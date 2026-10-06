using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Y4NGZUI
{
    /// <summary>
    /// #704 option A: the mod-compat layer that answers the two questions the presentation code
    /// deliberately does not know how to answer itself — "does another mod already own this
    /// element?" (<see cref="UiCoverageArbiter.CompetingOwnerProbe"/>) and "is a foreign modal
    /// covering the screen right now?" (<see cref="GameplayUiVisibility.ExternalModalActiveProbe"/>).
    ///
    /// <para>Both probes are installed unconditionally and both answer false on a profile with no
    /// competing mod, so an unmodded profile behaves exactly as it did before this type existed.
    /// Detection is lazy rather than eager: BepInEx's <see cref="Chainloader.PluginInfos"/> is not
    /// guaranteed to be populated at our own Awake, and the coverage modules first query at
    /// HUDManager.Start, long after chainload. Each answer is latched on its first query.</para>
    /// </summary>
    internal static class ModCompatArbitration
    {
        /// <summary>
        /// One row per (competing mod, element) pair. Adding a mod or an element is one entry —
        /// no other code in this type changes. LethalHUD is the pack's dominant HUD mod: it styles
        /// chat, owns the compass presentation, and colors the clock and misc status text, so all
        /// three covered elements yield to it under Auto.
        /// </summary>
        private static readonly YieldRule[] YieldTable =
        {
            new YieldRule(UiCoverageElement.Chat, LethalHudName, "Chat Coverage"),
            new YieldRule(UiCoverageElement.Compass, LethalHudName, "Compass Coverage"),
            new YieldRule(UiCoverageElement.StatusText, LethalHudName, "Status Text Coverage"),
        };

        private const string LethalHudName = "LethalHUD";

        // BepInEx names a plugin's config file by GUID, and this mod ships LethalHUD.cfg, so the
        // GUID is the bare name rather than a reverse-DNS id.
        private const string LethalHudGuid = "LethalHUD";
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
        private static bool _lethalHudAdvised;
        private static bool[] _elementLogged;

        private static bool _tooManyEmotesResolved;
        private static bool _tooManyEmotesPresent;
        private static bool _emoteMenuResolved;
        private static bool _emoteMenuUnavailableLogged;
        private static PropertyInfo _emoteMenuOpenProperty;
        private static FieldInfo _emoteMenuOpenField;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            _elementLogged = new bool[YieldTable.Length];
            UiCoverageArbiter.CompetingOwnerProbe = HasCompetingOwner;
            GameplayUiVisibility.ExternalModalActiveProbe = IsExternalModalActive;
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;

            _initialized = false;

            // Only ever retract our own probe: another owner may have installed one since.
            if (UiCoverageArbiter.CompetingOwnerProbe == (Func<UiCoverageElement, bool>)HasCompetingOwner)
                UiCoverageArbiter.CompetingOwnerProbe = null;
            if (GameplayUiVisibility.ExternalModalActiveProbe == (Func<bool>)IsExternalModalActive)
                GameplayUiVisibility.ExternalModalActiveProbe = null;

            _elementLogged = null;
        }

        private static bool HasCompetingOwner(UiCoverageElement element)
        {
            for (int i = 0; i < YieldTable.Length; i++)
            {
                YieldRule rule = YieldTable[i];
                if (rule.Element != element || !IsOwnerPresent(rule.Owner))
                    continue;

                AnnounceOnce(i, rule);
                return true;
            }

            return false;
        }

        private static bool IsOwnerPresent(string owner) =>
            owner == LethalHudName && IsLethalHudPresent();

        /// <summary>One Info per element, on the first query that actually yields.</summary>
        private static void AnnounceOnce(int index, YieldRule rule)
        {
            bool[] logged = _elementLogged;
            if (logged == null || index >= logged.Length || logged[index])
                return;

            logged[index] = true;
            UiPlugin.Log?.LogInfo(
                $"UI coverage '{rule.Element}' yields to {rule.Owner} (mode Auto). Set "
                + $"'{rule.ConfigKey} = On' in com.y4ngz.ui.cfg to override.");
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

            if (_lethalHudPresent && !_lethalHudAdvised)
            {
                _lethalHudAdvised = true;
                UiPlugin.Log?.LogInfo(
                    "LethalHUD detected. Y4NGZUI keeps drawing its own health, stamina, weight and "
                    + "battery readouts, so LethalHUD's equivalents will overlap the Y4NGZ player "
                    + "HUD; disable them in LethalHUD.cfg if you want only one set. Advisory only - "
                    + "nothing is changed automatically.");
            }

            return _lethalHudPresent;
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

        private readonly struct YieldRule
        {
            internal YieldRule(UiCoverageElement element, string owner, string configKey)
            {
                Element = element;
                Owner = owner;
                ConfigKey = configKey;
            }

            internal UiCoverageElement Element { get; }
            internal string Owner { get; }

            /// <summary>The key in "07 - UI Coverage" a user sets to On to override this row.</summary>
            internal string ConfigKey { get; }
        }
    }
}
