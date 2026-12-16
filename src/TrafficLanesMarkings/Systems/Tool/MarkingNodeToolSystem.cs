using System.Collections.Generic;
using Colossal.Logging;
using Game;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Topology;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// The marking tool: per-node line and area editing, toggled by
    /// <see cref="TLMToolHotkeySystem"/>. Raycast, cursor state and the cancel / click order
    /// come from <see cref="TLMToolSystemBase"/>. The state machine follows Traffic's
    /// LaneConnectorToolSystem:
    ///
    ///   Default: no node selected; click a node to select it.
    ///   NodeSelected: dots shown; click a dot to start a line.
    ///   SourceSelected: click a second dot to create the line, or remove it if it exists.
    ///   AreaSelecting: placing the vertices of an area polygon.
    ///
    /// Cancel (Esc) steps back one state. Every state transition is logged.
    /// Area mode lives in MarkingNodeToolSystem.Area.cs, cursor hit-testing in
    /// MarkingNodeToolSystem.HitTest.cs.
    /// </summary>
    public partial class MarkingNodeToolSystem : TLMToolSystemBase
    {
        public const string kToolKey = "markings";

        public override string toolID => nameof(TrafficLanesMarkings) + ".MarkingNodeTool";
        public override string ToolKey => kToolKey;
        public override string ToggleActionName => TLMSetting.ToggleMarkingTool;

        // One hint per state; the keys need entries in HINTS in the UI's mods/toolbar.tsx.
        public override string HintKey
        {
            get
            {
                switch (_state)
                {
                    case MarkingToolState.NodeSelected when _selectedEdge != Entity.Null: return "markings.edge";
                    case MarkingToolState.NodeSelected: return "markings.node";
                    case MarkingToolState.SourceSelected: return "markings.source";
                    case MarkingToolState.AreaSelecting: return "markings.area";
                    default: return "markings";
                }
            }
        }

        private MarkingToolState _state;
        private Entity _selectedNode;
        private List<MarkingEndpoint> _endpoints = new List<MarkingEndpoint>();
        // Corner anchors where the kerbs of neighbouring edges meet. Used only by area mode.
        private List<MarkingCornerAnchor> _cornerAnchors = new List<MarkingCornerAnchor>();

        // Line-crossing anchors for area mode. Re-extracted whenever the node's line topology
        // hash changes, since adding or deleting a line or editing curvature moves the crossings
        // (see RefreshIntersectionAnchorsIfStale).
        private List<MarkingIntersectionAnchor> _lineIntersections = new List<MarkingIntersectionAnchor>();
        private int _lineIntersectionsHash;

        // Vertices placed so far in AreaSelecting; committed as a MarkingArea on the closing
        // click and cleared on exit, cancel or commit.
        private readonly List<AreaPolygonVertex> _areaPolygon = new List<AreaPolygonVertex>();
        // Candidate under the cursor in AreaSelecting.
        private AreaCandidate _areaHover = AreaCandidate.None;
        private int _sourceIdx = -1;
        private int _hoverIdx = -1;
        private int _lastLoggedHoverIdx = -2; // -2 = "never logged"; -1 = "no hover"

        // Style for the next line drawn. Kept when the tool is closed and reopened within a
        // session, so a style picked once stays picked.
        private MarkingStyle _currentStyle = MarkingStyle.Solid;
        private ProxyAction _cycleStyleAction;

        private ProxyAction _enterAreaAction;
        // Fill style for the next closed area, the area counterpart of _currentStyle.
        private ProxyAction _cycleAreaStyleAction;
        private int _currentAreaStyle;

        // A click in NodeSelected that misses every dot is hit-tested against committed lines,
        // and the panel expands the row of the line that was hit. The panel watches the tick,
        // so clicking the same line twice still registers. Line -1 means empty space: collapse
        // all rows.
        private int _lastClickedLine = -1;
        private int _lastClickedTick;

        // Line under the cursor in NodeSelected, for the overlay highlight. Kept apart from the
        // UI hover so hovering the panel doesn't override it; the overlay prefers the UI hover.
        private int _hoveredLineInGame = -1;

        // Area the cursor is inside (NodeSelected only, and only when no dot or line is hovered,
        // since those are more specific). -1 means none. Highlights the panel row and the overlay.
        private int _hoveredAreaInGame = -1;

        public MarkingToolState ToolState => _state;
        public Entity SelectedNode => _selectedNode;
        public IReadOnlyList<MarkingEndpoint> Endpoints => _endpoints;
        public IReadOnlyList<MarkingCornerAnchor> CornerAnchors => _cornerAnchors;
        public IReadOnlyList<MarkingIntersectionAnchor> LineIntersections => _lineIntersections;
        public IReadOnlyList<AreaPolygonVertex> AreaPolygon => _areaPolygon;
        public AreaCandidate AreaHover => _areaHover;
        public int SourceEndpointIndex => _sourceIdx;
        public int HoveredEndpointIndex => _hoverIdx;
        public MarkingStyle CurrentStyle => _currentStyle;
        public int CurrentAreaStyle => _currentAreaStyle;
        public int LastClickedLine => _lastClickedLine;
        public int LastClickedTick => _lastClickedTick;
        public int HoveredLineInGame => _hoveredLineInGame;
        public int HoveredAreaInGame => _hoveredAreaInGame;

        // Entry points for the panel controls that mirror the hotkeys (TLMUISystem).
        // They are called from TriggerBinding handlers on the main thread, in the same phase as
        // OnUpdate, so no synchronisation is needed. The area-mode ones are in the Area part.

        /// <summary>Sets the style for the next line drawn (the state the style hotkey cycles).
        /// A plain style ends a picked template (the Templates part).</summary>
        public void SetCurrentStyle(MarkingStyle style)
        {
            _currentStyle = style;
            _lineTemplate = null;
            log.Debug($"tool: UI set next-line style → {_currentStyle}");
        }

        /// <summary>Sets the fill style for the next closed area (the state the area-style hotkey
        /// cycles). A disabled style falls back to solid concrete. A plain style ends a picked
        /// template (the Templates part).</summary>
        public void SetCurrentAreaStyle(int styleId)
        {
            _fillTemplate = null;
            _currentAreaStyle = math.clamp(styleId, 0, MarkingAreaEmissionSystem.kStyleCount - 1);
            if (!MarkingAreaEmissionSystem.IsStyleEnabled(_currentAreaStyle))
                _currentAreaStyle = MarkingAreaEmissionSystem.kStyleSolidConcrete;
            log.Debug($"tool: UI set next-area style → {_currentAreaStyle}");
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            // The actions stay disabled until OnToolActivated, so their keys aren't intercepted
            // while the tool is inactive.
            if (Mod.Settings != null)
            {
                _cycleStyleAction = Mod.Settings.GetAction(TLMSetting.CycleMarkingStyle);
                _enterAreaAction = Mod.Settings.GetAction(TLMSetting.EnterAreaMode);
                _cycleAreaStyleAction = Mod.Settings.GetAction(TLMSetting.CycleAreaStyle);
                _copyAction = Mod.Settings.GetAction(TLMSetting.CopyMarkings);
                _pasteAction = Mod.Settings.GetAction(TLMSetting.PasteMarkings);
            }
            CreateZoomBarrier();
            log.Info($"MarkingNodeToolSystem: OnCreate — toolID='{toolID}' registered with ToolSystem.tools (count={m_ToolSystem.tools.Count}), cycleStyleAction={(_cycleStyleAction != null ? "OK" : "NULL")}, enterAreaAction={(_enterAreaAction != null ? "OK" : "NULL")}, cycleAreaStyleAction={(_cycleAreaStyleAction != null ? "OK" : "NULL")}");
        }

        protected override void OnToolActivated()
        {
            ResetSelection();
            SetModActionsEnabled(true);
            // Every time the tool opens: the files are shared with other cities and may have
            // been changed outside the game.
            bool told = LoadPresets(report: true);
            // One message at a time: with one about a preset file on show, the template
            // file's waits for the next time the tool opens.
            LoadTemplates(report: true, hold: told);
        }

        protected override void OnToolDeactivated()
        {
            log.Debug($"MarkingNodeToolSystem: state was {_state}, selectedNode #{_selectedNode.Index}");
            SetModActionsEnabled(false);
            SetZoomBlocked(false);
            ResetSelection();
        }

        /// <summary>Enables or disables the mod's own tool hotkeys. Each may be null when the
        /// settings or the binding failed to resolve.</summary>
        private void SetModActionsEnabled(bool enabled)
        {
            if (_cycleStyleAction != null) _cycleStyleAction.shouldBeEnabled = enabled;
            if (_enterAreaAction != null) _enterAreaAction.shouldBeEnabled = enabled;
            if (_cycleAreaStyleAction != null) _cycleAreaStyleAction.shouldBeEnabled = enabled;
            if (_copyAction != null) _copyAction.shouldBeEnabled = enabled;
            if (_pasteAction != null) _pasteAction.shouldBeEnabled = enabled;
        }

        private void ResetSelection()
        {
            _state = MarkingToolState.Default;
            _selectedNode = Entity.Null;
            _selectedEdge = Entity.Null;
            _hoveredEdge = Entity.Null;
            _endpoints.Clear();
            _cornerAnchors.Clear();
            _areaPolygon.Clear();
            _areaHover = AreaCandidate.None;
            _sourceIdx = -1;
            _hoverIdx = -1;
            _lastLoggedHoverIdx = -2;
            _lastClickedLine = -1; // so a new selection doesn't expand a stale panel row
            _lastClickedTick++;
            _hoveredLineInGame = -1;
            ForgetPaste();
        }

        /// <summary>Hover tests and the tool's own hotkeys. The base class handles cancel and
        /// the clicks afterwards.</summary>
        protected override void OnToolUpdate()
        {
            _hoverIdx = (_state != MarkingToolState.Default && _state != MarkingToolState.AreaSelecting && HitSomething) ? FindHoveredEndpoint(CursorWorldPos) : -1;
            // Lines can change from the panel while an area is being drawn.
            if (_state == MarkingToolState.AreaSelecting) RefreshIntersectionAnchorsIfStale();
            _areaHover = (_state == MarkingToolState.AreaSelecting && HitSomething) ? FindHoveredAreaCandidate(CursorWorldPos) : AreaCandidate.None;

            // Skipped in SourceSelected, where the cursor is aiming at a target dot and line
            // highlights would be noise.
            _hoveredLineInGame = (_state == MarkingToolState.NodeSelected && _hoverIdx < 0 && HitSomething)
                ? HitTestLines(CursorWorldPos)
                : -1;

            // Dots and lines are more specific targets, so they take priority over areas.
            _hoveredAreaInGame = (_state == MarkingToolState.NodeSelected && _hoverIdx < 0 && _hoveredLineInGame < 0 && HitSomething)
                ? HitTestAreas(CursorWorldPos)
                : -1;
            UpdateRoadHover();

            LogHoverChange();
            UpdatePointOffsetInput();
            UpdateClipboardInput();

            // Works in any state; affects only lines created afterwards.
            if (_cycleStyleAction != null && _cycleStyleAction.WasPerformedThisFrame())
            {
                _currentStyle = NextStyle(_currentStyle);
                _lineTemplate = null;
                log.Debug($"tool: cycled style → {_currentStyle}");
            }

            if (_cycleAreaStyleAction != null && _cycleAreaStyleAction.WasPerformedThisFrame())
            {
                _currentAreaStyle = MarkingAreaEmissionSystem.NextEnabledStyle(_currentAreaStyle);
                _fillTemplate = null;
                log.Debug($"tool: cycled area style → {_currentAreaStyle}");
            }

            // The area hotkey enters area mode, and pressing it again leaves without committing.
            if (_enterAreaAction != null && _enterAreaAction.WasPerformedThisFrame())
            {
                if (_state == MarkingToolState.NodeSelected)
                {
                    EnterAreaSelecting();
                    log.Debug($"area: entered AreaSelecting on node #{_selectedNode.Index}");
                }
                else if (_state == MarkingToolState.AreaSelecting)
                {
                    log.Debug($"area: cancelled AreaSelecting via hotkey (had {_areaPolygon.Count} vertices)");
                    LeaveAreaSelecting();
                }
            }
        }

        /// <summary>Right-click in area mode undoes the last vertex, as in IMT. Outside area
        /// mode it does nothing: lines are removed by repeating the create gesture (see
        /// TogglePair).</summary>
        protected override bool OnSecondaryClick()
        {
            if (_state != MarkingToolState.AreaSelecting) return false;
            AreaUndoVertex();
            return true;
        }

        /// <summary>Logs hover changes only, not every frame.</summary>
        private void LogHoverChange()
        {
            if (_hoverIdx == _lastLoggedHoverIdx) return;
            if (_hoverIdx >= 0)
            {
                var ep = _endpoints[_hoverIdx];
                log.Debug($"tool: hover endpoint idx={_hoverIdx} edge=#{ep.edge.Index} gap={ep.gapIndex}");
            }
            else if (_lastLoggedHoverIdx >= 0)
            {
                log.Debug($"tool: hover cleared (was idx={_lastLoggedHoverIdx})");
            }
            _lastLoggedHoverIdx = _hoverIdx;
        }

        /// <summary>Cancel steps back one state; from Default there is nothing to step back
        /// from, and the base class closes the tool.</summary>
        protected override bool StepBack()
        {
            if (_state == MarkingToolState.AreaSelecting)
            {
                log.Debug($"area: cancelled AreaSelecting via Esc (had {_areaPolygon.Count} vertices)");
                LeaveAreaSelecting();
                return true;
            }
            if (_state == MarkingToolState.SourceSelected)
            {
                log.Debug($"tool: cancel — clearing source #{_sourceIdx}");
                DropSource();
                return true;
            }
            if (_state == MarkingToolState.NodeSelected)
            {
                log.Debug($"tool: cancel — deselecting node #{_selectedNode.Index}");
                ResetSelection();
                return true;
            }
            return false;
        }

        protected override void OnClick()
        {
            bool hitSomething = HitSomething;
            Entity hitEntity = HitEntity;
            bool hitNode = HoveredNode != Entity.Null;
            int hitIndex = hitSomething ? hitEntity.Index : -1;
            // Tells apart a missing apply event, a click with no raycast hit, and a hit on
            // something that isn't a node.
            log.Debug($"tool: LMB fired — state={_state}, hitSomething={hitSomething}, hitEntity=#{hitIndex}, hasNode={hitNode}");
            switch (_state)
            {
                case MarkingToolState.Default:
                    if (hitNode)
                        SelectNode(hitEntity);
                    else if (RoadUnderCursor() is var road && road != Entity.Null)
                        SelectEdge(road);
                    else
                        log.Debug($"tool: click in Default ignored (hit #{hitIndex}, no Node or road)");
                    break;

                case MarkingToolState.NodeSelected:
                    if (_hoverIdx >= 0)
                    {
                        _sourceIdx = _hoverIdx;
                        _state = MarkingToolState.SourceSelected;
                        log.Debug($"tool: source endpoint chosen — idx={_sourceIdx} edge=#{_endpoints[_sourceIdx].edge.Index} gap={_endpoints[_sourceIdx].gapIndex}");
                    }
                    else if (hitNode && hitEntity != _selectedNode)
                    {
                        SelectNode(hitEntity);
                    }
                    else if (HitTestLines(CursorWorldPos) < 0 && HitTestAreas(CursorWorldPos) < 0 && ShouldSwitchToRoad(RoadUnderCursor()))
                    {
                        SelectEdge(RoadUnderCursor());
                    }
                    else if (hitSomething)
                    {
                        // Neither a dot nor another node: expand the panel row of the line
                        // under the cursor, if any.
                        int clickedLine = HitTestLines(CursorWorldPos);
                        _lastClickedLine = clickedLine;
                        _lastClickedTick++;
                        log.Debug($"tool: click on line #{clickedLine} (or -1 = empty space)");
                    }
                    else
                    {
                        log.Debug("tool: click in NodeSelected — no dot/raycast, ignored");
                    }
                    break;

                case MarkingToolState.SourceSelected:
                    if (_hoverIdx >= 0 && _hoverIdx != _sourceIdx)
                    {
                        TogglePair(_endpoints[_sourceIdx], _endpoints[_hoverIdx]);
                        DropSource();
                    }
                    else
                    {
                        log.Debug("tool: click in SourceSelected — no different target dot hovered, ignored");
                    }
                    break;

                case MarkingToolState.AreaSelecting:
                    if (!_areaHover.IsValid)
                        log.Debug("area: LMB with no hovered candidate, ignored");
                    else if (AreaCanCloseOn(_areaHover))
                        AreaClose();
                    else
                        AreaAddVertex(_areaHover);
                    break;
            }
        }

        private void SelectNode(Entity node)
        {
            _selectedEdge = Entity.Null;
            _hoveredEdge = Entity.Null;
            if (node != _selectedNode) ForgetPaste();
            _selectedNode = node;
            // Logs a per-edge, per-lane breakdown, to debug missing endpoints from a user's log.
            // Runs only on node click.
            _endpoints = MarkingEndpointExtractor.Extract(EntityManager, node, log: true);
            _cornerAnchors = MarkingEndpointExtractor.ExtractCornerAnchors(EntityManager, node);
            RefreshIntersectionAnchors();
            _sourceIdx = -1;
            _state = MarkingToolState.NodeSelected;
            int existingLines = EntityManager.HasBuffer<MarkingLine>(node)
                ? EntityManager.GetBuffer<MarkingLine>(node, isReadOnly: true).Length
                : 0;
            int existingSegs = EntityManager.HasBuffer<MarkingSegment>(node)
                ? EntityManager.GetBuffer<MarkingSegment>(node, isReadOnly: true).Length
                : 0;
            log.Debug($"tool: selected node #{node.Index} — {_endpoints.Count} endpoint(s), {_cornerAnchors.Count} corner(s), {existingLines} line(s), {existingSegs} segment(s)");
        }

        /// <summary>Forgets the half-picked line and goes back to NodeSelected.</summary>
        private void DropSource()
        {
            _sourceIdx = -1;
            _state = MarkingToolState.NodeSelected;
        }

        /// <summary>Forgets a half-picked line and a fill being drawn: both refer to the dots
        /// and lines as they were.</summary>
        private void DropUnfinished()
        {
            if (_state == MarkingToolState.SourceSelected) DropSource();
            if (_state == MarkingToolState.AreaSelecting) LeaveAreaSelecting();
        }

        /// <summary>Brings the tool's picture of the selection back in line with what is
        /// stored on it, after the markings of <paramref name="owner"/> were replaced as a
        /// whole: a paste or rotate (ApplyClipboard), the panel's Reset
        /// (TLMUISystem.OnResetNode), and Reset all markings and Import markings of the City
        /// settings (CityMaintenanceSystem). Does nothing unless <paramref name="owner"/> is
        /// the selected junction or road. Drops a half-picked line and a fill being drawn,
        /// reads the dots and the crossing anchors again, collapses the panel row that was
        /// open and clears the in-game hover. The paste link is not touched: WatchPasteLink
        /// ends it when what is stored is no longer what the paste wrote.</summary>
        public void RefreshSelection(Entity owner)
        {
            if (owner == Entity.Null || owner != _selectedNode) return;
            DropUnfinished();
            // Dots may have moved and every line and fill index is new.
            _endpoints = MarkingEndpointExtractor.Extract(EntityManager, _selectedNode);
            RefreshIntersectionAnchors();
            _lastClickedLine = -1; // collapses the panel row that was open
            _lastClickedTick++;
            _hoveredLineInGame = -1;
            _hoveredAreaInGame = -1;
        }

        /// <summary>Removes the line between the two endpoints (in either direction) if it
        /// exists, otherwise adds it, as in Traffic. On removal,
        /// MarkingTopologySystem.OnLineRemoved reindexes the segment buffer so per-segment
        /// overrides on the other lines survive.</summary>
        private void TogglePair(MarkingEndpoint src, MarkingEndpoint dst)
        {
            if (!EntityManager.HasBuffer<MarkingLine>(_selectedNode))
                EntityManager.AddBuffer<MarkingLine>(_selectedNode);
            var buf = EntityManager.GetBuffer<MarkingLine>(_selectedNode);

            for (int i = 0; i < buf.Length; i++)
            {
                var p = buf[i];
                bool sameDirection = LineStartsAt(p, src) && LineEndsAt(p, dst);
                bool swappedSides = LineStartsAt(p, dst) && LineEndsAt(p, src);
                if (sameDirection || swappedSides)
                {
                    log.Debug($"tool: toggled OFF line #{i} on node #{_selectedNode.Index}");
                    buf.RemoveAt(i);
                    MarkingTopologySystem.OnLineRemoved(EntityManager, _selectedNode, i);
                    EntityManager.MarkUpdated(_selectedNode);
                    if (_selectedEdge != Entity.Null && ShiftHeld) ToggleLineAlongStretch(p, added: false);
                    return;
                }
            }

            EnsureNodeSettings(_selectedNode);
            var line = new MarkingLine
            {
                sourceEdge = src.edge,
                sourceGapIndex = src.gapIndex,
                targetEdge = dst.edge,
                targetGapIndex = dst.gapIndex,
                style = (int)_currentStyle,
                // A picked template gives the line its curvature; without one the curve is
                // fitted to the two dots.
                curvature = _lineTemplate != null ? _lineTemplate.curvature
                    : _selectedEdge != Entity.Null ? RoadLineCurvature(src, dst) : MarkingCurveBuilder.AdaptivePullFactor(src, dst),
            };
            buf = EntityManager.GetBuffer<MarkingLine>(_selectedNode);
            buf.Add(line);
            int lineCount = buf.Length;
            EntityManager.MarkUpdated(_selectedNode);
            if (_selectedEdge != Entity.Null && ShiftHeld) ToggleLineAlongStretch(line, added: true);
            log.Debug($"tool: toggled ON line #{lineCount - 1} on node #{_selectedNode.Index} style={_currentStyle} — "
                + $"src(edge=#{src.edge.Index} gap={src.gapIndex}) → "
                + $"dst(edge=#{dst.edge.Index} gap={dst.gapIndex})");
        }

        private static bool LineStartsAt(MarkingLine line, MarkingEndpoint ep)
            => line.sourceEdge == ep.edge && line.sourceGapIndex == ep.gapIndex;

        private static bool LineEndsAt(MarkingLine line, MarkingEndpoint ep)
            => line.targetEdge == ep.edge && line.targetGapIndex == ep.gapIndex;

        /// <summary>Next <see cref="MarkingStyle"/> value, wrapping around. New enum values join
        /// the cycle automatically.</summary>
        private static MarkingStyle NextStyle(MarkingStyle current)
        {
            var values = (MarkingStyle[])System.Enum.GetValues(typeof(MarkingStyle));
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] == current) return values[(i + 1) % values.Length];
            }
            return MarkingStyle.Solid;
        }
    }
}
