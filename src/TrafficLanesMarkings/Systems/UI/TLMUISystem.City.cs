using System;
using Game;
using Game.SceneFlow;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.UI
{
    // The city window (mods/city-window.tsx): Policies, Features and Maintenance for the
    // loaded city. The values live in CitySettingsSystem and the actions in
    // CityMaintenanceSystem; this publishes them and passes on what the player clicks.
    public partial class TLMUISystem
    {
        // Keys of the maintenance actions on the wire, by MaintenanceAction value.
        private static readonly string[] kMaintenanceKeys =
        {
            "", "clearTraffic", "removeParked", "resetRules", "resetMarkings", "export", "import",
            "exportMarkings", "importMarkings",
        };

        private ValueBindingHelper<CityWindowVM> _cityWindow;
        private ulong _lastCityHash;
        private int _lastMaintenanceSerial;

        private void CreateCityBindings()
        {
            _cityWindow = CreateBinding("GetCityWindow", new CityWindowVM());
            // Feature switches are named by their tool's key.
            CreateTrigger<string, bool>("SetCityFeature", OnSetCityFeature);
            CreateTrigger<string, int>("SetCityPolicy", OnSetCityPolicy);
            CreateTrigger<string>("RunCityMaintenance", OnRunCityMaintenance);
        }

        private void OnSetCityFeature(string toolKey, bool on)
        {
            if (!CityFeatures.TryGetFeature(toolKey, out Feature feature))
            {
                log.Warn($"SetCityFeature: no feature switch for tool '{toolKey}'");
                return;
            }
            CitySettingsSystem.SetFeature(feature, on);
        }

        private void OnSetCityPolicy(string key, int value)
        {
            PolicyDefinition definition = CityPolicies.Find(key);
            if (definition == null)
            {
                log.Warn($"SetCityPolicy: unknown policy '{key}'");
                return;
            }
            CitySettingsSystem.SetPolicy(definition.id, value);
        }

        private void OnRunCityMaintenance(string key)
        {
            int action = Array.IndexOf(kMaintenanceKeys, key);
            if (action <= 0)
            {
                log.Warn($"RunCityMaintenance: unknown action '{key}'");
                return;
            }
            if (!CityMaintenanceSystem.Request((MaintenanceAction)action))
                log.Debug($"RunCityMaintenance: '{key}' refused, another action is running or no city is loaded");
        }

        /// <summary>A feature whose tool is missing (a hidden UseVanilla... setting) or was
        /// taken away for the session (ModConflicts) cannot be used whatever its switch says.</summary>
        private static bool IsFeatureLocked(string toolKey)
        {
            if (ModConflicts.IsToolBlocked(toolKey)) return true;
            var tools = TLMToolSystemBase.Tools;
            for (int i = 0; i < tools.Count; i++)
            {
                if (tools[i].ToolKey == toolKey) return false;
            }
            return true;
        }

        private void RefreshCityWindow()
        {
            bool available = GameManager.instance.gameMode.IsGame() && CitySettingsSystem.HasCity;
            int serial = CityMaintenanceSystem.Serial;
            bool busy = CityMaintenanceSystem.Busy;

            var h = Fnv1a.Create();
            h.Add(available);
            h.Add(CitySettingsSystem.Version);
            h.Add(serial);
            h.Add(busy);
            h.Add(TLMToolSystemBase.Tools.Count);
            for (int i = 0; i < CityFeatures.All.Length; i++)
                h.Add(IsFeatureLocked(CityFeatures.ToolKey(CityFeatures.All[i])));
            if (h.Value == _lastCityHash) return;
            _lastCityHash = h.Value;

            MaintenanceResult last = CityMaintenanceSystem.Last;
            // The marking panel's hover indices point at rows that are gone after a reset.
            if (serial != _lastMaintenanceSerial && last.action == MaintenanceAction.ResetMarkings) ClearUIHover();
            _lastMaintenanceSerial = serial;

            var vm = new CityWindowVM { available = available, busy = busy };
            if (available)
            {
                CitySettings settings = CitySettingsSystem.Current;
                vm.features = new CityFeatureVM[CityFeatures.All.Length];
                for (int i = 0; i < vm.features.Length; i++)
                {
                    Feature feature = CityFeatures.All[i];
                    string key = CityFeatures.ToolKey(feature);
                    vm.features[i] = new CityFeatureVM { key = key, on = settings.IsOn(feature), locked = IsFeatureLocked(key) };
                }

                var policies = CityPolicies.All;
                vm.policies = new CityPolicyVM[policies.Count];
                for (int i = 0; i < policies.Count; i++)
                {
                    PolicyDefinition definition = policies[i];
                    vm.policies[i] = new CityPolicyVM
                    {
                        key = definition.key,
                        group = (int)definition.group,
                        kind = (int)definition.kind,
                        value = settings.GetRaw((int)definition.id),
                        min = definition.min,
                        max = definition.max,
                        step = definition.step,
                        choices = definition.choices,
                    };
                }

                vm.filePath = CityMaintenanceSystem.FilePath;
                vm.markingsFilePath = CityMaintenanceSystem.MarkingsFilePath;
                vm.result = new CityResultVM
                {
                    action = kMaintenanceKeys[(int)last.action],
                    ok = last.ok,
                    a = last.a,
                    b = last.b,
                    detail = last.detail ?? "",
                    error = last.error ?? "",
                    serial = serial,
                };
            }
            _cityWindow.Value = vm;
        }
    }
}
