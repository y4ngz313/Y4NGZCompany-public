using System;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C2: a stock HUD part that is not a <see cref="HudSurface"/> of its own and that another mod draws, so
    /// Y4NGZUI leaves it alone (<see cref="HudKnownOwnerRegistration.StockPartRules"/>).
    /// </summary>
    internal enum StockPart
    {
        /// <summary>The stock chat: its log, input field and typing indicator.</summary>
        Chat,

        /// <summary>The stock weight counter.</summary>
        Weight,

        /// <summary>The stock sprint meter (<c>TopLeftCorner/SprintMeter</c>).</summary>
        SprintMeter,

        /// <summary>The stock injury overlay (<c>TopLeftCorner/SelfRed</c>).</summary>
        SelfRed,

        /// <summary>InsanityDisplay's meter, a clone of the sprint meter named <c>InsanityMeter</c>.</summary>
        InsanityMeter,

        /// <summary>Oxygen's meter, a clone of the sprint meter named <c>OxygenMeter</c>.</summary>
        OxygenMeter,

        /// <summary>The stock HANDS FULL text (<c>HUDManager.holdingTwoHandedItem</c>).</summary>
        HandsFull,

        /// <summary>The stock scan markers' fade-in.</summary>
        ScanFade,
    }

    /// <summary>The runtime's (surface, plugin GUID) pairs, shared by initialization and headless regressions.</summary>
    internal static class HudKnownOwnerRegistration
    {
        internal const string LethalHudGuid = "LethalHUD";
        internal const string NiceChatGuid = "taffyko.NiceChat";
        internal const string EladsHudGuid = "me.eladnlg.customhud";
        internal const string PlayerHudTweaksGuid = "Swaggies.PlayerHUDTweaks";
        internal const string InsanityDisplayGuid = "InsanityDisplay.Confusified.com.GitHub";
        internal const string OxygenGuid = "consequential.Oxygen";

        // #1882 F13: LethalHUD takes no Notifications, so Hairline draws tips, notices and status effects beside it;
        // only the stock HANDS FULL route yields to it (StockPart.HandsFull below).
        internal static readonly YieldRule[] Rules =
        {
            new YieldRule(HudSurface.Chat, LethalHudGuid, "Chat Coverage"),
            new YieldRule(HudSurface.Compass, LethalHudGuid, "Compass Coverage"),
            new YieldRule(HudSurface.Clock, LethalHudGuid, "Status Text Coverage"),
            new YieldRule(HudSurface.Vitals, EladsHudGuid, null),
            new YieldRule(HudSurface.Vitals, LethalHudGuid, null),
            // #1882 C4: Hairline draws Oxygen's and InsanityDisplay's meters as bars in its own vitals. Only an Oxygen reader
            // that cannot bind hands the vitals to Oxygen, so its own meter shows; InsanityDisplay's value is the game's own,
            // so it gets no rule.
            new YieldRule(HudSurface.Vitals, OxygenGuid, null, OxygenMeterReader.SharedUnbound),
            new YieldRule(HudSurface.Hotbar, "FlipMods.ReservedItemSlotCore", null),
            new YieldRule(HudSurface.Hotbar, "FlipMods.HotbarPlus", null),
            new YieldRule(HudSurface.Chat, NiceChatGuid, "Chat Coverage"),
        };

        /// <summary>
        /// #1882 C2: (stock part, plugin GUID): the stock parts each mod draws. While one of them is loaded the part is
        /// foreign (<see cref="IsStockPartForeign"/>): the colour preset never tints it and our pulse, fade or route on it
        /// steps aside. LethalHUD needs no tint rows: while it is loaded no part is tinted
        /// (<see cref="PresetTintSuspendedByLethalHud"/>).
        /// </summary>
        internal static readonly StockPartRule[] StockPartRules =
        {
            new StockPartRule(StockPart.Weight, LethalHudGuid),
            new StockPartRule(StockPart.HandsFull, LethalHudGuid),
            new StockPartRule(StockPart.ScanFade, LethalHudGuid),
            new StockPartRule(StockPart.Weight, PlayerHudTweaksGuid),
            new StockPartRule(StockPart.SprintMeter, PlayerHudTweaksGuid),
            new StockPartRule(StockPart.SelfRed, PlayerHudTweaksGuid),
            new StockPartRule(StockPart.SprintMeter, InsanityDisplayGuid),
            new StockPartRule(StockPart.InsanityMeter, InsanityDisplayGuid),
            new StockPartRule(StockPart.SprintMeter, OxygenGuid),
            new StockPartRule(StockPart.OxygenMeter, OxygenGuid),
            new StockPartRule(StockPart.Chat, NiceChatGuid),
        };

        private const int StockPartCount = (int)StockPart.ScanFade + 1;
        private static readonly bool[] PartForeign = new bool[StockPartCount];
        private static Func<string, bool> _pluginLoaded;
        private static bool _partsResolved;
        private static bool _anyPartForeign;
        private static bool _lethalHudLoaded;

        /// <summary>
        /// Registers every rule with Core's resolver. A rule yields while its owner is loaded (<paramref name="ownerLoaded"/>)
        /// and its <see cref="YieldRule.OnlyWhen"/> holds; only then is <paramref name="yielded"/> told, so a rule whose
        /// condition fails reports not loaded and announces nothing. The game and the regressions run this same check.
        /// </summary>
        internal static void RegisterKnownOwners(Func<int, bool> ownerLoaded, Action<int> yielded = null)
        {
            for (int i = 0; i < Rules.Length; i++)
            {
                int index = i;
                HudSurfaceOwnership.RegisterKnownOwner(
                    Rules[i].Surface, Rules[i].Owner, () => Yields(index, ownerLoaded, yielded));
            }
        }

        /// <summary>#1882 C4: a rule's extra condition; true without one, false when it throws (as Core treats a throwing check).</summary>
        internal static bool OnlyWhenHolds(YieldRule rule)
        {
            Func<bool> onlyWhen = rule.OnlyWhen;
            if (onlyWhen == null)
                return true;

            try
            {
                return onlyWhen();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool Yields(int index, Func<int, bool> ownerLoaded, Action<int> yielded)
        {
            if (!ownerLoaded(index) || !OnlyWhenHolds(Rules[index]))
                return false;

            yielded?.Invoke(index);
            return true;
        }

        /// <summary>
        /// #1882 C2: installs the plugin-presence check (by GUID) behind every stock-part answer and drops the cached
        /// answers: ModCompatArbitration's presence checks in the game, a GUID set in the regressions. With none
        /// installed every part is ours and nothing is cached. Plugin presence is fixed after chainloading, so the
        /// answers are filled once, on the first read, which comes at HUDManager.Start or later.
        /// </summary>
        internal static void InstallStockPartProbe(Func<string, bool> pluginLoaded)
        {
            _pluginLoaded = pluginLoaded;
            _partsResolved = false;
            _anyPartForeign = false;
            _lethalHudLoaded = false;
            Array.Clear(PartForeign, 0, PartForeign.Length);
        }

        /// <summary>The installed presence check, so its owner retracts only its own.</summary>
        internal static Func<string, bool> StockPartProbe => _pluginLoaded;

        /// <summary>#1882 C2: whether a loaded mod draws <paramref name="part"/>. An array read once filled.</summary>
        internal static bool IsStockPartForeign(StockPart part)
        {
            return (uint)part < StockPartCount && ResolveStockParts() && PartForeign[(int)part];
        }

        /// <summary>#1882 C2: whether any stock part is foreign; false on a profile with none of these mods.</summary>
        internal static bool AnyStockPartForeign => ResolveStockParts() && _anyPartForeign;

        /// <summary>
        /// #1882 C2: the plugin GUID of the first loaded mod that draws <paramref name="part"/>, for help text; null
        /// while none does (or no presence check is installed).
        /// </summary>
        internal static string StockPartOwnerOf(StockPart part)
        {
            Func<string, bool> pluginLoaded = _pluginLoaded;
            if (pluginLoaded == null)
                return null;

            for (int i = 0; i < StockPartRules.Length; i++)
            {
                if (StockPartRules[i].Part == part && IsLoaded(pluginLoaded, StockPartRules[i].Owner))
                    return StockPartRules[i].Owner;
            }
            return null;
        }

        /// <summary>
        /// #1882 C2 (decision [a]): while LethalHUD is loaded the colour preset tints nothing on the stock HUD under the
        /// Vanilla theme, which then looks as on the Vanilla preset; the saved preset is never rewritten. Read by the
        /// tint pass and, for its help line, by the settings page.
        /// </summary>
        internal static bool PresetTintSuspendedByLethalHud => ResolveStockParts() && _lethalHudLoaded;

        /// <summary>#1882 C2: the colour preset may tint <paramref name="part"/>: the tint is on and no loaded mod draws it.</summary>
        internal static bool MayPresetTint(StockPart part) => !PresetTintSuspendedByLethalHud && !IsStockPartForeign(part);

        /// <summary>
        /// #1882 C2: the owner the stock HUD's preset tint answers to for <paramref name="surface"/>:
        /// <see cref="HudSurfaceOwnership.OwnerOf"/>, unless that is the stock HUD, then
        /// <see cref="HudSurfaceOwnership.ThirdPartyOwnerOf"/>. Under a themed HUD this is exactly
        /// <see cref="HudSurfaceOwnership.OwnerOf"/>; under the Vanilla theme it names a loaded registered third party.
        /// </summary>
        internal static HudSurfaceOwner PresetTintOwnerOf(HudSurface surface)
        {
            HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(surface);
            return owner.Kind == HudSurfaceOwnerKind.Stock ? HudSurfaceOwnership.ThirdPartyOwnerOf(surface) : owner;
        }

        // Fills the answers once per installed check; false, caching nothing, while none is installed.
        private static bool ResolveStockParts()
        {
            if (_partsResolved)
                return true;

            Func<string, bool> pluginLoaded = _pluginLoaded;
            if (pluginLoaded == null)
                return false;

            for (int i = 0; i < StockPartRules.Length; i++)
            {
                if (IsLoaded(pluginLoaded, StockPartRules[i].Owner))
                {
                    PartForeign[(int)StockPartRules[i].Part] = true;
                    _anyPartForeign = true;
                }
            }

            _lethalHudLoaded = IsLoaded(pluginLoaded, LethalHudGuid);
            _partsResolved = true;
            return true;
        }

        private static bool IsLoaded(Func<string, bool> pluginLoaded, string guid)
        {
            try
            {
                return pluginLoaded(guid);
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal readonly struct YieldRule
        {
            internal YieldRule(HudSurface surface, string owner, string configKey, Func<bool> onlyWhen = null)
            {
                Surface = surface;
                Owner = owner;
                ConfigKey = configKey;
                OnlyWhen = onlyWhen;
            }

            internal HudSurface Surface { get; }
            internal string Owner { get; }
            internal string ConfigKey { get; }

            /// <summary>#1882 C4: an extra condition on top of the owner being loaded; null for none.</summary>
            internal Func<bool> OnlyWhen { get; }
        }

        internal readonly struct StockPartRule
        {
            internal StockPartRule(StockPart part, string owner)
            {
                Part = part;
                Owner = owner;
            }

            internal StockPart Part { get; }
            internal string Owner { get; }
        }
    }
}
