using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        // IC-HELP: while Immersive's frame draws the chat, the Idle Fade Chat row and the Chat idle opacity row say the
        // chat keeps its own levels; without the frame chat both read their own text. Each line fits the help line.
        private static void ChatHelpSaysTheFrameChatKeepsItsLevels(Fixture fixture, Action<bool, string> assert)
        {
            StubThemePackage immersive = null;
            try
            {
                StockPartOwnershipRows.Begin(new HashSet<string>(), HudTheme.Immersive, false);
                immersive = TestThemePackages.InstallImmersive();
                immersive.ChatRenderer = new FrameChatRenderer();
                HudThemePackages.RefreshRenderers();
                NativeSettingsRegistry registry = Builtins();
                HudSettingsControl chat = Find(registry, ChatIdleId);
                HudSettingsControl opacity = Find(registry, ChatOpacityId);
                bool framed = HudThemePackages.Active?.Theme == HudTheme.Immersive && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat);
                string chatText = chat.Description;
                string opacityText = opacity.Description;
                assert(framed
                    && chatText == "Under Immersive the chat keeps its own levels: Follow HUD, Vanilla and Fade when idle leave it; Hide when idle and Minimal hide it at rest."
                    && opacityText == "Under Immersive the chat keeps its own levels; this opacity does not dim it."
                    && chatText.Length <= 150 && opacityText.Length <= 150,
                    $"IC-HELP: while Immersive's frame draws the chat (drawn: {framed}) the Chat row must say only Hide when idle and Minimal hide it at rest and the Chat idle opacity row that it does not dim it (got '{chatText}' and '{opacityText}').");

                immersive.ChatRenderer = null;
                HudThemePackages.RefreshRenderers();
                assert(chat.Description == OwnHelpOf(ChatIdleId)
                    && opacity.Description == "Opacity the chat rests at once it goes quiet, with Fade when idle or the Hairline theme; 0 hides it until the next message.",
                    "IC-HELP: under Immersive without a frame chat both chat rows must read their own text.");
            }
            finally
            {
                if (immersive != null)
                    immersive.ChatRenderer = null;
                HudThemePackages.RefreshRenderers();
                StockPartOwnershipRows.Reset();
            }
        }

        // The frame chat's renderer as far as ownership goes: Immersive renders the chat.
        private sealed class FrameChatRenderer : HudSurfaceRenderer
        {
            public override HudSurfaceAttachment Attach(Transform root) => null;
        }
    }
}
