using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // What every TLM tool shares on screen besides the tool box itself:
    //   - world icons: tools hand over icons anchored to world positions
    //     (TLMToolSystemBase.CollectIcons); this projects them to the screen and publishes
    //     them, and hooks/worldIcons.ts draws them;
    //   - the hints panel: the active tool's hint key and its transient message;
    //   - the options the UI needs from the settings (hints shown, overlay opacity).
    public partial class TLMUISystem
    {
        // Icons this far outside the screen edge are dropped, in pixels.
        private const float kIconScreenMargin = 60f;

        private ValueBindingHelper<WorldIconVM[]> _worldIcons;
        private ValueBindingHelper<ToolHintVM> _toolHint;
        private ValueBindingHelper<UiOptionsVM> _uiOptions;
        private ulong _lastIconsHash;
        private ulong _lastOptionsHash;
        private string _lastHintTool, _lastHintKey, _lastHintMessage;
        private readonly List<WorldIcon> _iconScratch = new List<WorldIcon>();
        private readonly List<WorldIconVM> _iconVMScratch = new List<WorldIconVM>();
        // Whether the tool box is open, reported by the UI; persistent overlays follow it.
        private bool _toolboxOpen;

        /// <summary>Whether the tool box is open. Overlays that are not world icons (the lane
        /// connector curves) read it for their persistent pass.</summary>
        public bool ToolboxOpen => _toolboxOpen;

        private void CreateOverlayBindings()
        {
            _worldIcons = CreateBinding("GetWorldIcons", Array.Empty<WorldIconVM>());
            _toolHint = CreateBinding("GetToolHint", new ToolHintVM());
            _uiOptions = CreateBinding("GetUiOptions", BuildUiOptions());
            CreateTrigger<bool>("SetToolboxOpen", open => _toolboxOpen = open);
            CreateTrigger<bool>("SetHintsVisible", OnSetHintsVisible);
            CreateTrigger<bool>("SetToolboxLocked", OnSetToolboxLocked);
        }

        private void OnSetHintsVisible(bool visible)
        {
            if (Mod.Settings == null) return;
            Mod.Settings.HintsVisible = visible;
            Mod.Settings.Apply();
        }

        private void OnSetToolboxLocked(bool locked)
        {
            if (Mod.Settings == null) return;
            Mod.Settings.ToolboxLocked = locked;
            Mod.Settings.Apply();
        }

        private static UiOptionsVM BuildUiOptions()
        {
            var settings = Mod.Settings;
            return new UiOptionsVM
            {
                hintsVisible = settings == null || settings.HintsVisible,
                toolboxLocked = settings != null && settings.ToolboxLocked,
                overlayOpacity = settings == null ? 1f : math.clamp(settings.OverlayOpacity / 100f, 0.1f, 1f),
            };
        }

        /// <summary>Settings can change from the options page at any time, so the options are
        /// compared every frame and pushed on change.</summary>
        private void RefreshUiOptions()
        {
            var vm = BuildUiOptions();
            var h = Fnv1a.Create();
            h.Add(vm.hintsVisible);
            h.Add(vm.toolboxLocked);
            h.Add(vm.overlayOpacity);
            if (h.Value == _lastOptionsHash) return;
            _lastOptionsHash = h.Value;
            _uiOptions.Value = vm;
        }

        private void RefreshToolHint()
        {
            string tool = "", hint = "", message = "";
            if (_toolSystem.activeTool is TLMToolSystemBase active)
            {
                tool = active.ToolKey ?? "";
                hint = active.HintKey ?? "";
                message = active.MessageKey ?? "";
            }
            if (tool == _lastHintTool && hint == _lastHintKey && message == _lastHintMessage) return;
            _lastHintTool = tool;
            _lastHintKey = hint;
            _lastHintMessage = message;
            _toolHint.Value = new ToolHintVM { tool = tool, hint = hint, message = message };
        }

        /// <summary>Collects the icons of the active tool (full detail) and, while the tool
        /// box is open, the persistent icons of the others; projects them and pushes the
        /// result when it differs from the last push.</summary>
        private void RefreshWorldIcons()
        {
            var cam = Camera.main;
            var tools = TLMToolSystemBase.Tools;
            _iconVMScratch.Clear();
            var hash = Fnv1a.Create();

            if (cam != null)
            {
                float3 cameraPosition = cam.transform.position;
                int screenW = Screen.width;
                int screenH = Screen.height; // Unity screen Y is bottom-up, CSS is top-down
                for (int t = 0; t < tools.Count; t++)
                {
                    var tool = tools[t];
                    bool active = tool.IsActive;
                    if (!active && !_toolboxOpen) continue;

                    _iconScratch.Clear();
                    tool.CollectIcons(active ? OverlayLevel.Active : OverlayLevel.Persistent, cameraPosition, _iconScratch);
                    for (int i = 0; i < _iconScratch.Count; i++)
                    {
                        var icon = _iconScratch[i];
                        if (icon.kind == WorldIconKind.None) continue;
                        var screen = cam.WorldToScreenPoint(icon.position);
                        if (screen.z <= 0f) continue; // behind the camera
                        if (screen.x < -kIconScreenMargin || screen.x > screenW + kIconScreenMargin
                            || screen.y < -kIconScreenMargin || screen.y > screenH + kIconScreenMargin) continue;

                        float x = screen.x;
                        float y = screenH - screen.y;
                        float scale = WorldIconMetrics.Scale(screen.z);
                        _iconVMScratch.Add(new WorldIconVM
                        {
                            source = t,
                            id = icon.id,
                            highlight = icon.highlight,
                            kind = (int)icon.kind,
                            label = icon.label ?? "",
                            x = x,
                            y = y,
                            scale = scale,
                        });
                        hash.Add(t);
                        hash.Add(icon.id);
                        hash.Add(icon.highlight);
                        hash.Add((int)icon.kind);
                        if (icon.label != null)
                        {
                            for (int c = 0; c < icon.label.Length; c++) hash.Add((int)icon.label[c]);
                        }
                        // Quantised so sub-pixel camera jitter does not force pushes.
                        hash.Add((int)math.round(x * 4f));
                        hash.Add((int)math.round(y * 4f));
                        hash.Add((int)math.round(scale * 100f));
                    }
                }
            }

            if (hash.Value == _lastIconsHash) return;
            _lastIconsHash = hash.Value;
            _worldIcons.Value = _iconVMScratch.Count == 0 ? Array.Empty<WorldIconVM>() : _iconVMScratch.ToArray();
        }
    }
}
