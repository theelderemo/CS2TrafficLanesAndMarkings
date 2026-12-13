using System.Collections.Generic;
using Game.City;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Adjust Roads: pick a route of roads, then apply or remove bundles of rules along it
    /// from the panel (mods/adjust-roads-panel.tsx, TLMUISystem.AdjustRoads.cs). The bundles
    /// are in BulkRuleUtils and call the other tools' utilities; this tool stores nothing.
    ///
    /// Click a road: the stretch between the two nearest junctions becomes the route.
    /// Shift+click: the whole named street. With a route, a click on a road at one of its
    /// ends adds that road's stretch there; a click on the first or last stretch takes it
    /// off again. AdjustRoadsOverlaySystem draws the route on the road; the rings mark its
    /// junctions.
    /// </summary>
    public partial class AdjustRoadsToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "adjustRoads";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "adjustRoads";
        public const string kHintRoute = "adjustRoads.route";
        public const string kMsgMiddle = "adjustRoads.middle";
        public const string kMsgNoJoin = "adjustRoads.noJoin";
        public const string kMsgRouteLost = "adjustRoads.routeLost";
        public const string kMsgStreet = "adjustRoads.street";

        private const float kRefreshSeconds = 0.5f;
        // Lanes are rebuilt in the frame after an action; the states that read them follow.
        private const int kRefreshAfterActionFrames = 4;

        public override string toolID => nameof(TrafficLanesMarkings) + ".AdjustRoadsTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleAdjustRoadsTool;
        public override string HintKey => _route.IsEmpty ? kHint : kHintRoute;

        /// <summary>What a click on the road under the cursor would do.</summary>
        public enum HoverKind
        {
            None,
            /// <summary>Start a new route with the road's stretch (or street).</summary>
            Select,
            /// <summary>Add the stretch at an end of the route.</summary>
            Add,
            /// <summary>Take the first or last stretch off the route.</summary>
            Remove,
            /// <summary>Refused: a middle stretch, or a stretch that would not make one line.</summary>
            Refused,
        }

        /// <summary>What one bundle button can do on the route right now.</summary>
        public struct BundleState
        {
            public bool offered;
            public bool on;
            public int items;
        }

        public const int kBundleCount = 7;

        private CityConfigurationSystem _cityConfigurationSystem;
        private PrefabSystem _prefabSystem;

        private readonly Route _route = new Route();
        // The route's stretches, from its first node to its last.
        private readonly List<List<Entity>> _stretches = new List<List<Entity>>();
        private readonly List<Entity> _junctions = new List<Entity>();
        private readonly List<RouteEdge> _walkScratch = new List<RouteEdge>();

        // What a click would do, kept while the cursor stays on the same road.
        private Entity _hoverEdge;
        private bool _hoverShift;
        private int _hoverRevision = -1;
        private HoverKind _hoverKind;
        private readonly List<Entity> _hoverEdges = new List<Entity>();
        private readonly Route _hoverRoute = new Route();
        private int _hoverStretch = -1;
        private bool _hoverFront;

        private readonly BundleState[] _states = new BundleState[kBundleCount];
        private float _ringSpeed;
        private int _ringSpeedDisplay;
        private bool _ringSpeedMph;
        private float _nextRefreshTime;
        private int _refreshAfterFrames = -1;

        private int _pendingBundle = -1;
        private bool _pendingRemove;

        public Route Route => _route;
        public IReadOnlyList<Entity> Junctions => _junctions;
        public HoverKind Hover => _hoverKind;
        public IReadOnlyList<Entity> HoverEdges => _hoverEdges;
        public BundleState GetState(Bundle bundle) => _states[(int)bundle];
        public int RingSpeedDisplay => _ringSpeedDisplay;
        /// <summary>The route is a closed ring of one-way roads (RouteUtils.IsOneWayRing).</summary>
        public bool IsRing { get; private set; }
        public bool RingSpeedMph => _ringSpeedMph;
        /// <summary>What the last button press did, or null.</summary>
        public BundleReport LastReport { get; private set; }
        public int ReportSerial { get; private set; }
        /// <summary>Goes up whenever the route, a bundle state or the report changes.</summary>
        public int Revision { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
        }

        protected override void OnToolActivated()
        {
            ClearRoute();
            LastReport = null;
            Revision++;
        }

        protected override void OnToolDeactivated()
        {
            ClearRoute();
            _pendingBundle = -1;
        }

        private void ClearRoute()
        {
            _route.Clear();
            _stretches.Clear();
            _junctions.Clear();
            ForgetHover();
            for (int i = 0; i < _states.Length; i++) _states[i] = default;
            _ringSpeed = 0f;
            _ringSpeedDisplay = 0;
            IsRing = false;
            Revision++;
        }

        private void ForgetHover()
        {
            _hoverEdge = Entity.Null;
            _hoverRevision = -1;
            _hoverKind = HoverKind.None;
            _hoverEdges.Clear();
            _hoverRoute.Clear();
            _hoverStretch = -1;
        }

        /// <summary>A bundle button of the panel. Carried out at the start of the tool's next
        /// update, in the tool phase, like a click.</summary>
        public void Request(Bundle bundle, bool remove)
        {
            _pendingBundle = (int)bundle;
            _pendingRemove = remove;
        }

        private static bool ShiftHeld => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;

        protected override void OnToolUpdate()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            // A road of the route bulldozed, split or replaced since the last frame.
            if (!_route.IsEmpty && !RouteUtils.IsIntact(EntityManager, _route))
            {
                ClearRoute();
                ShowMessage(kMsgRouteLost);
            }

            if (_pendingBundle >= 0)
            {
                RunPending();
                _pendingBundle = -1;
            }

            UpdateHover();

            if (_refreshAfterFrames >= 0 && _refreshAfterFrames-- == 0) RefreshStates();
            else if (now >= _nextRefreshTime) RefreshStates();

            if (RightClicked && !StepBack()) CloseTool();
        }

        private void RunPending()
        {
            if (_route.IsEmpty || _pendingBundle >= kBundleCount) return;
            var bundle = (Bundle)_pendingBundle;
            RefreshStates();
            var state = _states[_pendingBundle];
            if (!state.offered) return;
            var ctx = Context();
            LastReport = _pendingRemove ? BulkRuleUtils.Remove(EntityManager, _route, bundle, ctx) : BulkRuleUtils.Apply(EntityManager, _route, bundle, ctx);
            ReportSerial++;
            log.Info($"Adjust Roads: {bundle} {(_pendingRemove ? "removed" : "applied")} along {_route.edges.Count} roads, {_junctions.Count} junctions: "
                + $"{LastReport.junctions.Count} junctions and {LastReport.roads.Count} roads changed");
            RefreshStates();
            _refreshAfterFrames = kRefreshAfterActionFrames;
            Revision++;
        }

        private BulkContext Context() => new BulkContext
        {
            leftHandTraffic = _cityConfigurationSystem.leftHandTraffic,
            laneChangePolicy = CitySettingsSystem.IsSet(PolicyId.LaneChange),
            ringSpeed = _ringSpeed,
            available = IsAvailable,
        };

        /// <summary>A tool whose part of a bundle may be written: it runs this session and its
        /// feature is on for the city.</summary>
        private static bool IsAvailable(string toolKey)
        {
            var tools = Tools;
            for (int i = 0; i < tools.Count; i++)
            {
                if (tools[i].ToolKey == toolKey) return CityFeatures.IsToolAvailable(toolKey);
            }
            return false;
        }

        /// <summary>Works out what every button can do on the route. Twice a second, after
        /// every change of the route and a few frames after every action.</summary>
        private void RefreshStates()
        {
            _nextRefreshTime = UnityEngine.Time.realtimeSinceStartup + kRefreshSeconds;
            var states = new BundleState[kBundleCount];
            float ringSpeed = 0f;
            int ringDisplay = 0;
            bool mph = Mod.Settings != null && Mod.Settings.SpeedUnitMph;
            if (!_route.IsEmpty)
            {
                bool naSigns = ThemeUtils.IsNorthAmerican(_prefabSystem, _cityConfigurationSystem.defaultTheme);
                if (BulkRuleUtils.TryGetRingSpeed(EntityManager, _route, mph, naSigns, out float speed, out int display))
                {
                    ringSpeed = speed;
                    ringDisplay = display;
                }
                _ringSpeed = ringSpeed;
                var ctx = Context();
                for (int i = 0; i < kBundleCount; i++)
                {
                    var bundle = (Bundle)i;
                    int items = BulkRuleUtils.CountItems(EntityManager, _route, bundle, ctx);
                    states[i] = new BundleState
                    {
                        items = items,
                        offered = items > 0,
                        on = items > 0 && BulkRuleUtils.IsOn(EntityManager, _route, bundle, ctx),
                    };
                }
            }
            bool changed = ringDisplay != _ringSpeedDisplay || mph != _ringSpeedMph;
            for (int i = 0; i < kBundleCount && !changed; i++)
                changed = states[i].offered != _states[i].offered || states[i].on != _states[i].on || states[i].items != _states[i].items;
            _ringSpeed = ringSpeed;
            _ringSpeedDisplay = ringDisplay;
            _ringSpeedMph = mph;
            System.Array.Copy(states, _states, kBundleCount);
            if (changed) Revision++;
        }

        // ----- picking the route --------------------------------------------------------

        private void UpdateHover()
        {
            Entity edge = HitSomething && !InputManager.instance.mouseOverUI && RouteUtils.IsRoad(EntityManager, HitEntity) ? HitEntity : Entity.Null;
            bool shift = ShiftHeld;
            if (edge == _hoverEdge && shift == _hoverShift && _hoverRevision == Revision) return;
            ForgetHover();
            _hoverEdge = edge;
            _hoverShift = shift;
            _hoverRevision = Revision;
            if (edge == Entity.Null) return;

            if (shift)
            {
                RouteUtils.CollectStreet(EntityManager, edge, _hoverEdges, _walkScratch);
                _hoverKind = RouteUtils.Build(EntityManager, _hoverEdges, _hoverRoute) ? HoverKind.Select : HoverKind.Refused;
                return;
            }

            if (_route.edgeSet.Contains(edge))
            {
                for (int s = 0; s < _stretches.Count; s++)
                {
                    if (!_stretches[s].Contains(edge)) continue;
                    _hoverEdges.AddRange(_stretches[s]);
                    bool end = s == 0 || s == _stretches.Count - 1;
                    _hoverKind = end ? HoverKind.Remove : HoverKind.Refused;
                    _hoverStretch = end ? s : -1;
                    break;
                }
                return;
            }

            RouteUtils.CollectStretch(EntityManager, edge, _hoverEdges, _walkScratch);
            for (int i = _hoverEdges.Count - 1; i >= 0; i--)
            {
                if (_route.edgeSet.Contains(_hoverEdges[i])) _hoverEdges.RemoveAt(i);
            }
            if (_hoverEdges.Count == 0) return;

            bool front = false, back = false;
            if (!_route.IsEmpty && !_route.closed)
            {
                for (int i = 0; i < _hoverEdges.Count; i++)
                {
                    front |= RouteUtils.Touches(EntityManager, _hoverEdges[i], _route.First);
                    back |= RouteUtils.Touches(EntityManager, _hoverEdges[i], _route.Last);
                }
            }
            if (!front && !back)
            {
                _hoverKind = RouteUtils.Build(EntityManager, _hoverEdges, _hoverRoute) ? HoverKind.Select : HoverKind.Refused;
                return;
            }
            var union = new List<Entity>(_route.edges);
            union.AddRange(_hoverEdges);
            _hoverFront = front && !back;
            _hoverKind = RouteUtils.Build(EntityManager, union, _hoverRoute) ? HoverKind.Add : HoverKind.Refused;
        }

        protected override void OnClick()
        {
            if ((_hoverKind == HoverKind.Select || _hoverKind == HoverKind.Add) && !RouteUtils.IsIntact(EntityManager, _hoverRoute))
            {
                ForgetHover();
                return;
            }
            switch (_hoverKind)
            {
                case HoverKind.Select:
                    _stretches.Clear();
                    _stretches.Add(new List<Entity>(_hoverEdges));
                    Commit(_hoverRoute);
                    if (_hoverShift) ShowMessage(kMsgStreet);
                    log.Debug($"AdjustRoadsToolSystem: new route of {_route.edges.Count} roads");
                    break;
                case HoverKind.Add:
                    if (_hoverFront) _stretches.Insert(0, new List<Entity>(_hoverEdges));
                    else _stretches.Add(new List<Entity>(_hoverEdges));
                    Commit(_hoverRoute);
                    log.Debug($"AdjustRoadsToolSystem: route extended to {_route.edges.Count} roads");
                    break;
                case HoverKind.Remove:
                    _stretches.RemoveAt(_hoverStretch);
                    if (_stretches.Count == 0)
                    {
                        ClearRoute();
                        break;
                    }
                    var rest = new List<Entity>();
                    for (int s = 0; s < _stretches.Count; s++) rest.AddRange(_stretches[s]);
                    var route = new Route();
                    if (RouteUtils.Build(EntityManager, rest, route)) Commit(route);
                    else ClearRoute();
                    break;
                case HoverKind.Refused:
                    ShowMessage(_route.edgeSet.Contains(_hoverEdge) ? kMsgMiddle : kMsgNoJoin);
                    break;
            }
        }

        /// <summary>Takes <paramref name="route"/> as the new route, turned so that it starts
        /// in the first stretch.</summary>
        private void Commit(Route route)
        {
            _route.CopyFrom(route);
            if (!_route.closed && _stretches.Count > 0 && !_stretches[0].Contains(_route.edges[0])) RouteUtils.Reverse(_route);
            RouteUtils.CollectJunctions(EntityManager, _route, _junctions);
            IsRing = RouteUtils.IsOneWayRing(EntityManager, _route);
            ForgetHover();
            Revision++;
            RefreshStates();
        }

        protected override bool StepBack()
        {
            if (_route.IsEmpty) return false;
            ClearRoute();
            return true;
        }

        // Right-click is handled in OnToolUpdate through RightClicked.
        protected override bool OnSecondaryClick() => false;

        public override void CollectRings(List<HoverRing> rings)
        {
            for (int i = 0; i < _junctions.Count; i++)
            {
                Entity node = _junctions[i];
                if (!EntityManager.HasComponent<Node>(node)) continue;
                rings.Add(new HoverRing
                {
                    position = EntityManager.GetComponentData<Node>(node).m_Position,
                    diameter = JunctionUtils.RingDiameter(EntityManager, node),
                    style = HoverRingStyle.Selected,
                });
            }
        }
    }
}
