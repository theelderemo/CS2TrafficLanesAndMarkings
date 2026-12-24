using System.Collections.Generic;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Signals
{
    /// <summary>One clickable light of the selected junction.</summary>
    public struct SignalItem
    {
        public Entity edge;
        public SignalMovements movement;
        public float3 position;
        public WorldIconKind icon;
        public int id;
    }

    /// <summary>A junction with a program, for the summary icons.</summary>
    public struct SignalMarker
    {
        public Entity node;
        public float3 position;
        public WorldIconKind icon;
        public float distanceSq;
    }

    /// <summary>
    /// What Manual and Timed Traffic Lights both put on the map: a light per way through the
    /// junction on each road (in a row across the road where its lanes enter, ordered as a
    /// driver sees them), one per crossing, and a marker on every junction with a program.
    /// </summary>
    public static class SignalItems
    {
        // Lights of one road sit this far apart across it, and this far out from where its
        // lanes enter the junction, in metres.
        private const float kSpacingM = 3.8f;
        private const float kSetbackM = 6f;
        public const float kMarkerMaxDistance = 500f;
        public const int kMaxMarkers = 150;

        public static void Build(EntityManager em, Entity node, List<SignalApproach> approaches, byte step, bool leftHandTraffic, List<SignalItem> items)
        {
            items.Clear();
            // Left to right as the driver sees them; the U-turn is on the side away from
            // the kerb.
            var order = leftHandTraffic
                ? new[] { SignalMovements.Left, SignalMovements.Ahead, SignalMovements.Right, SignalMovements.UTurn }
                : new[] { SignalMovements.UTurn, SignalMovements.Left, SignalMovements.Ahead, SignalMovements.Right };
            for (int a = 0; a < approaches.Count; a++)
            {
                var approach = approaches[a];
                SignalMovements green = TrafficLightProgramUtils.GetGreen(em, node, step, approach.edge);
                float2 inward = -approach.outward;
                float3 right = new float3(inward.y, 0f, -inward.x);
                float3 outward = new float3(approach.outward.x, 0f, approach.outward.y);
                int count = 0;
                for (int k = 0; k < order.Length; k++)
                {
                    if ((approach.movements & order[k]) != 0) count++;
                }
                float3 rowCentre = approach.vehicleAnchor + outward * kSetbackM;
                int place = 0;
                for (int k = 0; k < order.Length; k++)
                {
                    var movement = order[k];
                    if ((approach.movements & movement) == 0) continue;
                    float offset = (place - (count - 1) * 0.5f) * kSpacingM * WorldIconMetrics.SizeFactor;
                    place++;
                    items.Add(new SignalItem
                    {
                        edge = approach.edge,
                        movement = movement,
                        position = rowCentre + right * offset,
                        icon = IconFor(movement, (green & movement) != 0),
                        id = approach.edge.Index * 8 + Slot(movement),
                    });
                }
                if ((approach.movements & SignalMovements.Pedestrian) != 0)
                {
                    items.Add(new SignalItem
                    {
                        edge = approach.edge,
                        movement = SignalMovements.Pedestrian,
                        position = approach.crossingAnchor,
                        icon = IconFor(SignalMovements.Pedestrian, (green & SignalMovements.Pedestrian) != 0),
                        id = approach.edge.Index * 8 + Slot(SignalMovements.Pedestrian),
                    });
                }
            }
        }

        private static int Slot(SignalMovements movement)
        {
            switch (movement)
            {
                case SignalMovements.Left: return 0;
                case SignalMovements.Ahead: return 1;
                case SignalMovements.Right: return 2;
                case SignalMovements.UTurn: return 3;
                default: return 4;
            }
        }

        public static WorldIconKind IconFor(SignalMovements movement, bool green)
        {
            switch (movement)
            {
                case SignalMovements.Left: return green ? WorldIconKind.SignalLeftGreen : WorldIconKind.SignalLeftRed;
                case SignalMovements.Ahead: return green ? WorldIconKind.SignalAheadGreen : WorldIconKind.SignalAheadRed;
                case SignalMovements.Right: return green ? WorldIconKind.SignalRightGreen : WorldIconKind.SignalRightRed;
                case SignalMovements.UTurn: return green ? WorldIconKind.SignalUTurnGreen : WorldIconKind.SignalUTurnRed;
                default: return green ? WorldIconKind.SignalPedestrianGreen : WorldIconKind.SignalPedestrianRed;
            }
        }

        /// <summary>Index of the position under the mouse among <paramref name="positions"/>,
        /// compared on screen because the icons keep their size whatever the zoom; -1 for
        /// none.</summary>
        public static int HitTest(List<float3> positions)
        {
            if (positions.Count == 0) return -1;
            var cam = Camera.main;
            if (cam == null || InputManager.instance.mouseOverUI) return -1;
            Vector3 mouse = InputManager.instance.mousePosition;
            int best = -1;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(positions[i]);
                if (screen.z <= 0f) continue;
                float radius = WorldIconMetrics.HitRadiusPixels(WorldIconMetrics.Scale(screen.z));
                float dx = screen.x - mouse.x;
                float dy = screen.y - mouse.y;
                float distanceSq = dx * dx + dy * dy;
                if (distanceSq <= radius * radius && distanceSq < bestDistanceSq)
                {
                    best = i;
                    bestDistanceSq = distanceSq;
                }
            }
            return best;
        }

        /// <summary>Every junction with a program near the camera, nearest first.</summary>
        public static void CollectMarkers(EntityManager em, EntityQuery programQuery, float3 cameraPosition, List<SignalMarker> markers)
        {
            markers.Clear();
            float maxDistanceSq = kMarkerMaxDistance * kMarkerMaxDistance;
            using var nodes = programQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                Entity node = nodes[i];
                if (!em.HasComponent<Node>(node)) continue;
                float3 position = em.GetComponentData<Node>(node).m_Position;
                float distanceSq = math.distancesq(position, cameraPosition);
                if (distanceSq > maxDistanceSq) continue;
                var program = em.GetComponentData<TrafficLightProgram>(node);
                WorldIconKind icon;
                if (program.kind == TrafficLightProgramKind.Manual) icon = WorldIconKind.SignalProgramManual;
                else
                {
                    var timeline = em.GetComponentData<TrafficLightProgram>(TrafficLightProgramUtils.LeaderOf(em, node));
                    icon = (timeline.flags & TrafficLightProgramFlags.Running) != 0 ? WorldIconKind.SignalProgramRunning : WorldIconKind.SignalProgramTimed;
                }
                markers.Add(new SignalMarker { node = node, position = position, icon = icon, distanceSq = distanceSq });
            }
            if (markers.Count > kMaxMarkers)
            {
                markers.Sort((x, y) => x.distanceSq.CompareTo(y.distanceSq));
                markers.RemoveRange(kMaxMarkers, markers.Count - kMaxMarkers);
            }
        }

        public static EntityQueryDesc ProgramQueryDesc() => new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<TrafficLightProgram>() },
            None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
        };
    }
}
