using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Toggle Traffic Lights: click a junction to add or remove its traffic lights.
    ///
    /// The tool writes the game's own upgrade flags (<see cref="TrafficLightUtils"/>), so the
    /// result is the same as using the vanilla road-upgrade button, and records the choice on
    /// the node (TrafficLightChoice), so it outlasts a later change to the roads there and
    /// the "automatically add traffic lights" policy. While it is active every eligible
    /// junction near the camera carries an icon: lights, no lights, or locked (level
    /// crossings, where the game forces signals).
    ///
    /// Esc, or a right-click that is not a camera drag, leaves the tool.
    /// </summary>
    public partial class TrafficLightToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "trafficLights";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "trafficLights";
        public const string kMessageLevelCrossing = "trafficLights.levelCrossing";
        public const string kMessageRoundabout = "trafficLights.roundabout";

        // Icons are shown for junctions within this distance of the camera. Farther out they
        // would overlap into noise; the player moves closer to see more.
        private const float kIconMaxDistance = 500f;
        // Nearest junctions win when there are more than this.
        private const int kMaxIcons = 150;
        // The junction list is searched again at this interval, when the camera has moved this
        // far, and every frame for a moment after a click (the game needs a frame or two to
        // rebuild the junction).
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;

        public override string toolID => nameof(TrafficLanesMarkings) + ".TrafficLightTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleTrafficLightTool;
        public override string HintKey => kHint;

        private struct Candidate
        {
            public Entity node;
            public float3 position;
            public JunctionLightState state;
            public float distanceSq;
        }

        private EntityQuery _nodeQuery;
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private float3 _candidatesCenter;
        private float _nextRefreshTime;
        private int _fastRefreshFrames;

        private Entity _hovered;
        private JunctionLightState _hoveredState;

        protected override void OnCreate()
        {
            base.OnCreate();
            _nodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<ConnectedEdge>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnToolActivated()
        {
            _hovered = Entity.Null;
            _hoveredState = JunctionLightState.NotEligible;
            _candidates.Clear();
            _nextRefreshTime = 0f;
        }

        protected override void OnToolDeactivated()
        {
            _hovered = Entity.Null;
            _hoveredState = JunctionLightState.NotEligible;
            _candidates.Clear();
        }

        protected override void OnToolUpdate()
        {
            _hovered = ResolveHoveredJunction();
            _hoveredState = TrafficLightUtils.GetState(EntityManager, _hovered);
            if (_hoveredState == JunctionLightState.NotEligible) _hovered = Entity.Null;

            if (RightClicked)
            {
                log.Debug("TrafficLightToolSystem: right-click, closing");
                CloseTool();
            }
        }
        protected override void OnClick()
        {
            switch (_hoveredState)
            {
                case JunctionLightState.On:
                case JunctionLightState.Off:
                    bool turnOn = _hoveredState == JunctionLightState.Off;
                    if (TrafficLightUtils.SetLights(EntityManager, _hovered, turnOn, keepSigns: CitySettingsSystem.IsSet(PolicyId.PrioritySignsAtLights)))
                    {
                        log.Debug($"TrafficLightToolSystem: node {_hovered.Index} lights {(turnOn ? "on" : "off")}");
                        _fastRefreshFrames = kFastRefreshFrames;
                    }
                    break;
                case JunctionLightState.LevelCrossing:
                    ShowMessage(kMessageLevelCrossing);
                    break;
                case JunctionLightState.Roundabout:
                    ShowMessage(kMessageRoundabout);
                    break;
            }
        }

        // The tool has a single state, so Esc always closes it. Right-click is handled in
        // OnToolUpdate through RightClicked, which tells a click from a camera drag.
        protected override bool StepBack() => false;
        protected override bool OnSecondaryClick() => false;

        public override void CollectRings(List<HoverRing> rings)
        {
            if (_hovered == Entity.Null || !EntityManager.HasComponent<Node>(_hovered)) return;
            var ring = new HoverRing
            {
                position = EntityManager.GetComponentData<Node>(_hovered).m_Position,
                diameter = JunctionUtils.RingDiameter(EntityManager, _hovered),
            };
            if (_hoveredState == JunctionLightState.LevelCrossing || _hoveredState == JunctionLightState.Roundabout)
                ring.style = HoverRingStyle.Locked;
            else
                ring.style = applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal;
            rings.Add(ring);
        }
        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            // Plain traffic lights have no persistent overlay: the lights themselves are
            // visible in the world.
            if (level != OverlayLevel.Active) return;

            RefreshCandidates(cameraPosition);
            for (int i = 0; i < _candidates.Count; i++)
            {
                var candidate = _candidates[i];
                icons.Add(new WorldIcon
                {
                    id = candidate.node.Index,
                    position = candidate.position,
                    kind = IconFor(candidate.state),
                });
            }
        }

        private static WorldIconKind IconFor(JunctionLightState state)
        {
            switch (state)
            {
                case JunctionLightState.On: return WorldIconKind.TrafficLightOn;
                case JunctionLightState.Off: return WorldIconKind.TrafficLightOff;
                case JunctionLightState.LevelCrossing: return WorldIconKind.TrafficLightLocked;
                default: return WorldIconKind.None;
            }
        }

        /// <summary>Rebuilds the list of junctions that get an icon. Looking at every node of
        /// a large city each frame would cost too much, so the list is kept and only rebuilt
        /// when it can have changed.</summary>
        private void RefreshCandidates(float3 cameraPosition)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _candidatesCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && now < _nextRefreshTime) return;

            _nextRefreshTime = now + kRefreshSeconds;
            _candidatesCenter = cameraPosition;
            _candidates.Clear();

            float maxDistanceSq = kIconMaxDistance * kIconMaxDistance;
            using var entities = _nodeQuery.ToEntityArray(Allocator.Temp);
            using var nodes = _nodeQuery.ToComponentDataArray<Node>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float distanceSq = math.distancesq(nodes[i].m_Position, cameraPosition);
                if (distanceSq > maxDistanceSq) continue;
                var state = TrafficLightUtils.GetState(EntityManager, entities[i]);
                // Roundabouts get no icon: there is nothing to show and nothing to do there.
                if (state == JunctionLightState.NotEligible || state == JunctionLightState.Roundabout) continue;
                _candidates.Add(new Candidate
                {
                    node = entities[i],
                    position = nodes[i].m_Position,
                    state = state,
                    distanceSq = distanceSq,
                });
            }

            if (_candidates.Count > kMaxIcons)
            {
                _candidates.Sort((a, b) => a.distanceSq.CompareTo(b.distanceSq));
                _candidates.RemoveRange(kMaxIcons, _candidates.Count - kMaxIcons);
            }
        }
    }
}
