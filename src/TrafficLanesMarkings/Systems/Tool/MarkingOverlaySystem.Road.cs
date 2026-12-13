using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Utilities;
using static TrafficLanesMarkings.Systems.Tool.OverlayPalette;

namespace TrafficLanesMarkings.Systems.Tool
{
    // Overlay of a road in the marking tool: the road under the cursor, the selected road, the
    // line hovered in the panel, and with Shift the stretch a Shift+click would change.
    public partial class MarkingOverlaySystem
    {
        // On a road only the dots this near the cursor are drawn, in metres: a long road has
        // hundreds. The rows are 8 m apart, so this shows about ten rows.
        private const float kRoadDotRadiusM = 40f;

        // Kerb outline of a road under the cursor, and of the selected one.
        private const float kRoadOutlineWidth = 0.25f;
        private static readonly Color kColRoadHover = new Color(0.30f, 0.95f, 1.00f, 0.45f);
        private static readonly Color kColRoadSelected = new Color(0.30f, 0.95f, 1.00f, 0.85f);
        private static readonly Color kColRoadStretch = new Color(1.00f, 0.85f, 0.20f, 0.60f);

        private readonly List<Entity> _stretchEdges = new List<Entity>();
        private readonly List<RouteEdge> _stretchScratch = new List<RouteEdge>();
        private Entity _stretchFor;

        /// <summary>Whether a dot of the selected owner is drawn: always at a junction, near the
        /// cursor on a road.</summary>
        private bool ShowRoadDot(float3 position)
        {
            if (_tool.SelectedEdge == Entity.Null) return true;
            float3 cursor = _tool.CursorWorldPos;
            if (cursor.Equals(float3.zero)) return false;
            return math.distancesq(position.xz, cursor.xz) <= kRoadDotRadiusM * kRoadDotRadiusM;
        }

        /// <summary>The road a click would select, and the selected road with the line hovered
        /// in the panel and, with Shift, its stretch.</summary>
        private void DrawRoads(OverlayRenderSystem.Buffer buf)
        {
            if (_tool.HoveredEdge != Entity.Null)
                DrawRoadOutline(buf, _tool.HoveredEdge, kColRoadHover);

            Entity edge = _tool.SelectedEdge;
            if (edge == Entity.Null || !EntityManager.Exists(edge)) return;

            if (Keyboard.current != null && Keyboard.current.shiftKey.isPressed)
            {
                if (_stretchFor != edge)
                {
                    _stretchFor = edge;
                    RouteUtils.CollectStretch(EntityManager, edge, _stretchEdges, _stretchScratch);
                }
                for (int i = 0; i < _stretchEdges.Count; i++)
                    if (_stretchEdges[i] != edge) DrawRoadOutline(buf, _stretchEdges[i], kColRoadStretch);
            }
            else
            {
                _stretchFor = Entity.Null;
            }

            DrawRoadOutline(buf, edge, kColRoadSelected);
            if (_uiSystem.TryGetHoveredRoadLine(out Entity rowEdge, out float lateral) && rowEdge == edge
                && MarkingEdgeLineExtractor.TryGetBoundaryCurves(EntityManager, edge, lateral, out var start, out var end))
            {
                buf.DrawCurve(kColHighlightedCurve, start, kHoveredSegmentCurveWidth);
                buf.DrawCurve(kColHighlightedCurve, end, kHoveredSegmentCurveWidth);
            }
        }

        private void DrawRoadOutline(OverlayRenderSystem.Buffer buf, Entity edge, Color color)
        {
            if (!EntityManager.HasComponent<EdgeGeometry>(edge)) return;
            var geometry = EntityManager.GetComponentData<EdgeGeometry>(edge);
            DrawKerb(buf, geometry.m_Start.m_Left, color);
            DrawKerb(buf, geometry.m_Start.m_Right, color);
            DrawKerb(buf, geometry.m_End.m_Left, color);
            DrawKerb(buf, geometry.m_End.m_Right, color);
        }

        private static void DrawKerb(OverlayRenderSystem.Buffer buf, Bezier4x3 curve, Color color)
        {
            if (math.distancesq(curve.a, curve.d) < 0.0001f) return;
            buf.DrawCurve(color, curve, kRoadOutlineWidth);
        }
    }
}
