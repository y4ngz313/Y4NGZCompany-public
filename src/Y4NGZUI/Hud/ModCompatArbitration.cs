using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

using Y4NGZCompany.Experience.UITheme;
using YieldRule = Y4NGZUI.HudKnownOwnerRegistration.YieldRule;

namespace Y4NGZUI
{
    /// <summary>
    /// #704 option A: the mod-compat layer that answers the two questions the presentation code
    /// deliberately does not know how to answer itself — "does another mod already own this
    /// surface?" (registered with <see cref="HudSurfaceOwnership"/> as known owners, #1523) and
    /// "is a foreign modal covering the screen right now?"
    /// (<see cref="GameplayUiVisibility.ExternalModalActiveProbe"/>).
    ///
    /// <para>Both are installed unconditionally and both answer "no" on a profile with no
    /// competing mod, so an unmodded profile behaves exactly as it did before this type existed.
    /// Detection is lazy rather than eager: BepInEx's <see cref="Chainloader.PluginInfos"/> is not
    /// guaranteed to be populated at our own Awake, and ownership is first resolved at
    /// HUDManager.Start, long after chainload. Plugin presence is latched on first query; GI's
    /// clock options are cached entries whose change events re-resolve ownership.</para>
    /// </summary>
    internal static class ModCompatArbitration
    {
        /// <summary>The runtime and headless regressions use the same registered owner pairs.</summary>
        private static readonly YieldRule[] YieldTable = HudKnownOwnerRegistration.Rules;

        private const string LethalHudGuid = HudKnownOwnerRegistration.LethalHudGuid;
        private const string LethalHudAssembly = "LethalHUD";
        private const string TooManyEmotesToken = "TooManyEmotes";

        // Resolved by name only: this assembly must not reference the mod. Verified against
        // TooManyEmotes.dll in the deployed profile - TooManyEmotes.UI.EmoteMenu is a static class
        // exposing a static bool property isMenuOpen.
        private const string EmoteMenuTypeName = "TooManyEmotes.UI.EmoteMenu";
        private const string EmoteMenuOpenMember = "isMenuOpen";

        private static bool _initialized;

        private static bool _lethalHudResolved;
        private static bool _lethalHudPresent;
        private static bool[] _elementLogged;

        private static bool _generalImprovementsClockResolved;
        private static bool _generalImprovementsPresent;
        private static bool _generalImprovementsClockAdvised;
        private static ConfigEntry<bool> _generalImprovementsAlwaysShowClock;
        private static ConfigEntry<bool> _generalImprovementsTwentyFourHourClock;

        private static bool _tooManyEmotesResolved;
        private static bool _tooManyEmotesPresent;
        private static bool _emoteMenuResolved;
        private static bool _emoteMenuUnavailableLogged;
        private static PropertyInfo _emoteMenuOpenProperty;
        private static FieldInfo _emoteMenuOpenField;

        // #1882 C4: the plugin-table size at Oxygen's last miss (-1: none yet); see IsOxygenInstanceReady.
        private static int _oxygenMissedAtCount = -1;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            _elementLogged = new bool[YieldTable.Length];
            HudSurfaceOwnership.ModeProvider = UiCoverageSettings.SurfaceMode;
            // #1882 C4: the meter readers live for the process, so each binds (or warns) once however often this layer
            // restarts. They bind on first need, never here: Oxygen's rule below asks its reader at the first resolve.
            if (OxygenMeterReader.Shared == null)
                OxygenMeterReader.Shared = new OxygenMeterReader(IsOxygenInstanceReady, FindLoadedType, OxygenVersion, WarnMeterReader);
            if (InsanityMeterReader.Shared == null)
                InsanityMeterReader.Shared = new InsanityMeterReader(IsInsanityDisplayLoaded, FindLoadedType, WarnMeterReader);
            // Registration resolves nothing while ownership is unresolved, so this stays lazy.
            // A repeat Initialize after Shutdown finds its rows already registered (false) and
            // keeps them: each row's check reads the live _initialized below.
            HudKnownOwnerRegistration.RegisterKnownOwners(IsOwnerLoaded, AnnounceOnce);
            ClockOwnership.RegisterKnownOwners(IsGeneralImprovementsClockOwner);
            // #1882 C2: the stock-part table asks the same presence checks; it fills itself on first read.
            HudKnownOwnerRegistration.InstallStockPartProbe(StockPartProbe);
            GameplayUiVisibility.ExternalModalActiveProbe = IsExternalModalActive;
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;

            _initialized = false;
            ResetGeneralImprovementsClock();

            // Only ever retract our own delegates: another owner may have installed one since.
            if (HudSurfaceOwnership.ModeProvider == (Func<HudSurface, HudSurfaceMode>)UiCoverageSettings.SurfaceMode)
                HudSurfaceOwnership.ModeProvider = null;
            if (GameplayUiVisibility.ExternalModalActiveProbe == (Func<bool>)IsExternalModalActive)
                GameplayUiVisibility.ExternalModalActiveProbe = null;
            if (HudKnownOwnerRegistration.StockPartProbe == StockPartProbe)
                HudKnownOwnerRegistration.InstallStockPartProbe(null);

            _elementLogged = null;
        }

        /// <summary>
        /// One known owner's presence, called by the resolver only for a surface in Auto mode. False
        /// after Shutdown, so the registrations Core keeps stop yielding once this layer is gone.
        /// #1882 C4: the registration then asks the rule's own condition (<see cref="YieldRule.OnlyWhen"/>) and
        /// calls <see cref="AnnounceOnce"/> only when both hold, so a rule that does not yield logs nothing.
        /// </summary>
        private static bool IsOwnerLoaded(int index)
        {
            if (!_initialized || index < 0 || index >= YieldTable.Length)
                return false;

            return IsOwnerPresent(YieldTable[index].Owner);
        }

        private static bool IsOwnerPresent(string owner) =>
            owner == LethalHudGuid ? IsLethalHudPresent() : HasPluginGuid(owner, exact: true);

        // One cached delegate, so Shutdown can tell its own probe from another's.
        private static readonly Func<string, bool> StockPartProbe = IsOwnerPresent;

        /// <summary>One Info per surface, on the first resolve that actually yields it.</summary>
        private static void AnnounceOnce(int index)
        {
            bool[] logged = _elementLogged;
            if (logged == null || index < 0 || index >= logged.Length || logged[index])
                return;

            logged[index] = true;
            YieldRule rule = YieldTable[index];
            UiPlugin.Log?.LogInfo(
                $"UI coverage '{rule.Surface}' yields to {rule.Owner} (mode Auto)."
                + (rule.ConfigKey == null ? string.Empty
                    : $" Set '{rule.ConfigKey} = On' in com.y4ngz.ui.cfg to override."));
        }

        /// <summary>
        /// #1882 C4: whether Oxygen's plugin instance exists, the gate of its meter reader's one bind. The reader asks
        /// until it holds, which on a profile without Oxygen is every frame the Hairline vitals draw, so a miss is kept
        /// until the plugin table grows (it grows only while chainloading).
        /// </summary>
        private static bool IsOxygenInstanceReady()
        {
            try
            {
                int count = Chainloader.PluginInfos.Count;
                if (count == _oxygenMissedAtCount)
                    return false;

                PluginInfo info = FindPluginInfo(HudKnownOwnerRegistration.OxygenGuid);
                if (info == null)
                {
                    _oxygenMissedAtCount = count;
                    return false;
                }
                return info.Instance != null;
            }
            catch
            {
                return false;
            }
        }

        private static string OxygenVersion()
        {
            PluginInfo info = FindPluginInfo(HudKnownOwnerRegistration.OxygenGuid);
            return info?.Metadata?.Version?.ToString();
        }

        private static bool IsInsanityDisplayLoaded() =>
            HasPluginGuid(HudKnownOwnerRegistration.InsanityDisplayGuid, exact: true);

        private static void WarnMeterReader(string message) => UiPlugin.Log?.LogWarning(message);

        // The plugin under guid, matched as HasPluginGuid matches it (ordinal-ignore-case), or null.
        private static PluginInfo FindPluginInfo(string guid)
        {
            foreach (var pair in Chainloader.PluginInfos)
            {
                if (pair.Key != null && string.Equals(pair.Key, guid, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return null;
        }

        /// <summary>
        /// #1882 C4: a loaded type by its exact full name, for the meter readers' one bind each. No short-name fallback
        /// and no log of its own, so a missing type gives only the reader's warning.
        /// </summary>
        private static Type FindLoadedType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType(fullName, false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // An assembly that cannot answer does not hide the type in the others.
                }
            }
            return null;
        }

        private static bool IsLethalHudPresent()
        {
            if (_lethalHudResolved)
                return _lethalHudPresent;

            _lethalHudResolved = true;
            _lethalHudPresent = HasPluginGuid(LethalHudGuid, exact: true)
                || HasLoadedAssembly(LethalHudAssembly)
                || HasType("LethalHUD.Plugins")
                || HasType("LethalHUD.Plugin");

            return _lethalHudPresent;
        }

        private static bool IsGeneralImprovementsClockOwner()
        {
            if (!_initialized)
                return false;

            ResolveGeneralImprovementsClock();
            bool active = ClockOwnership.GeneralImprovementsActive(
                _generalImprovementsPresent,
                _generalImprovementsAlwaysShowClock?.Value == true,
                _generalImprovementsTwentyFourHourClock?.Value == true);
            if (active && !_generalImprovementsClockAdvised)
            {
                _generalImprovementsClockAdvised = true;
                UiPlugin.Log?.LogInfo(
                    $"UI coverage 'Clock' yields to {ClockOwnership.GeneralImprovementsGuid} "
                    + "(clock option enabled, mode Auto). Set 'Status Text Coverage = On' in "
                    + "com.y4ngz.ui.cfg to override.");
            }
            return active;
        }

        private static void ResolveGeneralImprovementsClock()
        {
            if (_generalImprovementsClockResolved)
                return;

            _generalImprovementsClockResolved = true;
            if (!Chainloader.PluginInfos.TryGetValue(ClockOwnership.GeneralImprovementsGuid, out var info)
                || info.Instance == null)
                return;

            // GeneralImprovements 1.5.5 binds both bools in UI. Read its existing entries, never
            // bind our own copies or reflect on every ownership query.
            ConfigFile config = info.Instance.Config;
            config.TryGetEntry<bool>("UI", "AlwaysShowClock", out _generalImprovementsAlwaysShowClock);
            config.TryGetEntry<bool>("UI", "TwentyFourHourClock", out _generalImprovementsTwentyFourHourClock);
            _generalImprovementsPresent = true;
            if (_generalImprovementsAlwaysShowClock != null)
                _generalImprovementsAlwaysShowClock.SettingChanged += OnGeneralImprovementsClockSettingChanged;
            if (_generalImprovementsTwentyFourHourClock != null)
                _generalImprovementsTwentyFourHourClock.SettingChanged += OnGeneralImprovementsClockSettingChanged;
        }

        private static void OnGeneralImprovementsClockSettingChanged(object sender, EventArgs args)
        {
            if (_initialized)
                HudSurfaceOwnership.Resolve();
        }

        private static void ResetGeneralImprovementsClock()
        {
            if (_generalImprovementsAlwaysShowClock != null)
                _generalImprovementsAlwaysShowClock.SettingChanged -= OnGeneralImprovementsClockSettingChanged;
            if (_generalImprovementsTwentyFourHourClock != null)
                _generalImprovementsTwentyFourHourClock.SettingChanged -= OnGeneralImprovementsClockSettingChanged;
            _generalImprovementsAlwaysShowClock = null;
            _generalImprovementsTwentyFourHourClock = null;
            _generalImprovementsClockResolved = false;
            _generalImprovementsPresent = false;
            _generalImprovementsClockAdvised = false;
        }

        /// <summary>
        /// True while TooManyEmotes' radial emote menu is open. Every reflection step is guarded,
        /// so a renamed or missing member degrades to "not modal" rather than throwing at the
        /// visibility gate.
        /// </summary>
        private static bool IsExternalModalActive()
        {
            if (!IsTooManyEmotesPresent())
                return false;

            try
            {
                if (!_emoteMenuResolved)
                {
                    _emoteMenuResolved = true;
                    Type menu = AccessTools.TypeByName(EmoteMenuTypeName);
                    if (menu != null)
                    {
                        _emoteMenuOpenProperty = AccessTools.Property(menu, EmoteMenuOpenMember);
                        if (_emoteMenuOpenProperty == null)
                            _emoteMenuOpenField = AccessTools.Field(menu, EmoteMenuOpenMember);
                    }

                    if (_emoteMenuOpenProperty == null && _emoteMenuOpenField == null
                        && !_emoteMenuUnavailableLogged)
                    {
                        _emoteMenuUnavailableLogged = true;
                        UiPlugin.Log?.LogDebug(
                            $"TooManyEmotes is loaded but '{EmoteMenuTypeName}.{EmoteMenuOpenMember}' "
                            + "could not be resolved; the emote menu will not auto-hide the Y4NGZ HUD.");
                    }
                }

                if (_emoteMenuOpenProperty != null)
                    return _emoteMenuOpenProperty.GetValue(null) is bool open && open;
                if (_emoteMenuOpenField != null)
                    return _emoteMenuOpenField.GetValue(null) is bool set && set;
            }
            catch
            {
                // Resolution is latched above, so a throwing member is asked at most once more
                // than a missing one and never propagates into the visibility computation.
            }

            return false;
        }

        private static bool IsTooManyEmotesPresent()
        {
            if (_tooManyEmotesResolved)
                return _tooManyEmotesPresent;

            _tooManyEmotesResolved = true;
            _tooManyEmotesPresent = HasPluginGuid(TooManyEmotesToken, exact: false)
                || HasLoadedAssembly(TooManyEmotesToken);
            return _tooManyEmotesPresent;
        }

        private static bool HasPluginGuid(string guid, bool exact)
        {
            try
            {
                foreach (string key in Chainloader.PluginInfos.Keys)
                {
                    if (key == null)
                        continue;
                    if (exact
                        ? string.Equals(key, guid, StringComparison.OrdinalIgnoreCase)
                        : key.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static bool HasLoadedAssembly(string name)
        {
            try
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    if (string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
                        return true;
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static bool HasType(string typeName)
        {
            try
            {
                return AccessTools.TypeByName(typeName) != null;
            }
            catch
            {
                return false;
            }
        }

    }
}
