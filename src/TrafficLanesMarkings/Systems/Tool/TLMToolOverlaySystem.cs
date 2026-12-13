using System.Collections.Generic;
using Game;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Ground overlay every TLM tool shares: the rings around whatever the active tool is
    /// hovering or has selected (<see cref="TLMToolSystemBase.CollectRings"/>). Drawn through the vanilla
    /// <see cref="OverlayRenderSystem"/>. A tool with more to draw keeps its own overlay
    /// system next to this one, as the marking tool does.
    /// </summary>
    public partial class TLMToolOverlaySystem : GameSystemBase
    {
        // Height above the terrain from which a ring counts as being on an elevated deck.
        private const float kElevatedMinHeight = 0.75f;
        private const float kOutlineWidth = 0.35f;
        private const float kPressedOutlineWidth = 0.6f;

        private static readonly Color kNormal = new Color(0.30f, 0.95f, 1.00f, 0.80f);
        private static readonly Color kPressed = new Color(1.00f, 1.00f, 1.00f, 0.95f);
        private static readonly Color kLocked = new Color(1.00f, 0.64f, 0.18f, 0.85f);
        private static readonly Color kNormalFill = new Color(0.30f, 0.95f, 1.00f, 0.06f);
        private static readonly Color kPressedFill = new Color(1.00f, 1.00f, 1.00f, 0.14f);
        private static readonly Color kLockedFill = new Color(1.00f, 0.64f, 0.18f, 0.08f);
        private static readonly Color kSelected = new Color(0.62f, 0.89f, 0.99f, 0.55f);
        private static readonly Color kSelectedFill = new Color(0.62f, 0.89f, 0.99f, 0.03f);

        private ToolSystem _toolSystem;
        private OverlayRenderSystem _overlayRenderSystem;
        private TerrainSystem _terrainSystem;
        private readonly List<HoverRing> _rings = new List<HoverRing>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            _overlayRenderSystem = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            _terrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();
        }

        protected override void OnUpdate()
        {
            if (!(_toolSystem.activeTool is TLMToolSystemBase tool)) return;
            _rings.Clear();
            tool.CollectRings(_rings);
            if (_rings.Count == 0) return;

            var buffer = _overlayRenderSystem.GetBuffer(out JobHandle deps);
            // Drawing happens on the main thread, so jobs still writing to the buffer finish first.
            deps.Complete();
            var heightData = _terrainSystem.GetHeightData();

            for (int i = 0; i < _rings.Count; i++)
            {
                HoverRing ring = _rings[i];
                Color outline, fill;
                float width = kOutlineWidth;
                switch (ring.style)
                {
                    case HoverRingStyle.Pressed: outline = kPressed; fill = kPressedFill; width = kPressedOutlineWidth; break;
                    case HoverRingStyle.Locked: outline = kLocked; fill = kLockedFill; break;
                    case HoverRingStyle.Selected: outline = kSelected; fill = kSelectedFill; break;
                    default: outline = kNormal; fill = kNormalFill; break;
                }

                // Projected rings follow the terrain; on a bridge or ramp projection would drop
                // the ring to the ground below, so there it is drawn at its true height.
                float ground = TerrainUtils.SampleHeight(ref heightData, ring.position);
                var style = ring.position.y - ground > kElevatedMinHeight
                    ? (OverlayRenderSystem.StyleFlags)0
                    : OverlayRenderSystem.StyleFlags.Projected;

                buffer.DrawCircle(
                    outlineColor: outline,
                    fillColor: fill,
                    outlineWidth: width,
                    styleFlags: style,
                    direction: new float2(0f, 1f),
                    position: ring.position,
                    diameter: ring.diameter);
            }

            _overlayRenderSystem.AddBufferWriter(Dependency);
        }
    }
}
