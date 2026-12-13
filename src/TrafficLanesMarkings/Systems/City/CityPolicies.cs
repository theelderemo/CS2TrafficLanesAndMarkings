using System.Collections.Generic;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Systems.City
{
    /// <summary>
    /// City-wide policies. The value is the policy's slot in <see cref="CitySettings.policies"/>:
    /// saved, append only, never renumbered, below <see cref="CitySettings.kMaxPolicies"/>.
    ///
    /// How to add a policy:
    ///   1. a value here, the next free number;
    ///   2. one Switch / Choice / Number line in the constructor of <see cref="CityPolicies"/>;
    ///   3. its text in the UI's i18n/strings.ts: "policy.&lt;key&gt;.label" and
    ///      "policy.&lt;key&gt;.description" (a Choice also "policy.&lt;key&gt;.choice.&lt;name&gt;").
    /// The Policies tab lists it without further work. Read it with
    /// <c>CitySettingsSystem.Get(PolicyId.X)</c> on the main thread, or in a job with
    /// <c>settings.Get(PolicyId.X)</c> on a <see cref="CitySettings"/> field filled from
    /// <c>CitySettingsSystem.Current</c>.
    /// </summary>
    public enum PolicyId : byte
    {
        /// <summary>Every junction approach without arrows or connectors of the player's gets
        /// the first dedicated-turning-lane layout (CustomLaneSystem.Connectors.cs).</summary>
        DedicatedTurningLanes = 0,
        /// <summary>Priority signs also count at junctions with traffic lights (TlmYield).</summary>
        PrioritySignsAtLights = 1,
        /// <summary>U-turns at junctions: 0 as the game builds them, 1 never, 2 always where
        /// the road is two-way (<see cref="CityPolicies.kUTurnNever"/>, kUTurnAlways).</summary>
        UTurns = 2,
        /// <summary>Lane changing while going straight on through a junction.</summary>
        LaneChange = 3,
        TurnOnRedNear = 4,
        /// <summary>Far-side turn on red, between one-way roads.</summary>
        TurnOnRedFar = 5,
        /// <summary>On: the game gives large junctions traffic lights, as it always has. Off:
        /// TrafficLightChoiceSystem takes those away.</summary>
        AutoTrafficLights = 6,
        /// <summary>Private cars and trucks may not use bus lanes: their path edges get those
        /// vehicle types added to the banned ones (CustomLanesModifiedSystem.Restrictions.cs).</summary>
        BusLanes = 7,
    }

    /// <summary>Which control the Policies tab draws. The numbers are part of the UI
    /// contract (hooks/useToolbar.ts).</summary>
    public enum PolicyKind
    {
        /// <summary>On or off; the value is 1 or 0.</summary>
        Switch = 0,
        /// <summary>One of a list; the value is the index.</summary>
        Choice = 1,
        /// <summary>A whole number between a minimum and a maximum.</summary>
        Number = 2,
    }

    /// <summary>Heading a policy is listed under; the UI names it by <c>policy.group.&lt;n&gt;</c>.
    /// The numbers are part of the UI contract; add at the end.</summary>
    public enum PolicyGroup
    {
        Junctions = 0,
        Roads = 1,
        Highways = 2,
        PriorityRoads = 3,
        Roundabouts = 4,
        Emergency = 5,
    }

    public sealed class PolicyDefinition
    {
        public PolicyId id;
        /// <summary>Stable name: the UI's text keys and the SetCityPolicy trigger use it.</summary>
        public string key;
        public PolicyGroup group;
        public PolicyKind kind;
        public int defaultValue;
        public int min;
        public int max;
        public int step = 1;
        /// <summary>Names of a Choice's options, in value order.</summary>
        public string[] choices = System.Array.Empty<string>();

        public int Clamp(int value) => value < min ? min : (value > max ? max : value);
    }

    /// <summary>The list of policies and their defaults. Managed; jobs read values through
    /// <see cref="CitySettingsExtensions"/>.</summary>
    public static class CityPolicies
    {
        private static readonly List<PolicyDefinition> s_All = new List<PolicyDefinition>();

        public static IReadOnlyList<PolicyDefinition> All => s_All;

        public const int kUTurnNever = 1;
        public const int kUTurnAlways = 2;

        static CityPolicies()
        {
            // One line per policy, in the order the Policies tab shows them.
            Switch(PolicyId.AutoTrafficLights, "autoTrafficLights", PolicyGroup.Junctions, defaultOn: true);
            Switch(PolicyId.PrioritySignsAtLights, "prioritySignsAtLights", PolicyGroup.Junctions, defaultOn: false);
            Switch(PolicyId.DedicatedTurningLanes, "dedicatedTurningLanes", PolicyGroup.Junctions, defaultOn: false);
            Choice(PolicyId.UTurns, "uTurns", PolicyGroup.Junctions, 0, "game", "never", "always");
            Switch(PolicyId.LaneChange, "laneChange", PolicyGroup.Junctions, defaultOn: false);
            Switch(PolicyId.TurnOnRedNear, "turnOnRedNear", PolicyGroup.Junctions, defaultOn: false);
            Switch(PolicyId.TurnOnRedFar, "turnOnRedFar", PolicyGroup.Junctions, defaultOn: false);
            Switch(PolicyId.BusLanes, "busLanes", PolicyGroup.Roads, defaultOn: false);
        }

        public static void Switch(PolicyId id, string key, PolicyGroup group, bool defaultOn)
            => Add(new PolicyDefinition { id = id, key = key, group = group, kind = PolicyKind.Switch, defaultValue = defaultOn ? 1 : 0, min = 0, max = 1 });

        public static void Choice(PolicyId id, string key, PolicyGroup group, int defaultIndex, params string[] choices)
            => Add(new PolicyDefinition { id = id, key = key, group = group, kind = PolicyKind.Choice, defaultValue = defaultIndex, min = 0, max = choices.Length - 1, choices = choices });

        public static void Number(PolicyId id, string key, PolicyGroup group, int defaultValue, int min, int max, int step = 1)
            => Add(new PolicyDefinition { id = id, key = key, group = group, kind = PolicyKind.Number, defaultValue = defaultValue, min = min, max = max, step = step < 1 ? 1 : step });

        private static void Add(PolicyDefinition definition)
        {
            if ((int)definition.id >= CitySettings.kMaxPolicies || Find(definition.id) != null || Find(definition.key) != null)
            {
                Mod.log.Error($"city policies: '{definition.key}' (slot {(int)definition.id}) is out of range or defined twice; ignored");
                return;
            }
            s_All.Add(definition);
        }

        public static PolicyDefinition Find(PolicyId id)
        {
            for (int i = 0; i < s_All.Count; i++)
            {
                if (s_All[i].id == id) return s_All[i];
            }
            return null;
        }

        public static PolicyDefinition Find(string key)
        {
            for (int i = 0; i < s_All.Count; i++)
            {
                if (s_All[i].key == key) return s_All[i];
            }
            return null;
        }

        /// <summary>Gives every policy the city has no value for its default: all of them in
        /// a city saved before the store existed, the later ones in a city saved before they
        /// were added. A stored value that is no longer allowed is pulled into range.</summary>
        public static void FillDefaults(ref CitySettings settings)
        {
            int stored = settings.policies.Length;
            for (int i = 0; i < s_All.Count; i++)
            {
                PolicyDefinition definition = s_All[i];
                int slot = (int)definition.id;
                settings.SetRaw(slot, slot < stored ? definition.Clamp(settings.GetRaw(slot)) : definition.defaultValue);
            }
        }
    }

    /// <summary>Typed reading of policy values, also from Burst jobs: no managed state here.</summary>
    public static class CitySettingsExtensions
    {
        public static int Get(this ref CitySettings settings, PolicyId id) => settings.GetRaw((int)id);

        public static bool IsSet(this ref CitySettings settings, PolicyId id) => settings.GetRaw((int)id) != 0;
    }
}
