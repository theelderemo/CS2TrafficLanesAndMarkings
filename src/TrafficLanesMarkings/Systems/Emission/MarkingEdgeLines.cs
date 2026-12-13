using System;
using System.Collections.Generic;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// Reading and writing the player's settings for the game's lines along a road
    /// (<see cref="MarkingEdgeLine"/>, and <see cref="MarkingOverride"/> on the edge for the
    /// whole road). Every write tags the edge Updated, so the secondary lane pass paints it
    /// again in the same frame's Modification4B. Main thread.
    /// </summary>
    public static class MarkingEdgeLines
    {
        /// <summary>Index of the setting for the line at <paramref name="lateralM"/>, or -1.</summary>
        public static int Find(DynamicBuffer<MarkingEdgeLine> lines, float lateralM)
        {
            for (int i = 0; i < lines.Length; i++)
                if (math.abs(lines[i].lateralM - lateralM) < MarkingEdgeLine.kMatchM) return i;
            return -1;
        }

        /// <summary>Sets one line: <paramref name="mode"/> null gives it back to the game.
        /// False when nothing changed.</summary>
        public static bool Set(EntityManager em, Entity edge, float lateralM, MarkingEdgeLineMode? mode, int style)
        {
            if (!em.HasBuffer<MarkingEdgeLine>(edge))
            {
                if (mode == null) return false;
                em.AddBuffer<MarkingEdgeLine>(edge);
            }
            var lines = em.GetBuffer<MarkingEdgeLine>(edge);
            int found = Find(lines, lateralM);
            if (mode == null)
            {
                if (found < 0) return false;
                lines.RemoveAt(found);
                if (lines.Length == 0) em.RemoveComponent<MarkingEdgeLine>(edge);
            }
            else
            {
                var entry = new MarkingEdgeLine
                {
                    lateralM = lateralM,
                    mode = mode.Value,
                    style = style,
                    signature = LaneConnectorUtils.Signature(em, edge),
                };
                if (found >= 0)
                {
                    var old = lines[found];
                    if (old.mode == entry.mode && (entry.mode != MarkingEdgeLineMode.Restyled || old.style == entry.style)) return false;
                    lines[found] = entry;
                }
                else
                {
                    lines.Add(entry);
                }
            }
            em.MarkUpdated(edge);
            return true;
        }

        public static bool IsHiddenWhole(EntityManager em, Entity edge)
            => edge != Entity.Null
               && em.HasComponent<MarkingOverride>(edge)
               && em.GetComponentData<MarkingOverride>(edge).HideAll;

        /// <summary>Hides or shows every one of the game's markings on the road, the junction's
        /// "vanilla markings" switch. False when nothing changed.</summary>
        public static bool SetHiddenWhole(EntityManager em, Entity edge, bool hidden)
        {
            if (IsHiddenWhole(em, edge) == hidden) return false;
            if (!hidden)
                em.RemoveComponent<MarkingOverride>(edge);
            else if (em.HasComponent<MarkingOverride>(edge))
                em.SetComponentData(edge, new MarkingOverride { hide = MarkingCategory.All });
            else
                em.AddComponentData(edge, new MarkingOverride { hide = MarkingCategory.All });
            em.MarkUpdated(edge);
            return true;
        }

        /// <summary>Gives every line of the road back to the game.</summary>
        public static void Reset(EntityManager em, Entity edge)
        {
            if (em.HasBuffer<MarkingEdgeLine>(edge)) em.RemoveComponent<MarkingEdgeLine>(edge);
            if (em.HasComponent<MarkingOverride>(edge)) em.RemoveComponent<MarkingOverride>(edge);
            em.MarkUpdated(edge);
        }

        public static bool HasAny(EntityManager em, Entity edge)
            => em.HasBuffer<MarkingEdgeLine>(edge) || em.HasComponent<MarkingOverride>(edge);

        /// <summary>Records the lane layout a road's drawn lines and fills belong to, the
        /// first time something is drawn on it.</summary>
        public static void EnsureLayout(EntityManager em, Entity edge)
        {
            if (edge == Entity.Null || em.HasComponent<MarkingRoadSettings>(edge)) return;
            em.AddComponentData(edge, new MarkingRoadSettings { signature = LaneConnectorUtils.Signature(em, edge) });
        }

        /// <summary>Removes what was drawn on the road when its lane layout changed: the dots
        /// it is anchored to are numbered by the layout. Called by SegmentRuleSystem for edges
        /// being rebuilt; true when something went.</summary>
        public static bool RemoveStaleDrawn(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<MarkingRoadSettings>(edge)) return false;
            uint signature = LaneConnectorUtils.Signature(em, edge);
            if (signature == 0 || em.GetComponentData<MarkingRoadSettings>(edge).signature == signature) return false;
            Topology.MarkingTopologySystem.ClearDrawn(em, edge);
            em.SetComponentData(edge, new MarkingRoadSettings { signature = signature });
            return true;
        }

        /// <summary>Removes the settings made for another lane layout. Called by
        /// SegmentRuleSystem for edges being rebuilt; returns how many went.</summary>
        public static int RemoveStale(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<MarkingEdgeLine>(edge)) return 0;
            uint signature = LaneConnectorUtils.Signature(em, edge);
            if (signature == 0) return 0;
            var lines = em.GetBuffer<MarkingEdgeLine>(edge);
            int removed = 0;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                if (lines[i].signature == signature) continue;
                lines.RemoveAt(i);
                removed++;
            }
            if (lines.Length == 0) em.RemoveComponent<MarkingEdgeLine>(edge);
            return removed;
        }

        private static readonly List<MarkingEdgeLine> s_Scratch = new List<MarkingEdgeLine>();

        /// <summary>Copies the road's settings to a piece of it after a split (SegmentRuleSystem).
        /// Lateral positions are seen along the edge, so they are mirrored for a piece that runs
        /// the other way; a setting whose line the piece does not have (another lane layout) is
        /// left behind.</summary>
        public static void CarryOver(EntityManager em, Entity from, Entity piece, bool sameWay)
        {
            MarkingRoadDrawing.CarryOver(em, from, piece, sameWay);
            if (em.HasComponent<MarkingOverride>(from) && !em.HasComponent<MarkingOverride>(piece))
                em.AddComponentData(piece, em.GetComponentData<MarkingOverride>(from));
            if (!em.HasBuffer<MarkingEdgeLine>(from) || em.HasBuffer<MarkingEdgeLine>(piece)) return;

            uint signature = LaneConnectorUtils.Signature(em, piece);
            s_Scratch.Clear();
            var source = em.GetBuffer<MarkingEdgeLine>(from, isReadOnly: true);
            for (int i = 0; i < source.Length; i++)
            {
                var entry = source[i];
                entry.lateralM = sameWay ? entry.lateralM : -entry.lateralM;
                entry.signature = signature;
                s_Scratch.Add(entry);
            }
            FilterToBoundaries(em, piece, s_Scratch);
            if (s_Scratch.Count == 0) return;
            var target = em.AddBuffer<MarkingEdgeLine>(piece);
            for (int i = 0; i < s_Scratch.Count; i++) target.Add(s_Scratch[i]);
        }

        private static readonly List<float> s_Boundaries = new List<float>();

        /// <summary>Drops the entries whose line the edge does not have.</summary>
        private static void FilterToBoundaries(EntityManager em, Entity edge, List<MarkingEdgeLine> entries)
        {
            MarkingEdgeLineExtractor.CollectBoundaries(em, edge, s_Boundaries);
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                bool found = false;
                for (int b = 0; b < s_Boundaries.Count && !found; b++)
                    found = math.abs(s_Boundaries[b] - entries[i].lateralM) < MarkingEdgeLine.kMatchM;
                if (!found) entries.RemoveAt(i);
            }
        }

        private static readonly List<Entity> s_Stretch = new List<Entity>();
        private static readonly List<RouteEdge> s_StretchWalk = new List<RouteEdge>();

        /// <summary>Runs <paramref name="apply"/> on every other road of the stretch between the
        /// two nearest junctions (RouteUtils.CollectStretch) whose lanes match the given one's:
        /// same road type and LaneConnectorUtils.Signature. <c>sameWay</c> is false for a road
        /// that runs the other way. apply returns false for a road it could not use; such roads
        /// and the ones that do not match are counted in <paramref name="skipped"/>.</summary>
        public static void ForEachInStretch(EntityManager em, Entity edge, Func<Entity, bool, bool> apply, out int applied, out int skipped)
        {
            applied = skipped = 0;
            RouteUtils.CollectStretch(em, edge, s_Stretch, s_StretchWalk);
            uint signature = LaneConnectorUtils.Signature(em, edge);
            Entity prefab = em.GetComponentData<PrefabRef>(edge).m_Prefab;
            for (int i = 0; i < s_StretchWalk.Count; i++)
            {
                Entity target = s_StretchWalk[i].edge;
                if (target == edge || !s_Stretch.Contains(target)) continue;
                bool matches = em.GetComponentData<PrefabRef>(target).m_Prefab == prefab
                               && LaneConnectorUtils.Signature(em, target) == signature;
                if (matches && apply(target, !s_StretchWalk[i].flipped)) applied++;
                else skipped++;
            }
        }

        /// <summary>Whether the edge has a line at <paramref name="lateralM"/>.</summary>
        public static bool HasBoundary(EntityManager em, Entity edge, float lateralM)
        {
            MarkingEdgeLineExtractor.CollectBoundaries(em, edge, s_Boundaries);
            for (int b = 0; b < s_Boundaries.Count; b++)
                if (math.abs(s_Boundaries[b] - lateralM) < MarkingEdgeLine.kMatchM) return true;
            return false;
        }
    }
}
