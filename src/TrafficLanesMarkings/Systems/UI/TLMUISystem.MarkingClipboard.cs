using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The marking panel's copy, paste and rotate buttons for a junction, and its copy, paste
    // and flip buttons for a road (flip is the road's rotate). The clipboard and
    // what the buttons do live in MarkingNodeToolSystem (MarkingNodeToolSystem.Clipboard.cs),
    // where the two hotkeys call the same methods; this passes the buttons on and publishes
    // their state.
    public partial class TLMUISystem
    {
        private int _lastPasteTick;

        private void CreateMarkingClipboardBindings()
        {
            CreateTrigger("CopyMarkings", () => _tool.CopyMarkings());
            CreateTrigger("PasteMarkings", () => _tool.PasteMarkings());
            CreateTrigger<int>("RotateMarkings", direction => _tool.RotateMarkings(direction));
        }

        /// <summary>A paste or rotate, by button or by key, renumbers the junction's lines and
        /// fills under a still cursor, like a delete (see ClearUIHover).</summary>
        private void RefreshMarkingClipboard()
        {
            if (_tool.PasteTick == _lastPasteTick) return;
            _lastPasteTick = _tool.PasteTick;
            ClearUIHover();
        }

        private void HashMarkingClipboard(ref Fnv1a h, bool isActive)
        {
            h.Add(isActive && _tool.CanCopyMarkings);
            h.Add(isActive && _tool.CanPasteMarkings);
            h.Add(isActive && _tool.PasteWrongKind);
            // Ends on its own after a few seconds, which the next frame's hash picks up.
            h.Add(isActive && _tool.PasteArmed);
            bool linked = isActive && _tool.PasteLinked;
            h.Add(linked && _tool.PasteOtherWay);
            h.Add(linked && !_tool.PasteOtherWay);
            bool shown = isActive && _tool.PasteResultShown;
            h.Add(shown);
            if (!shown) return;
            h.Add(_tool.PasteApplied);
            h.Add(_tool.PasteMovedDots);
            h.Add(_tool.PasteLineChoices);
            h.Add(_tool.PasteSkipped);
            h.Add(_tool.PasteTick);
        }

        private void FillMarkingClipboard(PanelStateVM vm, bool isActive)
        {
            if (!isActive) return;
            vm.canCopyMarkings = _tool.CanCopyMarkings;
            vm.canPasteMarkings = _tool.CanPasteMarkings;
            vm.pasteWrongKind = _tool.PasteWrongKind;
            vm.pasteArmed = _tool.PasteArmed;
            bool linked = _tool.PasteLinked;
            vm.canRotateMarkings = linked && _tool.PasteOtherWay;
            vm.pasteNoOtherWay = linked && !_tool.PasteOtherWay;
            vm.pasteShown = _tool.PasteResultShown;
            if (!vm.pasteShown) return;
            vm.pasteApplied = _tool.PasteApplied;
            vm.pasteMovedDots = _tool.PasteMovedDots;
            vm.pasteLineChoices = _tool.PasteLineChoices;
            vm.pasteSkipped = _tool.PasteSkipped;
            vm.pasteTick = _tool.PasteTick;
        }
    }
}
