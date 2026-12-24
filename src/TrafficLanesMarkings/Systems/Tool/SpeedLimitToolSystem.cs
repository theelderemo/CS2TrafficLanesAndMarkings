using System.Collections.Generic;
using Colossal.Mathematics;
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
using TrafficLanesMarkings.Systems.Lanes;
using TrafficLanesMarkings.Utilities;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Speed Limits: pick a speed in the tool's window (mods/speed-palette.tsx), then click a
    /// road or track to give it that limit. In lane mode the click sets one lane; in road type
    /// mode it sets the city's default for every road of that type that has no limit of its
    /// own (RoadTypeSpeedSystem). Shift+click applies to the whole stretch between two
    /// junctions, Shift+Alt+click to the whole named street. The limits are saved on the edge
    /// (<see cref="SpeedLimit"/>) and become the lanes' own speed in the lane system
    /// (CustomLaneSystem.Speed.cs), from which the game also places its speed signs.
    ///
    /// There is nothing to select: every road near the camera carries an icon with its speed,
    /// grey for the road's own, green for the city's default for its type and red for one the
    /// player set, and a click on the icon or on the road applies the picked speed. The icons
    /// take the look of the city's signs: round in a European city, upright in a North
    /// American one, whatever the unit. With the underground view on (the game's elevation
    /// keys), the icons and the clicks reach tunnels and subways instead of the surface.
    /// </summary>
    public partial class SpeedLimitToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "speedLimits";

        // Hint and message keys; each needs an entry in the UI's mods/toolbar.tsx.
        public const string kHint = "speedLimits";
        public const string kHintLane = "speedLimits.lane";
        public const string kHintType = "speedLimits.type";
        public const string kMsgRouteLanes = "speedLimits.routeLanes";
        public const string kMsgTypeSet = "speedLimits.typeSet";
        public const string kMsgTypeReset = "speedLimits.typeReset";

        /// <summary>Pick values besides a speed: give the road its own speed back, or no
        /// limit at all.</summary>
        public const int kPickReset = -1;
        public const int kPickUnlimited = 0;

        private static readonly int[] kKmh = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140 };
        private static readonly int[] kMph = { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90 };
        // In a North American city: the numbers that have a sign post (SpeedUnits.kNaSignsMph)
        // and the plain conversions between them.
        private static readonly int[] kMphNa = { 25, 30, 35, 40, 45, 50, 55, 60, 65, 70 };

        private const float kIconMaxDistance = 350f;
        private const int kSummaryMaxEdges = 120;
        private const float kRefreshSeconds = 0.5f;
        private const float kRefreshCameraMove = 25f;
        private const int kFastRefreshFrames = 45;
        // Lane icons stand in a row across the road, this far apart.
        private const float kLaneSlot = 4.2f;
        private const float kLanePickDistance = 2.5f;
        private const int kRouteMaxRings = 60;

        public override string toolID => nameof(TrafficLanesMarkings) + ".SpeedLimitTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleSpeedLimitTool;
        public override string HintKey => _typeMode ? kHintType : (EffectiveLaneMode ? kHintLane : kHint);
        protected override bool SupportsUnderground => true;

        private struct Item
        {
            public Entity edge;
            /// <summary>Lane index, or -1 for the icon of the whole edge.</summary>
            public int lane;
            /// <summary>Where the icon is drawn.</summary>
            public float3 position;
            /// <summary>For a lane: a point on the lane itself.</summary>
            public float3 lanePosition;
            public float order;
            public float speed;
            public bool overridden;
            public bool fromType;
        }

        private EntityQuery _edgeQuery;
        private EntityQuery _limitQuery;
        private ProxyAction _resetAction;
        private ProxyAction _upAction;
        private ProxyAction _downAction;
        private ProxyAction _unlimitedAction;
        private CityConfigurationSystem _cityConfigurationSystem;
        private PrefabSystem _prefabSystem;

        private int _pick = 50;
        private bool _pickMph;
        private bool _pickNa;
        private bool _laneMode;
        private bool _typeMode;
        private bool _ctrl;
        private bool _shift;
        private bool _alt;
        // The city's signs are North American: upright icons, and in mph the sign numbers.
        private bool _naSigns;

        // Lane mode: the edge whose lanes are shown, and its lanes. Rebuilt every frame.
        private Entity _focus;
        private readonly List<Item> _laneItems = new List<Item>();
        private int _hoveredLane = -1;
        // Road and road type mode: the edge a click would change.
        private Entity _hoveredEdge;
        private readonly List<SpeedLane> _lanes = new List<SpeedLane>();
        private readonly List<RouteEdge> _route = new List<RouteEdge>();

        // One icon per edge near the camera, for the active and the persistent overlay.
        private readonly List<Item> _summary = new List<Item>();
        private readonly List<(float distanceSq, Entity edge)> _near = new List<(float, Entity)>();
        private float3 _summaryCenter;
        private float _nextSummaryTime;
        private int _fastRefreshFrames;
        private OverlayLevel _summaryLevel;
        private bool _summaryUnderground;
        private int _summaryTypeVersion;

        /// <summary>The picked speed in the current unit, or <see cref="kPickReset"/> or
        /// <see cref="kPickUnlimited"/>.</summary>
        public int Pick { get { SyncUnit(); return _pick; } }
        public bool LaneMode => _laneMode;
        public bool TypeMode => _typeMode;
        /// <summary>Lane mode as it is this frame: holding Ctrl flips it; road type mode wins.</summary>
        public bool EffectiveLaneMode => !_typeMode && (_laneMode ^ (_ctrl && IsActive));
        public bool Mph => Mod.Settings != null && Mod.Settings.SpeedUnitMph;
        public bool NaSigns => _naSigns;
        public int[] Values => Mph ? (_naSigns ? kMphNa : kMph) : kKmh;

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            var roadOrTrack = new[]
            {
                ComponentType.ReadOnly<Road>(), ComponentType.ReadOnly<TrainTrack>(),
                ComponentType.ReadOnly<TramTrack>(), ComponentType.ReadOnly<SubwayTrack>(),
            };
            _edgeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<SubLane>() },
                Any = roadOrTrack,
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _limitQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<SubLane>(), ComponentType.ReadOnly<SpeedLimit>() },
                Any = roadOrTrack,
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            if (Mod.Settings != null)
            {
                _resetAction = Mod.Settings.GetAction(TLMSetting.ResetSelection);
                _upAction = Mod.Settings.GetAction(TLMSetting.SpeedLimitUp);
                _downAction = Mod.Settings.GetAction(TLMSetting.SpeedLimitDown);
                _unlimitedAction = Mod.Settings.GetAction(TLMSetting.SpeedLimitUnlimited);
            }
        }

        protected override void OnToolActivated()
        {
            ClearHover();
            RefreshTheme();
            _nextSummaryTime = 0f;
        }

        protected override void OnToolDeactivated()
        {
            ClearHover();
            _ctrl = false;
            _shift = false;
            _alt = false;
            SetActionsEnabled(false);
        }

        private void ClearHover()
        {
            _focus = Entity.Null;
            _laneItems.Clear();
            _hoveredLane = -1;
            _hoveredEdge = Entity.Null;
        }

        private void SetActionsEnabled(bool enabled)
        {
            if (_resetAction != null) _resetAction.shouldBeEnabled = enabled;
            if (_upAction != null) _upAction.shouldBeEnabled = enabled;
            if (_downAction != null) _downAction.shouldBeEnabled = enabled;
            if (_unlimitedAction != null) _unlimitedAction.shouldBeEnabled = enabled;
        }

        /// <summary>The city's theme decides the look of the signs (ThemeUtils); the unit stays
        /// the player's choice.</summary>
        private void RefreshTheme()
        {
            _naSigns = ThemeUtils.IsNorthAmerican(_prefabSystem, _cityConfigurationSystem.defaultTheme);
        }

        // ----- what the window sets ---------------------------------------------------

        public void SetPick(int value)
        {
            SyncUnit();
            if (value != kPickReset && value != kPickUnlimited && System.Array.IndexOf(Values, value) < 0) return;
            _pick = value;
        }

        public void SetLaneMode(bool laneMode)
        {
            _laneMode = laneMode;
            if (laneMode) _typeMode = false;
        }

        public void SetTypeMode(bool typeMode)
        {
            _typeMode = typeMode;
        }

        public void SetMph(bool mph)
        {
            if (Mod.Settings == null || Mod.Settings.SpeedUnitMph == mph) return;
            Mod.Settings.SpeedUnitMph = mph;
            Mod.Settings.Apply();
            SyncUnit();
        }

        /// <summary>The unit can also change on the options page, and the speeds on offer
        /// change with the city's signs; the pick then moves to the nearest speed on offer.</summary>
        private void SyncUnit()
        {
            bool mph = Mph;
            if (_pickMph == mph && _pickNa == _naSigns) return;
            if (_pick > 0)
            {
                int wanted = SpeedUnits.ToDisplay(SpeedUnits.FromDisplay(_pick, _pickMph, _pickNa), mph, _naSigns);
                var values = Values;
                int best = values[0];
                for (int i = 1; i < values.Length; i++)
                {
                    if (math.abs(values[i] - wanted) < math.abs(best - wanted)) best = values[i];
                }
                _pick = best;
            }
            _pickMph = mph;
            _pickNa = _naSigns;
        }

        /// <summary>Next higher or lower pick; "no limit" sits above the highest speed.</summary>
        private void Step(int direction)
        {
            SyncUnit();
            var values = Values;
            if (_pick == kPickReset)
            {
                if (direction > 0) _pick = values[0];
                return;
            }
            if (_pick == kPickUnlimited)
            {
                if (direction < 0) _pick = values[values.Length - 1];
                return;
            }
            int index = System.Array.IndexOf(values, _pick) + direction;
            if (index >= values.Length) _pick = kPickUnlimited;
            else if (index >= 0) _pick = values[index];
        }

        // ----- per frame ------------------------------------------------------------

        protected override void OnToolUpdate()
        {
            // Every frame: see the note on shared actions in todo.md 2.3.
            SetActionsEnabled(true);
            SyncUnit();

            var keyboard = Keyboard.current;
            _ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
            _shift = keyboard != null && keyboard.shiftKey.isPressed;
            _alt = keyboard != null && keyboard.altKey.isPressed;

            if (_resetAction != null && _resetAction.WasPerformedThisFrame()) _pick = kPickReset;
            if (_unlimitedAction != null && _unlimitedAction.WasPerformedThisFrame()) _pick = kPickUnlimited;
            if (_upAction != null && _upAction.WasPerformedThisFrame()) Step(1);
            if (_downAction != null && _downAction.WasPerformedThisFrame()) Step(-1);

            Entity road = HitSomething && SpeedLimitUtils.IsEligible(EntityManager, HitEntity) ? HitEntity : Entity.Null;
            bool overUI = InputManager.instance.mouseOverUI;
            if (overUI) road = Entity.Null;

            if (EffectiveLaneMode)
            {
                _hoveredEdge = Entity.Null;
                BuildLaneItems(_focus);
                _hoveredLane = overUI ? -1 : FindIconUnderCursor(_laneItems);
                if (_hoveredLane < 0 && road != Entity.Null)
                {
                    // The cursor is on a road: its lanes are shown, and the lane under the
                    // cursor is the one a click changes.
                    if (road != _focus) BuildLaneItems(road);
                    _hoveredLane = FindLaneUnderCursor();
                }
            }
            else
            {
                _focus = Entity.Null;
                _laneItems.Clear();
                _hoveredLane = -1;
                int icon = overUI ? -1 : FindIconUnderCursor(_summary);
                _hoveredEdge = icon >= 0 ? _summary[icon].edge : road;
                if (_hoveredEdge != Entity.Null && !SpeedLimitUtils.IsEligible(EntityManager, _hoveredEdge)) _hoveredEdge = Entity.Null;
            }

            if (RightClicked) CloseTool();
        }

        private void BuildLaneItems(Entity edge)
        {
            _laneItems.Clear();
            _focus = Entity.Null;
            if (!SpeedLimitUtils.CollectLanes(EntityManager, edge, _lanes)) return;
            _focus = edge;

            var bezier = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            float3 middle = MathUtils.Position(bezier, 0.5f);
            float3 tangent = MathUtils.Tangent(bezier, 0.5f);
            float2 right = math.normalizesafe(new float2(tangent.z, -tangent.x));
            for (int i = 0; i < _lanes.Count; i++)
            {
                float offset = (i - (_lanes.Count - 1) * 0.5f) * kLaneSlot * WorldIconMetrics.SizeFactor;
                _laneItems.Add(new Item
                {
                    edge = edge,
                    lane = _lanes[i].index,
                    position = middle + new float3(right.x, 0f, right.y) * offset,
                    lanePosition = _lanes[i].position,
                    order = _lanes[i].order,
                    speed = _lanes[i].speed,
                    overridden = _lanes[i].overridden,
                    fromType = _lanes[i].fromType,
                });
            }
        }

        /// <summary>The icon under the mouse, compared in screen space because the icons keep
        /// their size on screen whatever the zoom.</summary>
        private static int FindIconUnderCursor(List<Item> items)
        {
            if (items.Count == 0) return -1;
            var cam = Camera.main;
            if (cam == null) return -1;

            Vector3 mouse = InputManager.instance.mousePosition;
            int best = -1;
            float bestDistanceSq = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(items[i].position);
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

        /// <summary>The lane of the focused edge the cursor is on, by its place across the
        /// road.</summary>
        private int FindLaneUnderCursor()
        {
            if (_focus == Entity.Null || _laneItems.Count == 0) return -1;
            var bezier = EntityManager.GetComponentData<Curve>(_focus).m_Bezier;
            MathUtils.Distance(bezier.xz, CursorWorldPos.xz, out float t);
            float3 tangent = MathUtils.Tangent(bezier, t);
            float2 right = math.normalizesafe(new float2(tangent.z, -tangent.x));
            float across = math.dot(CursorWorldPos.xz - MathUtils.Position(bezier, t).xz, right);

            int best = -1;
            float bestDistance = kLanePickDistance;
            for (int i = 0; i < _laneItems.Count; i++)
            {
                float distance = math.abs(_laneItems[i].order - across);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
            return best;
        }

        /// <summary>The roads a click covers besides the one under the cursor: with Shift and
        /// Alt the whole named street, with Shift the stretch between two junctions, else
        /// the road alone.</summary>
        private void CollectTargets(Entity edge)
        {
            if (_shift && _alt) SpeedLimitUtils.CollectNamedRoad(EntityManager, edge, _route);
            else if (_shift) SpeedLimitUtils.CollectRoute(EntityManager, edge, _route);
            else
            {
                _route.Clear();
                _route.Add(new RouteEdge { edge = edge });
            }
        }

        protected override void OnClick()
        {
            float? speed = _pick == kPickReset ? (float?)null
                : _pick == kPickUnlimited ? SpeedLimit.kUnlimited
                : SpeedUnits.FromDisplay(_pick, _pickMph, _pickNa);

            if (_typeMode)
            {
                if (_hoveredEdge == Entity.Null || !EntityManager.HasComponent<PrefabRef>(_hoveredEdge)) return;
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(_hoveredEdge).m_Prefab;
                if (RoadTypeSpeedSystem.Set(prefab, speed)) ShowMessage(speed == null ? kMsgTypeReset : kMsgTypeSet);
                log.Debug($"SpeedLimitToolSystem: road type of edge {_hoveredEdge.Index}: pick {_pick}");
            }
            else if (EffectiveLaneMode)
            {
                if (_focus == Entity.Null || _hoveredLane < 0 || _hoveredLane >= _laneItems.Count) return;
                int lane = _laneItems[_hoveredLane].lane;
                int changed = 0, skipped = 0;
                CollectTargets(_focus);
                for (int i = 0; i < _route.Count; i++)
                {
                    int mapped = SpeedLimitUtils.MapLane(EntityManager, _focus, lane, _route[i].edge, _route[i].flipped);
                    if (mapped < 0) { skipped++; continue; }
                    if (SpeedLimitUtils.SetLane(EntityManager, _route[i].edge, mapped, speed)) changed++;
                }
                if (skipped > 0) ShowMessage(kMsgRouteLanes);
                log.Debug($"SpeedLimitToolSystem: edge {_focus.Index} lane {lane}: pick {_pick}, {changed} changed, {skipped} skipped");
            }
            else
            {
                if (_hoveredEdge == Entity.Null) return;
                int changed = 0;
                CollectTargets(_hoveredEdge);
                for (int i = 0; i < _route.Count; i++)
                {
                    if (SpeedLimitUtils.SetEdge(EntityManager, _route[i].edge, speed)) changed++;
                }
                log.Debug($"SpeedLimitToolSystem: edge {_hoveredEdge.Index}: pick {_pick}, {changed} changed");
            }
            _fastRefreshFrames = kFastRefreshFrames;
        }

        // Nothing to step back from: Esc and right-click close the tool.
        protected override bool StepBack() => false;

        // Right-click is handled in OnToolUpdate through RightClicked.
        protected override bool OnSecondaryClick() => false;

        // ----- overlays ---------------------------------------------------------------

        public override void CollectRings(List<HoverRing> rings)
        {
            var style = applyAction.IsPressed() ? HoverRingStyle.Pressed : HoverRingStyle.Normal;
            Entity target = EffectiveLaneMode ? (_hoveredLane >= 0 ? _focus : Entity.Null) : _hoveredEdge;
            if (target == Entity.Null || !SpeedLimitUtils.IsEligible(EntityManager, target)) return;

            if (EffectiveLaneMode)
            {
                rings.Add(new HoverRing { position = _laneItems[_hoveredLane].lanePosition, diameter = 4f, style = style });
            }
            else
            {
                rings.Add(new HoverRing
                {
                    position = SpeedLimitUtils.Midpoint(EntityManager, target),
                    diameter = math.clamp(SpeedLimitUtils.Width(EntityManager, target) + 2f, 8f, 60f),
                    style = style,
                });
            }

            // With Shift held, the rest of the stretch (with Alt: the named street) a click
            // would cover.
            if (!_shift || _typeMode) return;
            CollectTargets(target);
            for (int i = 1; i < _route.Count && i <= kRouteMaxRings; i++)
            {
                rings.Add(new HoverRing
                {
                    position = SpeedLimitUtils.Midpoint(EntityManager, _route[i].edge),
                    diameter = EffectiveLaneMode ? 6f : math.clamp(SpeedLimitUtils.Width(EntityManager, _route[i].edge) + 2f, 8f, 60f),
                    style = HoverRingStyle.Normal,
                });
            }
        }

        public override void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons)
        {
            if (level == OverlayLevel.Persistent && (Mod.Settings == null || !Mod.Settings.PersistentSpeedLimits || !CitySettingsSystem.IsOn(Feature.SpeedLimits)))
                return;

            bool mph = Mph;
            bool laneMode = level == OverlayLevel.Active && EffectiveLaneMode;
            if (laneMode)
            {
                for (int i = 0; i < _laneItems.Count; i++)
                    icons.Add(MakeIcon(_laneItems[i], (_focus.Index << 6) | (i + 1), i == _hoveredLane, mph));
            }

            RefreshSummary(cameraPosition, level);
            for (int i = 0; i < _summary.Count; i++)
            {
                if (laneMode && _summary[i].edge == _focus) continue;
                bool highlight = level == OverlayLevel.Active && !laneMode && _summary[i].edge == _hoveredEdge;
                icons.Add(MakeIcon(_summary[i], _summary[i].edge.Index << 6, highlight, mph));
            }
        }

        private WorldIcon MakeIcon(in Item item, int id, bool highlight, bool mph)
        {
            var icon = new WorldIcon { id = id, position = item.position, highlight = highlight };
            if ((item.overridden || item.fromType) && SpeedLimitUtils.IsUnlimited(item.speed))
            {
                icon.kind = WorldIconKind.SpeedUnlimited;
                return icon;
            }
            // The "Mph" kinds are the upright sign of a North American city (ToolOverlayTypes).
            if (item.overridden) icon.kind = _naSigns ? WorldIconKind.SpeedSetMph : WorldIconKind.SpeedSet;
            else if (item.fromType) icon.kind = _naSigns ? WorldIconKind.SpeedTypeDefaultMph : WorldIconKind.SpeedTypeDefault;
            else icon.kind = _naSigns ? WorldIconKind.SpeedDefaultMph : WorldIconKind.SpeedDefault;
            icon.label = SpeedUnits.ToDisplay(item.speed, mph, _naSigns).ToString();
            return icon;
        }

        /// <summary>Rebuilds the list of edge icons near the camera: every road and track for
        /// the active tool, only those with a limit of the player's for the persistent
        /// overlay; on the surface, or in the underground view only tunnels and subways.</summary>
        private void RefreshSummary(float3 cameraPosition, OverlayLevel level)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool fast = _fastRefreshFrames > 0;
            if (fast) _fastRefreshFrames--;
            bool underground = IsActive && Underground;
            bool moved = math.distancesq(cameraPosition, _summaryCenter) > kRefreshCameraMove * kRefreshCameraMove;
            bool changed = level != _summaryLevel || underground != _summaryUnderground || RoadTypeSpeedSystem.Version != _summaryTypeVersion;
            if (!fast && !moved && !changed && now < _nextSummaryTime) return;

            _nextSummaryTime = now + kRefreshSeconds;
            _summaryCenter = cameraPosition;
            _summaryLevel = level;
            _summaryUnderground = underground;
            _summaryTypeVersion = RoadTypeSpeedSystem.Version;
            _summary.Clear();
            _near.Clear();
            RefreshTheme();

            float maxDistanceSq = kIconMaxDistance * kIconMaxDistance;
            var query = level == OverlayLevel.Active ? _edgeQuery : _limitQuery;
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

            for (int n = 0; n < _near.Count && _summary.Count < kSummaryMaxEdges; n++)
            {
                Entity edge = _near[n].edge;
                SpeedLimitUtils.GetLayer(EntityManager, edge, out bool below, out bool above);
                if (underground ? !below : !above) continue;
                if (!SpeedLimitUtils.TryGetEdgeSpeed(EntityManager, edge, _lanes, out float speed, out bool overridden, out bool fromType)) continue;
                _summary.Add(new Item
                {
                    edge = edge,
                    lane = -1,
                    position = SpeedLimitUtils.Midpoint(EntityManager, edge),
                    speed = speed,
                    overridden = overridden,
                    fromType = fromType,
                });
            }
        }
    }
}
