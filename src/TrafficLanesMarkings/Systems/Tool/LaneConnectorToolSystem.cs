using System.Collections.Generic;
using Colossal.Mathematics;
using Game.City;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Lane Connectors: decide, lane by lane, where traffic may go through a junction.
    ///
    /// Select a junction; a marker appears where each car lane meets it. Click the marker of
    /// an incoming lane, then click markers of outgoing lanes to add or remove connectors. A
    /// lane with connectors connects only to them; a lane without keeps what the game built
    /// (shown as thin grey curves). The connectors are saved on the junction's node
    /// (<see cref="LaneConnector"/>) and applied by CustomLaneSystem.Connectors.cs.
    ///
    /// Right-click or Esc steps back: lane, junction, then closes the tool. The reset key
    /// removes the junction's connectors; the stay-in-lane key cycles through presets that
    /// keep every lane straight ahead.
    ///
    /// <see cref="LaneConnectorOverlaySystem"/> draws everything, from the state this class
    /// exposes.
    /// </summary>
    public partial class LaneConnectorToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "laneConnectors";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "laneConnectors";
        public const string kHintNode = "laneConnectors.node";
        public const string kHintLane = "laneConnectors.lane";
        public const string kMsgRoundabout = "laneConnectors.roundabout";
        public const string kMsgIncompatible = "laneConnectors.incompatible";
        public const string kMsgStayBoth = "laneConnectors.stay.both";
        public const string kMsgStayForward = "laneConnectors.stay.forward";
        public const string kMsgStayBackward = "laneConnectors.stay.backward";
        public const string kMsgStayNone = "laneConnectors.stay.none";
        public const string kMsgStayNoStraight = "laneConnectors.stay.noStraight";
        public const string kMsgStayTooMany = "laneConnectors.stay.tooMany";

        /// <summary>Markers sit this far up the incoming lane and down the outgoing lane from
        /// the junction's edge, so the two rows stay apart where roads meet end to end.</summary>
        public const float kMarkerOffset = 2.2f;
        // The cursor counts as on a marker within this distance of its centre.
        private const float kMarkerHitRadius = 1.3f;
        // Markers on a road passing over or under the cursor's road are out of reach.
        private const float kMarkerHitHeight = 4f;
        // Stay In Lane is for simple junctions, as in TM:PE.
        private const int kStayInLaneMaxRoads = 4;

        // Other junctions' connectors are shown within this distance of the camera.
        private const float kSummaryMaxDistance = 600f;
        private const int kSummaryMaxNodes = 40;
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;

        public override string toolID => nameof(TrafficLanesMarkings) + ".LaneConnectorTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleLaneConnectorTool;
        public override string HintKey => _selected == Entity.Null ? kHint : (_sourceIndex >= 0 ? kHintLane : kHintNode);

        private CityConfigurationSystem _cityConfigurationSystem;
        private EntityQuery _connectorNodeQuery;
        private ProxyAction _resetAction;
        private ProxyAction _stayInLaneAction;

        private Entity _selected;
        // Lane ends and existing connections of the selected junction, rebuilt every frame the
        // tool is active: the game rebuilds the junction a frame or two after each change.
        private readonly List<LaneEnd> _ends = new List<LaneEnd>();
        private readonly List<LaneLink> _links = new List<LaneLink>();
        // The selected incoming lane, by name, and its index in _ends this frame (-1: none).
        private bool _hasSource;
        private Entity _sourceEdge;
        private byte _sourceLane;
        private int _sourceIndex = -1;
        // Index into _ends of the marker under the cursor, or -1.
        private int _hoveredEnd = -1;
        private Entity _hoveredJunction;
        private bool _hoveredJunctionLocked;
        // Stay In Lane: the junction the cycle was started on and the preset applied last.
        private Entity _stayNode;
        private int _stayMode = -1;

        // Connections the player made on other junctions near the camera.
        private readonly List<SummaryLink> _summary = new List<SummaryLink>();
        private readonly List<LaneEnd> _summaryEnds = new List<LaneEnd>();
        private readonly List<LaneLink> _summaryLinks = new List<LaneLink>();
        private float3 _summaryCenter;
        private float _nextSummaryTime;
        private int _fastRefreshFrames;

        /// <summary>A player-made connection on some junction, for the summary overlay.</summary>
        public struct SummaryLink
        {
            public Entity node;
            public Bezier4x3 curve;
            /// <summary><see cref="LaneEnd.order"/> of its source lane; picks the colour.</summary>
            public int sourceOrder;
        }

        public Entity SelectedNode => _selected;
        public IReadOnlyList<LaneEnd> Ends => _ends;
        public IReadOnlyList<LaneLink> Links => _links;
        public int SelectedSourceIndex => _sourceIndex;
        public int HoveredEndIndex => _hoveredEnd;

        /// <summary>Where the marker of a lane end is drawn and clicked.</summary>
        public static float3 MarkerPosition(in LaneEnd end)
            => end.position + end.direction * (end.isSource ? -kMarkerOffset : kMarkerOffset);

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _connectorNodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<LaneConnector>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            // Both stay disabled until the tool is active, so their keys are not intercepted
            // elsewhere.
            if (Mod.Settings != null)
            {
                _resetAction = Mod.Settings.GetAction(TLMSetting.ResetSelection);
                _stayInLaneAction = Mod.Settings.GetAction(TLMSetting.StayInLane);
            }
        }

        protected override void OnToolActivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            _nextSummaryTime = 0f;
        }

        protected override void OnToolDeactivated()
        {
            Deselect();
            _hoveredJunction = Entity.Null;
            if (_resetAction != null) _resetAction.shouldBeEnabled = false;
            if (_stayInLaneAction != null) _stayInLaneAction.shouldBeEnabled = false;
        }

        private void Deselect()
        {
            _selected = Entity.Null;
            _ends.Clear();
            _links.Clear();
            ClearSource();
            _hoveredEnd = -1;
            _stayNode = Entity.Null;
            _stayMode = -1;
        }

        private void ClearSource()
        {
            _hasSource = false;
            _sourceEdge = Entity.Null;
            _sourceLane = 0;
            _sourceIndex = -1;
        }

        protected override void OnToolUpdate()
        {
            // Every frame, not once on activation: when the player switches from another TLM
            // tool that shares an action, that tool's deactivation can run after this tool's
            // activation and would switch the action off again.
            if (_resetAction != null) _resetAction.shouldBeEnabled = true;
            if (_stayInLaneAction != null) _stayInLaneAction.shouldBeEnabled = true;

            // The selected junction can disappear under the tool (bulldozed, rebuilt).
            if (_selected != Entity.Null)
            {
                if (LaneConnectorUtils.CollectLaneEnds(EntityManager, _selected, _ends))
                    LaneConnectorUtils.CollectLinks(EntityManager, _selected, _ends, _links);
                else
                    Deselect();
            }

            _sourceIndex = -1;
            if (_hasSource)
            {
                for (int i = 0; i < _ends.Count; i++)
                {
                    if (_ends[i].isSource && _ends[i].Is(_sourceEdge, _sourceLane)) { _sourceIndex = i; break; }
                }
                if (_sourceIndex < 0) ClearSource();
            }

            _hoveredEnd = FindEndUnderCursor();

            _hoveredJunction = Entity.Null;
            _hoveredJunctionLocked = false;
            if (_hoveredEnd < 0)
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
                int removed = LaneConnectorUtils.Reset(EntityManager, _selected);
                log.Debug($"LaneConnectorToolSystem: reset node {_selected.Index}, {removed} connectors removed");
                ClearSource();
                _stayMode = -1;
                _fastRefreshFrames = kFastRefreshFrames;
            }

            if (_selected != Entity.Null && _stayInLaneAction != null && _stayInLaneAction.WasPerformedThisFrame())
                CycleStayInLane();

            if (RightClicked && !StepBack())
                CloseTool();
        }

        /// <summary>The marker under the cursor: any incoming lane, and outgoing lanes once an
        /// incoming lane is selected. Compared on the ground, where the markers are drawn.</summary>
        private int FindEndUnderCursor()
        {
            if (_ends.Count == 0 || !HitSomething || InputManager.instance.mouseOverUI) return -1;

            int best = -1;
            float bestDistanceSq = kMarkerHitRadius * kMarkerHitRadius;
            for (int i = 0; i < _ends.Count; i++)
            {
                if (!_ends[i].isSource && _sourceIndex < 0) continue;
                float3 marker = MarkerPosition(_ends[i]);
                if (math.abs(marker.y - CursorWorldPos.y) > kMarkerHitHeight) continue;
                float distanceSq = math.distancesq(marker.xz, CursorWorldPos.xz);
                if (distanceSq <= bestDistanceSq)
                {
                    best = i;
                    bestDistanceSq = distanceSq;
                }
            }
            return best;
        }

        protected override void OnClick()
        {
            if (_hoveredEnd >= 0)
            {
                var end = _ends[_hoveredEnd];
                if (end.isSource)
                {
                    // A second click on the selected lane lets go of it.
                    if (_hoveredEnd == _sourceIndex)
                    {
                        ClearSource();
                    }
                    else
                    {
                        _hasSource = true;
                        _sourceEdge = end.edge;
                        _sourceLane = end.laneIndex;
                        _sourceIndex = _hoveredEnd;
                    }
                    return;
                }
                if (_sourceIndex < 0) return;

                var source = _ends[_sourceIndex];
                if ((source.roadTypes & end.roadTypes) == 0)
                {
                    ShowMessage(kMsgIncompatible);
                    return;
                }
                bool added = LaneConnectorUtils.Toggle(EntityManager, _selected, source, end);
                log.Debug($"LaneConnectorToolSystem: node {_selected.Index} edge {source.edge.Index} lane {source.laneIndex} -> edge {end.edge.Index} lane {end.laneIndex}: {(added ? "added" : "removed")}");
                _stayMode = -1;
                _fastRefreshFrames = kFastRefreshFrames;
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
                log.Debug($"LaneConnectorToolSystem: selected node {_selected.Index}");
            }
        }

        /// <summary>One step back: the lane, then the junction. With nothing selected the
        /// base class (Esc) or OnToolUpdate (right-click) closes the tool.</summary>
        protected override bool StepBack()
        {
            if (_hasSource)
            {
                ClearSource();
                return true;
            }
            if (_selected != Entity.Null)
            {
                Deselect();
                return true;
            }
            return false;
        }

        // Right-click is handled in OnToolUpdate through RightClicked, which tells a click
        // from a camera drag.
        protected override bool OnSecondaryClick() => false;

        /// <summary>Applies the next Stay In Lane preset to the selected junction: both
        /// directions, one, the other, none, and round again.</summary>
        private void CycleStayInLane()
        {
            int roads = CountRoads();
            if (roads > kStayInLaneMaxRoads)
            {
                ShowMessage(kMsgStayTooMany);
                return;
            }
            if (_stayNode != _selected)
            {
                _stayNode = _selected;
                _stayMode = -1;
            }
            _stayMode = (_stayMode + 1) % 4;
            var mode = (LaneConnectorUtils.StayInLaneMode)_stayMode;
            int written = LaneConnectorUtils.StayInLane(EntityManager, _selected, _ends, mode, _cityConfigurationSystem.leftHandTraffic);
            log.Debug($"LaneConnectorToolSystem: stay in lane {mode} on node {_selected.Index}, {written} connectors");
            ClearSource();
            _fastRefreshFrames = kFastRefreshFrames;

            if (mode == LaneConnectorUtils.StayInLaneMode.None) ShowMessage(kMsgStayNone);
            else if (written == 0) ShowMessage(kMsgStayNoStraight);
            else if (mode == LaneConnectorUtils.StayInLaneMode.Both) ShowMessage(kMsgStayBoth);
            else if (mode == LaneConnectorUtils.StayInLaneMode.Forward) ShowMessage(kMsgStayForward);
            else ShowMessage(kMsgStayBackward);
        }

        private int CountRoads()
        {
            int roads = 0;
            for (int i = 0; i < _ends.Count; i++)
            {
                bool first = true;
                for (int j = 0; j < i && first; j++)
                {
                    if (_ends[j].edge == _ends[i].edge && _ends[j].edgeEnd == _ends[i].edgeEnd) first = false;
                }
                if (first) roads++;
            }
            return roads;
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

        /// <summary>Whether the source lane at this index of <see cref="Ends"/> has connectors.</summary>
        public bool IsOverridden(int endIndex)
            => _selected != Entity.Null && LaneConnectorUtils.IsOverridden(EntityManager, _selected, _ends[endIndex]);

        /// <summary>Whether the player connected the selected incoming lane to this target.</summary>
        public bool IsConnectedToSelection(int targetIndex)
            => _sourceIndex >= 0 && LaneConnectorUtils.IsConnected(EntityManager, _selected, _ends[_sourceIndex], _ends[targetIndex]);

        /// <summary>The connections the player made on junctions near the camera, for the
        /// overlay. Searched again every half second, when the camera has moved, and every
        /// frame for a moment after a change. Works whether or not the tool is active.</summary>
        public IReadOnlyList<SummaryLink> GetSummary(float3 cameraPosition)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool moved = math.distancesq(cameraPosition, _summaryCenter) > kRefreshCameraMove * kRefreshCameraMove;
            if (!fast && !moved && now < _nextSummaryTime) return _summary;

            _nextSummaryTime = now + kRefreshSeconds;
            _summaryCenter = cameraPosition;
            _summary.Clear();

            // Nearest junctions first, and only so many of them.
            var near = new List<(float distanceSq, Entity node)>();
            float maxDistanceSq = kSummaryMaxDistance * kSummaryMaxDistance;
            using (var nodes = _connectorNodeQuery.ToEntityArray(Allocator.Temp))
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
                if (!LaneConnectorUtils.CollectLaneEnds(EntityManager, node, _summaryEnds)) continue;
                LaneConnectorUtils.CollectLinks(EntityManager, node, _summaryEnds, _summaryLinks);
                for (int i = 0; i < _summaryLinks.Count; i++)
                {
                    var link = _summaryLinks[i];
                    var source = _summaryEnds[link.source];
                    if (!LaneConnectorUtils.IsOverridden(EntityManager, node, source)) continue;
                    _summary.Add(new SummaryLink
                    {
                        node = node,
                        curve = link.direct
                            ? NetUtils.StraightCurve(source.position, _summaryEnds[link.target].position)
                            : link.curve,
                        sourceOrder = source.order,
                    });
                }
            }
            return _summary;
        }
    }
}
