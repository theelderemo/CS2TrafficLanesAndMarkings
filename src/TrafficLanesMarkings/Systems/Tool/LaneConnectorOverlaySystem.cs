using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Net;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.UI;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Overlay of the Lane Connectors tool, drawn on the road through the vanilla
    /// <see cref="OverlayRenderSystem"/>.
    ///
    /// Selected junction (tool active): a marker where each car lane meets it, filled for
    /// incoming lanes and hollow for outgoing ones, and a curve for every connection that
    /// exists: in the incoming lane's colour when the player made it, thin and grey when it
    /// is the game's. With an incoming lane selected, its curves stand out and the outgoing
    /// lanes it is connected to are filled in its colour. Red marks what needs attention:
    /// a lane nothing leads into or out of, and a connector the game could not build.
    ///
    /// Other junctions: the connections the player made, as coloured curves. Shown while the
    /// tool is active and, when the Overlays option is on, whenever the tool box is open.
    /// </summary>
    public partial class LaneConnectorOverlaySystem : GameSystemBase
    {
        // Height above the terrain from which a shape counts as being on an elevated deck.
        private const float kElevatedMinHeight = 0.75f;

        private const float kSourceDiameter = 1.7f;
        private const float kTargetDiameter = 1.5f;
        private const float kHoverScale = 1.3f;
        private const float kMarkerOutline = 0.22f;
        private const float kCustomWidth = 0.45f;
        private const float kSelectedWidth = 0.7f;
        private const float kDefaultWidth = 0.22f;
        private const float kSummaryWidth = 0.4f;

        // One colour per incoming lane, in the order LaneConnectorUtils numbers them. No red:
        // red means a problem.
        private static readonly Color[] kPalette =
        {
            new Color(0.25f, 0.85f, 1.00f),
            new Color(1.00f, 0.70f, 0.20f),
            new Color(0.55f, 0.95f, 0.35f),
            new Color(0.95f, 0.45f, 0.95f),
            new Color(1.00f, 0.95f, 0.30f),
            new Color(0.45f, 0.60f, 1.00f),
            new Color(0.30f, 0.95f, 0.75f),
            new Color(1.00f, 0.60f, 0.70f),
        };
        private static readonly Color kDefaultLink = new Color(1f, 1f, 1f, 0.28f);
        private static readonly Color kTargetIdle = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color kTargetReady = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color kSelectedRim = new Color(1f, 1f, 1f, 1f);
        private static readonly Color kProblem = new Color(1.00f, 0.25f, 0.20f, 0.95f);
        private static readonly Color kNone = new Color(0f, 0f, 0f, 0f);

        private ToolSystem _toolSystem;
        private LaneConnectorToolSystem _tool;
        private OverlayRenderSystem _overlayRenderSystem;
        private TerrainSystem _terrainSystem;
        private TLMUISystem _uiSystem;
        private TerrainHeightData _heightData;
        // Per-frame scratch: whether anything leads out of / into each lane end.
        private readonly List<bool> _linked = new List<bool>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            _tool = World.GetOrCreateSystemManaged<LaneConnectorToolSystem>();
            _overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            _terrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
            _uiSystem = World.GetOrCreateSystemManaged<TLMUISystem>();
        }

        protected override void OnUpdate()
        {
            bool active = _toolSystem.activeTool == _tool;
            bool persistent = !active && _uiSystem.ToolboxOpen
                && Mod.Settings != null && Mod.Settings.PersistentLaneConnectors
                && CitySettingsSystem.IsOn(Feature.LaneConnectors);
            if (!active && !persistent) return;
            var cam = Camera.main;
            if (cam == null) return;

            _heightData = _terrainSystem.GetHeightData();
            var buffer = _overlayRenderSystem.GetBuffer(out JobHandle deps);
            // Drawing happens on the main thread, so jobs still writing to the buffer finish first.
            deps.Complete();

            Entity selected = active ? _tool.SelectedNode : Entity.Null;
            var summary = _tool.GetSummary(cam.transform.position);
            for (int i = 0; i < summary.Count; i++)
            {
                // The selected junction is drawn in full below.
                if (summary[i].node == selected) continue;
                DrawCurve(buffer, WithAlpha(SourceColor(summary[i].sourceOrder), 0.7f), summary[i].curve, kSummaryWidth);
            }

            if (selected != Entity.Null) DrawSelected(buffer, selected);

            _overlayRenderSystem.AddBufferWriter(Dependency);
        }

        private void DrawSelected(OverlayRenderSystem.Buffer buffer, Entity node)
        {
            var ends = _tool.Ends;
            var links = _tool.Links;
            int selectedSource = _tool.SelectedSourceIndex;
            int hovered = _tool.HoveredEndIndex;

            _linked.Clear();
            for (int i = 0; i < ends.Count; i++) _linked.Add(false);

            // Connections that exist. The game's own are drawn first so the player's lie on top.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < links.Count; i++)
                {
                    var link = links[i];
                    _linked[link.source] = true;
                    _linked[link.target] = true;
                    bool custom = _tool.IsOverridden(link.source);
                    if (custom != (pass == 1)) continue;

                    Color color;
                    float width;
                    if (custom)
                    {
                        bool ofSelection = link.source == selectedSource;
                        color = WithAlpha(SourceColor(ends[link.source].order), selectedSource < 0 || ofSelection ? 0.95f : 0.3f);
                        width = ofSelection ? kSelectedWidth : kCustomWidth;
                    }
                    else
                    {
                        color = kDefaultLink;
                        width = kDefaultWidth;
                    }
                    DrawLink(buffer, color, width, ends[link.source], ends[link.target], link);
                }
            }

            // Connectors the game did not turn into a lane (a U-turn the road forbids, for
            // example): a red dashed line, so the player sees the click had no effect.
            if (EntityManager.HasBuffer<LaneConnector>(node))
            {
                var connectors = EntityManager.GetBuffer<LaneConnector>(node, isReadOnly: true);
                for (int c = 0; c < connectors.Length; c++)
                {
                    int source = -1, target = -1;
                    for (int i = 0; i < ends.Count; i++)
                    {
                        if (ends[i].isSource && ends[i].Is(connectors[c].sourceEdge, connectors[c].sourceLane)) source = i;
                        if (!ends[i].isSource && ends[i].Is(connectors[c].targetEdge, connectors[c].targetLane)) target = i;
                    }
                    if (source < 0 || target < 0) continue;
                    bool built = false;
                    for (int i = 0; i < links.Count && !built; i++)
                        built = links[i].source == source && links[i].target == target;
                    if (built) continue;
                    var from = LaneConnectorToolSystem.MarkerPosition(ends[source]);
                    var to = LaneConnectorToolSystem.MarkerPosition(ends[target]);
                    buffer.DrawDashedLine(kProblem, new Line3.Segment(from, to), kCustomWidth, 1.2f, 0.8f);
                }
            }

            // Markers.
            for (int i = 0; i < ends.Count; i++)
            {
                var end = ends[i];
                float3 position = LaneConnectorToolSystem.MarkerPosition(end);
                float scale = i == hovered ? kHoverScale : 1f;
                var style = StyleAt(position);

                if (end.isSource)
                {
                    Color color = SourceColor(end.order);
                    bool isSelected = i == selectedSource;
                    Color rim = !_linked[i] ? kProblem : (isSelected ? kSelectedRim : color);
                    float fill = isSelected ? 0.95f : (_tool.IsOverridden(i) ? 0.75f : 0.3f);
                    if (selectedSource >= 0 && !isSelected) fill *= 0.5f;
                    buffer.DrawCircle(rim, WithAlpha(color, fill), isSelected ? kMarkerOutline * 1.6f : kMarkerOutline,
                        style, new float2(0f, 1f), position, kSourceDiameter * scale * (isSelected ? 1.15f : 1f));
                }
                else
                {
                    Color rim = !_linked[i] ? kProblem : (selectedSource >= 0 ? kTargetReady : kTargetIdle);
                    Color fill = kNone;
                    if (selectedSource >= 0 && _tool.IsConnectedToSelection(i))
                        fill = WithAlpha(SourceColor(ends[selectedSource].order), 0.9f);
                    buffer.DrawCircle(rim, fill, kMarkerOutline, style, new float2(0f, 1f), position, kTargetDiameter * scale);
                }
            }
        }

        // A connection from marker to marker: a stub up the incoming lane, the junction lane's
        // own curve, a stub down the outgoing lane. Lanes joined directly have no curve.
        private void DrawLink(OverlayRenderSystem.Buffer buffer, Color color, float width, in LaneEnd source, in LaneEnd target, in LaneLink link)
        {
            float3 from = LaneConnectorToolSystem.MarkerPosition(source);
            float3 to = LaneConnectorToolSystem.MarkerPosition(target);
            if (link.direct)
            {
                DrawCurve(buffer, color, NetUtils.StraightCurve(from, to), width);
                return;
            }
            DrawCurve(buffer, color, NetUtils.StraightCurve(from, link.curve.a), width);
            DrawCurve(buffer, color, link.curve, width);
            DrawCurve(buffer, color, NetUtils.StraightCurve(link.curve.d, to), width);
        }

        private void DrawCurve(OverlayRenderSystem.Buffer buffer, Color color, Bezier4x3 curve, float width)
        {
            if (math.distancesq(curve.a, curve.d) < 0.0001f) return;
            // At the lane's own height, not projected onto the terrain: junction lanes carry
            // their real height, on the ground and on bridges alike. Same call as the marking
            // overlay's curves.
            buffer.DrawCurve(color, curve, width);
        }

        /// <summary>Projected onto the terrain at ground level, so shapes follow slopes; at
        /// true height on bridges and ramps, where projection would drop them to the ground
        /// below.</summary>
        private OverlayRenderSystem.StyleFlags StyleAt(float3 position)
        {
            float ground = TerrainUtils.SampleHeight(ref _heightData, position);
            return position.y - ground > kElevatedMinHeight
                ? (OverlayRenderSystem.StyleFlags)0
                : OverlayRenderSystem.StyleFlags.Projected;
        }

        private static Color SourceColor(int order) => kPalette[((order % kPalette.Length) + kPalette.Length) % kPalette.Length];

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
    }
}
