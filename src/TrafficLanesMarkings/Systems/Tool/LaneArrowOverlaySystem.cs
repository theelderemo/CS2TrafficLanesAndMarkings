using Colossal.Mathematics;
using Game;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Overlay of the Lane Arrows tool: on each incoming lane of the selected junction, one
    /// round button per direction a road leaves in, with an arrow drawn in it. Filled = the lane
    /// leads that way; blue fill = the player set this lane's arrows, pale = the game's own;
    /// hollow = switched off; orange rim = the lane has lane connectors and is locked.
    /// Idle unless <see cref="LaneArrowToolSystem"/> is the active tool.
    /// </summary>
    public partial class LaneArrowOverlaySystem : GameSystemBase
    {
        // Height above the terrain from which a shape counts as being on an elevated deck.
        private const float kElevatedMinHeight = 0.75f;
        private const float kHoverScale = 1.25f;
        private const float kRimWidth = 0.08f;
        private const float kGlyphWidth = 0.11f;
        // Half the arrow's length, as a share of the button's diameter.
        private const float kGlyphScale = 0.3f;

        private static readonly Color kSetFill = new Color(0.25f, 0.80f, 1.00f, 0.90f);
        private static readonly Color kDefaultFill = new Color(1f, 1f, 1f, 0.32f);
        private static readonly Color kNoFill = new Color(0f, 0f, 0f, 0f);
        private static readonly Color kRim = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color kHoverRim = new Color(1f, 1f, 1f, 1f);
        private static readonly Color kLockedRim = new Color(1.00f, 0.64f, 0.18f, 0.90f);
        private static readonly Color kGlyphOn = new Color(1f, 1f, 1f, 1f);
        private static readonly Color kGlyphOff = new Color(1f, 1f, 1f, 0.38f);

        private ToolSystem _toolSystem;
        private LaneArrowToolSystem _tool;
        private OverlayRenderSystem _overlayRenderSystem;
        private TerrainSystem _terrainSystem;

        protected override void OnCreate()
        {
            base.OnCreate();
            _toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            _tool = World.GetOrCreateSystemManaged<LaneArrowToolSystem>();
            _overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            _terrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
        }

        protected override void OnUpdate()
        {
            if (_toolSystem.activeTool != _tool || _tool.SelectedNode == Entity.Null) return;
            var lanes = _tool.Lanes;
            if (lanes.Count == 0) return;

            var heightData = _terrainSystem.GetHeightData();
            var buffer = _overlayRenderSystem.GetBuffer(out JobHandle deps);
            deps.Complete();

            var ends = _tool.Ends;
            for (int i = 0; i < lanes.Count; i++)
            {
                var lane = lanes[i];
                var end = ends[lane.end];
                float3 forward = end.direction;
                float3 right = math.normalizesafe(new float3(forward.z, 0f, -forward.x));

                for (int d = 0; d < 3; d++)
                {
                    var direction = (ArrowDirection)(1 << d);
                    if ((lane.available & direction) == 0) continue;

                    float3 centre = LaneArrowToolSystem.ButtonPosition(end, direction);
                    bool on = (lane.current & direction) != 0;
                    bool hovered = i == _tool.HoveredLane && direction == _tool.HoveredDirection;
                    float diameter = LaneArrowToolSystem.kButtonDiameterM * (hovered ? kHoverScale : 1f);

                    Color fill = !on ? kNoFill : (lane.isSet ? kSetFill : kDefaultFill);
                    Color rim = hovered ? kHoverRim : (lane.locked ? kLockedRim : kRim);
                    if (lane.locked) fill.a *= 0.5f;

                    float ground = TerrainUtils.SampleHeight(ref heightData, centre);
                    var style = centre.y - ground > kElevatedMinHeight
                        ? (OverlayRenderSystem.StyleFlags)0
                        : OverlayRenderSystem.StyleFlags.Projected;
                    buffer.DrawCircle(rim, fill, kRimWidth, style, new float2(0f, 1f), centre, diameter);
                    DrawGlyph(buffer, on ? kGlyphOn : kGlyphOff, direction, centre, right, forward, diameter * kGlyphScale);
                }
            }

            _overlayRenderSystem.AddBufferWriter(Dependency);
        }

        // Arrow shapes in button coordinates: x across the lane to the driver's right, y along
        // the direction of travel, both in units of half the arrow's length.
        private static void DrawGlyph(OverlayRenderSystem.Buffer buffer, Color color, ArrowDirection direction, float3 centre, float3 right, float3 forward, float scale)
        {
            if (direction == ArrowDirection.Forward)
            {
                Stroke(buffer, color, centre, right, forward, scale, 0f, -1f, 0f, 1f);
                Stroke(buffer, color, centre, right, forward, scale, 0f, 1f, -0.55f, 0.35f);
                Stroke(buffer, color, centre, right, forward, scale, 0f, 1f, 0.55f, 0.35f);
                return;
            }
            // A stem up the lane, then the arrow off to the side; mirrored for a left turn.
            float side = direction == ArrowDirection.Right ? 1f : -1f;
            Stroke(buffer, color, centre, right, forward, scale, -0.5f * side, -1f, -0.5f * side, 0.3f);
            Stroke(buffer, color, centre, right, forward, scale, -0.5f * side, 0.3f, 0.9f * side, 0.3f);
            Stroke(buffer, color, centre, right, forward, scale, 0.9f * side, 0.3f, 0.35f * side, 0.85f);
            Stroke(buffer, color, centre, right, forward, scale, 0.9f * side, 0.3f, 0.35f * side, -0.25f);
        }

        private static void Stroke(OverlayRenderSystem.Buffer buffer, Color color, float3 centre, float3 right, float3 forward, float scale, float x0, float y0, float x1, float y1)
        {
            float3 a = centre + (right * x0 + forward * y0) * scale;
            float3 b = centre + (right * x1 + forward * y1) * scale;
            buffer.DrawLine(color, new Line3.Segment(a, b), kGlyphWidth);
        }
    }
}
