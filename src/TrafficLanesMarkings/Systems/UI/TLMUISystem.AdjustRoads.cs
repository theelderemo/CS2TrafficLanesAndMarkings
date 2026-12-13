using System.Collections.Generic;
using Game.UI;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The Adjust Roads panel (mods/adjust-roads-panel.tsx): the route the tool has picked,
    // what each bundle button can do on it, and what the last press did. The buttons are
    // passed on to AdjustRoadsToolSystem, which carries them out in its next update.
    public partial class TLMUISystem
    {
        private ValueBindingHelper<AdjustRoadsVM> _adjustRoads;
        private ValueBindingHelper<ToolboxLayoutVM> _adjustRoadsLayout;
        private AdjustRoadsToolSystem _adjustTool;
        private NameSystem _nameSystem;
        private ulong _lastAdjustRoadsHash;
        private readonly List<Entity> _streetScratch = new List<Entity>();

        private void CreateAdjustRoadsBindings()
        {
            _adjustTool = World.GetOrCreateSystemManaged<AdjustRoadsToolSystem>();
            _nameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            _adjustRoads = CreateBinding("GetAdjustRoads", new AdjustRoadsVM());
            _adjustRoadsLayout = CreateBinding("GetAdjustRoadsLayout", ParseSpeedPaletteLayout(Mod.Settings?.AdjustRoadsLayout));
            CreateTrigger<int, bool>("AdjustRoadsRun", (bundle, remove) => _adjustTool.Request((Bundle)bundle, remove));
            // Sent once when a drag of the panel ends.
            CreateTrigger<int, int>("SetAdjustRoadsLayout", OnSetAdjustRoadsLayout);
        }

        private void OnSetAdjustRoadsLayout(int x, int y)
        {
            var vm = new ToolboxLayoutVM { x = System.Math.Max(0, x), y = System.Math.Max(0, y) };
            if (Mod.Settings != null)
            {
                Mod.Settings.AdjustRoadsLayout = $"{vm.x},{vm.y}";
                Mod.Settings.Apply();
            }
            _adjustRoadsLayout.Value = vm;
        }

        private void RefreshAdjustRoads()
        {
            var tool = _adjustTool;
            bool active = tool != null && tool.IsActive;
            var h = Fnv1a.Create();
            h.Add(active);
            if (active)
            {
                h.Add(tool.Revision);
                h.Add(tool.ReportSerial);
            }
            if (h.Value == _lastAdjustRoadsHash) return;
            _lastAdjustRoadsHash = h.Value;
            _adjustRoads.Value = active ? BuildAdjustRoads(tool) : new AdjustRoadsVM();
        }

        private AdjustRoadsVM BuildAdjustRoads(AdjustRoadsToolSystem tool)
        {
            var route = tool.Route;
            var vm = new AdjustRoadsVM
            {
                active = true,
                hasRoute = !route.IsEmpty,
                roads = route.edges.Count,
                lengthM = (int)math.round(route.length),
                junctions = tool.Junctions.Count,
                closed = route.closed,
                ring = tool.IsRing,
                ringSpeed = tool.RingSpeedDisplay,
                ringSpeedMph = tool.RingSpeedMph,
            };
            if (vm.hasRoute)
            {
                RouteUtils.CollectStreets(EntityManager, route, _streetScratch);
                vm.streets = _streetScratch.Count;
                vm.name = _streetScratch.Count > 0 ? _nameSystem.GetRenderedLabelName(_streetScratch[0]) ?? "" : "";
            }
            vm.bundles = new AdjustBundleVM[AdjustRoadsToolSystem.kBundleCount];
            for (int i = 0; i < vm.bundles.Length; i++)
            {
                var state = tool.GetState((Bundle)i);
                vm.bundles[i] = new AdjustBundleVM { offered = state.offered, on = state.on, items = state.items };
            }

            var report = tool.LastReport;
            if (report != null)
            {
                vm.report = new AdjustReportVM
                {
                    serial = tool.ReportSerial,
                    bundle = (int)report.bundle,
                    removed = report.removed,
                    junctions = report.junctions.Count,
                    roads = report.roads.Count,
                    off = report.partsOff.ToArray(),
                };
                var skipped = new List<AdjustSkipVM>();
                foreach (var pair in report.skipped)
                    skipped.Add(new AdjustSkipVM { reason = SkipKey(pair.Key), count = pair.Value });
                vm.report.skipped = skipped.ToArray();
            }
            return vm;
        }

        // camelCase of the enum value; the UI names the text "adjustRoads.skip.<key>".
        private static string SkipKey(SkipReason reason)
        {
            string name = reason.ToString();
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }
    }
}
