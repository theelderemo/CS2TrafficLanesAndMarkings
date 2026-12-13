using System.Collections.Generic;
using Game.City;
using Game.Input;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Lane Arrows: choose, per incoming lane of a junction, the directions it may leave in.
    ///
    /// Select a junction; every incoming car lane shows a button for each direction a road
    /// leaves in (left, ahead, right). Click a button to switch that direction on or off for the
    /// lane. The arrows are saved on the node (<see cref="LaneArrow"/>) and turned into lanes by
    /// CustomLaneSystem.Connectors.cs. A lane with lane connectors is locked: connectors decide.
    ///
    /// Alt+click a button, or the dedicated-turning-lanes key for the whole junction, cycles
    /// through turning lane layouts and then back to the game's own. The reset key removes the
    /// junction's arrows. <see cref="LaneArrowOverlaySystem"/> draws the buttons.
    /// </summary>
    public partial class LaneArrowToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "laneArrows";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "laneArrows";
        public const string kHintSelected = "laneArrows.selected";
        public const string kMsgRoundabout = "laneArrows.roundabout";
        public const string kMsgLocked = "laneArrows.locked";
        public const string kMsgLastArrow = "laneArrows.lastArrow";
        public const string kMsgLayout = "laneArrows.layout";
        public const string kMsgLayoutReset = "laneArrows.layoutReset";
        public const string kMsgNoLayout = "laneArrows.noLayout";

        // Buttons sit this far up the lane from the junction's edge, side by side across it.
        public const float kButtonBackM = 3.2f;
        public const float kButtonSpacingM = 1f;
        public const float kButtonDiameterM = 0.95f;
        private const float kButtonHitRadiusM = 0.6f;
        // Buttons on a road passing over or under the cursor's road are out of reach.
        private const float kButtonHitHeightM = 4f;

        public override string toolID => nameof(TrafficLanesMarkings) + ".LaneArrowTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleLaneArrowTool;
        public override string HintKey => _selected == Entity.Null ? kHint : kHintSelected;

        private CityConfigurationSystem _cityConfigurationSystem;
        private ProxyAction _resetAction;
        private ProxyAction _turningLanesAction;

        private Entity _selected;
        // Rebuilt every frame the tool is active: the game rebuilds the junction a frame or
        // two after each change.
        private readonly List<LaneEnd> _ends = new List<LaneEnd>();
        private readonly List<LaneLink> _links = new List<LaneLink>();
        private readonly List<ArrowLane> _lanes = new List<ArrowLane>();
        private readonly List<ArrowLane> _approachScratch = new List<ArrowLane>();
        private int _hoveredLane = -1;
        private ArrowDirection _hoveredDirection;
        private Entity _hoveredJunction;
        private bool _hoveredJunctionLocked;
        // Layout applied last by the turning-lane cycle, for the junction and per approach.
        private int _junctionLayout = -1;
        private readonly Dictionary<int, int> _approachLayouts = new Dictionary<int, int>();

        public Entity SelectedNode => _selected;
        public IReadOnlyList<LaneEnd> Ends => _ends;
        public IReadOnlyList<ArrowLane> Lanes => _lanes;
        public int HoveredLane => _hoveredLane;
        public ArrowDirection HoveredDirection => _hoveredDirection;

        /// <summary>Centre of a lane's button for one direction.</summary>
        public static float3 ButtonPosition(in LaneEnd end, ArrowDirection direction)
        {
            float3 right = math.normalizesafe(new float3(end.direction.z, 0f, -end.direction.x));
            float offset = direction == ArrowDirection.Left ? -kButtonSpacingM
                : (direction == ArrowDirection.Right ? kButtonSpacingM : 0f);
            return end.position - end.direction * kButtonBackM + right * offset;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            if (Mod.Settings != null)
            {
                _resetAction = Mod.Settings.GetAction(TLMSetting.ResetSelection);
                _turningLanesAction = Mod.Settings.GetAction(TLMSetting.DedicatedTurningLanes);
            }
        }

        protected override void OnToolActivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
        }

        protected override void OnToolDeactivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            if (_resetAction != null) _resetAction.shouldBeEnabled = false;
            if (_turningLanesAction != null) _turningLanesAction.shouldBeEnabled = false;
        }

        private void Deselect()
        {
            _selected = Entity.Null;
            _ends.Clear();
            _links.Clear();
            _lanes.Clear();
            _hoveredLane = -1;
            ForgetLayouts();
        }

        private void ForgetLayouts()
        {
            _junctionLayout = -1;
            _approachLayouts.Clear();
        }

        protected override void OnToolUpdate()
        {
            // Every frame: see the note on shared actions in todo.md 2.3.
            if (_resetAction != null) _resetAction.shouldBeEnabled = true;
            if (_turningLanesAction != null) _turningLanesAction.shouldBeEnabled = true;

            if (_selected != Entity.Null)
            {
                if (LaneConnectorUtils.CollectLaneEnds(EntityManager, _selected, _ends))
                {
                    LaneConnectorUtils.CollectLinks(EntityManager, _selected, _ends, _links);
                    LaneArrowUtils.Collect(EntityManager, _selected, _ends, _links, _lanes);
                }
                else
                {
                    Deselect();
                }
            }

            FindButtonUnderCursor();

            _hoveredJunction = Entity.Null;
            _hoveredJunctionLocked = false;
            if (_hoveredLane < 0)
            {
                Entity junction = ResolveHoveredJunction();
                if (junction != Entity.Null && junction != _selected)
                {
                    var state = LaneConnectorUtils.GetState(EntityManager, junction);
                    if (state != ConnectorNodeState.NotEligible)
                    {
                        _hoveredJunction = junction;
                        _hoveredJunctionLocked = state == ConnectorNodeState.Roundabout;
                    }
                }
            }

            if (_selected != Entity.Null && _resetAction != null && _resetAction.WasPerformedThisFrame())
            {
                int removed = LaneArrowUtils.Reset(EntityManager, _selected);
                log.Debug($"LaneArrowToolSystem: reset node {_selected.Index}, {removed} lanes");
                ForgetLayouts();
            }

            if (_selected != Entity.Null && _turningLanesAction != null && _turningLanesAction.WasPerformedThisFrame())
                CycleJunctionLayout();

            if (RightClicked && !StepBack())
                CloseTool();
        }

        private void FindButtonUnderCursor()
        {
            _hoveredLane = -1;
            _hoveredDirection = ArrowDirection.None;
            if (_lanes.Count == 0 || !HitSomething || InputManager.instance.mouseOverUI) return;

            float bestDistanceSq = kButtonHitRadiusM * kButtonHitRadiusM;
            for (int i = 0; i < _lanes.Count; i++)
            {
                for (int d = 0; d < 3; d++)
                {
                    var direction = (ArrowDirection)(1 << d);
                    if ((_lanes[i].available & direction) == 0) continue;
                    float3 button = ButtonPosition(_ends[_lanes[i].end], direction);
                    if (math.abs(button.y - CursorWorldPos.y) > kButtonHitHeightM) continue;
                    float distanceSq = math.distancesq(button.xz, CursorWorldPos.xz);
                    if (distanceSq <= bestDistanceSq)
                    {
                        bestDistanceSq = distanceSq;
                        _hoveredLane = i;
                        _hoveredDirection = direction;
                    }
                }
            }
        }

        protected override void OnClick()
        {
            if (_hoveredLane >= 0)
            {
                var lane = _lanes[_hoveredLane];
                if (Keyboard.current != null && Keyboard.current.altKey.isPressed)
                {
                    CycleApproachLayout(lane.approach);
                    return;
                }
                if (lane.locked)
                {
                    ShowMessage(kMsgLocked);
                    return;
                }
                ArrowDirection directions = lane.current ^ _hoveredDirection;
                if (directions == ArrowDirection.None)
                {
                    ShowMessage(kMsgLastArrow);
                    return;
                }
                if (!KeepPolicyLayout(lane, directions))
                    LaneArrowUtils.Set(EntityManager, _selected, _ends[lane.end], directions);
                log.Debug($"LaneArrowToolSystem: node {_selected.Index} edge {_ends[lane.end].edge.Index} lane {_ends[lane.end].laneIndex}: {directions}");
                ForgetLayouts();
                return;
            }

            if (_hoveredJunction != Entity.Null)
            {
                if (_hoveredJunctionLocked)
                {
                    ShowMessage(kMsgRoundabout);
                    return;
                }
                Deselect();
                _selected = _hoveredJunction;
                _hoveredJunction = Entity.Null;
                log.Debug($"LaneArrowToolSystem: selected node {_selected.Index}");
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

        /// <summary>Under the dedicated-turning-lanes policy an approach follows the policy
        /// only while none of its lanes has arrows of the player's. So the first arrow set on
        /// such an approach stores the arrows of all its lanes as they are shown, or the
        /// other lanes would fall back to the game's own the moment one is changed.</summary>
        private bool KeepPolicyLayout(in ArrowLane changed, ArrowDirection directions)
        {
            if (!CitySettingsSystem.IsSet(PolicyId.DedicatedTurningLanes)) return false;
            LaneArrowUtils.ApproachLanes(_ends, _lanes, changed.approach, _approachScratch);
            var layout = new ArrowDirection[_approachScratch.Count];
            for (int i = 0; i < _approachScratch.Count; i++)
            {
                if (_approachScratch[i].isSet || _approachScratch[i].locked) return false;
                layout[i] = _approachScratch[i].end == changed.end ? directions : _approachScratch[i].current;
                if (layout[i] == ArrowDirection.None) return false;
            }
            LaneArrowUtils.ApplyLayout(EntityManager, _selected, _ends, _approachScratch, layout);
            return true;
        }

        private List<ArrowDirection[]> LayoutsFor(int approach)
        {
            LaneArrowUtils.ApproachLanes(_ends, _lanes, approach, _approachScratch);
            if (_approachScratch.Count == 0) return new List<ArrowDirection[]>();
            return LaneArrowUtils.Layouts(_approachScratch.Count, _approachScratch[0].available, _cityConfigurationSystem.leftHandTraffic);
        }

        /// <summary>Next turning lane layout for one approach; after the last, back to the
        /// game's own arrows.</summary>
        private void CycleApproachLayout(int approach)
        {
            var layouts = LayoutsFor(approach);
            if (layouts.Count == 0)
            {
                ShowMessage(kMsgNoLayout);
                return;
            }
            _approachLayouts.TryGetValue(approach, out int last);
            int next = _approachLayouts.ContainsKey(approach) ? last + 1 : 0;
            _junctionLayout = -1;
            if (next >= layouts.Count)
            {
                LaneArrowUtils.ResetApproach(EntityManager, _selected, _ends, _lanes, approach);
                _approachLayouts.Remove(approach);
                ShowMessage(kMsgLayoutReset);
                return;
            }
            LaneArrowUtils.ApplyLayout(EntityManager, _selected, _ends, _approachScratch, layouts[next]);
            _approachLayouts[approach] = next;
            ShowMessage(kMsgLayout);
        }

        /// <summary>The same for every approach of the junction at once.</summary>
        private void CycleJunctionLayout()
        {
            int approaches = 0;
            for (int i = 0; i < _lanes.Count; i++) approaches = math.max(approaches, _lanes[i].approach + 1);

            int most = 0;
            for (int a = 0; a < approaches; a++) most = math.max(most, LayoutsFor(a).Count);
            if (most == 0)
            {
                ShowMessage(kMsgNoLayout);
                return;
            }

            int next = _junctionLayout + 1;
            _approachLayouts.Clear();
            if (next >= most)
            {
                LaneArrowUtils.Reset(EntityManager, _selected);
                _junctionLayout = -1;
                ShowMessage(kMsgLayoutReset);
                return;
            }
            for (int a = 0; a < approaches; a++)
            {
                var layouts = LayoutsFor(a);
                if (layouts.Count == 0) continue;
                LaneArrowUtils.ApplyLayout(EntityManager, _selected, _ends, _approachScratch, layouts[math.min(next, layouts.Count - 1)]);
            }
            _junctionLayout = next;
            ShowMessage(kMsgLayout);
        }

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
        }
    }
}
