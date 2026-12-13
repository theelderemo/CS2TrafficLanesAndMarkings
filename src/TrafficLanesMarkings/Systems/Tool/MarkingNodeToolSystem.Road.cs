using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    // A road (one edge between two nodes) as the thing being edited. The edge then takes the
    // node's place as the owner of the lines and fills (_selectedNode holds it, the state is
    // NodeSelected), so drawing works as at a junction; _selectedEdge says it is a road.
    public partial class MarkingNodeToolSystem
    {
        // A click on a road that touches the selected junction switches to the road only this far
        // from the junction's centre, in metres. Nearer, the click is aimed at the junction's dots
        // and lines on that road (the setback row sits 8 m into it) and only collapses the panel
        // rows, as before roads could be selected.
        private const float kSwitchToRoadDistanceM = 20f;

        private Entity _selectedEdge;
        private Entity _lastSelectedEdge;
        // Road a click would select, for the overlay.
        private Entity _hoveredEdge;

        public Entity SelectedEdge => _selectedEdge;
        public Entity HoveredEdge => _hoveredEdge;

        // Result of the last change along the stretch (Shift), shown in the panel until another
        // road is selected; the tick counts the changes.
        public int StretchApplied { get; private set; }
        public int StretchSkipped { get; private set; }
        public int StretchTick { get; private set; }

        private static bool ShiftHeld => UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.shiftKey.isPressed;

        public void ReportStretch(int applied, int skipped)
        {
            StretchApplied = applied;
            StretchSkipped = skipped;
            StretchTick++;
        }

        private readonly Dictionary<int, int> _stretchMap = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _stretchLineMap = new Dictionary<int, int>();

        /// <summary>Shift+click on a road: the line just drawn (or removed) between the two dots
        /// is drawn (or removed) on every road of the stretch whose lanes match, mirrored where a
        /// road runs the other way.</summary>
        private void ToggleLineAlongStretch(MarkingLine line, bool added)
        {
            Entity edge = _selectedEdge;
            MarkingEdgeLines.ForEachInStretch(EntityManager, edge, (target, sameWay) =>
            {
                MarkingRoadDrawing.MapForStretch(EntityManager, edge, target, sameWay, _stretchMap);
                return added
                    ? MarkingRoadDrawing.AddLine(EntityManager, edge, line, target, _stretchMap) >= 0
                    : MarkingRoadDrawing.RemoveLine(EntityManager, edge, line, target, _stretchMap);
            }, out int applied, out int skipped);
            ReportStretch(applied + 1, skipped);
            log.Debug($"tool: line {(added ? "drawn" : "removed")} along the stretch of road #{edge.Index}: {applied} other road(s), {skipped} skipped");
        }

        /// <summary>Shift+click closing a fill on a road: the same fill on every road of the
        /// stretch whose lanes match. A vertex on a crossing of two lines needs both lines on
        /// that road.</summary>
        private void AddAreaAlongStretch(int areaIndex)
        {
            Entity edge = _selectedEdge;
            var lines = EntityManager.HasBuffer<MarkingLine>(edge) ? EntityManager.GetBuffer<MarkingLine>(edge, isReadOnly: true).ToNativeArray(Unity.Collections.Allocator.Temp) : default;
            MarkingEdgeLines.ForEachInStretch(EntityManager, edge, (target, sameWay) =>
            {
                MarkingRoadDrawing.MapForStretch(EntityManager, edge, target, sameWay, _stretchMap);
                _stretchLineMap.Clear();
                if (lines.IsCreated && EntityManager.HasBuffer<MarkingLine>(target))
                {
                    var targetLines = EntityManager.GetBuffer<MarkingLine>(target, isReadOnly: true);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (!_stretchMap.TryGetValue(lines[i].sourceGapIndex, out int a) || !_stretchMap.TryGetValue(lines[i].targetGapIndex, out int b)) continue;
                        int found = MarkingRoadDrawing.FindLine(targetLines, target, a, b);
                        if (found >= 0) _stretchLineMap[i] = found;
                    }
                }
                return MarkingRoadDrawing.AddArea(EntityManager, edge, areaIndex, target, _stretchMap, _stretchLineMap);
            }, out int applied, out int skipped);
            if (lines.IsCreated) lines.Dispose();
            ReportStretch(applied + 1, skipped);
            log.Debug($"tool: fill copied along the stretch of road #{edge.Index}: {applied} other road(s), {skipped} skipped");
        }

        /// <summary>The road under the cursor that a click would select, or Entity.Null.</summary>
        private Entity RoadUnderCursor()
        {
            if (!HitSomething || HoveredNode != Entity.Null) return Entity.Null;
            Entity hit = HitEntity;
            return EntityManager.HasComponent<Edge>(hit) && EntityManager.HasComponent<EdgeGeometry>(hit) && RouteUtils.IsRoad(EntityManager, hit)
                ? hit
                : Entity.Null;
        }

        /// <summary>Called after the dot, line and area hover tests of the frame.</summary>
        private void UpdateRoadHover()
        {
            Entity road = RoadUnderCursor();
            if (_state == MarkingToolState.Default)
                _hoveredEdge = road;
            else if (_state == MarkingToolState.NodeSelected && _hoverIdx < 0 && _hoveredLineInGame < 0 && _hoveredAreaInGame < 0 && ShouldSwitchToRoad(road))
                _hoveredEdge = road;
            else
                _hoveredEdge = Entity.Null;
        }

        /// <summary>From a selected junction or road: whether a click on <paramref name="road"/>
        /// should switch to that road.</summary>
        private bool ShouldSwitchToRoad(Entity road)
        {
            if (road == Entity.Null || road == _selectedEdge) return false;
            if (_selectedEdge != Entity.Null) return true;
            if (!RouteUtils.Touches(EntityManager, road, _selectedNode)) return true;
            if (!EntityManager.HasComponent<Node>(_selectedNode)) return true;
            float3 centre = EntityManager.GetComponentData<Node>(_selectedNode).m_Position;
            return math.distance(centre.xz, CursorWorldPos.xz) > kSwitchToRoadDistanceM;
        }

        private void SelectEdge(Entity edge)
        {
            SelectNode(edge);
            if (edge != _lastSelectedEdge) StretchApplied = StretchSkipped = 0;
            _lastSelectedEdge = edge;
            _selectedEdge = edge;
            log.Debug($"tool: selected road edge #{edge.Index}");
        }

        /// <summary>Starting curvature of a line drawn on a road: a line along the road follows
        /// its bend (both dots' tangents run along the chord), any other one is straight, since a
        /// line across the road or a diagonal between rows is straight in real paint. At a
        /// junction the adaptive arc is used instead.</summary>
        private static float RoadLineCurvature(MarkingEndpoint src, MarkingEndpoint dst)
        {
            float2 chord = math.normalizesafe(dst.position.xz - src.position.xz);
            bool along = math.abs(math.dot(src.tangent, chord)) > 0.5f && math.abs(math.dot(dst.tangent, chord)) > 0.5f;
            return along ? MarkingCurveBuilder.AdaptivePullFactor(src, dst) : 0f;
        }
    }
}
