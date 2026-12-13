using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Topology;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The marking panel's settings beyond lines and areas: the junction's automatic / manual
    // switch, crosswalk paint per approach, the offset of the picked dot, and line fills.
    public partial class TLMUISystem
    {
        // Approach row hovered in the panel (-1 = none); MarkingOverlaySystem draws its cap.
        private int _uiHoveredApproach = -1;
        public int UIHoveredApproachIndex => _uiHoveredApproach;

        private readonly List<Entity> _markingApproachScratch = new List<Entity>(8);

        private void CreateMarkingRuleBindings()
        {
            CreateTrigger<int>("SetAutoMode", OnSetAutoMode);
            CreateTrigger<int>("ToggleApproachCrosswalk", OnToggleApproachCrosswalk);
            CreateTrigger<int>("SetHoveredApproach", OnSetHoveredApproach);
            CreateTrigger<int>("SetSourceDotOffset", OnSetSourceDotOffset);
            CreateTrigger<int, int>("SetAreaFillKind", OnSetAreaFillKind);
            CreateTrigger<int, int>("SetAreaFillAngle", OnSetAreaFillAngle);
            CreateTrigger<int, int>("SetAreaFillSpacing", OnSetAreaFillSpacing);
            CreateTrigger<int, int>("SetAreaFillLineStyle", OnSetAreaFillLineStyle);
        }

        /// <summary>The roads entering the junction, in ConnectedEdge order: the panel's
        /// approach rows and the overlay's highlight use the same list.</summary>
        public static void CollectApproachEdges(EntityManager em, Entity node, List<Entity> into)
        {
            into.Clear();
            if (node == Entity.Null || !em.HasBuffer<ConnectedEdge>(node)) return;
            var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!em.HasComponent<Edge>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start == node || ends.m_End == node) into.Add(edge);
            }
        }

        private static MarkingApproachFlags GetApproachFlags(EntityManager em, Entity node, Entity edge)
        {
            if (!em.HasBuffer<MarkingApproach>(node)) return MarkingApproachFlags.None;
            var approaches = em.GetBuffer<MarkingApproach>(node, isReadOnly: true);
            for (int i = 0; i < approaches.Length; i++)
                if (approaches[i].edge == edge) return approaches[i].flags;
            return MarkingApproachFlags.None;
        }

        private MarkingAutoMode GetAutoMode(Entity node)
            => node != Entity.Null && EntityManager.HasComponent<MarkingNodeSettings>(node)
                ? EntityManager.GetComponentData<MarkingNodeSettings>(node).autoMode
                : MarkingAutoMode.Automatic;

        private void HashMarkingRules(ref Fnv1a h, Entity node)
        {
            h.Add((int)GetAutoMode(node));
            h.Add(AutoMarkingSystem.GlobalOn);
            CollectApproachEdges(EntityManager, node, _markingApproachScratch);
            h.Add(_markingApproachScratch.Count);
            for (int i = 0; i < _markingApproachScratch.Count; i++)
                h.Add((uint)GetApproachFlags(EntityManager, node, _markingApproachScratch[i]));
            bool hasDot = _tool.TryGetSourceDot(out var dot);
            h.Add(hasDot);
            if (hasDot) h.Add(MarkingEndpointExtractor.GetOffset(EntityManager, node, dot.edge, dot.gapIndex));
        }

        private void FillMarkingRules(PanelStateVM vm, Entity node)
        {
            vm.autoMode = (int)GetAutoMode(node);
            vm.autoGlobalOn = AutoMarkingSystem.GlobalOn;
            CollectApproachEdges(EntityManager, node, _markingApproachScratch);
            vm.approaches = new ApproachVM[_markingApproachScratch.Count];
            for (int i = 0; i < _markingApproachScratch.Count; i++)
            {
                vm.approaches[i] = new ApproachVM
                {
                    approachIndex = i,
                    hideCrosswalk = (GetApproachFlags(EntityManager, node, _markingApproachScratch[i]) & MarkingApproachFlags.HideCrosswalkPaint) != 0,
                };
            }
            vm.hasSourceDot = _tool.TryGetSourceDot(out var dot);
            vm.sourceDotOffsetM = vm.hasSourceDot ? MarkingEndpointExtractor.GetOffset(EntityManager, node, dot.edge, dot.gapIndex) : 0f;
        }

        /// <summary>0 automatic, 1 manual. AutoMarkingSystem sees the change through its change
        /// filter and repaints the junction.</summary>
        private void OnSetAutoMode(int mode)
        {
            if (!TryGetSelectedNode("SetAutoMode", out var node)) return;
            var value = mode == 1 ? MarkingAutoMode.Manual : MarkingAutoMode.Automatic;
            if (EntityManager.HasComponent<MarkingNodeSettings>(node))
                EntityManager.SetComponentData(node, new MarkingNodeSettings { autoMode = value });
            else
                EntityManager.AddComponentData(node, new MarkingNodeSettings { autoMode = value });
            log.Debug($"UI: node#{node.Index} markings from traffic rules → {value}");
        }

        /// <summary>Hides or shows the game's crosswalk paint across one road; the crossing and
        /// its pedestrian lane stay. The node is rebuilt so the secondary lane pass redraws it.</summary>
        private void OnToggleApproachCrosswalk(int approachIndex)
        {
            if (!TryGetSelectedNode("ToggleApproachCrosswalk", out var node)) return;
            CollectApproachEdges(EntityManager, node, _markingApproachScratch);
            if (approachIndex < 0 || approachIndex >= _markingApproachScratch.Count) return;
            Entity edge = _markingApproachScratch[approachIndex];

            if (!EntityManager.HasBuffer<MarkingApproach>(node)) EntityManager.AddBuffer<MarkingApproach>(node);
            var approaches = EntityManager.GetBuffer<MarkingApproach>(node);
            int found = -1;
            for (int i = 0; i < approaches.Length; i++)
                if (approaches[i].edge == edge) { found = i; break; }
            var flags = found >= 0 ? approaches[found].flags : MarkingApproachFlags.None;
            flags ^= MarkingApproachFlags.HideCrosswalkPaint;
            if (found >= 0) approaches.RemoveAt(found);
            if (flags != MarkingApproachFlags.None) approaches.Add(new MarkingApproach { edge = edge, flags = flags });
            // Dropped approaches of roads no longer at the junction go with any edit.
            for (int i = approaches.Length - 1; i >= 0; i--)
                if (!_markingApproachScratch.Contains(approaches[i].edge)) approaches.RemoveAt(i);
            if (approaches.Length == 0) EntityManager.RemoveComponent<MarkingApproach>(node);
            EntityManager.MarkUpdated(node);
            log.Debug($"UI: node#{node.Index} approach {approachIndex} (edge #{edge.Index}) crosswalk paint → {((flags & MarkingApproachFlags.HideCrosswalkPaint) != 0 ? "hidden" : "shown")}");
        }

        private void OnSetHoveredApproach(int approachIndex)
        {
            _uiHoveredApproach = approachIndex;
        }

        /// <summary>Offset of the picked dot, in centimetres from the panel.</summary>
        private void OnSetSourceDotOffset(int centimetres)
        {
            _tool.SetSourceDotOffset(centimetres / 100f);
        }

        /// <summary>Applies an edit to one area's fill and has the node rebuilt: the stripe
        /// keys stay the same when only their geometry changes, so the old stripes must go
        /// with the node's lanes (see MarkingFillEmissionSystem).</summary>
        private void EditAreaFill(string command, int areaIndex, System.Func<MarkingArea, MarkingArea> edit)
        {
            if (!TryGetSelectedBuffer<MarkingArea>(command, out var node, out var areas) || !IsInRange(areas, areaIndex)) return;
            var before = areas[areaIndex];
            var after = edit(before);
            areas[areaIndex] = after;
            if (EntityManager.HasComponent<MarkingAreaTopologyState>(node))
                EntityManager.SetComponentData(node, new MarkingAreaTopologyState { combinedHash = 0 });
            EntityManager.MarkUpdated(node);
            log.Debug($"UI: {command} area#{areaIndex} on node#{node.Index} → kind={after.fillKind} angle={after.fillAngleDeg:0} spacing={after.fillSpacingM:0.0} style={(MarkingStyle)after.fillLineStyle}");
        }

        private void OnSetAreaFillKind(int areaIndex, int kind)
        {
            var value = (MarkingFillKind)math.clamp(kind, 0, (int)MarkingFillKind.Chevron);
            EditAreaFill("SetAreaFillKind", areaIndex, a =>
            {
                a.fillKind = value;
                // Areas from before version 2 of the buffer, or drawn without the defaults.
                if (a.fillSpacingM <= 0f) a.fillSpacingM = MarkingArea.kDefaultFillSpacingM;
                if (a.fillAngleDeg <= 0f) a.fillAngleDeg = MarkingArea.kDefaultFillAngleDeg;
                return a;
            });
        }

        private void OnSetAreaFillAngle(int areaIndex, int degrees)
            => EditAreaFill("SetAreaFillAngle", areaIndex, a => { a.fillAngleDeg = math.clamp(degrees, 10, 170); return a; });

        /// <summary>Spacing in decimetres from the panel.</summary>
        private void OnSetAreaFillSpacing(int areaIndex, int decimetres)
            => EditAreaFill("SetAreaFillSpacing", areaIndex, a =>
            {
                a.fillSpacingM = math.clamp(decimetres / 10f, MarkingArea.kMinFillSpacingM, MarkingArea.kMaxFillSpacingM);
                return a;
            });

        private void OnSetAreaFillLineStyle(int areaIndex, int style)
            => EditAreaFill("SetAreaFillLineStyle", areaIndex, a => { a.fillLineStyle = style; return a; });
    }
}
