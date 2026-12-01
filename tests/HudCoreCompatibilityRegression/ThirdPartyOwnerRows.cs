using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1882 C2: Core's HudSurfaceOwnership.ThirdPartyOwnerOf, the owner a stock-level Y4NGZ feature steps aside for: under a
// themed HUD it is OwnerOf when that is a third party, else Stock; under the Vanilla theme it is the first loaded registered
// third party, coverage modes ignored. Then the Minimal chat, which reads it, over the runtime's real registrations.
internal static class ThirdPartyOwnerRows
{
    private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            ThemedAnswerIsTheThirdPartyOwnerOrStock(check);
            VanillaAnswerIsTheFirstLoadedOwnerAndIgnoresModes(check);
            InvalidSurfacesAndResetAnswerStock(check);
            OwnershipChangedFiresWhenOnlyTheThirdPartyAnswerMoves(check);
            ChatMinimalStepsAsideForAChatModUnderEveryTheme(check);
        }
        finally
        {
            HudThemeContractRows.Reset();
        }
    }

    private static void ThemedAnswerIsTheThirdPartyOwnerOrStock(Action<bool, string> check)
    {
        HudSurfaceMode mode = HudSurfaceMode.Auto;
        Begin(id => id == "ChatHud", () => mode);
        foreach (HudSurfaceMode m in new[] { HudSurfaceMode.Auto, HudSurfaceMode.On, HudSurfaceMode.Off })
        {
            mode = m;
            HudSurfaceOwnership.Resolve();
            HudSurfaceOwner expected = m == HudSurfaceMode.Auto ? HudSurfaceOwner.ThirdParty("ChatHud") : HudSurfaceOwner.Stock;
            bool agrees = true;
            foreach (HudSurface surface in Surfaces)
            {
                HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(surface);
                agrees &= HudSurfaceOwnership.ThirdPartyOwnerOf(surface)
                    == (owner.Kind == HudSurfaceOwnerKind.ThirdParty ? owner : HudSurfaceOwner.Stock);
            }

            check(agrees && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == expected,
                $"C2-TP-C1: under Hairline with Chat {m}, ThirdPartyOwnerOf must equal OwnerOf for a third party and be Stock for Y4NGZUI or the stock HUD.");
        }
    }

    private static void VanillaAnswerIsTheFirstLoadedOwnerAndIgnoresModes(Action<bool, string> check)
    {
        var loaded = new HashSet<string> { "ChatHud", "SecondChatHud" };
        HudSurfaceMode mode = HudSurfaceMode.On;
        Begin(loaded.Contains, () => mode);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        foreach (HudSurfaceMode m in new[] { HudSurfaceMode.On, HudSurfaceMode.Off, HudSurfaceMode.Auto })
        {
            mode = m;
            HudSurfaceOwnership.Resolve();
            check(HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("ChatHud"),
                $"C2-TP-C2: under Vanilla with Chat {m}, the chat stays stock but its third-party owner is the first loaded one.");
        }

        loaded.Remove("ChatHud");
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("SecondChatHud"),
            "C2-TP-C2: under Vanilla the next loaded registered owner answers once the first is gone.");
        loaded.Clear();
        HudSurfaceOwnership.Resolve();
        bool allStock = true;
        foreach (HudSurface surface in Surfaces)
            allStock &= HudSurfaceOwnership.ThirdPartyOwnerOf(surface) == HudSurfaceOwner.Stock;
        check(allStock, "C2-TP-C2: under Vanilla with no registered owner loaded every surface answers Stock.");
    }

    private static void InvalidSurfacesAndResetAnswerStock(Action<bool, string> check)
    {
        Begin(_ => true, () => HudSurfaceMode.Auto);
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("ChatHud")
            && HudSurfaceOwnership.ThirdPartyOwnerOf((HudSurface)(-1)) == HudSurfaceOwner.Stock
            && HudSurfaceOwnership.ThirdPartyOwnerOf((HudSurface)HudSurfaces.Count) == HudSurfaceOwner.Stock,
            "C2-TP-C3: a surface outside the enum must answer Stock.");
        HudThemeContractRows.Reset();
        check(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock,
            "C2-TP-C3: ResetForTests must clear the third-party answers with the registrations.");
    }

    private static void OwnershipChangedFiresWhenOnlyTheThirdPartyAnswerMoves(Action<bool, string> check)
    {
        bool loaded = false;
        Begin(_ => loaded, () => HudSurfaceMode.Auto);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HudSurfaceOwnership.Resolve();
        int changes = 0;
        Action onChanged = () => changes++;
        HudSurfaceOwnership.OwnershipChanged += onChanged;
        try
        {
            loaded = true;
            HudSurfaceOwnership.Resolve();
            bool fired = changes == 1 && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty("ChatHud");
            HudSurfaceOwnership.Resolve();
            check(fired && changes == 1,
                "C2-TP-C4: under Vanilla a loaded owner moves only the third-party answer, which must raise OwnershipChanged once.");
        }
        finally
        {
            HudSurfaceOwnership.OwnershipChanged -= onChanged;
        }
    }

    private static void ChatMinimalStepsAsideForAChatModUnderEveryTheme(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            HudIdleFadeSettings.BindConfig(new ConfigFile(Path.Combine(root, "ThirdPartyOwnerRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            });
        }

        bool enabled = HudIdleFadeSettings.Enabled.Value;
        HudIdleMode chatMode = HudIdleFadeSettings.Chat.Value;
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        try
        {
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                foreach (string chatMod in new[] { HudKnownOwnerRegistration.NiceChatGuid, HudKnownOwnerRegistration.LethalHudGuid })
                {
                    BeginRuntime(new HashSet<string> { chatMod }, theme);
                    check(!ChatMinimal.Applies(),
                        $"C2-CM1: under {theme} the Minimal chat must leave {chatMod}'s chat alone.");
                }

                BeginRuntime(new HashSet<string>(), theme);
                check(ChatMinimal.Applies(),
                    $"C2-CM1: under {theme} with no chat mod loaded the Minimal chat applies as before.");
            }
        }
        finally
        {
            HudIdleFadeSettings.Enabled.Value = enabled;
            HudIdleFadeSettings.Chat.Value = chatMode;
        }
    }

    // Two Chat owners in registration order: ChatHud through its delegate, SecondChatHud through the plugin probe.
    private static void Begin(Func<string, bool> loaded, Func<HudSurfaceMode> chatMode)
    {
        HudThemeContractRows.Reset();
        HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat ? chatMode() : HudSurfaceMode.Auto;
        HudSurfaceOwnership.PluginLoadedProbe = loaded;
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "ChatHud", () => loaded("ChatHud"));
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "SecondChatHud");
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
    }

    private static void BeginRuntime(HashSet<string> loaded, HudTheme theme)
    {
        HudThemeContractRows.Reset();
        HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
        HudKnownOwnerRegistration.RegisterKnownOwners(index => loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        UiThemeState.PublishHudTheme(theme);
        HudSurfaceOwnership.Resolve();
    }
}
