using System;
using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.SceneFlow;
using Game.UI;
using Game.UI.Localization;
using Unity.Entities;

namespace TrafficLanesMarkings.Systems.City
{
    /// <summary>
    /// Other mods and the game systems TLM replaces. Two checks:
    ///
    /// By behaviour (reliable). Each game system TLM disables and replaces is claimed with
    /// <see cref="Claim{TVanilla,TCustom}"/> in Mod.cs. A system someone else has already
    /// disabled is not claimed, and the caller leaves the job to that mod. After the first
    /// city has loaded, <see cref="ModConflictSystem"/> looks again: a claimed system that
    /// is running after all means another mod switched it back on, and TLM's copy stands
    /// down so that the two never run together.
    ///
    /// By name (best effort): <see cref="kKnownMods"/>.
    ///
    /// To put another replaced system under the behaviour check, replace it in Mod.cs with
    /// one <c>ModConflicts.Claim&lt;Vanilla, Custom&gt;(world, tool keys...)</c> line; nothing
    /// here changes.
    /// </summary>
    public static class ModConflicts
    {
        private static readonly ILog log = Mod.log;

        public enum Reaction
        {
            /// <summary>A message; everything keeps running.</summary>
            SoftWarning,
            /// <summary>TLM leaves lane building to the game for this session, as with the
            /// hidden UseVanillaLaneSystem setting.</summary>
            StopLaneSystem,
            /// <summary>TLM registers nothing this session.</summary>
            StopAll,
        }

        private struct KnownMod
        {
            public string assembly;
            public string title;
            public Reaction reaction;
            public string reason;
        }

        // Matched against ModManager.ModInfo.asset.name, the mod's assembly name. [V] = name
        // confirmed, [?] = believed, not confirmed against the mod itself.
        //   TownRoadLane [V]: the mod this one is forked from; replaces SecondaryLaneSystem.
        //   Traffic [V] (krzychu124): name confirmed from its project file (Traffic.csproj, no
        //     AssemblyName override). Replaces LaneSystem; the behaviour check also catches a
        //     LaneSystem that was disabled before TLM loaded.
        //   C2VM.TrafficLightsEnhancement [V]: name confirmed from its project file
        //     (AssemblyName). Believed to replace the traffic light systems.
        //     TLM replaces neither today; its turn on red writes signals after the game's
        //     TrafficLightSystem, so it may not show next to another signal system.
        // Considered and not listed: Road Builder (no system both mods replace is known),
        // TrafficToolEssentials (assembly name not known).
        private static readonly KnownMod[] kKnownMods =
        {
            new KnownMod
            {
                assembly = "TownRoadLane", title = "Town Road Lane", reaction = Reaction.StopAll,
                reason = "Both mods replace the game's lane-marking system and cannot run together.",
            },
            new KnownMod
            {
                assembly = "Traffic", title = "Traffic", reaction = Reaction.StopLaneSystem,
                reason = "Both mods build the game's traffic lanes and only one can, so Traffic, Lanes & Markings leaves that to Traffic.",
            },
            new KnownMod
            {
                assembly = "C2VM.TrafficLightsEnhancement", title = "Traffic Lights Enhancement", reaction = Reaction.SoftWarning,
                reason = "It runs its own traffic light system. Markings and the lane tools work next to it. For traffic lights use one of the two mods: manual and timed traffic lights here have not been tested with it, and turn on red may have no effect. To leave the lights to it, switch Timed Traffic Lights off in City settings, Features.",
            },
        };

        private sealed class Replacement
        {
            public ComponentSystemBase vanilla;
            public Type custom;
            public string[] toolKeys;
        }

        private static readonly List<Replacement> s_Claims = new List<Replacement>();
        private static readonly HashSet<string> s_BlockedTools = new HashSet<string>();
        private static readonly List<string> s_SoftWarnings = new List<string>();
        private static bool s_Scanned;
        private static int s_SoftWarningsShown;

        /// <summary>A known mod asks for all of TLM to stay off; set by <see cref="Scan"/>.</summary>
        public static bool StopAll { get; private set; }

        /// <summary>A known mod asks for lane building to be left to the game.</summary>
        public static bool StopLaneSystem { get; private set; }

        /// <summary>Why <see cref="StopAll"/> or <see cref="StopLaneSystem"/> is set.</summary>
        public static string StopReason { get; private set; } = "";

        /// <summary>Tools taken away for this session because the system they depend on is
        /// not TLM's to run. Feature switches are separate (CityFeatures).</summary>
        public static bool IsToolBlocked(string toolKey) => s_BlockedTools.Contains(toolKey);

        /// <summary>Looks through the installed mods for the known ones. ModManager lists
        /// every mod before it loads the first, so load order does not matter.</summary>
        public static void Scan()
        {
            if (s_Scanned) return;
            s_Scanned = true;
            foreach (var info in GameManager.instance.modManager)
            {
                if (info.asset == null) continue;
                string name = info.asset.name;
                for (int i = 0; i < kKnownMods.Length; i++)
                {
                    KnownMod known = kKnownMods[i];
                    if (!string.Equals(name, known.assembly, StringComparison.OrdinalIgnoreCase)) continue;
                    log.Warn($"mod check: '{known.title}' ({name}) is installed: {known.reaction}. {known.reason}");
                    string line = $"{known.title}: {known.reason}";
                    switch (known.reaction)
                    {
                        case Reaction.StopAll:
                            StopAll = true;
                            StopReason = line;
                            break;
                        case Reaction.StopLaneSystem:
                            StopLaneSystem = true;
                            if (!StopAll) StopReason = line;
                            break;
                        default:
                            s_SoftWarnings.Add(line);
                            break;
                    }
                }
            }
        }

        /// <summary>True while nobody has disabled the game system: it is free to replace.</summary>
        public static bool IsFree<TVanilla>(World world) where TVanilla : ComponentSystemBase
            => world.GetOrCreateSystemManaged<TVanilla>().Enabled;

        /// <summary>Disables the game's <typeparamref name="TVanilla"/> so that TLM's
        /// <typeparamref name="TCustom"/> can run in its place, and puts the pair under the
        /// check after the first city load. Returns false, and touches nothing, when the
        /// system is already disabled: another mod has replaced it. <paramref name="toolKeys"/>
        /// are the tools that need TLM's copy.</summary>
        public static bool Claim<TVanilla, TCustom>(World world, params string[] toolKeys)
            where TVanilla : ComponentSystemBase
            where TCustom : ComponentSystemBase
        {
            TVanilla vanilla = world.GetOrCreateSystemManaged<TVanilla>();
            if (!vanilla.Enabled)
            {
                log.Warn($"mod check: {typeof(TVanilla).Name} was already disabled when TLM loaded; another mod has replaced it, {typeof(TCustom).Name} is not used");
                s_SoftWarnings.Add($"The game's {typeof(TVanilla).Name} was already switched off by another mod, so the TLM tools that need it are off for this session.");
                Block(toolKeys);
                return false;
            }
            vanilla.Enabled = false;
            s_Claims.Add(new Replacement { vanilla = vanilla, custom = typeof(TCustom), toolKeys = toolKeys });
            log.Info($"vanilla {typeof(TVanilla).Name} disabled, replaced by {typeof(TCustom).Name}");
            return true;
        }

        private static void Block(string[] toolKeys)
        {
            for (int i = 0; i < toolKeys.Length; i++) s_BlockedTools.Add(toolKeys[i]);
        }

        /// <summary>The second look, once a city is running. A claimed system that is enabled
        /// again was switched back on by another mod: TLM's copy is disabled and its tools
        /// are taken away for the session. A system of another mod whose name ends like a
        /// claimed one is only reported: a name is not proof.</summary>
        internal static void CheckAfterLoad(World world)
        {
            for (int i = 0; i < s_Claims.Count; i++)
            {
                Replacement claim = s_Claims[i];
                string vanillaName = claim.vanilla.GetType().Name;
                ComponentSystemBase custom = world.GetExistingSystemManaged(claim.custom);
                if (claim.vanilla.Enabled && custom != null && custom.Enabled)
                {
                    custom.Enabled = false;
                    Block(claim.toolKeys);
                    log.Warn($"mod check: {vanillaName} is running again, another mod re-enabled it; {claim.custom.Name} disabled for this session");
                    s_SoftWarnings.Add($"Another mod switched the game's {vanillaName} back on. Traffic, Lanes & Markings has stopped its own copy, and the tools that need it are off until the game is restarted.");
                }
            }

            foreach (ComponentSystemBase system in world.Systems)
            {
                Type type = system.GetType();
                if (type.Assembly == typeof(ModConflicts).Assembly || type.Assembly == typeof(GameSystemBase).Assembly) continue;
                // The longest claimed name the type's name ends with: "...SecondaryLaneSystem"
                // is about SecondaryLaneSystem, not LaneSystem.
                string match = null;
                for (int i = 0; i < s_Claims.Count; i++)
                {
                    string vanillaName = s_Claims[i].vanilla.GetType().Name;
                    if (type.Name.EndsWith(vanillaName, StringComparison.OrdinalIgnoreCase) && (match == null || vanillaName.Length > match.Length))
                        match = vanillaName;
                }
                if (match == null) continue;
                log.Warn($"mod check: system {type.FullName} from {type.Assembly.GetName().Name} looks like a replacement of {match}");
                s_SoftWarnings.Add($"The mod '{type.Assembly.GetName().Name}' seems to replace the game's {match} as well ({type.Name}). If roads or traffic misbehave, remove one of the two mods.");
            }
            ShowSoftWarnings();
        }

        /// <summary>One dialog with the warnings collected since the last call, so each is
        /// shown once per session and never again when another city loads.</summary>
        public static void ShowSoftWarnings()
        {
            if (s_SoftWarningsShown >= s_SoftWarnings.Count) return;
            string text = string.Join("\n\n", s_SoftWarnings.GetRange(s_SoftWarningsShown, s_SoftWarnings.Count - s_SoftWarningsShown));
            s_SoftWarningsShown = s_SoftWarnings.Count;
            Show("Traffic, Lanes & Markings: other mods", text);
        }

        // GameManager.InitializeUI runs before the mods load, so appBindings exists, and
        // ErrorDialogManager queues the dialog until it can be shown.
        public static void Show(string title, string message)
        {
            GameManager.instance.userInterface.appBindings.ShowErrorDialog(new ErrorDialog
            {
                severity = ErrorDialog.Severity.Warning,
                actions = ErrorDialog.ActionBits.Continue,
                localizedTitle = LocalizedString.Value(title),
                localizedMessage = LocalizedString.Value(message),
            });
        }
    }

    /// <summary>Runs <see cref="ModConflicts.CheckAfterLoad"/> once, when the first city of
    /// the session has finished loading: by then every mod has loaded and set up its
    /// systems. Created in Mod.cs; it has no update of its own.</summary>
    public partial class ModConflictSystem : GameSystemBase
    {
        private bool _checked;

        protected override void OnUpdate()
        {
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            if (_checked || !mode.IsGame()) return;
            _checked = true;
            ModConflicts.CheckAfterLoad(World);
        }
    }
}
