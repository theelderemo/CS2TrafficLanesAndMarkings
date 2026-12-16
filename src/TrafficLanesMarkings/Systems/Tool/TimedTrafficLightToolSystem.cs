using System.Collections.Generic;
using Game.City;
using Game.Input;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Signals;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Timed Traffic Lights: select a junction with lights; its program is edited in the
    /// panel (mods/traffic-lights-panel.tsx, TLMUISystem.TrafficLights.cs) and on the map,
    /// where the lights of the step chosen in the panel are switched by clicking them, as in
    /// Manual Traffic Lights.
    ///
    /// While a stopped program is selected the junction shows the step being edited (Hold);
    /// Test runs it while the junction stays selected. Neither is saved: both end when the
    /// junction is deselected or the tool closes. Start makes it run for good.
    ///
    /// While the program runs or is tested and <see cref="Follow"/> is on, the step being
    /// edited is the step on show, and moves on with the program. Picking a step in the
    /// panel, adding one or switching a light ends following; the panel's Follow button and
    /// every start bring it back.
    ///
    /// Group mode: a click on another junction with lights adds it to the selected
    /// junction's group instead of selecting it.
    ///
    /// The reset key removes the selected junction's program, a timed one on its second
    /// press, like the panel's Remove button. Right-click or Esc leaves
    /// group mode, then deselects, then closes the tool.
    /// </summary>
    public partial class TimedTrafficLightToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "timedTrafficLights";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "timedTrafficLights";
        public const string kHintSelected = "timedTrafficLights.selected";
        public const string kHintGroup = "timedTrafficLights.group";
        public const string kMessageGroupAdded = "timedTrafficLights.groupAdded";
        public const string kMessageGroupOther = "timedTrafficLights.groupOther";
        public const string kMessageGroupSteps = "timedTrafficLights.groupSteps";
        public const string kMessageGroupManual = "timedTrafficLights.groupManual";
        public const string kMessageInGroup = "timedTrafficLights.inGroup";
        public const string kMessageCopied = "timedTrafficLights.copied";
        public const string kMessagePasteMismatch = "timedTrafficLights.pasteMismatch";
        public const string kMessageLastStep = "timedTrafficLights.lastStep";

        // How long the first press of Remove or of the reset key waits for the second: as long
        // as the panel's other two-click buttons (CONFIRM_TIMEOUT_MS in hooks/useConfirm.ts).
        private const float kRemoveConfirmSeconds = 3f;

        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;

        public override string toolID => nameof(TrafficLanesMarkings) + ".TimedTrafficLightTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleTimedTrafficLightTool;
        public override string HintKey => _selected == Entity.Null ? kHint : (GroupMode ? kHintGroup : kHintSelected);

        private CityConfigurationSystem _cityConfigurationSystem;
        private EntityQuery _programQuery;
        private ProxyAction _resetAction;

        private Entity _selected;
        // The junction whose timed program waits for the second press of Remove or of the
        // reset key, and until when.
        private Entity _removeArmedNode;
        private float _removeArmedUntil;
        private readonly List<SignalApproach> _approaches = new List<SignalApproach>();
        private readonly List<SignalItem> _items = new List<SignalItem>();
        private readonly List<float3> _positions = new List<float3>();
        private int _hoveredItem = -1;
        private Entity _hoveredJunction;
        private JunctionLightState _hoveredState;

        private readonly List<SignalMarker> _markers = new List<SignalMarker>();
        private float3 _markersCenter;
        private float _nextRefreshTime;
        private int _fastRefreshFrames;

        /// <summary>The junction the panel shows, or Entity.Null.</summary>
        public Entity Selected => _selected;
        /// <summary>The step whose lights the map shows and clicks switch.</summary>
        public int EditStep { get; private set; }
        /// <summary>While the program runs or is tested, <see cref="EditStep"/> is the step
        /// on show. Not saved: on at every selection and every start.</summary>
        public bool Follow { get; private set; } = true;
        public bool GroupMode { get; private set; }
        /// <summary>The next press of Remove or of the reset key removes the selected
        /// junction's timed program. Ends on its own.</summary>
        public bool RemoveArmed
            => _removeArmedNode != Entity.Null && _removeArmedNode == _selected && UnityEngine.Time.realtimeSinceStartup < _removeArmedUntil;
        public TrafficLightClipboard Clipboard { get; private set; }
        /// <summary>Goes up with every change the panel cannot see in the program data.</summary>
        public int Revision { get; private set; }
        public bool LeftHandTraffic => _cityConfigurationSystem.leftHandTraffic;

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _programQuery = GetEntityQuery(SignalItems.ProgramQueryDesc());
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
            if (_selected != Entity.Null) TrafficLightProgramUtils.Release(EntityManager, _selected);
            _selected = Entity.Null;
            _removeArmedNode = Entity.Null;
            _approaches.Clear();
            _items.Clear();
            _positions.Clear();
            _hoveredItem = -1;
            EditStep = 0;
            Follow = true;
            GroupMode = false;
            Revision++;
        }

        /// <summary>The step a timeline shows: the one that is green, during a change-over
        /// the one being left, and the one coming while the program is only taking the
        /// junction over.</summary>
        private static int ShownStep(in TrafficLightProgram timeline)
            => timeline.step == TrafficLightProgram.kSnapshotStep ? timeline.nextStep : timeline.step;

        /// <summary>The selected junction's timed program, if it has one.</summary>
        public bool TryGetTimed(out TrafficLightProgram program)
        {
            program = default;
            if (_selected == Entity.Null || !TrafficLightProgramUtils.HasProgram(EntityManager, _selected)) return false;
            program = TrafficLightProgramUtils.Get(EntityManager, _selected);
            return program.kind == TrafficLightProgramKind.Timed;
        }

        protected override void OnToolUpdate()
        {
            // Every frame: see the note on shared actions in todo.md 2.3.
            if (_resetAction != null) _resetAction.shouldBeEnabled = true;

            _items.Clear();
            _positions.Clear();
            if (_selected != Entity.Null)
            {
                if (!TrafficLightProgramUtils.CollectApproaches(EntityManager, _selected, _approaches))
                {
                    Deselect();
                }
                else if (TryGetTimed(out _))
                {
                    int count = TrafficLightProgramUtils.StepCount(EntityManager, _selected);
                    if (Follow)
                    {
                        // A running or tested program is followed: the step on show is the
                        // one the panel marks and the map shows.
                        var timeline = TrafficLightProgramUtils.Get(EntityManager, TrafficLightProgramUtils.LeaderOf(EntityManager, _selected));
                        if ((timeline.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test)) != 0) EditStep = ShownStep(timeline);
                    }
                    EditStep = math.clamp(EditStep, 0, math.max(0, count - 1));
                    // A stopped program shows the step being edited.
                    TrafficLightProgramUtils.ShowStep(EntityManager, _selected, (byte)EditStep);
                    SignalItems.Build(EntityManager, _selected, _approaches, (byte)EditStep, LeftHandTraffic, _items);
                    for (int i = 0; i < _items.Count; i++) _positions.Add(_items[i].position);
                }
            }
            _hoveredItem = SignalItems.HitTest(_positions);

            _hoveredJunction = Entity.Null;
            _hoveredState = JunctionLightState.NotEligible;
            if (_hoveredItem < 0)
            {
                Entity junction = ResolveHoveredJunction();
                var state = TrafficLightUtils.GetState(EntityManager, junction);
                if (junction != _selected && state != JunctionLightState.NotEligible && state != JunctionLightState.Roundabout)
                {
                    _hoveredJunction = junction;
                    _hoveredState = state;
                }
            }

            if (_selected != Entity.Null && _resetAction != null && _resetAction.WasPerformedThisFrame()) RemoveProgram();

            if (RightClicked)
            {
                if (GroupMode) SetGroupMode(false);
                else if (_selected != Entity.Null) Deselect();
                else CloseTool();
            }
        }

        protected override void OnClick()
        {
            if (_hoveredItem >= 0 && _hoveredItem < _items.Count && _selected != Entity.Null)
            {
                var item = _items[_hoveredItem];
                TrafficLightProgramUtils.ToggleLight(EntityManager, _selected, (byte)EditStep, item.edge, item.movement);
                // The step being changed stays the one edited, whatever the program moves on to.
                Follow = false;
                Changed();
                return;
            }
            if (_hoveredJunction == Entity.Null) return;
            if (_hoveredState == JunctionLightState.LevelCrossing)
            {
                ShowMessage(ManualTrafficLightToolSystem.kMessageLevelCrossing);
                return;
            }
            if (!TrafficLightProgramUtils.CanHaveProgram(EntityManager, _hoveredJunction))
            {
                ShowMessage(ManualTrafficLightToolSystem.kMessageNoLights);
                return;
            }
            if (GroupMode && _selected != Entity.Null)
            {
                var result = TrafficLightProgramUtils.AddToGroup(EntityManager, _selected, _hoveredJunction);
                switch (result)
                {
                    case GroupResult.Ok: ShowMessage(kMessageGroupAdded); break;
                    case GroupResult.OtherGroup: ShowMessage(kMessageGroupOther); break;
                    case GroupResult.StepCount: ShowMessage(kMessageGroupSteps); break;
                    case GroupResult.Manual: ShowMessage(kMessageGroupManual); break;
                }
                Changed();
                return;
            }
            Deselect();
            _selected = _hoveredJunction;
            _hoveredJunction = Entity.Null;
            if (TryGetTimed(out _))
                EditStep = ShownStep(TrafficLightProgramUtils.Get(EntityManager, TrafficLightProgramUtils.LeaderOf(EntityManager, _selected)));
            Changed();
            log.Debug($"TimedTrafficLightToolSystem: selected node {_selected.Index}");
        }

        protected override bool StepBack()
        {
            if (GroupMode)
            {
                SetGroupMode(false);
                return true;
            }
            if (_selected == Entity.Null) return false;
            Deselect();
            return true;
        }

        protected override bool OnSecondaryClick() => false;

        private void Changed()
        {
            Revision++;
            _fastRefreshFrames = kFastRefreshFrames;
        }

        // ---- Panel actions (TLMUISystem.TrafficLights.cs) ----

        public void CreateProgram(TrafficLightPreset preset)
        {
            if (_selected == Entity.Null) return;
            if (TrafficLightProgramUtils.InGroup(EntityManager, _selected))
            {
                ShowMessage(kMessageInGroup);
                return;
            }
            if (TrafficLightProgramUtils.CreateTimed(EntityManager, _selected, preset, LeftHandTraffic)) EditStep = 0;
            Changed();
        }

        public void ConvertManual()
        {
            if (_selected != Entity.Null && TrafficLightProgramUtils.ConvertToTimed(EntityManager, _selected)) EditStep = 0;
            Changed();
        }

        public void SelectStep(int index)
        {
            if (!TryGetTimed(out _)) return;
            EditStep = math.clamp(index, 0, math.max(0, TrafficLightProgramUtils.StepCount(EntityManager, _selected) - 1));
            Follow = false;
            Changed();
        }

        /// <summary>The panel's Follow button. Only counts while the program runs or is tested.</summary>
        public void SetFollow(bool on)
        {
            Follow = on;
            Changed();
        }

        public void AddStep(bool scramble)
        {
            if (!TryGetTimed(out _)) return;
            int after = scramble ? TrafficLightProgramUtils.StepCount(EntityManager, _selected) - 1 : EditStep;
            int index = TrafficLightProgramUtils.AddStep(EntityManager, _selected, after, scramble);
            if (index >= 0)
            {
                // The new step is the one to edit, also while the program runs.
                EditStep = index;
                Follow = false;
            }
            Changed();
        }

        public void RemoveStep(int index)
        {
            if (!TryGetTimed(out _)) return;
            // The only refusal: a program keeps one step. Running or in a group, a step goes
            // (at every junction of the group).
            if (TrafficLightProgramUtils.StepCount(EntityManager, TrafficLightProgramUtils.LeaderOf(EntityManager, _selected)) <= 1) ShowMessage(kMessageLastStep);
            else if (TrafficLightProgramUtils.RemoveStep(EntityManager, _selected, index) && EditStep >= index && EditStep > 0) EditStep--;
            Changed();
        }

        public void MoveStep(int index, int direction)
        {
            if (!TryGetTimed(out _)) return;
            if (TrafficLightProgramUtils.MoveStep(EntityManager, _selected, index, direction))
            {
                if (EditStep == index) EditStep = index + direction;
                else if (EditStep == index + direction) EditStep = index;
            }
            Changed();
        }

        public void RenameStep(int index, string name)
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.RenameStep(EntityManager, _selected, index, name);
            Changed();
        }

        public void SetStepTimes(int index, int minSeconds, int maxSeconds)
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.SetStepTimes(EntityManager, _selected, index, minSeconds, maxSeconds);
            Changed();
        }

        public void SetRunning(bool on)
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.SetRun(EntityManager, _selected, TrafficLightProgramFlags.Running, on);
            if (!on) TrafficLightProgramUtils.SetRun(EntityManager, _selected, TrafficLightProgramFlags.Test, false);
            else Follow = true;
            Changed();
        }

        public void SetTest(bool on)
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.SetRun(EntityManager, _selected, TrafficLightProgramFlags.Test, on);
            if (on) Follow = true;
            Changed();
        }

        public void Skip()
        {
            TrafficLightProgramUtils.Skip(EntityManager, _selected);
            Changed();
        }

        public void SetGroupMode(bool on)
        {
            GroupMode = on && TryGetTimed(out _);
            Changed();
        }

        public void LeaveGroup()
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.LeaveGroup(EntityManager, _selected);
            Changed();
        }

        public void Copy()
        {
            Clipboard = TrafficLightProgramUtils.Copy(EntityManager, _selected);
            if (Clipboard != null) ShowMessage(kMessageCopied);
            Changed();
        }

        public void Paste()
        {
            if (_selected == Entity.Null || Clipboard == null) return;
            if (TrafficLightProgramUtils.InGroup(EntityManager, _selected)) ShowMessage(kMessageInGroup);
            else if (!TrafficLightProgramUtils.Paste(EntityManager, _selected, Clipboard)) ShowMessage(kMessagePasteMismatch);
            else EditStep = 0;
            Changed();
        }

        public void Rotate(int direction)
        {
            if (!TryGetTimed(out _)) return;
            TrafficLightProgramUtils.Rotate(EntityManager, _selected, direction);
            Changed();
        }

        /// <summary>The panel's Remove button and the reset key. A timed program goes on the
        /// second press within <see cref="kRemoveConfirmSeconds"/>, whichever of the two each
        /// press is; the panel shows that it waits (<see cref="RemoveArmed"/>). A manual
        /// setting goes at once.</summary>
        public void RemoveProgram()
        {
            if (_selected == Entity.Null) return;
            if (TryGetTimed(out _) && !RemoveArmed)
            {
                _removeArmedNode = _selected;
                _removeArmedUntil = UnityEngine.Time.realtimeSinceStartup + kRemoveConfirmSeconds;
                Changed();
                return;
            }
            _removeArmedNode = Entity.Null;
            TrafficLightProgramUtils.Remove(EntityManager, _selected);
            EditStep = 0;
            GroupMode = false;
            Changed();
        }

        // ---- Overlays ----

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
                bool usable = _hoveredState == JunctionLightState.On && TrafficLightProgramUtils.CanHaveProgram(EntityManager, _hoveredJunction);
                rings.Add(new HoverRing
                {
                    position = EntityManager.GetComponentData<Node>(_hoveredJunction).m_Position,
                    diameter = JunctionUtils.RingDiameter(EntityManager, _hoveredJunction),
                    style = !usable ? HoverRingStyle.Locked : (applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal),
                });
            }
        }

        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            if (level == OverlayLevel.Persistent && (Mod.Settings == null || !Mod.Settings.PersistentTrafficLightPrograms || !CitySettingsSystem.IsOn(Feature.TimedTrafficLights)))
                return;
            if (level == OverlayLevel.Active)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    icons.Add(new WorldIcon { id = _items[i].id, position = _items[i].position, kind = _items[i].icon, highlight = i == _hoveredItem });
                }
            }
            RefreshMarkers(cameraPosition);
            for (int i = 0; i < _markers.Count; i++)
            {
                if (level == OverlayLevel.Active && _markers[i].node == _selected) continue;
                icons.Add(new WorldIcon { id = _markers[i].node.Index * 8 + 6, position = _markers[i].position, kind = _markers[i].icon });
            }
        }

        private void RefreshMarkers(float3 cameraPosition)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _markersCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && now < _nextRefreshTime) return;
            _nextRefreshTime = now + kRefreshSeconds;
            _markersCenter = cameraPosition;
            SignalItems.CollectMarkers(EntityManager, _programQuery, cameraPosition, _markers);
        }
    }
}
