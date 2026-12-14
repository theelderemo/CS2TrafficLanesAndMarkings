using Game.Input;
using Unity.Entities;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    // Copy, paste and rotate of a junction's markings, as Timed Traffic Lights does it for a
    // program (TimedTrafficLightToolSystem.Copy / Paste / Rotate). The mapping between the
    // two junctions is in MarkingClipboardUtils. The panel's buttons and the two hotkeys
    // call the same entry points.
    // The same for a selected road: its copy goes on another road, as copied or end for end,
    // and the panel's Flip button is the road's rotate. "Node" and "junction" below then
    // stand for the road (_selectedNode holds it, see MarkingNodeToolSystem.Road.cs).
    public partial class MarkingNodeToolSystem
    {
        // Message keys; each needs an entry in MESSAGES in the UI's mods/toolbar.tsx.
        public const string kMessageCopied = "markings.copied";
        public const string kMessageCopiedRoad = "markings.copied.road";
        public const string kMessageNothingToCopy = "markings.nothingToCopy";
        public const string kMessageNothingToCopyRoad = "markings.nothingToCopy.road";
        public const string kMessageNothingCopied = "markings.nothingCopied";
        public const string kMessagePasteConfirm = "markings.pasteConfirm";
        public const string kMessagePasteConfirmRoad = "markings.pasteConfirm.road";
        public const string kMessagePasteNoMatch = "markings.pasteNoMatch";
        public const string kMessagePasteNoMatchRoad = "markings.pasteNoMatch.road";
        // The copy is a junction's and a road is selected, and the reverse.
        public const string kMessageJunctionCopy = "markings.junctionCopy";
        public const string kMessageRoadCopy = "markings.roadCopy";

        // How long a first Paste on a junction that already has markings waits for the second
        // one: as long as the message that asks for it stays up (TLMToolSystemBase.ShowMessage).
        private const float kPasteConfirmSeconds = 4f;

        private ProxyAction _copyAction;
        private ProxyAction _pasteAction;

        /// <summary>The copied markings. Kept for the session, also while the tool is closed;
        /// not saved.</summary>
        public MarkingClipboard Clipboard { get; private set; }

        // The paste link: the junction the clipboard was last pasted on, and how many roads
        // round. The rotate buttons paste again one road further. They work while that junction
        // stays selected and is still exactly what the paste wrote: a rotate replaces what is
        // drawn there, so the first hand edit ends the link (WatchPasteLink).
        private Entity _pasteNode;
        private int _pasteRotation;
        // What that paste wrote: the copy, or a preset (MarkingNodeToolSystem.Presets.cs).
        // The rotate buttons paste this again, whatever the clipboard holds by then.
        private MarkingClipboard _pasteSource;
        // What the junction looked like after the paste (MarkingClipboardUtils.DrawnHash and
        // SegmentsHash). The lines' parts are rewritten once by MarkingTopologySystem after a
        // paste; until that has happened (_pasteSettling) their fingerprint is the one from
        // before the rewrite, and rotate waits.
        private ulong _pasteDrawnHash;
        private ulong _pasteSegmentsHash;
        private bool _pasteSettling;
        // Whether a paste another way round would write anything, worked out once when the
        // paste is made (a dry run of every other rotation). Without one, the rotate buttons
        // and Flip are off.
        private bool _pasteOtherWay;

        // A Paste waiting for its second press (the junction already has markings), and what
        // it pastes: the copy (null) or the preset of this name. The second press has to be
        // for the same one.
        private Entity _pasteArmedNode;
        private float _pasteArmedUntil;
        private string _pasteArmedPreset;

        /// <summary>Result of the last paste or rotate, shown in the panel while its junction
        /// stays selected: lines and fills pasted, dots moved, choices set for the game's
        /// lines along a road, and how many of all those had no counterpart here. The tick
        /// counts the pastes.</summary>
        public int PasteApplied { get; private set; }
        public int PasteMovedDots { get; private set; }
        public int PasteLineChoices { get; private set; }
        public int PasteSkipped { get; private set; }
        public int PasteTick { get; private set; }

        /// <summary>A junction is selected, not a road.</summary>
        private bool JunctionSelected
            => _state != MarkingToolState.Default && _selectedEdge == Entity.Null && MarkingClipboardUtils.IsJunction(EntityManager, _selectedNode);

        /// <summary>A road is selected, not a junction.</summary>
        private bool RoadSelected
            => _state != MarkingToolState.Default && _selectedEdge != Entity.Null && _selectedEdge == _selectedNode && MarkingClipboardUtils.IsRoad(EntityManager, _selectedEdge);

        /// <summary>Something a copy can be taken from and pasted on is selected.</summary>
        private bool OwnerSelected => JunctionSelected || RoadSelected;

        public bool CanCopyMarkings => OwnerSelected && MarkingClipboardUtils.CanCopy(EntityManager, _selectedNode);
        public bool CanPasteMarkings => OwnerSelected && MarkingClipboardUtils.CanPaste(EntityManager, _selectedNode, Clipboard);
        /// <summary>There is a copy, but a junction's with a road selected or the reverse.</summary>
        public bool PasteWrongKind => OwnerSelected && Clipboard != null && Clipboard.isRoad != RoadSelected;
        /// <summary>The selected junction or road is still exactly what the last paste wrote.</summary>
        public bool PasteLinked
            => OwnerSelected && _pasteNode == _selectedNode && MarkingClipboardUtils.CanPaste(EntityManager, _selectedNode, _pasteSource) && PasteLinkIntact();
        /// <summary>Another way round would write something of the copy. Without one the
        /// rotate buttons and Flip are off although the paste link holds.</summary>
        public bool PasteOtherWay => _pasteOtherWay;
        public bool CanRotateMarkings => PasteLinked && _pasteOtherWay;
        public bool PasteResultShown => OwnerSelected && _pasteNode == _selectedNode;

        /// <summary>A paste on the selected junction waits for its second press.</summary>
        private bool PasteWaiting
            => _pasteArmedNode != Entity.Null && _pasteArmedNode == _selectedNode && UnityEngine.Time.realtimeSinceStartup < _pasteArmedUntil;

        /// <summary>The next Paste replaces the selected junction's markings.</summary>
        public bool PasteArmed => PasteWaiting && _pasteArmedPreset == null;

        /// <summary>The preset whose next click replaces the selected junction's markings, or
        /// an empty string.</summary>
        public string PasteArmedPreset => PasteWaiting && _pasteArmedPreset != null ? _pasteArmedPreset : "";

        private void UpdateClipboardInput()
        {
            WatchPasteLink();
            if (_copyAction != null && _copyAction.WasPerformedThisFrame()) CopyMarkings();
            if (_pasteAction != null && _pasteAction.WasPerformedThisFrame()) PasteMarkings();
        }

        /// <summary>Ends the link between the clipboard and the junction it was pasted on: the
        /// rotate buttons and the result line go.</summary>
        private void ForgetPaste()
        {
            _pasteNode = Entity.Null;
            _pasteRotation = 0;
            _pasteSource = null;
            _pasteSettling = false;
            _pasteOtherWay = false;
            _pasteArmedNode = Entity.Null;
            _pasteArmedPreset = null;
        }

        /// <summary>Whether the pasted junction is still what the last paste or rotate wrote.
        /// While the lines' parts are being rewritten after the paste, they count as untouched
        /// as long as nothing else changed; RotateMarkings waits for that to finish.</summary>
        private bool PasteLinkIntact()
        {
            if (_pasteNode == Entity.Null || !EntityManager.Exists(_pasteNode)) return false;
            if (MarkingClipboardUtils.DrawnHash(EntityManager, _pasteNode) != _pasteDrawnHash) return false;
            return _pasteSettling || MarkingClipboardUtils.SegmentsHash(EntityManager, _pasteNode) == _pasteSegmentsHash;
        }

        /// <summary>Every frame the tool is active: ends the paste link at the first hand edit
        /// of the pasted junction, so a rotate can never replace one. This is the one place
        /// hand edits are noticed; it compares what is saved on the junction with what the
        /// paste wrote, so it covers every way of editing it: drawing or removing a line or a
        /// fill and moving a dot in this tool, and the panel's commands in TLMUISystem (line
        /// style, curvature and delete; a part's style and visibility; a fill's style,
        /// visibility, fill kind, angle, spacing, line style and delete; the vanilla markings
        /// switch; a road's crosswalk paint; on a selected road the choice for one of the
        /// game's lines; reset). Selecting something else ends the link in
        /// SelectNode and ResetSelection, a new copy in CopyMarkings.</summary>
        private void WatchPasteLink()
        {
            if (_pasteNode == Entity.Null) return;
            bool intact = _pasteNode == _selectedNode && EntityManager.Exists(_pasteNode)
                && MarkingClipboardUtils.DrawnHash(EntityManager, _pasteNode) == _pasteDrawnHash;
            if (intact)
            {
                ulong segments = MarkingClipboardUtils.SegmentsHash(EntityManager, _pasteNode);
                if (_pasteSettling && MarkingClipboardUtils.SegmentsSettled(EntityManager, _pasteNode))
                {
                    // The topology has split the pasted lines: this is the state to compare with.
                    _pasteSegmentsHash = segments;
                    _pasteSettling = false;
                }
                // Before that, a part changed by hand differs from what the paste wrote.
                intact = segments == _pasteSegmentsHash;
            }
            if (intact) return;
            log.Debug($"tool: node #{_pasteNode.Index} was edited after the paste, rotate is off until the next paste");
            ForgetPaste();
        }

        /// <summary>Copy button and hotkey: takes the selected junction's lines, fills, dot
        /// offsets, its "hide the game's markings" switch and its roads' crosswalk paint
        /// switches. From a selected road: its lines, fills, dot offsets, the whole-road
        /// switch and the choice for each of the game's lines.</summary>
        public void CopyMarkings()
        {
            if (!OwnerSelected) return;
            bool road = RoadSelected;
            var copied = MarkingClipboardUtils.Copy(EntityManager, _selectedNode);
            if (copied == null)
            {
                // The earlier copy stays.
                ShowMessage(road ? kMessageNothingToCopyRoad : kMessageNothingToCopy);
                return;
            }
            Clipboard = copied;
            // A new copy ends the paste link: rotate belongs to the paste before it.
            ForgetPaste();
            ShowMessage(road ? kMessageCopiedRoad : kMessageCopied);
            log.Debug($"tool: copied the markings of {(road ? "road" : "node")} #{_selectedNode.Index}");
        }

        /// <summary>Paste button and hotkey: replaces the selected junction's hand-drawn
        /// markings with the copied ones, at the rotation that fits most of them (a copy of
        /// switches only: as copied, drawing nothing). A junction no rotation fits is left as
        /// it is; one that already has markings needs a second press within
        /// <see cref="kPasteConfirmSeconds"/>. The same on a selected road, where the two
        /// rotations are as copied and end for end, and a choice for one of the game's lines
        /// counts as a marking it already has. A junction's copy does not go on a road, nor a
        /// road's on a junction.</summary>
        public void PasteMarkings()
        {
            if (!OwnerSelected) return;
            bool road = RoadSelected;
            if (Clipboard == null)
            {
                ShowMessage(kMessageNothingCopied);
                return;
            }
            if (Clipboard.isRoad != road)
            {
                ShowMessage(road ? kMessageJunctionCopy : kMessageRoadCopy);
                return;
            }
            PasteFrom(Clipboard, null);
        }

        /// <summary>The paste itself, for the copy (<paramref name="preset"/> null) and for a
        /// preset (its name): <paramref name="source"/> is of the selection's kind. Finds the
        /// rotation, refuses when none fits, and asks for the second press where there are
        /// markings already; the messages name the copy or the preset.</summary>
        private void PasteFrom(MarkingClipboard source, string preset)
        {
            bool road = RoadSelected;
            // Before anything is cleared, and before asking for the second press.
            if (!MarkingClipboardUtils.TryBestRotation(EntityManager, _selectedNode, source, out int rotation))
            {
                _pasteArmedNode = Entity.Null;
                if (preset == null) ShowMessage(road ? kMessagePasteNoMatchRoad : kMessagePasteNoMatch);
                else ShowMessage(road ? kMessagePresetNoMatchRoad : kMessagePresetNoMatch);
                return;
            }
            if (MarkingClipboardUtils.HasMarkings(EntityManager, _selectedNode) && !(PasteWaiting && _pasteArmedPreset == preset))
            {
                _pasteArmedNode = _selectedNode;
                _pasteArmedPreset = preset;
                _pasteArmedUntil = UnityEngine.Time.realtimeSinceStartup + kPasteConfirmSeconds;
                if (preset == null) ShowMessage(road ? kMessagePasteConfirmRoad : kMessagePasteConfirm);
                else ShowMessage(road ? kMessagePresetConfirmRoad : kMessagePresetConfirm);
                return;
            }
            ApplyClipboard(source, rotation);
        }

        /// <summary>Rotate buttons: the markings just pasted, further round the junction,
        /// clockwise (<paramref name="direction"/> +1) or anticlockwise (-1), from the rotation
        /// the paste chose to the next one at which something is written; with no other such
        /// rotation the buttons are off (<see cref="PasteOtherWay"/>). Pastes what was pasted
        /// (the copy or a preset) again, so a line that had no
        /// place on one road comes back when a later road has one. Only while the junction is
        /// still what the paste wrote (checked here too, not only once a frame), so nothing
        /// drawn or changed by hand is replaced. On a road this is the Flip button: there are
        /// two rotations, as copied and end for end, so either direction goes to the other
        /// one.</summary>
        public void RotateMarkings(int direction)
        {
            if (!CanRotateMarkings || _pasteSettling) return;
            if (!MarkingClipboardUtils.TryNextRotation(EntityManager, _selectedNode, _pasteSource, _pasteRotation, direction < 0 ? -1 : 1, out int rotation)) return;
            ApplyClipboard(_pasteSource, rotation);
        }

        private void ApplyClipboard(MarkingClipboard source, int rotation)
        {
            // A half-picked line or a fill being drawn refers to the lines about to go.
            if (_state == MarkingToolState.SourceSelected) DropSource();
            if (_state == MarkingToolState.AreaSelecting) LeaveAreaSelecting();
            _pasteArmedNode = Entity.Null;
            _pasteArmedPreset = null;
            if (!MarkingClipboardUtils.Paste(EntityManager, _selectedNode, source, rotation, out var result)) return;
            if (result.drawn > 0) EnsureNodeSettings(_selectedNode);

            _pasteNode = _selectedNode;
            _pasteRotation = rotation;
            _pasteSource = source;
            _pasteDrawnHash = MarkingClipboardUtils.DrawnHash(EntityManager, _selectedNode);
            _pasteSegmentsHash = MarkingClipboardUtils.SegmentsHash(EntityManager, _selectedNode);
            _pasteSettling = true;
            // A dry run; the direction does not matter for whether there is another way round.
            _pasteOtherWay = MarkingClipboardUtils.TryNextRotation(EntityManager, _selectedNode, source, rotation, 1, out _);
            PasteApplied = result.drawn;
            PasteMovedDots = result.movedDots;
            PasteLineChoices = result.lineChoices;
            PasteSkipped = result.skipped;
            PasteTick++;

            // Dots may have moved and every line and fill index is new.
            _endpoints = MarkingEndpointExtractor.Extract(EntityManager, _selectedNode);
            RefreshIntersectionAnchors();
            _lastClickedLine = -1; // collapses the panel row that was open
            _lastClickedTick++;
            _hoveredLineInGame = -1;
            _hoveredAreaInGame = -1;
            log.Debug($"tool: pasted markings on node #{_selectedNode.Index}, rotation {rotation}: {result.drawn} line(s) and fill(s), {result.movedDots} moved dot(s), {result.lineChoices} game line choice(s), {result.skipped} skipped; another way round: {_pasteOtherWay}");
        }
    }
}
