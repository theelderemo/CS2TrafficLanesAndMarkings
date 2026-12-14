using System.Collections.Generic;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The marking panel's named templates: the settings of a line or of a fill saved under a
    // name, kept in one file and shared by all cities. The file, the list and the templates
    // picked for the next line and fill live in MarkingNodeToolSystem
    // (MarkingNodeToolSystem.Templates.cs); this passes the buttons on, publishes the lists,
    // and applies a template to an existing line or fill.
    public partial class TLMUISystem
    {
        private void CreateMarkingTemplateBindings()
        {
            CreateTrigger<int, string>("SaveLineTemplate", OnSaveLineTemplate);
            CreateTrigger<int, string>("SaveFillTemplate", OnSaveFillTemplate);
            CreateTrigger<string>("PickLineTemplate", name => _tool.PickLineTemplate(name));
            CreateTrigger<string>("PickFillTemplate", name => _tool.PickFillTemplate(name));
            CreateTrigger<int, string>("ApplyLineTemplate", OnApplyLineTemplate);
            CreateTrigger<int, string>("ApplyFillTemplate", OnApplyFillTemplate);
            CreateTrigger<bool, string, string>("RenameMarkingTemplate", (fill, from, to) => _tool.RenameMarkingTemplate(fill, from, to));
            CreateTrigger<bool, string>("DeleteMarkingTemplate", (fill, name) => _tool.DeleteMarkingTemplate(fill, name));
        }

        private void HashMarkingTemplates(ref Fnv1a h, bool isActive)
        {
            h.Add(isActive);
            if (!isActive) return;
            h.Add(_tool.TemplatesTick);
            h.Add(_tool.TemplateSavedTick);
            HashText(ref h, _tool.CurrentLineTemplate);
            HashText(ref h, _tool.CurrentFillTemplate);
            // Ends on its own after a few seconds, like a preset save's second click.
            HashText(ref h, _tool.TemplateSaveArmed);
            h.Add(_tool.TemplateSaveArmedFill);
        }

        private void FillMarkingTemplates(PanelStateVM vm, bool isActive)
        {
            if (!isActive) return;
            var lines = new List<LineTemplateVM>();
            var fills = new List<FillTemplateVM>();
            var templates = _tool.Templates;
            for (int i = 0; i < templates.Count; i++)
            {
                MarkingTemplate template = templates[i];
                if (template.isFill)
                {
                    fills.Add(new FillTemplateVM
                    {
                        name = template.name,
                        styleId = template.styleId,
                        fillKind = (int)template.fillKind,
                        fillAngle = (int)math.round(template.fillAngleDeg),
                        fillSpacing = template.fillSpacingM,
                        fillLineStyle = template.fillLineStyle,
                    });
                }
                else
                {
                    lines.Add(new LineTemplateVM
                    {
                        name = template.name,
                        style = template.style,
                        // Percent, as LineVM.curv.
                        curv = (int)math.round(math.saturate(template.curvature / MarkingCurveBuilder.kMaxPullFactor) * 100f),
                    });
                }
            }
            vm.lineTemplates = lines.ToArray();
            vm.fillTemplates = fills.ToArray();
            vm.lineTemplate = _tool.CurrentLineTemplate;
            vm.fillTemplate = _tool.CurrentFillTemplate;
            vm.templateSaveArmed = _tool.TemplateSaveArmed;
            vm.templateSaveArmedFill = _tool.TemplateSaveArmedFill;
            vm.templateSavedTick = _tool.TemplateSavedTick;
        }

        /// <summary>"Save as template" on a line's row: the line's style and curvature.</summary>
        private void OnSaveLineTemplate(int lineIndex, string name)
        {
            if (!TryGetSelectedBuffer<MarkingLine>("SaveLineTemplate", out _, out var lines) || !IsInRange(lines, lineIndex)) return;
            _tool.SaveLineTemplate(name, lines[lineIndex]);
        }

        /// <summary>"Save as template" on a fill's row: the fill's settings.</summary>
        private void OnSaveFillTemplate(int areaIndex, string name)
        {
            if (!TryGetSelectedBuffer<MarkingArea>("SaveFillTemplate", out _, out var areas) || !IsInRange(areas, areaIndex)) return;
            _tool.SaveFillTemplate(name, areas[areaIndex]);
        }

        /// <summary>A template picked in a line's row: the line gets its style, as from the
        /// row's style list (<see cref="OnSetLineStyle"/>), and its curvature.</summary>
        private void OnApplyLineTemplate(int lineIndex, string name)
        {
            MarkingTemplate template = _tool.FindTemplate(false, name);
            if (template == null) return;
            if (!TryGetSelectedBuffer<MarkingLine>("ApplyLineTemplate", out var node, out var lines) || !IsInRange(lines, lineIndex)) return;

            // Restyles the line's parts, resets the topology hash and marks the node updated;
            // the curvature then goes with the same rebuild.
            OnSetLineStyle(lineIndex, template.style);
            lines = EntityManager.GetBuffer<MarkingLine>(node);
            var line = lines[lineIndex];
            line.curvature = template.curvature;
            lines[lineIndex] = line;
            log.Debug($"UI: line#{lineIndex} on node#{node.Index} from template '{template.name}' (curvature {template.curvature:0.###})");
        }

        /// <summary>A template picked in a fill's row: the fill gets its style and kind, and
        /// for stripes, grid and chevron its line style, angle and spacing.</summary>
        private void OnApplyFillTemplate(int areaIndex, string name)
        {
            MarkingTemplate template = _tool.FindTemplate(true, name);
            if (template == null) return;
            EditAreaFill("ApplyFillTemplate", areaIndex, a =>
            {
                a.styleId = template.styleId;
                a.fillKind = template.fillKind;
                if (template.IsLineFill)
                {
                    a.fillLineStyle = template.fillLineStyle;
                    a.fillAngleDeg = template.fillAngleDeg;
                    a.fillSpacingM = template.fillSpacingM;
                }
                return a;
            });
        }
    }
}
