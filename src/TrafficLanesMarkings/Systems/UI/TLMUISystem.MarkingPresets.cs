using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The marking panel's named presets: saved copies of a junction's or a road's markings,
    // kept as files and shared by all cities. The files, the list and what the buttons do
    // live in MarkingNodeToolSystem (MarkingNodeToolSystem.Presets.cs); this passes the
    // buttons on and publishes the list for the selection.
    public partial class TLMUISystem
    {
        private void CreateMarkingPresetBindings()
        {
            CreateTrigger<string>("SaveMarkingPreset", name => _tool.SaveMarkingPreset(name));
            CreateTrigger<string>("ApplyMarkingPreset", name => _tool.ApplyMarkingPreset(name));
            CreateTrigger<string, string>("RenameMarkingPreset", (from, to) => _tool.RenameMarkingPreset(from, to));
            CreateTrigger<string>("DeleteMarkingPreset", name => _tool.DeleteMarkingPreset(name));
        }

        private static void HashText(ref Fnv1a h, string text)
        {
            h.Add(text.Length);
            for (int i = 0; i < text.Length; i++) h.Add((int)text[i]);
        }

        private void HashMarkingPresets(ref Fnv1a h, bool isActive)
        {
            h.Add(isActive);
            if (!isActive) return;
            // Which presets are listed follows the list and the kind of the selection; the
            // panel state's hash already has what is selected.
            h.Add(_tool.PresetsTick);
            h.Add(_tool.PresetSavedTick);
            // Both end on their own after a few seconds, like the paste's second press.
            HashText(ref h, _tool.PasteArmedPreset);
            HashText(ref h, _tool.PresetSaveArmed);
        }

        private void FillMarkingPresets(PanelStateVM vm, bool isActive)
        {
            if (!isActive) return;
            vm.presets = _tool.PresetNames();
            vm.presetArmed = _tool.PasteArmedPreset;
            vm.presetSaveArmed = _tool.PresetSaveArmed;
            vm.presetSavedTick = _tool.PresetSavedTick;
        }
    }
}
