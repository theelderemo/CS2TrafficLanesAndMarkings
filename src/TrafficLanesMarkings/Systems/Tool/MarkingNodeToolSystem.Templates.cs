using System;
using System.Collections.Generic;
using System.IO;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    // Named templates: the settings of a line (style and curvature) or of a fill (style and
    // kind; for stripes, grid and chevron also line style, angle and spacing) saved under a
    // name, all in one file (MarkingTemplateFile), shared by all cities. Saving, renaming and
    // deleting follow the named presets (the Presets part). A picked template gives its
    // settings to the next line or fill drawn, until a plain style is picked; applying one to
    // an existing line or fill is done by TLMUISystem, which edits the buffers.
    public partial class MarkingNodeToolSystem
    {
        // Message keys; each needs an entry in MESSAGES in the UI's mods/toolbar.tsx.
        public const string kMessageTemplateSaved = "markings.templateSaved";
        public const string kMessageTemplateBadName = "markings.templateBadName";
        public const string kMessageTemplateReplaceConfirm = "markings.templateReplaceConfirm";
        public const string kMessageTemplateNameTaken = "markings.templateNameTaken";
        public const string kMessageTemplateFileFailed = "markings.templateFileFailed";
        public const string kMessageTemplateUnreadable = "markings.templateUnreadable";

        // The templates of the file, line and fill, by name.
        private readonly List<MarkingTemplate> _templates = new List<MarkingTemplate>();
        // The file is there but could not be read: there are no templates then, and the file
        // is never written over, so nothing in it is lost.
        private bool _templatesUnreadable;
        // When the unreadable file was last written, as of the report: it is reported once,
        // and again only after it has changed (as the presets' files, _unreadablePresets).
        private DateTime? _templatesReported;

        // The templates picked for the next line and the next fill, or null. A picked line
        // template sets _currentStyle too, a picked fill template _currentAreaStyle.
        private MarkingTemplate _lineTemplate;
        private MarkingTemplate _fillTemplate;

        // A save under a name that is taken, waiting for its second click.
        private string _templateSaveArmedName;
        private bool _templateSaveArmedFill;
        private float _templateSaveArmedUntil;

        /// <summary>Goes up when the list of templates changes.</summary>
        public int TemplatesTick { get; private set; }
        /// <summary>Goes up when a template was saved; the panel then empties its name boxes.</summary>
        public int TemplateSavedTick { get; private set; }

        public IReadOnlyList<MarkingTemplate> Templates => _templates;

        /// <summary>The template the next line takes its settings from, or an empty string.</summary>
        public string CurrentLineTemplate => _lineTemplate != null ? _lineTemplate.name : "";
        /// <summary>The template the next fill takes its settings from, or an empty string.</summary>
        public string CurrentFillTemplate => _fillTemplate != null ? _fillTemplate.name : "";

        /// <summary>The name a save waits to replace, or an empty string;
        /// <see cref="TemplateSaveArmedFill"/> says whether it is a fill template's.</summary>
        public string TemplateSaveArmed
            => _templateSaveArmedName != null && UnityEngine.Time.realtimeSinceStartup < _templateSaveArmedUntil ? _templateSaveArmedName : "";
        public bool TemplateSaveArmedFill => _templateSaveArmedFill;

        public MarkingTemplate FindTemplate(bool fill, string name)
        {
            int index = MarkingTemplateFile.IndexOf(_templates, fill, name ?? "");
            return index >= 0 ? _templates[index] : null;
        }

        private void SortTemplates()
            => _templates.Sort((a, b) => a.isFill != b.isFill ? a.isFill.CompareTo(b.isFill) : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads the template file again. A file that cannot be read leaves no
        /// templates. With <paramref name="report"/> (when the tool opens) such a file is
        /// logged and one message is shown, once until the file changes; <paramref name="hold"/>
        /// keeps that for the next time the tool opens, when another message was just shown.</summary>
        private void LoadTemplates(bool report, bool hold = false)
        {
            string lineName = _lineTemplate?.name;
            string fillName = _fillTemplate?.name;
            _templates.Clear();
            TemplatesTick++;
            _templateSaveArmedName = null;
            _templatesUnreadable = false;

            string path = MarkingTemplateFile.FilePath;
            try
            {
                if (File.Exists(path)) _templates.AddRange(MarkingTemplateFile.Read(path));
                if (report) _templatesReported = null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                _templatesUnreadable = true;
                if (report && !hold)
                {
                    DateTime written = WrittenAt(path);
                    if (_templatesReported != written)
                    {
                        _templatesReported = written;
                        log.Warn($"marking templates: skipped '{path}': {e.Message}");
                        ShowMessage(kMessageTemplateUnreadable);
                    }
                }
            }
            SortTemplates();

            // The picked templates, by name: the file may have been changed outside the game.
            _lineTemplate = lineName != null ? FindTemplate(false, lineName) : null;
            _fillTemplate = fillName != null ? FindTemplate(true, fillName) : null;
            if (_lineTemplate != null) UseLineTemplate(_lineTemplate);
            if (_fillTemplate != null) UseFillTemplate(_fillTemplate);
        }

        private void UseLineTemplate(MarkingTemplate template)
        {
            _currentStyle = (MarkingStyle)template.style;
            _lineTemplate = template;
        }

        private void UseFillTemplate(MarkingTemplate template)
        {
            // Checks the style as a pick in the panel does, and drops the picked template.
            SetCurrentAreaStyle(template.styleId);
            _fillTemplate = template;
        }

        /// <summary>A template picked in the "next line" list: the next lines drawn get its
        /// style and its curvature, until a plain style is picked.</summary>
        public void PickLineTemplate(string name)
        {
            var template = FindTemplate(false, name);
            if (template == null) return;
            UseLineTemplate(template);
            log.Debug($"tool: next lines from template '{template.name}' (style {_currentStyle}, curvature {template.curvature:0.###})");
        }

        /// <summary>A template picked in the "next fill" list: the next fills drawn get its
        /// settings, until a plain fill style is picked.</summary>
        public void PickFillTemplate(string name)
        {
            var template = FindTemplate(true, name);
            if (template == null) return;
            UseFillTemplate(template);
            log.Debug($"tool: next fills from template '{template.name}' (style {template.styleId}, kind {template.fillKind})");
        }

        /// <summary>"Save as template" on a line's row: keeps the line's style and curvature
        /// under <paramref name="typed"/>.</summary>
        public void SaveLineTemplate(string typed, MarkingLine line)
            => SaveTemplate(typed, new MarkingTemplate { style = line.style, curvature = line.curvature });

        /// <summary>"Save as template" on a fill's row: keeps the fill's style and kind, and
        /// for stripes, grid and chevron its line style, angle and spacing.</summary>
        public void SaveFillTemplate(string typed, MarkingArea area)
        {
            var template = new MarkingTemplate
            {
                isFill = true,
                styleId = area.styleId,
                // A kind this version does not know is drawn as a surface.
                fillKind = area.fillKind <= MarkingFillKind.Chevron ? area.fillKind : MarkingFillKind.Surface,
            };
            if (template.IsLineFill)
            {
                template.fillLineStyle = area.fillLineStyle;
                template.fillAngleDeg = area.fillAngleDeg;
                template.fillSpacingM = area.fillSpacingM;
            }
            SaveTemplate(typed, template);
        }

        /// <summary>Stores a template under <paramref name="typed"/>. A name the preset rules
        /// refuse is refused; a name that is taken by a template of the same kind (line or
        /// fill) needs a second click within <see cref="kPasteConfirmSeconds"/> before that
        /// template is replaced.</summary>
        private void SaveTemplate(string typed, MarkingTemplate template)
        {
            if (!MarkingPresetFile.TryCleanName(typed, out string name))
            {
                ShowMessage(kMessageTemplateBadName);
                return;
            }
            // A file that could not be read is left as it is. It may have been put right since.
            if (_templatesUnreadable) LoadTemplates(report: false);
            if (_templatesUnreadable)
            {
                ShowMessage(kMessageTemplateUnreadable);
                return;
            }
            template.name = name;
            var existing = FindTemplate(template.isFill, name);
            if (existing != null
                && !(_templateSaveArmedFill == template.isFill && string.Equals(TemplateSaveArmed, name, StringComparison.OrdinalIgnoreCase)))
            {
                _templateSaveArmedName = name;
                _templateSaveArmedFill = template.isFill;
                _templateSaveArmedUntil = UnityEngine.Time.realtimeSinceStartup + kPasteConfirmSeconds;
                ShowMessage(kMessageTemplateReplaceConfirm);
                return;
            }
            var next = new List<MarkingTemplate>(_templates);
            if (existing != null) next[next.IndexOf(existing)] = template;
            else next.Add(template);
            if (!WriteTemplates(next, existing, template)) return;
            TemplateSavedTick++;
            ShowMessage(kMessageTemplateSaved);
            log.Debug($"tool: saved {(template.isFill ? "fill" : "line")} template '{name}'");
        }

        /// <summary>Writes <paramref name="next"/> as the new list of templates and, when that
        /// worked, makes it the list. <paramref name="from"/> is the template that was replaced,
        /// renamed or deleted, <paramref name="to"/> what stands in its place (null for a
        /// deleted one): a pick of the one moves to the other. False, with a message, when the
        /// file could not be written; the list is then as it was.</summary>
        private bool WriteTemplates(List<MarkingTemplate> next, MarkingTemplate from, MarkingTemplate to)
        {
            string path = MarkingTemplateFile.FilePath;
            try
            {
                MarkingTemplateFile.Write(path, next);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Warn($"marking templates: '{path}' could not be written: {e.Message}");
                ShowMessage(kMessageTemplateFileFailed);
                return false;
            }
            _templates.Clear();
            _templates.AddRange(next);
            SortTemplates();
            TemplatesTick++;
            _templateSaveArmedName = null;
            if (from != null && _lineTemplate == from)
            {
                _lineTemplate = null;
                if (to != null) UseLineTemplate(to);
            }
            if (from != null && _fillTemplate == from)
            {
                _fillTemplate = null;
                if (to != null) UseFillTemplate(to);
            }
            return true;
        }

        /// <summary>Gives a template another name. Refused like a save for a bad name; a name
        /// another template of the same kind has is refused too, never replaced.</summary>
        public void RenameMarkingTemplate(bool fill, string from, string typed)
        {
            var template = FindTemplate(fill, from);
            if (template == null) return;
            if (!MarkingPresetFile.TryCleanName(typed, out string name))
            {
                ShowMessage(kMessageTemplateBadName);
                return;
            }
            if (name == template.name) return;
            // Another spelling of the same name (capitals) is this template, not a name that is taken.
            var other = FindTemplate(fill, name);
            if (other != null && other != template)
            {
                ShowMessage(kMessageTemplateNameTaken);
                return;
            }
            var renamed = template.Renamed(name);
            var next = new List<MarkingTemplate>(_templates);
            next[next.IndexOf(template)] = renamed;
            WriteTemplates(next, template, renamed);
        }

        /// <summary>Deletes a template. The panel asks for the second click.</summary>
        public void DeleteMarkingTemplate(bool fill, string name)
        {
            var template = FindTemplate(fill, name);
            if (template == null) return;
            var next = new List<MarkingTemplate>(_templates);
            next.Remove(template);
            WriteTemplates(next, template, null);
        }
    }
}
