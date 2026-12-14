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
    public partial class MarkingNodeToolSystem
    {
        // Message keys; each needs an entry in MESSAGES in the UI's mods/toolbar.tsx.
        public const string kMessageCopied = "markings.copied";
        public const string kMessageNothingToCopy = "markings.nothingToCopy";
        public const string kMessageNothingCopied = "markings.nothingCopied";
        public const string kMessagePasteConfirm = "markings.pasteConfirm";
        public const string kMessagePasteNoMatch = "markings.pasteNoMatch";
        public const string kMessageJunctionOnly = "markings.junctionOnly";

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
        // What the junction looked like after the paste (MarkingClipboardUtils.DrawnHash and
        // SegmentsHash). The lines' parts are rewritten once by MarkingTopologySystem after a
        // paste; until that has happened (_pasteSettling) their fingerprint is the one from
        // before the rewrite, and rotate waits.
        private ulong _pasteDrawnHash;
        private ulong _pasteSegmentsHash;
        private bool _pasteSettling;

        // A Paste waiting for its second press (the junction already has markings).
        private Entity _pasteArmedNode;
        private float _pasteArmedUntil;

        /// <summary>Result of the last paste or rotate, shown in the panel while its junction
        /// stays selected; the tick counts them.</summary>
        public int PasteApplied { get; private set; }
        public int PasteSkipped { get; private set; }
        public int PasteTick { get; private set; }

        /// <summary>A junction is selected, not a road.</summary>
        private bool JunctionSelected
            => _state != MarkingToolState.Default && _selectedEdge == Entity.Null && MarkingClipboardUtils.IsJunction(EntityManager, _selectedNode);

        public bool CanCopyMarkings => JunctionSelected && MarkingClipboardUtils.CanCopy(EntityManager, _selectedNode);
        public bool CanPasteMarkings => JunctionSelected && Clipboard != null;
        public bool CanRotateMarkings => CanPasteMarkings && _pasteNode == _selectedNode && PasteLinkIntact();
        public bool PasteResultShown => JunctionSelected && _pasteNode == _selectedNode;

        /// <summary>The next Paste replaces the selected junction's markings.</summary>
        public bool PasteArmed
            => _pasteArmedNode != Entity.Null && _pasteArmedNode == _selectedNode && UnityEngine.Time.realtimeSinceStartup < _pasteArmedUntil;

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
            _pasteSettling = false;
            _pasteArmedNode = Entity.Null;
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
        /// switch; a road's crosswalk paint; reset). Selecting something else ends the link in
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
        /// switches.</summary>
        public void CopyMarkings()
        {
            if (!JunctionSelected)
            {
                if (_selectedEdge != Entity.Null) ShowMessage(kMessageJunctionOnly);
                return;
            }
            var copied = MarkingClipboardUtils.Copy(EntityManager, _selectedNode);
            if (copied == null)
            {
                // The earlier copy stays.
                ShowMessage(kMessageNothingToCopy);
                return;
            }
            Clipboard = copied;
            // The rotate buttons would now paste something else.
            ForgetPaste();
            ShowMessage(kMessageCopied);
            log.Debug($"tool: copied the markings of node #{_selectedNode.Index}");
        }

        /// <summary>Paste button and hotkey: replaces the selected junction's hand-drawn
        /// markings with the copied ones, at the rotation that fits most of them (a copy of
        /// switches only: as copied, drawing nothing). A junction no rotation fits is left as
        /// it is; one that already has markings needs a second press within
        /// <see cref="kPasteConfirmSeconds"/>.</summary>
        public void PasteMarkings()
        {
            if (!JunctionSelected)
            {
                if (_selectedEdge != Entity.Null) ShowMessage(kMessageJunctionOnly);
                return;
            }
            if (Clipboard == null)
            {
                ShowMessage(kMessageNothingCopied);
                return;
            }
            // Before anything is cleared, and before asking for the second press.
            if (!MarkingClipboardUtils.TryBestRotation(EntityManager, _selectedNode, Clipboard, out int rotation))
            {
                _pasteArmedNode = Entity.Null;
                ShowMessage(kMessagePasteNoMatch);
                return;
            }
            if (MarkingClipboardUtils.HasDrawn(EntityManager, _selectedNode) && !PasteArmed)
            {
                _pasteArmedNode = _selectedNode;
                _pasteArmedUntil = UnityEngine.Time.realtimeSinceStartup + kPasteConfirmSeconds;
                ShowMessage(kMessagePasteConfirm);
                return;
            }
            ApplyClipboard(rotation);
        }

        /// <summary>Rotate buttons: the markings just pasted, further round the junction,
        /// clockwise (<paramref name="direction"/> +1) or anticlockwise (-1), from the rotation
        /// the paste chose to the next one at which something is written; with no other such
        /// rotation the press does nothing. Pastes the clipboard again, so a line that had no
        /// place on one road comes back when a later road has one. Only while the junction is
        /// still what the paste wrote (checked here too, not only once a frame), so nothing
        /// drawn or changed by hand is replaced.</summary>
        public void RotateMarkings(int direction)
        {
            if (!CanRotateMarkings || _pasteSettling) return;
            if (!MarkingClipboardUtils.TryNextRotation(EntityManager, _selectedNode, Clipboard, _pasteRotation, direction < 0 ? -1 : 1, out int rotation)) return;
            ApplyClipboard(rotation);
        }

        private void ApplyClipboard(int rotation)
        {
            // A half-picked line or a fill being drawn refers to the lines about to go.
            if (_state == MarkingToolState.SourceSelected) DropSource();
            if (_state == MarkingToolState.AreaSelecting) LeaveAreaSelecting();
            _pasteArmedNode = Entity.Null;
            if (!MarkingClipboardUtils.Paste(EntityManager, _selectedNode, Clipboard, rotation, out int pasted, out int skipped)) return;
            if (pasted > 0) EnsureNodeSettings(_selectedNode);

            _pasteNode = _selectedNode;
            _pasteRotation = rotation;
            _pasteDrawnHash = MarkingClipboardUtils.DrawnHash(EntityManager, _selectedNode);
            _pasteSegmentsHash = MarkingClipboardUtils.SegmentsHash(EntityManager, _selectedNode);
            _pasteSettling = true;
            PasteApplied = pasted;
            PasteSkipped = skipped;
            PasteTick++;

            // Dots may have moved and every line and fill index is new.
            _endpoints = MarkingEndpointExtractor.Extract(EntityManager, _selectedNode);
            RefreshIntersectionAnchors();
            _lastClickedLine = -1; // collapses the panel row that was open
            _lastClickedTick++;
            _hoveredLineInGame = -1;
            _hoveredAreaInGame = -1;
            log.Debug($"tool: pasted markings on node #{_selectedNode.Index}, rotation {rotation}: {pasted} pasted, {skipped} skipped");
        }
    }
}
