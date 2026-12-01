using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1631 (SB1): real idle/coverage precedence and the stock compass holder over the real suppression registry.
internal static class ElementVisibilityRows
{
    internal static void Run(Action<bool, string> check)
    {
        var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "ElementVisibilityRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
        {
            SaveOnConfigSet = false,
        };
        HudIdleFadeSettings.BindConfig(config);
        UiCoverageSettings.BindConfig(config);
        ConfigEntryBase[] entries =
        {
            HudIdleFadeSettings.Enabled, HudIdleFadeSettings.Chat, HudIdleFadeSettings.DelaySeconds,
            HudIdleFadeSettings.FadeSeconds, HudIdleFadeSettings.RestingOpacity,
            UiCoverageSettings.ChatIdleOpacity, UiCoverageSettings.CompassVisibility, UiCoverageSettings.CompassCoverage,
        };
        var originals = new object[entries.Length];
        var saving = new Dictionary<ConfigFile, bool>();
        for (int i = 0; i < entries.Length; i++)
        {
            originals[i] = entries[i].BoxedValue;
            ConfigFile owner = entries[i].ConfigFile;
            if (!saving.ContainsKey(owner))
                saving.Add(owner, owner.SaveOnConfigSet);
            owner.SaveOnConfigSet = false;
        }

        HUDManager previous = HUDManager.Instance;
        HudThemeContractRows.Reset();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudSurfaceOwnership.ModeProvider = UiCoverageSettings.SurfaceMode;
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        HudIdleFadeSettings.RestingOpacity.Value = 0.3f;
        UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
        HudIdleFade.Initialize();
        try
        {
            ChatFadeUsesItsRestAndCoverageStandsDown(check);
            MasterOffIgnoresEveryChatIdleMode(check);
            ChatFollowKeepsExistingPolicy(check);
            ChatOwnershipChangeDoesNotRestoreAnOldTarget(check);
            CompassHiddenHandsBackOnToggleAndThemeChange(check);
            CompassResetAndReplacementReleaseOnlyItsOwnHold(check);
        }
        finally
        {
            CompassHidden.ResetForSession();
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
            for (int i = 0; i < entries.Length; i++)
                entries[i].BoxedValue = originals[i];
            foreach (KeyValuePair<ConfigFile, bool> item in saving)
                item.Key.SaveOnConfigSet = item.Value;
            HudIdleFade.Shutdown();
            HUDManager.Instance = previous;
            HudThemeContractRows.Reset();
        }
    }

    private static void ChatFadeUsesItsRestAndCoverageStandsDown(Action<bool, string> check)
    {
        HudIdleFadeSettings.Enabled.Value = true;
        foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
        {
            UiThemeState.PublishHudTheme(theme);
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Fade;
            UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
            HUDElement chat = Element("Chat", 0.13f);
            var hud = new HUDManager { Chat = chat };
            HUDManager.Instance = hud;
            var targets = new Dictionary<HUDElement, float> { [chat] = 0.2f };
            HudIdleFade.Reset();
            var coverage = new ChatIdleOpacityOverride();
            coverage.Enforce(chat);
            check(chat.targetAlpha == 0.13f,
                $"SB1-C4a: explicit Chat Fade under {theme} must prevent coverage from rewriting vanilla's settle-band target.");
            HudIdleFade.Frame(hud, true, 1.5f, targets);
            check(chat.targetAlpha == 0.04f,
                $"SB1-C4b: explicit Chat Fade under {theme} must rest at Chat Idle Opacity, not the global 0.3 above vanilla's 0.2.");
            UiCoverageSettings.ChatIdleOpacity.Value = 0.07f;
            HudIdleFade.Frame(hud, true, 0f, targets);
            check(chat.targetAlpha == 0.07f,
                $"SB1-C4c: changing Chat Idle Opacity under {theme} must update an already-resting chat without activity or a restart.");
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Hide;
            chat.targetAlpha = 0.13f;
            coverage.Enforce(chat);
            bool untouched = chat.targetAlpha == 0.13f;
            HudIdleFade.Frame(hud, true, 0f, targets);
            check(untouched && chat.targetAlpha == 0f,
                $"SB1-C4d: Chat Hide under {theme} must retain idle ownership and settle at zero rather than coverage opacity.");
        }
        HudIdleFadeSettings.Enabled.Value = false;
    }

    // #1882 (R2): Enabled is the master. With it off the Chat's Fade, Hide and Minimal are ignored: the idle driver stays
    // off and coverage's settle-band override keeps working (Chat Idle Opacity stays live), exactly as under Follow, the
    // shipped default, in both themes.
    private static void MasterOffIgnoresEveryChatIdleMode(Action<bool, string> check)
    {
        foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
        {
            UiThemeState.PublishHudTheme(theme);
            HudIdleFadeSettings.Enabled.Value = false;
            UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
            foreach (HudIdleMode mode in new[]
                { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide, HudIdleMode.Minimal })
            {
                HudIdleFadeSettings.Chat.Value = mode;
                HUDElement chat = Element("Chat", 0.13f);
                var hud = new HUDManager { Chat = chat };
                HUDManager.Instance = hud;
                var targets = new Dictionary<HUDElement, float> { [chat] = 0.2f };
                HudIdleFade.Reset();
                var coverage = new ChatIdleOpacityOverride();
                coverage.Enforce(chat);
                bool covered = chat.targetAlpha == 0.04f;
                HudIdleFade.Frame(hud, true, 5f, targets);
                bool noIdle = !HudIdleFade.Active && chat.targetAlpha == 0.04f
                    && HudIdleFade.Effective(chat, 0.2f) == 0.2f;
                coverage.Release(chat);
                check(covered && noIdle && chat.targetAlpha == 0.13f
                        && !ChatMinimal.Applies(HudSurfaceOwner.Stock) && !ChatMinimal.Applies(HudSurfaceOwner.Y4ngzUi),
                    $"R2-M1: with the master off, Chat {mode} under {theme} must leave the idle fade inactive, keep coverage's "
                    + "Chat Idle Opacity override live with its exact hand-back, and never apply Minimal.");
            }
        }
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
    }

    private static void ChatFollowKeepsExistingPolicy(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
        foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Never })
        {
            HudIdleFadeSettings.Chat.Value = mode;
            HudIdleFadeSettings.Enabled.Value = false;
            HUDElement chat = Element("Chat", 0.13f);
            var coverage = new ChatIdleOpacityOverride();
            coverage.Enforce(chat);
            bool covered = chat.targetAlpha == 0.04f;
            coverage.Release(chat);
            check(covered && chat.targetAlpha == 0.13f,
                $"SB1-C5a: Chat {mode} must retain coverage's settle opacity and exact hand-back.");
            foreach (float target in new[] { 0f, 0.05f, 0.2f, 1f })
            {
                chat.targetAlpha = target;
                coverage.Enforce(chat);
                check(chat.targetAlpha == target,
                    $"SB1-C5b: Chat {mode} coverage must leave non-settle target {target} unchanged.");
            }
        }

        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        HudIdleFadeSettings.Enabled.Value = true;
        HUDElement followed = Element("Chat", 0.2f);
        var hud = new HUDManager { Chat = followed };
        HUDManager.Instance = hud;
        HudIdleFade.Reset();
        HudIdleFade.Frame(hud, true, 1.5f, new Dictionary<HUDElement, float> { [followed] = 0.2f });
        check(followed.targetAlpha == 0.2f,
            "SB1-C5c: Follow with global fading on must keep the global resting policy, capped by vanilla's 0.2, rather than take explicit Chat Fade's opacity.");
        HudIdleFadeSettings.Enabled.Value = false;
    }

    private static void ChatOwnershipChangeDoesNotRestoreAnOldTarget(Action<bool, string> check)
    {
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        HUDElement chat = Element("Chat", 0.13f);
        var coverage = new ChatIdleOpacityOverride();
        coverage.Enforce(chat);
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Fade;
        chat.targetAlpha = 0.04f;
        coverage.Release(chat);
        check(chat.targetAlpha == 0.04f,
            "SB1-C6: coverage hand-back after enabling explicit Chat Fade must not restore its stale pre-idle target.");
        HudIdleFadeSettings.Enabled.Value = false;
    }

    private static void CompassHiddenHandsBackOnToggleAndThemeChange(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiCoverageSettings.CompassCoverage.Value = "Auto";
        UiCoverageSettings.CompassVisibility.Value = "Hidden";
        HUDElement compass = Element("Compass", 0.12f);
        CompassHidden.Apply(compass);
        check(HudSuppressionRegistry.IsHeldBy(compass.canvasGroup, CompassHidden.Holder)
            && compass.targetAlpha == 0f && compass.canvasGroup.alpha == 0f,
            "SB1-C7a: Hidden must hold the stock compass immediately even with coverage inactive under Vanilla.");
        HudSuppressionRegistry.UpdateHeldTarget(compass, 0.8f);
        compass.targetAlpha = 0.8f;
        CompassHidden.Apply(compass);
        UiCoverageSettings.CompassVisibility.Value = "Vanilla";
        CompassHidden.Apply(compass);
        check(!HudSuppressionRegistry.IsHeldBy(compass.canvasGroup, CompassHidden.Holder)
            && compass.targetAlpha == 0.8f && compass.canvasGroup.alpha == 0.12f,
            "SB1-C7b: toggling Show compass on must drop its holder and restore the latest vanilla target, not the hidden zero.");

        UiCoverageSettings.CompassVisibility.Value = "Hidden";
        CompassHidden.Apply(compass);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        CompassHidden.Apply(compass);
        check(UiCoverageArbiter.IsActive(UiCoverageElement.Compass)
            && !HudSuppressionRegistry.IsHeldBy(compass.canvasGroup, CompassHidden.Holder)
            && compass.targetAlpha == 0.8f,
            "SB1-C7c: changing to active Hairline coverage must release the stock-only holder for the coverage path to take over.");
        UiCoverageSettings.CompassCoverage.Value = "Off";
        CompassHidden.Apply(compass);
        check(HudSuppressionRegistry.IsHeldBy(compass.canvasGroup, CompassHidden.Holder)
            && compass.targetAlpha == 0f,
            "SB1-C7d: Hidden must retake the stock compass when coverage is disabled without changing the theme.");
        CompassHidden.ResetForSession();
    }

    private static void CompassResetAndReplacementReleaseOnlyItsOwnHold(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiCoverageSettings.CompassVisibility.Value = "Hidden";
        HUDElement old = Element("OldCompass", 0.12f);
        HUDElement next = Element("NextCompass", 0.6f);
        CompassHidden.Apply(old);
        CompassHidden.Apply(next);
        check(!HudSuppressionRegistry.IsHeldBy(old.canvasGroup, CompassHidden.Holder)
            && old.targetAlpha == 0.12f && old.canvasGroup.alpha == 0.12f
            && HudSuppressionRegistry.IsHeldBy(next.canvasGroup, CompassHidden.Holder),
            "SB1-C8a: replacing the HUD must return the previous compass and hold only the new one.");
        HudSuppressionRegistry.Suppress(next.canvasGroup, HudSuppressionHolders.MonitorTakeover, next);
        CompassHidden.ResetForSession();
        check(!HudSuppressionRegistry.IsHeldBy(next.canvasGroup, CompassHidden.Holder)
            && HudSuppressionRegistry.IsHeldBy(next.canvasGroup, HudSuppressionHolders.MonitorTakeover)
            && next.canvasGroup.alpha == 0f && next.targetAlpha == 0f,
            "SB1-C8b: session reset must remove CompassHidden without releasing another holder or revealing the compass.");
        HudSuppressionRegistry.Release(next.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        check(next.targetAlpha == 0.6f && next.canvasGroup.alpha == 0.6f,
            "SB1-C8c: after session reset, the last co-holder must restore the original compass rather than a stale hidden snapshot.");
    }

    private static HUDElement Element(string name, float alpha)
    {
        var group = new GameObject(name).AddComponent<CanvasGroup>();
        group.alpha = alpha;
        return new HUDElement { canvasGroup = group, targetAlpha = alpha };
    }
}
