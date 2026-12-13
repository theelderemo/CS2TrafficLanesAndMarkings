using Game.Input;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Topology;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    // Sideways offsets of anchor dots (MarkingPointOffset): Ctrl + mouse wheel on a hovered dot,
    // or the number field the panel shows for the picked dot.
    public partial class MarkingNodeToolSystem
    {
        // One wheel notch moves the dot this far; with Shift five times as far.
        private const float kOffsetStepM = 0.1f;

        // Holds the game's camera zoom while Ctrl is down over a dot, so the wheel moves the dot
        // instead of the camera. InputManager.CreateActionBarrier, the same mechanism the game's
        // own UI uses for the camera map (InputBindings).
        private InputBarrier _zoomBarrier;

        protected override void OnDestroy()
        {
            _zoomBarrier?.Dispose();
            _zoomBarrier = null;
            base.OnDestroy();
        }

        private void CreateZoomBarrier()
        {
            try
            {
                _zoomBarrier = InputManager.instance?.CreateActionBarrier("Camera", "Zoom", nameof(MarkingNodeToolSystem));
                if (_zoomBarrier != null) _zoomBarrier.blocked = false;
            }
            catch (System.Exception e)
            {
                // Without it the wheel still moves the dot; the camera zooms along.
                log.Warn($"tool: camera zoom barrier not available ({e.Message})");
                _zoomBarrier = null;
            }
        }

        private void SetZoomBlocked(bool blocked)
        {
            if (_zoomBarrier != null && _zoomBarrier.blocked != blocked) _zoomBarrier.blocked = blocked;
        }

        /// <summary>Ctrl + wheel over a dot moves it sideways. Runs every frame the tool is
        /// active; outside the dot states it only releases the camera.</summary>
        private void UpdatePointOffsetInput()
        {
            var keyboard = Keyboard.current;
            bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
            bool overDot = _hoverIdx >= 0 && _hoverIdx < _endpoints.Count
                && (_state == MarkingToolState.NodeSelected || _state == MarkingToolState.SourceSelected);
            SetZoomBlocked(ctrl && overDot);
            if (!ctrl || !overDot) return;

            var mouse = Mouse.current;
            float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (wheel == 0f) return;
            float step = kOffsetStepM * (keyboard.shiftKey.isPressed ? 5f : 1f) * math.sign(wheel);
            var ep = _endpoints[_hoverIdx];
            float current = MarkingEndpointExtractor.GetOffset(EntityManager, _selectedNode, ep.edge, ep.gapIndex);
            SetPointOffset(ep.edge, ep.gapIndex, current + step);
        }

        /// <summary>The dot picked as the start of a line, for the panel's offset field.</summary>
        public bool TryGetSourceDot(out MarkingEndpoint ep)
        {
            ep = default;
            if (_state != MarkingToolState.SourceSelected || _sourceIdx < 0 || _sourceIdx >= _endpoints.Count) return false;
            ep = _endpoints[_sourceIdx];
            return true;
        }

        /// <summary>Panel: sets the offset of the dot picked as the start of a line.</summary>
        public void SetSourceDotOffset(float offsetM)
        {
            if (!TryGetSourceDot(out var ep)) return;
            SetPointOffset(ep.edge, ep.gapIndex, offsetM);
        }

        /// <summary>Stores a dot's offset on the selected node (removing the entry at 0), and has
        /// both topology systems rebuild the node: their hashes cover which dots lines use, not
        /// where the dots are.</summary>
        private void SetPointOffset(Entity edge, int gapIndex, float offsetM)
        {
            if (_selectedNode == Entity.Null) return;
            offsetM = math.clamp(math.round(offsetM * 100f) / 100f, -MarkingPointOffset.kMaxOffsetM, MarkingPointOffset.kMaxOffsetM);
            if (!EntityManager.HasBuffer<MarkingPointOffset>(_selectedNode))
            {
                if (offsetM == 0f) return;
                EntityManager.AddBuffer<MarkingPointOffset>(_selectedNode);
            }
            var offsets = EntityManager.GetBuffer<MarkingPointOffset>(_selectedNode);
            int found = -1;
            for (int i = 0; i < offsets.Length; i++)
                if (offsets[i].edge == edge && offsets[i].gapIndex == gapIndex) { found = i; break; }
            if (found >= 0 && offsets[found].offsetM == offsetM) return;
            if (found >= 0) offsets.RemoveAt(found);
            if (offsetM != 0f) offsets.Add(new MarkingPointOffset { edge = edge, gapIndex = gapIndex, offsetM = offsetM });
            if (_selectedEdge != Entity.Null) MarkingEdgeLines.EnsureLayout(EntityManager, _selectedEdge);

            if (EntityManager.HasComponent<MarkingTopologyState>(_selectedNode))
                EntityManager.SetComponentData(_selectedNode, new MarkingTopologyState { linesHash = 0 });
            if (EntityManager.HasComponent<MarkingAreaTopologyState>(_selectedNode))
                EntityManager.SetComponentData(_selectedNode, new MarkingAreaTopologyState { combinedHash = 0 });
            EntityManager.MarkUpdated(_selectedNode);

            _endpoints = MarkingEndpointExtractor.Extract(EntityManager, _selectedNode);
            RefreshIntersectionAnchors();
            log.Debug($"tool: dot edge=#{edge.Index} gap={gapIndex} offset → {offsetM:0.00} m on node #{_selectedNode.Index}");
        }

        /// <summary>A node the player draws on for the first time is stored as automatic, so
        /// the one-time switch to manual for older hand-drawn junctions (AutoMarkingSystem)
        /// never applies to it.</summary>
        private void EnsureNodeSettings(Entity node)
        {
            // A road has no automatic markings to switch (AutoMarkingSystem works on junctions);
            // what it records is the lane layout its drawing belongs to.
            if (_selectedEdge != Entity.Null) { MarkingEdgeLines.EnsureLayout(EntityManager, _selectedEdge); return; }
            if (node == Entity.Null || EntityManager.HasComponent<MarkingNodeSettings>(node)) return;
            EntityManager.AddComponentData(node, new MarkingNodeSettings { autoMode = MarkingAutoMode.Automatic });
        }
    }
}
