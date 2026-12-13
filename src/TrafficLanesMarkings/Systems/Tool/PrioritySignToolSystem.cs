using System.Collections.Generic;
using Game.City;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Priority Signs: select a junction, then click the icon on each road entering it to cycle
    /// its sign: none, priority, yield, stop. The signs are saved on the node
    /// (<see cref="PrioritySign"/>) and become the game's own right-of-way lane flags
    /// (CustomLaneSystem.Connectors.cs, TlmYield), from which the game also places the sign
    /// posts and stop lines.
    ///
    /// Selected junction: an icon on every approach, showing what the game does there when the
    /// player has set nothing. Elsewhere, and in the persistent overlay, only the player's signs.
    /// Junctions with traffic lights are refused: signals decide there, unless the city's
    /// policy lets signs count at lights too.
    ///
    /// Shift+click an approach's icon: that road gets priority and every side road yields, at
    /// each junction along the street the road belongs to (the game's own street grouping,
    /// PrioritySignUtils.CollectStreetJunctions). With Ctrl as well the side roads get stop
    /// signs. Rings show the junctions while Shift is held.
    /// </summary>
    public partial class PrioritySignToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "prioritySigns";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "prioritySigns";
        public const string kHintSelected = "prioritySigns.selected";
        public const string kMsgSignals = "prioritySigns.signals";
        public const string kMsgRoundabout = "prioritySigns.roundabout";
        public const string kMsgRoute = "prioritySigns.route";
        public const string kMsgRouteNone = "prioritySigns.routeNone";

        private const float kIconMaxDistance = 500f;
        private const int kSummaryMaxNodes = 60;
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;

        public override string toolID => nameof(TrafficLanesMarkings) + ".PrioritySignTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.TogglePrioritySignTool;
        public override string HintKey => _selected != Entity.Null ? kHintSelected : kHint;

        private EntityQuery _signNodeQuery;
        private ProxyAction _resetAction;
        private CityConfigurationSystem _cityConfigurationSystem;
        private PrefabSystem _prefabSystem;
        // North American cities show their own yield sign and no priority diamond.
        private bool _northAmerican;

        // The street of the approach under the cursor while Shift is held.
        private readonly HashSet<Entity> _street = new HashSet<Entity>();
        private readonly List<Entity> _streetJunctions = new List<Entity>();
        private Entity _streetEdge;
        private float _nextStreetTime;

        private static bool SignsAtLights => CitySettingsSystem.IsSet(PolicyId.PrioritySignsAtLights);

        private Entity _selected;
        // Rebuilt every frame the tool is active.
        private readonly List<LaneEnd> _ends = new List<LaneEnd>();
        private readonly List<LaneLink> _links = new List<LaneLink>();
        private readonly List<SignApproach> _approaches = new List<SignApproach>();
        private int _hoveredApproach = -1;
        private Entity _hoveredJunction;
        private bool _hoveredJunctionLocked;
        private SignNodeState _hoveredJunctionState;

        // The player's signs on junctions near the camera, for the summary and persistent
        // overlays.
        private readonly List<SignApproach> _summary = new List<SignApproach>();
        private readonly List<LaneEnd> _summaryEnds = new List<LaneEnd>();
        private readonly List<SignApproach> _summaryScratch = new List<SignApproach>();
        private float3 _summaryCenter;
        private float _nextSummaryTime;
        private int _fastRefreshFrames;

        protected override void OnCreate()
        {
            base.OnCreate();
            _signNodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<PrioritySign>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            if (Mod.Settings != null)
                _resetAction = Mod.Settings.GetAction(TLMSetting.ResetSelection);
        }

        protected override void OnToolActivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            _nextSummaryTime = 0f;
        }

        private void ForgetStreet()
        {
            _streetEdge = Entity.Null;
            _street.Clear();
            _streetJunctions.Clear();
        }

        protected override void OnToolDeactivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            if (_resetAction != null) _resetAction.shouldBeEnabled = false;
        }

        private void Deselect()
        {
            _selected = Entity.Null;
            _ends.Clear();
            _links.Clear();
            _approaches.Clear();
            _hoveredApproach = -1;
            ForgetStreet();
        }

        protected override void OnToolUpdate()
        {
            // Every frame: see the note on shared actions in todo.md 2.3.
            if (_resetAction != null) _resetAction.shouldBeEnabled = true;

            _approaches.Clear();
            if (_selected != Entity.Null)
            {
                // Lights added to the selected junction by another tool take it out of reach.
                if (PrioritySignUtils.GetState(EntityManager, _selected, SignsAtLights) == SignNodeState.Usable
                    && LaneConnectorUtils.CollectLaneEnds(EntityManager, _selected, _ends))
                {
                    LaneConnectorUtils.CollectLinks(EntityManager, _selected, _ends, _links);
                    PrioritySignUtils.CollectApproaches(EntityManager, _selected, _ends, _links, _approaches);
                }
                else
                {
                    Deselect();
                }
            }

            _hoveredApproach = FindApproachUnderCursor();
            UpdateStreet();

            _hoveredJunction = Entity.Null;
            _hoveredJunctionLocked = false;
            if (_hoveredApproach < 0)
            {
                Entity junction = ResolveHoveredJunction();
                if (junction != Entity.Null && junction != _selected)
                {
                    _hoveredJunctionState = PrioritySignUtils.GetState(EntityManager, junction, SignsAtLights);
                    if (_hoveredJunctionState != SignNodeState.NotEligible)
                    {
                        _hoveredJunction = junction;
                        _hoveredJunctionLocked = _hoveredJunctionState != SignNodeState.Usable;
                    }
                }
            }

            if (_selected != Entity.Null && _resetAction != null && _resetAction.WasPerformedThisFrame())
            {
                int removed = PrioritySignUtils.Reset(EntityManager, _selected);
                log.Debug($"PrioritySignToolSystem: reset node {_selected.Index}, {removed} signs removed");
                _fastRefreshFrames = kFastRefreshFrames;
            }

            if (RightClicked && !StepBack())
                CloseTool();
        }

        private static bool ShiftHeld => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        private static bool CtrlHeld => Keyboard.current != null && Keyboard.current.ctrlKey.isPressed;

        /// <summary>While Shift is held over an approach icon: the junctions along that road's
        /// street, for the rings and for the click. Searched again when the approach changes
        /// and twice a second, not every frame.</summary>
        private void UpdateStreet()
        {
            if (_hoveredApproach < 0 || !ShiftHeld)
            {
                if (_streetEdge != Entity.Null) ForgetStreet();
                return;
            }
            Entity edge = _approaches[_hoveredApproach].edge;
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (edge == _streetEdge && now < _nextStreetTime) return;
            _streetEdge = edge;
            _nextStreetTime = now + kRefreshSeconds;
            PrioritySignUtils.CollectStreetJunctions(EntityManager, edge, _street, _streetJunctions);
        }

        /// <summary>The approach icon under the mouse, compared in screen space because the
        /// icons keep their size on screen whatever the zoom.</summary>
        private int FindApproachUnderCursor()
        {
            if (_approaches.Count == 0) return -1;
            var cam = Camera.main;
            if (cam == null || InputManager.instance.mouseOverUI) return -1;

            Vector3 mouse = InputManager.instance.mousePosition;
            int best = -1;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < _approaches.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(_approaches[i].iconPosition);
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
            if (_hoveredApproach >= 0)
            {
                var approach = _approaches[_hoveredApproach];
                if (ShiftHeld)
                {
                    PrioritySignUtils.CollectStreetJunctions(EntityManager, approach.edge, _street, _streetJunctions);
                    var side = CtrlHeld ? PrioritySignType.Stop : PrioritySignType.Yield;
                    int signed = PrioritySignUtils.ApplyAlongStreet(EntityManager, _street, _streetJunctions, side);
                    log.Debug($"PrioritySignToolSystem: street of edge {approach.edge.Index}: priority, side roads {side}, {signed} junctions");
                    ShowMessage(signed > 0 ? kMsgRoute : kMsgRouteNone);
                    _fastRefreshFrames = kFastRefreshFrames;
                    return;
                }
                var sign = PrioritySignUtils.Cycle(EntityManager, _selected, approach, _approaches);
                log.Debug($"PrioritySignToolSystem: node {_selected.Index} edge {approach.edge.Index}: {sign}");
                _fastRefreshFrames = kFastRefreshFrames;
                return;
            }
            if (_hoveredJunction != Entity.Null)
            {
                if (_hoveredJunctionLocked)
                {
                    ShowMessage(_hoveredJunctionState == SignNodeState.Roundabout ? kMsgRoundabout : kMsgSignals);
                    return;
                }
                Deselect();
                _selected = _hoveredJunction;
                _hoveredJunction = Entity.Null;
                log.Debug($"PrioritySignToolSystem: selected node {_selected.Index}");
            }
        }

        protected override bool StepBack()
        {
            if (_selected == Entity.Null) return false;
            Deselect();
            return true;
        }

        // Right-click is handled in OnToolUpdate through RightClicked.
        protected override bool OnSecondaryClick() => false;

        public override void CollectRings(List<HoverRing> rings)
        {
            if (_selected != Entity.Null && EntityManager.HasComponent<Node>(_selected))
            {
                rings.Add(new HoverRing
                {
                    position = EntityManager.GetComponentData<Node>(_selected).m_Position,
                    diameter = JunctionUtils.RingDiameter(EntityManager, _selected),
                    style = HoverRingStyle.Selected,
                });
            }
            if (_hoveredJunction != Entity.Null && EntityManager.HasComponent<Node>(_hoveredJunction))
            {
                rings.Add(new HoverRing
                {
                    position = EntityManager.GetComponentData<Node>(_hoveredJunction).m_Position,
                    diameter = JunctionUtils.RingDiameter(EntityManager, _hoveredJunction),
                    style = _hoveredJunctionLocked ? HoverRingStyle.Locked
                        : (applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal),
                });
            }
            // The junctions a Shift+click would sign.
            for (int i = 0; i < _streetJunctions.Count; i++)
            {
                Entity node = _streetJunctions[i];
                if (node == _selected || !EntityManager.HasComponent<Node>(node)) continue;
                rings.Add(new HoverRing
                {
                    position = EntityManager.GetComponentData<Node>(node).m_Position,
                    diameter = JunctionUtils.RingDiameter(EntityManager, node),
                    style = applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal,
                });
            }
        }

        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            if (level == OverlayLevel.Persistent && (Mod.Settings == null || !Mod.Settings.PersistentPrioritySigns || !CitySettingsSystem.IsOn(Feature.PrioritySigns)))
                return;

            if (level == OverlayLevel.Active)
            {
                for (int i = 0; i < _approaches.Count; i++)
                {
                    icons.Add(new WorldIcon
                    {
                        id = _approaches[i].IconId,
                        position = _approaches[i].iconPosition,
                        kind = IconFor(_approaches[i]),
                        highlight = i == _hoveredApproach,
                    });
                }
            }

            RefreshSummary(cameraPosition);
            for (int i = 0; i < _summary.Count; i++)
            {
                if (level == OverlayLevel.Active && _summary[i].node == _selected) continue;
                icons.Add(new WorldIcon
                {
                    id = _summary[i].IconId,
                    position = _summary[i].iconPosition,
                    kind = IconFor(_summary[i]),
                });
            }
        }

        private WorldIconKind IconFor(in SignApproach approach)
        {
            switch (approach.sign)
            {
                case PrioritySignType.Priority: return _northAmerican ? WorldIconKind.SignPriorityNA : WorldIconKind.SignPriority;
                case PrioritySignType.Yield: return _northAmerican ? WorldIconKind.SignYieldNA : WorldIconKind.SignYield;
                case PrioritySignType.Stop: return WorldIconKind.SignStop;
            }
            switch (approach.builtIn)
            {
                case PrioritySignType.Yield: return WorldIconKind.SignBuiltInYield;
                case PrioritySignType.Stop: return WorldIconKind.SignBuiltInStop;
                default: return WorldIconKind.SignNone;
            }
        }

        /// <summary>Rebuilds the list of the player's signs near the camera. Only nodes that
        /// carry signs are looked at.</summary>
        private void RefreshSummary(float3 cameraPosition)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _summaryCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && now < _nextSummaryTime) return;

            _nextSummaryTime = now + kRefreshSeconds;
            _summaryCenter = cameraPosition;
            _summary.Clear();
            _northAmerican = ThemeUtils.IsNorthAmerican(_prefabSystem, _cityConfigurationSystem.defaultTheme);
            bool signsAtLights = SignsAtLights;

            var near = new List<(float distanceSq, Entity node)>();
            float maxDistanceSq = kIconMaxDistance * kIconMaxDistance;
            using (var nodes = _signNodeQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    float distanceSq = math.distancesq(EntityManager.GetComponentData<Node>(nodes[i]).m_Position, cameraPosition);
                    if (distanceSq <= maxDistanceSq) near.Add((distanceSq, nodes[i]));
                }
            }
            near.Sort((a, b) => a.distanceSq.CompareTo(b.distanceSq));

            for (int n = 0; n < near.Count && n < kSummaryMaxNodes; n++)
            {
                Entity node = near[n].node;
                // Signs are ignored while the junction has lights (unless the policy counts
                // them there), so they are not shown.
                if (PrioritySignUtils.GetState(EntityManager, node, signsAtLights) != SignNodeState.Usable) continue;
                if (!LaneConnectorUtils.CollectLaneEnds(EntityManager, node, _summaryEnds)) continue;
                PrioritySignUtils.CollectApproaches(EntityManager, node, _summaryEnds, null, _summaryScratch);
                for (int i = 0; i < _summaryScratch.Count; i++)
                {
                    if (_summaryScratch[i].sign != PrioritySignType.None) _summary.Add(_summaryScratch[i]);
                }
            }
        }
    }
}
