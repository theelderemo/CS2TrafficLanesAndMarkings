using Colossal.Mathematics;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using Edge = Game.Net.Edge;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// The rule behind "hide crosswalk paint" (<see cref="MarkingApproach"/> on the junction's
    /// node): which road a crosswalk lane crosses, and whether that road's paint is hidden.
    /// One place for the marking pass (CustomSecondaryLaneSystem.TlmHideCrosswalk) and
    /// <see cref="CrosswalkPaintSystem"/>. Called from a Burst job: lookups and buffers only.
    /// </summary>
    public static class CrosswalkPaint
    {
        /// <summary>The road a crosswalk lane of <paramref name="node"/> crosses. A crosswalk
        /// can be split into pieces at medians, so it is matched to a road by where it is: the
        /// road whose node-side cap is nearest to <paramref name="middle"/>, the middle of the
        /// piece. Entity.Null when the node has no road with geometry.</summary>
        public static Entity CrossedRoad(Entity node, float2 middle, DynamicBuffer<ConnectedEdge> connected,
            ref ComponentLookup<Edge> edges, ref ComponentLookup<EdgeGeometry> geometries)
        {
            Entity nearest = Entity.Null;
            float best = float.MaxValue;
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!edges.TryGetComponent(edge, out Edge ends) || !geometries.TryGetComponent(edge, out var geometry)) continue;
                Line2.Segment cap;
                if (ends.m_Start == node) cap = new Line2.Segment(geometry.m_Start.m_Left.a.xz, geometry.m_Start.m_Right.a.xz);
                else if (ends.m_End == node) cap = new Line2.Segment(geometry.m_End.m_Left.d.xz, geometry.m_End.m_Right.d.xz);
                else continue;
                float distance = MathUtils.Distance(cap, middle, out _);
                if (distance < best) { best = distance; nearest = edge; }
            }
            return nearest;
        }

        /// <summary>Whether <paramref name="road"/> is set to hide its crosswalk paint.</summary>
        public static bool IsHidden(DynamicBuffer<MarkingApproach> approaches, Entity road)
        {
            if (road == Entity.Null) return false;
            for (int i = 0; i < approaches.Length; i++)
                if (approaches[i].edge == road) return (approaches[i].flags & MarkingApproachFlags.HideCrosswalkPaint) != 0;
            return false;
        }
    }
}
