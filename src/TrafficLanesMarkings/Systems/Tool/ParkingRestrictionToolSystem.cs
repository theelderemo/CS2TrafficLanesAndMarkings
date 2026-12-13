using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Parking Restrictions: every road side with roadside parking near the camera carries an
    /// icon; a click on the icon, or on that side of the road, bans parking there or allows it
    /// again. Shift+click does the whole stretch between two junctions. The ban is saved on
    /// the edge (<see cref="ParkingBan"/>) and becomes the game's "parking disabled" lane flag
    /// (ParkingBanSystem).
    ///
    /// There is nothing to select. The persistent overlay shows only the bans.
    /// </summary>
    public partial class ParkingRestrictionToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "parkingRestrictions";

        // Hint key; needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "parkingRestrictions";

        private const float kIconMaxDistance = 350f;
        private const int kSummaryMaxEdges = 120;
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;
        private const float kSideRingDiameter = 5f;
        private const int kRouteMaxRings = 60;

        public override string toolID => nameof(TrafficLanesMarkings) + ".ParkingRestrictionTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleParkingRestrictionTool;
        public override string HintKey => kHint;

        private EntityQuery _roadQuery;
        private EntityQuery _banQuery;
        private bool _shift;

        // The road side a click would change; edge is Entity.Null for none.
        private ParkingSide _hovered;
        private readonly List<ParkingSide> _sides = new List<ParkingSide>();
        private readonly List<ParkingSide> _scratch = new List<ParkingSide>();
        private readonly List<RouteEdge> _route = new List<RouteEdge>();

        // The sides near the camera, for the active and the persistent overlay.
        private readonly List<ParkingSide> _summary = new List<ParkingSide>();
        private readonly List<(float distanceSq, Entity edge)> _near = new List<(float, Entity)>();
        private float3 _summaryCenter;
        private float _nextSummaryTime;
        private int _fastRefreshFrames;
        private OverlayLevel _summaryLevel;

        protected override void OnCreate()
        {
            base.OnCreate();
            _roadQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<SubLane>(), ComponentType.ReadOnly<Road>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _banQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<SubLane>(), ComponentType.ReadOnly<ParkingBan>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnToolActivated()
        {
            _hovered = default;
            _nextSummaryTime = 0f;
        }

        protected override void OnToolDeactivated()
        {
            _hovered = default;
            _shift = false;
        }

        protected override void OnToolUpdate()
        {
            var keyboard = Keyboard.current;
            _shift = keyboard != null && keyboard.shiftKey.isPressed;

            _hovered = default;
            if (!InputManager.instance.mouseOverUI)
            {
                int icon = FindIconUnderCursor();
                if (icon >= 0)
                {
                    _hovered = _summary[icon];
                }
                else if (HitSomething && ParkingRestrictionUtils.CollectSides(EntityManager, HitEntity, _sides))
                {
                    // On the road itself: the side of the centre line the cursor is on.
                    var bezier = EntityManager.GetComponentData<Curve>(HitEntity).m_Bezier;
                    MathUtils.Distance(bezier.xz, CursorWorldPos.xz, out float t);
                    float3 tangent = MathUtils.Tangent(bezier, t);
                    float2 right = math.normalizesafe(new float2(tangent.z, -tangent.x));
                    bool onRight = math.dot(CursorWorldPos.xz - MathUtils.Position(bezier, t).xz, right) >= 0f;
                    RoadSides wanted = onRight ? RoadSides.Right : RoadSides.Left;
                    for (int i = 0; i < _sides.Count; i++)
                    {
                        if (_sides[i].side == wanted) _hovered = _sides[i];
                    }
                }
            }
            // The summary is up to half a second old.
            if (_hovered.edge != Entity.Null)
            {
                if (!SpeedLimitUtils.IsEligible(EntityManager, _hovered.edge)) _hovered = default;
                else _hovered.banned = (ParkingRestrictionUtils.Get(EntityManager, _hovered.edge) & _hovered.side) != 0;
            }

            if (RightClicked) CloseTool();
        }

        /// <summary>The icon under the mouse, compared in screen space because the icons keep
        /// their size on screen whatever the zoom.</summary>
        private int FindIconUnderCursor()
        {
            if (_summary.Count == 0) return -1;
            var cam = Camera.main;
            if (cam == null) return -1;

            Vector3 mouse = InputManager.instance.mousePosition;
            int best = -1;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < _summary.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(_summary[i].position);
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

        protected override void OnClick()
        {
            if (_hovered.edge == Entity.Null) return;
            bool ban = !_hovered.banned;
            int changed = 0;
            if (_shift)
            {
                SpeedLimitUtils.CollectRoute(EntityManager, _hovered.edge, _route);
                for (int i = 0; i < _route.Count; i++)
                {
                    RoadSides side = _route[i].flipped ? ParkingRestrictionUtils.Flip(_hovered.side) : _hovered.side;
                    if (ParkingRestrictionUtils.Set(EntityManager, _route[i].edge, side, ban, _scratch)) changed++;
                }
            }
            else if (ParkingRestrictionUtils.Set(EntityManager, _hovered.edge, _hovered.side, ban, _scratch))
            {
                changed++;
            }
            log.Debug($"ParkingRestrictionToolSystem: edge {_hovered.edge.Index} {_hovered.side}: {(ban ? "banned" : "allowed")}, {changed} changed");
            _fastRefreshFrames = kFastRefreshFrames;
        }

        // Nothing to step back from: Esc and right-click close the tool.
        protected override bool StepBack() => false;

        // Right-click is handled in OnToolUpdate through RightClicked.
        protected override bool OnSecondaryClick() => false;

        public override void CollectRings(List<HoverRing> rings)
        {
            if (_hovered.edge == Entity.Null) return;
            rings.Add(new HoverRing
            {
                position = _hovered.position,
                diameter = kSideRingDiameter,
                style = applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal,
            });

            // With Shift held, the rest of the stretch a click would cover.
            if (!_shift) return;
            SpeedLimitUtils.CollectRoute(EntityManager, _hovered.edge, _route);
            for (int i = 1; i < _route.Count && i <= kRouteMaxRings; i++)
            {
                if (!ParkingRestrictionUtils.CollectSides(EntityManager, _route[i].edge, _scratch)) continue;
                RoadSides side = _route[i].flipped ? ParkingRestrictionUtils.Flip(_hovered.side) : _hovered.side;
                for (int k = 0; k < _scratch.Count; k++)
                {
                    if (_scratch[k].side == side)
                        rings.Add(new HoverRing { position = _scratch[k].position, diameter = kSideRingDiameter, style = HoverRingStyle.Normal });
                }
            }
        }

        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            if (level == OverlayLevel.Persistent && (Mod.Settings == null || !Mod.Settings.PersistentParkingRestrictions || !CitySettingsSystem.IsOn(Feature.ParkingRestrictions)))
                return;

            RefreshSummary(cameraPosition, level);
            for (int i = 0; i < _summary.Count; i++)
            {
                var side = _summary[i];
                if (level == OverlayLevel.Persistent && !side.banned) continue;
                bool hovered = level == OverlayLevel.Active && side.edge == _hovered.edge && side.side == _hovered.side;
                icons.Add(new WorldIcon
                {
                    id = (side.edge.Index << 2) | (side.side == RoadSides.Right ? 2 : 1),
                    position = side.position,
                    kind = side.banned ? WorldIconKind.ParkingBanned : WorldIconKind.ParkingAllowed,
                    highlight = hovered,
                });
            }
        }

        /// <summary>Rebuilds the list of road sides with parking near the camera: all of them
        /// for the active tool, only roads with a ban for the persistent overlay.</summary>
        private void RefreshSummary(float3 cameraPosition, OverlayLevel level)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _summaryCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && level == _summaryLevel && now < _nextSummaryTime) return;

            _nextSummaryTime = now + kRefreshSeconds;
            _summaryCenter = cameraPosition;
            _summaryLevel = level;
            _summary.Clear();
            _near.Clear();

            float maxDistanceSq = kIconMaxDistance * kIconMaxDistance;
            var query = level == OverlayLevel.Active ? _roadQuery : _banQuery;
            using (var edges = query.ToEntityArray(Allocator.Temp))
            using (var curves = query.ToComponentDataArray<Curve>(Allocator.Temp))
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    float3 middle = (curves[i].m_Bezier.a + curves[i].m_Bezier.d) * 0.5f;
                    float distanceSq = math.distancesq(middle, cameraPosition);
                    if (distanceSq <= maxDistanceSq) _near.Add((distanceSq, edges[i]));
                }
            }
            _near.Sort((a, b) => a.distanceSq.CompareTo(b.distanceSq));

            int counted = 0;
            for (int n = 0; n < _near.Count && counted < kSummaryMaxEdges; n++)
            {
                if (!ParkingRestrictionUtils.CollectSides(EntityManager, _near[n].edge, _scratch)) continue;
                counted++;
                _summary.AddRange(_scratch);
            }
        }
    }
}
