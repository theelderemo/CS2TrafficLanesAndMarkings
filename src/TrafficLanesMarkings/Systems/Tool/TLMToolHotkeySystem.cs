using System.Collections.Generic;
using Colossal.Logging;
using Game;
using Game.Input;
using Unity.Entities;
using TrafficLanesMarkings.Systems.City;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Toggles TLM tools. It polls the toggle hotkey of every registered tool
    /// (<see cref="TLMToolSystemBase.ToggleActionName"/>, rebindable in the mod settings) and
    /// carries out the toggles requested by the toolbar and the settings page. A tool whose
    /// feature is switched off for the city (CityFeatures) does not react to either, and is
    /// closed if it was open when the switch was flipped.
    ///
    /// It also polls the tool box key (<see cref="TLMSetting.ToggleToolbox"/>) and counts its
    /// presses in <see cref="ToolboxToggleTick"/>; the UI opens or closes the box when the
    /// count changes.
    /// </summary>
    public partial class TLMToolHotkeySystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private struct ToggleHotkey
        {
            public TLMToolSystemBase tool;
            public ProxyAction action;
        }

        // Rebuilt whenever the tool registry changes size, so the order in which the tool
        // systems and this one are created does not matter.
        private readonly List<ToggleHotkey> _hotkeys = new List<ToggleHotkey>();
        private int _resolvedToolCount = -1;
        private readonly List<string> _pendingToggles = new List<string>();

        // The tool box key. Its presses are only counted: whether the box is open is React
        // state (toolbar.tsx), which flips when the count changes. Starts at 1 so React can
        // tell the first value it receives from its 0 placeholder (see ToolbarVM.toolboxTick).
        private ProxyAction _toolboxAction;

        /// <summary>How often the tool box key has been pressed, plus one.</summary>
        public int ToolboxToggleTick { get; private set; } = 1;

        /// <summary>Asks for the tool with this <see cref="TLMToolSystemBase.ToolKey"/> to be
        /// toggled. The toggle happens on this system's next update: UI triggers and settings
        /// setters run outside the frame phase where activeTool can be switched.</summary>
        public static void RequestToggle(string toolKey)
        {
            var system = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TLMToolHotkeySystem>();
            if (system == null) { log.Warn($"TLMToolHotkeySystem not found — cannot toggle '{toolKey}'"); return; }
            system._pendingToggles.Add(toolKey);
        }

        protected override void OnDestroy()
        {
            SetHotkeysEnabled(false);
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            var tools = TLMToolSystemBase.Tools;
            if (tools.Count != _resolvedToolCount) ResolveHotkeys(tools);

            if (_toolboxAction != null && _toolboxAction.WasPerformedThisFrame()) ToolboxToggleTick++;

            for (int i = 0; i < tools.Count; i++)
            {
                if (!tools[i].IsActive || CityFeatures.IsToolAvailable(tools[i].ToolKey)) continue;
                _pendingToggles.Clear();
                tools[i].Toggle("feature switched off");
                return;
            }

            // At most one toggle per frame: a hotkey and a button in the same frame would
            // otherwise cancel each other out.
            TLMToolSystemBase target = null;
            string source = null;
            for (int i = 0; i < _hotkeys.Count && target == null; i++)
            {
                if (_hotkeys[i].action.WasPerformedThisFrame() && CityFeatures.IsToolAvailable(_hotkeys[i].tool.ToolKey))
                {
                    target = _hotkeys[i].tool;
                    source = "hotkey";
                }
            }
            if (_pendingToggles.Count > 0)
            {
                if (target == null)
                {
                    string key = _pendingToggles[_pendingToggles.Count - 1];
                    target = FindTool(tools, key);
                    source = "button";
                    if (target == null) log.Warn($"toggle requested for unknown tool '{key}'");
                    else if (!CityFeatures.IsToolAvailable(key)) target = null;
                }
                _pendingToggles.Clear();
            }
            target?.Toggle(source);
        }

        private static TLMToolSystemBase FindTool(IReadOnlyList<TLMToolSystemBase> tools, string key)
        {
            for (int i = 0; i < tools.Count; i++)
            {
                if (tools[i].ToolKey == key) return tools[i];
            }
            return null;
        }

        /// <summary>The ProxyAction references are stable for the session and follow rebinds
        /// made in the settings UI, so resolving them once per registry change is enough.</summary>
        private void ResolveHotkeys(IReadOnlyList<TLMToolSystemBase> tools)
        {
            SetHotkeysEnabled(false);
            _hotkeys.Clear();
            _resolvedToolCount = tools.Count;
            if (Mod.Settings == null)
            {
                log.Warn("TLMToolHotkeySystem: settings not initialised, tool hotkeys will not work");
                return;
            }
            _toolboxAction = Mod.Settings.GetAction(TLMSetting.ToggleToolbox);
            if (_toolboxAction == null) log.Warn($"TLMToolHotkeySystem: GetAction('{TLMSetting.ToggleToolbox}') returned null, the tool box has no hotkey");
            for (int i = 0; i < tools.Count; i++)
            {
                string actionName = tools[i].ToggleActionName;
                if (actionName == null) continue;
                ProxyAction action = Mod.Settings.GetAction(actionName);
                if (action == null)
                {
                    log.Warn($"TLMToolHotkeySystem: GetAction('{actionName}') returned null, tool '{tools[i].ToolKey}' has no hotkey");
                    continue;
                }
                _hotkeys.Add(new ToggleHotkey { tool = tools[i], action = action });
                log.Info($"TLMToolHotkeySystem: action '{actionName}' toggles tool '{tools[i].ToolKey}'");
            }
            SetHotkeysEnabled(true);
        }

        private void SetHotkeysEnabled(bool enabled)
        {
            if (_toolboxAction != null) _toolboxAction.shouldBeEnabled = enabled;
            for (int i = 0; i < _hotkeys.Count; i++)
                _hotkeys[i].action.shouldBeEnabled = enabled;
        }
    }
}
