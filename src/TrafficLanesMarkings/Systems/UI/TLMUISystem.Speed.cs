using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The Speed Limits window (mods/speed-palette.tsx): which speed is picked, road, lane or
    // road type mode, km/h or mph, the underground view, and where the player dragged the
    // window. The state lives in SpeedLimitToolSystem; this publishes it and passes on what the
    // player clicks. The window position is kept in the settings like the tool box's.
    public partial class TLMUISystem
    {
        private ValueBindingHelper<SpeedPaletteVM> _speedPalette;
        private ValueBindingHelper<ToolboxLayoutVM> _speedPaletteLayout;
        private ulong _lastSpeedHash;
        private SpeedLimitToolSystem _speedTool;

        private void CreateSpeedBindings()
        {
            _speedPalette = CreateBinding("GetSpeedPalette", new SpeedPaletteVM());
            _speedPaletteLayout = CreateBinding("GetSpeedPaletteLayout", ParseSpeedPaletteLayout(Mod.Settings?.SpeedPaletteLayout));
            CreateTrigger<int>("SetSpeedPick", value => SpeedTool()?.SetPick(value));
            CreateTrigger<bool>("SetSpeedLaneMode", laneMode => SpeedTool()?.SetLaneMode(laneMode));
            CreateTrigger<bool>("SetSpeedTypeMode", typeMode => SpeedTool()?.SetTypeMode(typeMode));
            CreateTrigger<bool>("SetSpeedUnit", mph => SpeedTool()?.SetMph(mph));
            CreateTrigger<bool>("SetSpeedUnderground", underground => SpeedTool()?.SetUnderground(underground));
            // Sent once when a drag of the window ends.
            CreateTrigger<int, int>("SetSpeedPaletteLayout", OnSetSpeedPaletteLayout);
        }

        /// <summary>Null when the tool is not registered (UseVanillaLaneSystem).</summary>
        private SpeedLimitToolSystem SpeedTool()
        {
            if (_speedTool == null) _speedTool = World.GetExistingSystemManaged<SpeedLimitToolSystem>();
            return _speedTool;
        }

        /// <summary>Stores the window position in UI pixels. Apply(), not ApplyAndSave(), for
        /// the reason given at the pinned styles in TLMUISystem.Commands.cs.</summary>
        private void OnSetSpeedPaletteLayout(int x, int y)
        {
            var vm = new ToolboxLayoutVM { x = System.Math.Max(0, x), y = System.Math.Max(0, y) };
            if (Mod.Settings != null)
            {
                Mod.Settings.SpeedPaletteLayout = $"{vm.x},{vm.y}";
                Mod.Settings.Apply();
            }
            _speedPaletteLayout.Value = vm;
        }

        /// <summary>"x,y", or the default (x = -1: never placed) for anything else.</summary>
        private static ToolboxLayoutVM ParseSpeedPaletteLayout(string value)
        {
            var vm = new ToolboxLayoutVM();
            if (string.IsNullOrEmpty(value)) return vm;
            var parts = value.Split(',');
            if (parts.Length != 2) return vm;
            if (!int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y)) return vm;
            if (x < 0 || y < 0) return vm;
            vm.x = x;
            vm.y = y;
            return vm;
        }

        private void RefreshSpeedPalette()
        {
            var tool = SpeedTool();
            bool active = tool != null && tool.IsActive;
            var h = Fnv1a.Create();
            h.Add(active);
            if (active)
            {
                h.Add(tool.EffectiveLaneMode);
                h.Add(tool.TypeMode);
                h.Add(tool.Mph);
                h.Add(tool.NaSigns);
                h.Add(tool.Underground);
                h.Add(tool.Pick);
            }
            if (h.Value == _lastSpeedHash) return;
            _lastSpeedHash = h.Value;

            var vm = new SpeedPaletteVM { active = active };
            if (active)
            {
                vm.laneMode = tool.EffectiveLaneMode;
                vm.typeMode = tool.TypeMode;
                vm.mph = tool.Mph;
                vm.naSigns = tool.NaSigns;
                vm.underground = tool.Underground;
                vm.pick = tool.Pick;
                vm.values = tool.Values;
            }
            _speedPalette.Value = vm;
        }
    }
}
