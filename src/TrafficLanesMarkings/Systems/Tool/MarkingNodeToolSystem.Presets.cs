using System;
using System.Collections.Generic;
using System.IO;
using Unity.Entities;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    // Named presets: copies of a junction's or a road's markings saved under a name, one file
    // each (MarkingPresetFile), shared by all cities. Saving takes what Copy takes; clicking a
    // preset pastes it through the same path as Paste (PasteFrom in the Clipboard part), so it
    // has the same best fit, refusal, second press, and rotate or flip afterwards. A preset
    // does not replace the session's copy. The panel's buttons call the entry points here.
    public partial class MarkingNodeToolSystem
    {
        // Message keys; each needs an entry in MESSAGES in the UI's mods/toolbar.tsx.
        public const string kMessagePresetSaved = "markings.presetSaved";
        public const string kMessagePresetNothing = "markings.presetNothing";
        public const string kMessagePresetNothingRoad = "markings.presetNothing.road";
        public const string kMessagePresetBadName = "markings.presetBadName";
        public const string kMessagePresetReplaceConfirm = "markings.presetReplaceConfirm";
        public const string kMessagePresetNameTaken = "markings.presetNameTaken";
        // The name belongs to a road preset and a junction is selected, and the reverse.
        public const string kMessagePresetOtherKind = "markings.presetOtherKind";
        public const string kMessagePresetOtherKindRoad = "markings.presetOtherKind.road";
        public const string kMessagePresetFileFailed = "markings.presetFileFailed";
        public const string kMessagePresetUnreadable = "markings.presetUnreadable";
        public const string kMessagePresetConfirm = "markings.presetConfirm";
        public const string kMessagePresetConfirmRoad = "markings.presetConfirm.road";
        public const string kMessagePresetNoMatch = "markings.presetNoMatch";
        public const string kMessagePresetNoMatchRoad = "markings.presetNoMatch.road";

        // The presets whose files could be read, junction's and road's, by name.
        private readonly List<MarkingPreset> _presets = new List<MarkingPreset>();
        // Files that could not be read, with the time each was last written when that was
        // reported: a file is reported once, and again only after it has changed.
        private Dictionary<string, DateTime> _unreadablePresets = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        // A save under a name that is taken, waiting for its second click.
        private string _presetSaveArmedName;
        private Entity _presetSaveArmedNode;
        private float _presetSaveArmedUntil;

        /// <summary>Goes up when the list of presets changes.</summary>
        public int PresetsTick { get; private set; }
        /// <summary>Goes up when a preset was saved; the panel then empties its name box.</summary>
        public int PresetSavedTick { get; private set; }

        /// <summary>The name a save waits to replace, or an empty string.</summary>
        public string PresetSaveArmed
            => _presetSaveArmedName != null && _presetSaveArmedNode == _selectedNode && UnityEngine.Time.realtimeSinceStartup < _presetSaveArmedUntil
                ? _presetSaveArmedName : "";

        /// <summary>The presets that fit the selection: junction presets for a junction, road
        /// presets for a road, none without a selection.</summary>
        public string[] PresetNames()
        {
            if (!OwnerSelected) return Array.Empty<string>();
            bool road = RoadSelected;
            var names = new List<string>(_presets.Count);
            for (int i = 0; i < _presets.Count; i++)
            {
                if (_presets[i].markings.isRoad == road) names.Add(_presets[i].name);
            }
            return names.ToArray();
        }

        private MarkingPreset FindPreset(string name)
        {
            for (int i = 0; i < _presets.Count; i++)
            {
                // As the file system compares their files.
                if (string.Equals(_presets[i].name, name, StringComparison.OrdinalIgnoreCase)) return _presets[i];
            }
            return null;
        }

        private static DateTime WrittenAt(string file)
        {
            try
            {
                return File.GetLastWriteTimeUtc(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return default;
            }
        }

        /// <summary>Reads the preset folder again. A file that cannot be read is left out and
        /// never stops the rest. With <paramref name="report"/> (when the tool opens) such a
        /// file is logged and one message is shown, once per file until the file changes;
        /// without it (after a save, rename or delete) they wait for the next time the tool
        /// opens, so the message does not hide the one about what the player just did.
        /// Returns whether the message was shown.</summary>
        private bool LoadPresets(bool report)
        {
            _presets.Clear();
            PresetsTick++;
            _presetSaveArmedName = null;
            // The paste that waits for its second click may be of a preset that is gone.
            if (_pasteArmedPreset != null)
            {
                _pasteArmedNode = Entity.Null;
                _pasteArmedPreset = null;
            }

            string[] files;
            try
            {
                string folder = MarkingPresetFile.Folder;
                if (!Directory.Exists(folder))
                {
                    if (report) _unreadablePresets.Clear();
                    return false;
                }
                files = Directory.GetFiles(folder, "*" + MarkingPresetFile.kExtension);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Warn($"marking presets: the folder cannot be read: {e.Message}");
                return false;
            }

            var unreadable = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            bool tell = false;
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                // The search pattern also matches longer extensions that start the same.
                if (!file.EndsWith(MarkingPresetFile.kExtension, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string name = MarkingPresetFile.NameOf(file);
                    if (name.Length == 0) throw new FormatException("the file has no name");
                    _presets.Add(new MarkingPreset { name = name, markings = MarkingPresetFile.Read(file) });
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
                {
                    if (!report) continue;
                    DateTime written = WrittenAt(file);
                    unreadable[file] = written;
                    if (_unreadablePresets.TryGetValue(file, out DateTime reported) && reported == written) continue;
                    tell = true;
                    log.Warn($"marking presets: skipped '{file}': {e.Message}");
                }
            }
            _presets.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            if (!report) return false;
            _unreadablePresets = unreadable;
            if (tell) ShowMessage(kMessagePresetUnreadable);
            return tell;
        }

        /// <summary>"Save as preset": stores what Copy would take from the selected junction or
        /// road, under <paramref name="typed"/>. A name that is empty, too long or has a
        /// character a file name cannot hold is refused, and so is the name of a preset of the
        /// other kind (a road's for a junction, a junction's for a road); a name that is taken
        /// by one of this kind needs a second click within <see cref="kPasteConfirmSeconds"/>
        /// before its preset is replaced.</summary>
        public void SaveMarkingPreset(string typed)
        {
            if (!OwnerSelected) return;
            bool road = RoadSelected;
            if (!MarkingPresetFile.TryCleanName(typed, out string name))
            {
                ShowMessage(kMessagePresetBadName);
                return;
            }
            var copied = MarkingClipboardUtils.Copy(EntityManager, _selectedNode);
            if (copied == null)
            {
                ShowMessage(road ? kMessagePresetNothingRoad : kMessagePresetNothing);
                return;
            }
            // A preset of the other kind is not in this panel's list: its name is refused, so
            // nothing is replaced that the player cannot see here.
            var existing = FindPreset(name);
            if (existing != null && existing.markings.isRoad != road)
            {
                _presetSaveArmedName = null;
                ShowMessage(road ? kMessagePresetOtherKindRoad : kMessagePresetOtherKind);
                return;
            }
            string path = MarkingPresetFile.PathFor(name);
            try
            {
                // A file of that name that could not be read is not in the list, and is replaced too.
                bool taken = existing != null || File.Exists(path);
                if (taken && !string.Equals(PresetSaveArmed, name, StringComparison.OrdinalIgnoreCase))
                {
                    _presetSaveArmedName = name;
                    _presetSaveArmedNode = _selectedNode;
                    _presetSaveArmedUntil = UnityEngine.Time.realtimeSinceStartup + kPasteConfirmSeconds;
                    ShowMessage(kMessagePresetReplaceConfirm);
                    return;
                }
                MarkingPresetFile.Write(path, copied);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Warn($"marking presets: '{path}' could not be written: {e.Message}");
                ShowMessage(kMessagePresetFileFailed);
                return;
            }
            LoadPresets(report: false);
            PresetSavedTick++;
            ShowMessage(kMessagePresetSaved);
            log.Debug($"tool: saved the markings of {(road ? "road" : "node")} #{_selectedNode.Index} as preset '{name}'");
        }

        /// <summary>A click on a preset in the panel: pastes it on the selected junction or
        /// road, as Paste pastes the copy (<see cref="PasteFrom"/>).</summary>
        public void ApplyMarkingPreset(string name)
        {
            if (!OwnerSelected) return;
            var preset = FindPreset(name);
            // The panel lists only the presets of the selection's kind.
            if (preset == null || preset.markings.isRoad != RoadSelected) return;
            PasteFrom(preset.markings, preset.name);
        }

        /// <summary>Gives a preset another name. Refused like a save for a bad name; a name
        /// another preset or file has is refused too, never replaced.</summary>
        public void RenameMarkingPreset(string from, string typed)
        {
            var preset = FindPreset(from);
            if (preset == null) return;
            if (!MarkingPresetFile.TryCleanName(typed, out string name))
            {
                ShowMessage(kMessagePresetBadName);
                return;
            }
            if (name == preset.name) return;
            string source = MarkingPresetFile.PathFor(preset.name);
            string target = MarkingPresetFile.PathFor(name);
            // Another spelling of the same name (capitals) is the same file to the file system,
            // and not a name that is taken.
            bool sameFile = string.Equals(name, preset.name, StringComparison.OrdinalIgnoreCase);
            try
            {
                if (!sameFile && (FindPreset(name) != null || File.Exists(target)))
                {
                    ShowMessage(kMessagePresetNameTaken);
                    return;
                }
                File.Move(source, target);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Warn($"marking presets: '{source}' could not be renamed to '{target}': {e.Message}");
                ShowMessage(kMessagePresetFileFailed);
            }
            LoadPresets(report: false);
        }

        /// <summary>Deletes a preset's file. The panel asks for the second click.</summary>
        public void DeleteMarkingPreset(string name)
        {
            var preset = FindPreset(name);
            if (preset == null) return;
            string path = MarkingPresetFile.PathFor(preset.name);
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Warn($"marking presets: '{path}' could not be deleted: {e.Message}");
                ShowMessage(kMessagePresetFileFailed);
            }
            LoadPresets(report: false);
        }
    }
}
