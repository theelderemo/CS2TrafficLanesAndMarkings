using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // Toolbar and tool box. The toolbar binding lists the registered TLM tools
    // (TLMToolSystemBase.Tools) in registry order; React draws one main button in the game's
    // top-left row, and that button opens the tool box: a floating window with one button per
    // tool. Where the player dragged the box and how they sized it is kept in the settings.
    // A tool whose feature is switched off for the city (CityFeatures) is left out of the list.
    // The binding also carries the press count of the tool box key (TLMToolHotkeySystem), so
    // the key opens and closes the box like the main button does.
    public partial class TLMUISystem
    {
        private ValueBindingHelper<ToolbarVM> _toolbar;
        private ValueBindingHelper<ToolboxLayoutVM> _toolboxLayout;
        private ulong _lastToolbarHash;
        private TLMToolHotkeySystem _hotkeySystem;

        private void CreateToolbarBindings()
        {
            _hotkeySystem = World.GetOrCreateSystemManaged<TLMToolHotkeySystem>();
            _toolbar = CreateBinding("GetToolbar", new ToolbarVM());
            _toolboxLayout = CreateBinding("GetToolboxLayout", ParseToolboxLayout(Mod.Settings?.ToolboxLayout));
            // Tool box buttons and the marking panel's close button: toggles the tool with
            // that key.
            CreateTrigger<string>("ToggleTool", OnToggleTool);
            // Sent once when a drag or resize of the tool box ends.
            CreateTrigger<int, int, int, int>("SetToolboxLayout", OnSetToolboxLayout);
        }

        private void OnToggleTool(string toolKey)
        {
            TLMToolHotkeySystem.RequestToggle(toolKey);
        }

        /// <summary>Stores the tool box rectangle in UI pixels. Width and height 0 mean "fit
        /// the content". Apply(), not ApplyAndSave(), for the reason given at the pinned
        /// styles in TLMUISystem.Commands.cs.</summary>
        private void OnSetToolboxLayout(int x, int y, int width, int height)
        {
            var vm = new ToolboxLayoutVM
            {
                x = System.Math.Max(0, x),
                y = System.Math.Max(0, y),
                w = System.Math.Max(0, width),
                h = System.Math.Max(0, height),
            };
            if (Mod.Settings != null)
            {
                Mod.Settings.ToolboxLayout = $"{vm.x},{vm.y},{vm.w},{vm.h}";
                Mod.Settings.Apply();
            }
            _toolboxLayout.Value = vm;
        }

        /// <summary>"x,y,w,h", or the default layout (x = -1: never placed) for anything
        /// else.</summary>
        private static ToolboxLayoutVM ParseToolboxLayout(string value)
        {
            var vm = new ToolboxLayoutVM();
            if (string.IsNullOrEmpty(value)) return vm;
            var parts = value.Split(',');
            if (parts.Length != 4) return vm;
            if (!int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y)
                || !int.TryParse(parts[2], out int w) || !int.TryParse(parts[3], out int h)) return vm;
            if (x < 0 || y < 0 || w < 0 || h < 0) return vm;
            vm.x = x;
            vm.y = y;
            vm.w = w;
            vm.h = h;
            return vm;
        }

        /// <summary>Pushes a new <see cref="ToolbarVM"/> only when the tool list, the active
        /// tool or the tool box key's press count changed.</summary>
        private void RefreshToolbar()
        {
            var tools = TLMToolSystemBase.Tools;
            var h = Fnv1a.Create();
            h.Add(tools.Count);
            h.Add(_hotkeySystem.ToolboxToggleTick);
            int shown = 0;
            for (int i = 0; i < tools.Count; i++)
            {
                bool available = CityFeatures.IsToolAvailable(tools[i].ToolKey);
                h.Add(tools[i].IsActive);
                h.Add(available);
                if (available) shown++;
            }
            if (h.Value == _lastToolbarHash) return;
            _lastToolbarHash = h.Value;

            var vm = new ToolbarVM { tools = new ToolButtonVM[shown], toolboxTick = _hotkeySystem.ToolboxToggleTick };
            int next = 0;
            for (int i = 0; i < tools.Count; i++)
            {
                if (CityFeatures.IsToolAvailable(tools[i].ToolKey))
                    vm.tools[next++] = new ToolButtonVM { key = tools[i].ToolKey, active = tools[i].IsActive };
            }
            _toolbar.Value = vm;
        }
    }
}
