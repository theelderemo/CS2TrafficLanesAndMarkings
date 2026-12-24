using System.Collections.Generic;
using Game.City;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Junction Restrictions: select a junction, then switch rules on or off per approach by
    /// clicking the row of icons that appears across each road entering it.
    ///
    ///   - Pedestrian crossing: the game's own road-upgrade flags (<see cref="CrosswalkUtils"/>).
    ///   - U-turn, lane change while going straight on, turn on red (near and far side):
    ///     <see cref="JunctionRule"/> on the node (<see cref="JunctionRuleUtils"/>).
    /// "Enter a blocked junction" is not offered: see todo.md 3.5.
    ///
    /// Selected junction: every rule that applies to an approach, default values included.
    /// Elsewhere, and in the persistent overlay, only what the player changed.
    ///
    /// City policies (U-turns, lane changing, turn on red) set what an untouched approach
    /// does. A click on an untouched rule stores the opposite of that default for the
    /// approach; a click on a changed rule takes the change back.
    ///
    /// Right-click or Esc deselects, then closes the tool. The reset key puts the selected
    /// junction back to what the game built.
    /// </summary>
    public partial class JunctionRestrictionToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "junctionRestrictions";

        // Hint keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "junctionRestrictions";
        public const string kHintSelected = "junctionRestrictions.selected";

        private enum Rule { Crossing, UTurn, LaneChange, TurnOnRedNear, TurnOnRedFar }

        /// <summary>One clickable icon: a rule on an approach.</summary>
        private struct Item
        {
            public Entity node;
            public Entity edge;
            public Rule rule;
            public float3 position;
            public WorldIconKind icon;
            public int id;
            // What a click on the U-turn icon needs to know.
            public bool uTurnExists;
            // A city policy switches this rule on where the player has set nothing.
            public bool defaultOn;
        }

        // Icons of one approach sit in a row across the road, this far apart. Each rule has a
        // fixed place in the row, so an icon does not move when its neighbours come and go.
        private const float kIconSpacingM = 4.2f;
        // Changed approaches are shown for junctions within this distance of the camera.
        private const float kIconMaxDistance = 500f;
        private const int kMaxIcons = 150;
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;

        public override string toolID => nameof(TrafficLanesMarkings) + ".JunctionRestrictionTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleJunctionRestrictionTool;
        public override string HintKey => _selected != Entity.Null ? kHintSelected : kHint;

        private CityConfigurationSystem _cityConfigurationSystem;
        private EntityQuery _upgradedEdgeQuery;
        private EntityQuery _ruleNodeQuery;
        private ProxyAction _resetAction;

        private Entity _selected;
        // Rebuilt every frame the tool is active.
        private readonly List<Approach> _approaches = new List<Approach>();
        private readonly List<LaneEnd> _ends = new List<LaneEnd>();
        private readonly List<LaneLink> _links = new List<LaneLink>();
        private readonly List<Item> _items = new List<Item>();
        private int _hoveredItem = -1;
        private Entity _hoveredJunction;
        private readonly List<Approach> _hoverScratch = new List<Approach>();

        // What the player changed, near the camera, for the summary and persistent overlays.
        private readonly List<Item> _summary = new List<Item>();
        private readonly List<Approach> _summaryScratch = new List<Approach>();
        private float3 _summaryCenter;
        private float _nextRefreshTime;
        private int _fastRefreshFrames;

        private bool LeftHandTraffic => _cityConfigurationSystem.leftHandTraffic;

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _upgradedEdgeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Upgraded>(), ComponentType.ReadOnly<Curve>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _ruleNodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<JunctionRule>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            // Stays disabled until the tool is active, so its key is not intercepted elsewhere.
            if (Mod.Settings != null)
                _resetAction = Mod.Settings.GetAction(TLMSetting.ResetSelection);
        }

        protected override void OnToolActivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            _nextRefreshTime = 0f;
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
            _approaches.Clear();
            _items.Clear();
            _hoveredItem = -1;
        }

        protected override void OnToolUpdate()
        {
            // Every frame: see the note on shared actions in todo.md 2.3.
            if (_resetAction != null) _resetAction.shouldBeEnabled = true;

            // The selected junction can disappear under the tool (bulldozed, rebuilt).
            _approaches.Clear();
            _items.Clear();
            if (_selected != Entity.Null)
            {
                if (CrosswalkUtils.CollectApproaches(EntityManager, _selected, LeftHandTraffic, _approaches))
                    BuildItems();
                else
                    Deselect();
            }

            _hoveredItem = FindItemUnderCursor();

            _hoveredJunction = Entity.Null;
            if (_hoveredItem < 0)
            {
                Entity junction = ResolveHoveredJunction();
                if (junction != Entity.Null && junction != _selected)
                {
                    _hoverScratch.Clear();
                    if (CrosswalkUtils.CollectApproaches(EntityManager, junction, LeftHandTraffic, _hoverScratch))
                        _hoveredJunction = junction;
                }
            }

            if (_selected != Entity.Null && _resetAction != null && _resetAction.WasPerformedThisFrame())
            {
                int changed = CrosswalkUtils.Reset(EntityManager, _selected, LeftHandTraffic);
                changed += JunctionRuleUtils.Reset(EntityManager, _selected);
                log.Debug($"JunctionRestrictionToolSystem: reset node {_selected.Index}, {changed} approaches changed");
                if (changed > 0) _fastRefreshFrames = kFastRefreshFrames;
            }

            if (RightClicked)
            {
                if (_selected != Entity.Null) Deselect();
                else CloseTool();
            }
        }

        /// <summary>The icons of the selected junction: for each approach its crossing, and
        /// each further rule that applies there.</summary>
        private void BuildItems()
        {
            // Lane rules need the junction's lanes; a node without usable ones (a roundabout,
            // for example) shows crossings only.
            bool lanes = LaneConnectorUtils.CollectLaneEnds(EntityManager, _selected, _ends);
            if (lanes) LaneConnectorUtils.CollectLinks(EntityManager, _selected, _ends, _links);
            // The lane-change policy counts at junctions only, as in the lane system.
            bool laneChangeDefault = CitySettingsSystem.IsSet(PolicyId.LaneChange) && JunctionRuleUtils.IsJunction(EntityManager, _selected);
            bool nearDefault = CitySettingsSystem.IsSet(PolicyId.TurnOnRedNear);
            bool farDefault = CitySettingsSystem.IsSet(PolicyId.TurnOnRedFar);

            for (int i = 0; i < _approaches.Count; i++)
            {
                var approach = _approaches[i];
                _items.Add(MakeItem(approach, Rule.Crossing, CrossingIcon(approach.crossing)));
                if (!lanes) continue;

                var rules = JunctionRuleUtils.Describe(EntityManager, _selected, approach.edge, !approach.isStart, _ends, _links, LeftHandTraffic);
                if (rules.uTurnApplies)
                {
                    var item = MakeItem(approach, Rule.UTurn, UTurnIcon(rules.flags, rules.uTurnExists));
                    item.uTurnExists = rules.uTurnExists;
                    _items.Add(item);
                }
                if (rules.laneChangeApplies) AddOnOff(approach, Rule.LaneChange, rules.flags, laneChangeDefault);
                if (rules.turnOnRedNearApplies) AddOnOff(approach, Rule.TurnOnRedNear, rules.flags, nearDefault);
                if (rules.turnOnRedFarApplies) AddOnOff(approach, Rule.TurnOnRedFar, rules.flags, farDefault);
            }
        }

        private void AddOnOff(in Approach approach, Rule rule, JunctionRuleFlags flags, bool defaultOn)
        {
            var item = MakeItem(approach, rule, OnOffIcon(rule, flags, defaultOn));
            item.defaultOn = defaultOn;
            _items.Add(item);
        }

        private Item MakeItem(in Approach approach, Rule rule, WorldIconKind icon)
        {
            // Places in the row, counted from the middle towards the driver's right: U-turn on
            // the median side, turn on red at the kerb it turns round. Mirrored for left-hand
            // traffic.
            int slot;
            switch (rule)
            {
                case Rule.UTurn: slot = -1; break;
                case Rule.LaneChange: slot = 1; break;
                case Rule.TurnOnRedNear: slot = 2; break;
                case Rule.TurnOnRedFar: slot = -2; break;
                default: slot = 0; break;
            }
            if (LeftHandTraffic) slot = -slot;

            float3 nodePosition = EntityManager.GetComponentData<Node>(approach.node).m_Position;
            float2 inward = math.normalizesafe(nodePosition.xz - approach.iconPosition.xz, new float2(0f, 1f));
            float3 right = new float3(inward.y, 0f, -inward.x);
            return new Item
            {
                node = approach.node,
                edge = approach.edge,
                rule = rule,
                position = approach.iconPosition + right * (slot * kIconSpacingM * WorldIconMetrics.SizeFactor),
                icon = icon,
                id = approach.IconId * 8 + (int)rule,
            };
        }

        private static WorldIconKind CrossingIcon(CrossingState state)
        {
            switch (state)
            {
                case CrossingState.DefaultOn: return WorldIconKind.CrossingDefault;
                case CrossingState.DefaultOff: return WorldIconKind.CrossingNone;
                case CrossingState.Banned: return WorldIconKind.CrossingBanned;
                case CrossingState.Added: return WorldIconKind.CrossingAdded;
                default: return WorldIconKind.None;
            }
        }

        private static WorldIconKind UTurnIcon(JunctionRuleFlags flags, bool exists)
        {
            if ((flags & JunctionRuleFlags.BanUTurn) != 0) return WorldIconKind.UTurnBanned;
            if ((flags & JunctionRuleFlags.AllowUTurn) != 0) return WorldIconKind.UTurnAdded;
            return exists ? WorldIconKind.UTurnDefault : WorldIconKind.UTurnNone;
        }

        /// <summary>Green: allowed by the player. Red: banned by the player. Grey: untouched,
        /// drawn as on or off after what the policy makes of it.</summary>
        private static WorldIconKind OnOffIcon(Rule rule, JunctionRuleFlags flags, bool defaultOn)
        {
            OnOffFlags(rule, out JunctionRuleFlags on, out JunctionRuleFlags off);
            int look = (flags & on) != 0 ? 0 : ((flags & off) != 0 ? 1 : (defaultOn ? 2 : 3));
            switch (rule)
            {
                case Rule.LaneChange:
                    return look == 0 ? WorldIconKind.LaneChangeOn : (look == 1 ? WorldIconKind.LaneChangeBanned
                        : (look == 2 ? WorldIconKind.LaneChangeDefaultOn : WorldIconKind.LaneChangeOff));
                case Rule.TurnOnRedNear:
                    return look == 0 ? WorldIconKind.TurnOnRedNearOn : (look == 1 ? WorldIconKind.TurnOnRedNearBanned
                        : (look == 2 ? WorldIconKind.TurnOnRedNearDefaultOn : WorldIconKind.TurnOnRedNearOff));
                default:
                    return look == 0 ? WorldIconKind.TurnOnRedFarOn : (look == 1 ? WorldIconKind.TurnOnRedFarBanned
                        : (look == 2 ? WorldIconKind.TurnOnRedFarDefaultOn : WorldIconKind.TurnOnRedFarOff));
            }
        }

        private static void OnOffFlags(Rule rule, out JunctionRuleFlags on, out JunctionRuleFlags off)
        {
            switch (rule)
            {
                case Rule.LaneChange: on = JunctionRuleFlags.LaneChange; off = JunctionRuleFlags.NoLaneChange; break;
                case Rule.TurnOnRedNear: on = JunctionRuleFlags.TurnOnRedNear; off = JunctionRuleFlags.NoTurnOnRedNear; break;
                default: on = JunctionRuleFlags.TurnOnRedFar; off = JunctionRuleFlags.NoTurnOnRedFar; break;
            }
        }

        /// <summary>The icon of the selected junction under the mouse, compared in screen space
        /// because the icons keep their size on screen whatever the zoom.</summary>
        private int FindItemUnderCursor()
        {
            if (_items.Count == 0) return -1;
            var cam = Camera.main;
            if (cam == null || InputManager.instance.mouseOverUI) return -1;

            Vector3 mouse = InputManager.instance.mousePosition;
            int best = -1;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < _items.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(_items[i].position);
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
            if (_hoveredItem >= 0)
            {
                Toggle(_items[_hoveredItem]);
                _fastRefreshFrames = kFastRefreshFrames;
                return;
            }
            if (_hoveredJunction != Entity.Null)
            {
                _selected = _hoveredJunction;
                _hoveredJunction = Entity.Null;
                log.Debug($"JunctionRestrictionToolSystem: selected node {_selected.Index}");
            }
        }

        /// <summary>Flips one rule. A player's change is taken back; an untouched U-turn gets
        /// the opposite of what is built there, any other untouched rule the opposite of what
        /// the city's policy makes of it (without a policy: on).</summary>
        private void Toggle(in Item item)
        {
            if (item.rule == Rule.Crossing)
            {
                CrosswalkUtils.Toggle(EntityManager, item.node, item.edge, LeftHandTraffic);
                log.Debug($"JunctionRestrictionToolSystem: node {item.node.Index} edge {item.edge.Index} crossing toggled");
                return;
            }

            var flags = JunctionRuleUtils.Get(EntityManager, item.node, item.edge);
            switch (item.rule)
            {
                case Rule.UTurn:
                    if ((flags & (JunctionRuleFlags.AllowUTurn | JunctionRuleFlags.BanUTurn)) != 0)
                        flags &= ~(JunctionRuleFlags.AllowUTurn | JunctionRuleFlags.BanUTurn);
                    else
                        flags |= item.uTurnExists ? JunctionRuleFlags.BanUTurn : JunctionRuleFlags.AllowUTurn;
                    break;
                default:
                    OnOffFlags(item.rule, out JunctionRuleFlags on, out JunctionRuleFlags off);
                    if ((flags & (on | off)) != 0) flags &= ~(on | off);
                    else flags |= item.defaultOn ? off : on;
                    break;
            }
            JunctionRuleUtils.Set(EntityManager, item.node, item.edge, flags);
            log.Debug($"JunctionRestrictionToolSystem: node {item.node.Index} edge {item.edge.Index} rules {flags}");
        }

        /// <summary>Esc deselects; with nothing selected the base class closes the tool.</summary>
        protected override bool StepBack()
        {
            if (_selected == Entity.Null) return false;
            Deselect();
            return true;
        }

        // Right-click is handled in OnToolUpdate through RightClicked, which tells a click
        // from a camera drag.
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
                    style = applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal,
                });
            }
        }

        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            if (level == OverlayLevel.Persistent && (Mod.Settings == null || !Mod.Settings.PersistentJunctionRestrictions || !CitySettingsSystem.IsOn(Feature.JunctionRestrictions)))
                return;

            if (level == OverlayLevel.Active)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    icons.Add(new WorldIcon
                    {
                        id = _items[i].id,
                        position = _items[i].position,
                        kind = _items[i].icon,
                        highlight = i == _hoveredItem,
                    });
                }
            }

            RefreshSummary(cameraPosition);
            for (int i = 0; i < _summary.Count; i++)
            {
                if (level == OverlayLevel.Active && _summary[i].node == _selected) continue;
                icons.Add(new WorldIcon { id = _summary[i].id, position = _summary[i].position, kind = _summary[i].icon });
            }
        }

        /// <summary>Rebuilds the list of what the player changed near the camera: crossings
        /// from edges that carry upgrade flags, the other rules from nodes that carry them.
        /// Both are a small part of any city.</summary>
        private void RefreshSummary(float3 cameraPosition)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _summaryCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && now < _nextRefreshTime) return;

            _nextRefreshTime = now + kRefreshSeconds;
            _summaryCenter = cameraPosition;
            _summary.Clear();

            float maxDistanceSq = kIconMaxDistance * kIconMaxDistance;
            bool leftHandTraffic = LeftHandTraffic;
            using (var edges = _upgradedEdgeQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    _summaryScratch.Clear();
                    CrosswalkUtils.CollectOverrides(EntityManager, edges[i], leftHandTraffic, _summaryScratch);
                    for (int j = 0; j < _summaryScratch.Count; j++)
                    {
                        if (math.distancesq(_summaryScratch[j].iconPosition, cameraPosition) <= maxDistanceSq)
                            _summary.Add(MakeItem(_summaryScratch[j], Rule.Crossing, CrossingIcon(_summaryScratch[j].crossing)));
                    }
                }
            }

            using (var nodes = _ruleNodeQuery.ToEntityArray(Allocator.Temp))
            {
                var rules = new List<JunctionRule>();
                for (int i = 0; i < nodes.Length; i++)
                {
                    Entity node = nodes[i];
                    if (math.distancesq(EntityManager.GetComponentData<Node>(node).m_Position, cameraPosition) > maxDistanceSq) continue;
                    rules.Clear();
                    var buffer = EntityManager.GetBuffer<JunctionRule>(node, isReadOnly: true);
                    for (int r = 0; r < buffer.Length; r++) rules.Add(buffer[r]);

                    _summaryScratch.Clear();
                    if (!CrosswalkUtils.CollectApproaches(EntityManager, node, leftHandTraffic, _summaryScratch)) continue;
                    bool lights = EntityManager.HasComponent<TrafficLights>(node);
                    // A "not here" only means something while its policy is on.
                    bool laneChangePolicy = CitySettingsSystem.IsSet(PolicyId.LaneChange);
                    bool nearPolicy = lights && CitySettingsSystem.IsSet(PolicyId.TurnOnRedNear);
                    bool farPolicy = lights && CitySettingsSystem.IsSet(PolicyId.TurnOnRedFar);
                    for (int r = 0; r < rules.Count; r++)
                    {
                        for (int a = 0; a < _summaryScratch.Count; a++)
                        {
                            if (_summaryScratch[a].edge != rules[r].edge) continue;
                            var approach = _summaryScratch[a];
                            var flags = rules[r].flags;
                            if ((flags & (JunctionRuleFlags.AllowUTurn | JunctionRuleFlags.BanUTurn)) != 0)
                                _summary.Add(MakeItem(approach, Rule.UTurn, UTurnIcon(flags, false)));
                            if ((flags & JunctionRuleFlags.LaneChange) != 0)
                                _summary.Add(MakeItem(approach, Rule.LaneChange, WorldIconKind.LaneChangeOn));
                            // Turn on red means nothing while the junction has no lights.
                            if (lights && (flags & JunctionRuleFlags.TurnOnRedNear) != 0)
                                _summary.Add(MakeItem(approach, Rule.TurnOnRedNear, WorldIconKind.TurnOnRedNearOn));
                            if (lights && (flags & JunctionRuleFlags.TurnOnRedFar) != 0)
                                _summary.Add(MakeItem(approach, Rule.TurnOnRedFar, WorldIconKind.TurnOnRedFarOn));
                            if (laneChangePolicy && (flags & (JunctionRuleFlags.LaneChange | JunctionRuleFlags.NoLaneChange)) == JunctionRuleFlags.NoLaneChange)
                                _summary.Add(MakeItem(approach, Rule.LaneChange, WorldIconKind.LaneChangeBanned));
                            if (nearPolicy && (flags & (JunctionRuleFlags.TurnOnRedNear | JunctionRuleFlags.NoTurnOnRedNear)) == JunctionRuleFlags.NoTurnOnRedNear)
                                _summary.Add(MakeItem(approach, Rule.TurnOnRedNear, WorldIconKind.TurnOnRedNearBanned));
                            if (farPolicy && (flags & (JunctionRuleFlags.TurnOnRedFar | JunctionRuleFlags.NoTurnOnRedFar)) == JunctionRuleFlags.NoTurnOnRedFar)
                                _summary.Add(MakeItem(approach, Rule.TurnOnRedFar, WorldIconKind.TurnOnRedFarBanned));
                            break;
                        }
                    }
                }
            }

            if (_summary.Count > kMaxIcons)
            {
                _summary.Sort((a, b) => math.distancesq(a.position, cameraPosition).CompareTo(math.distancesq(b.position, cameraPosition)));
                _summary.RemoveRange(kMaxIcons, _summary.Count - kMaxIcons);
            }
        }
    }
}
