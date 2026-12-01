using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (D6): the hotbar's item artwork is never restyled, in any HUD theme. Drives the
    /// production <see cref="HotbarThemeTargets"/> (linked) through Core's real theme publisher and
    /// ownership resolver, with a stand-in for the pass that reaches the hotbar: the recolor's HUD
    /// pass (behind the non-Default preset: the hotbar frames' role ink, then the HUD-wide tint walk,
    /// which skips what <see cref="HotbarThemeTargets.IsItemArtwork"/> names and what already carries
    /// the role ink, as <c>ApplyGraphic</c> does). Every item icon starts with a role ink an earlier
    /// pass left on it.
    /// </summary>
    internal static class HotbarItemArtworkRows
    {
        private const int SlotCount = 4;

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                foreach (HudTheme theme in Enum.GetValues<HudTheme>())
                    ItemArtworkCarriesNoThemeUnder(theme, assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void ItemArtworkCarriesNoThemeUnder(HudTheme theme, Action<bool, string> assert)
        {
            Reset();
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.PublishHudTheme(theme);
            HudSurfaceOwnership.Resolve();

            var hotbar = new Hotbar();

            // HUDManager.Start: the recolor's postfix.
            RecolorPass(hotbar);

            // A preset change re-runs it.
            UiThemeState.Publish(HudColorPreset.Green);
            RecolorPass(hotbar);

            // #1523 P2: the color preset applies only under Vanilla. Under any other theme the effective
            // preset is Default, so the recolor pass does not run and HotbarThemeMeshEffect draws no role
            // ink: an effect an earlier pass left on an icon is inert there, and no frame takes one.
            bool presetApplies = UiThemeState.CurrentPreset != HudColorPreset.Default;
            assert(presetApplies == (HudThemePackages.Active == null),
                $"T5: under HUD Theme {theme} the configured Green must apply only while Vanilla is the active theme "
                + $"(effective preset {UiThemeState.CurrentPreset}, active package {HudThemePackages.Active?.Theme.ToString() ?? "none"}).");

            bool iconInked = hotbar.UtilityIcon.RoleInk;
            bool iconTinted = !Same(hotbar.UtilityIcon.Color, Color.white);
            for (int i = 0; i < SlotCount; i++)
            {
                iconInked |= hotbar.SlotIcons[i].RoleInk;
                iconTinted |= !Same(hotbar.SlotIcons[i].Color, Color.white);
            }

            assert(!(presetApplies && iconInked),
                $"T5: under HUD Theme {theme} with a non-Default preset, no hotbar item icon may draw the HUD color "
                + $"role ink, including one an earlier pass attached (utility icon: {hotbar.UtilityIcon.RoleInk}, "
                + $"slot icons: {Inks(hotbar.SlotIcons)}).");
            assert(!iconTinted,
                $"T5: under HUD Theme {theme} with a non-Default preset, no recolor pass may tint hotbar item icons "
                + $"(utility icon {Describe(hotbar.UtilityIcon.Color)}).");

            bool framesInked = hotbar.UtilityFrame.RoleInk;
            bool anyFrameInked = framesInked;
            for (int i = 0; i < SlotCount; i++)
            {
                framesInked &= hotbar.SlotFrames[i].RoleInk;
                anyFrameInked |= hotbar.SlotFrames[i].RoleInk;
            }

            if (presetApplies)
            {
                assert(framesInked,
                    $"T5: under HUD Theme {theme} with a non-Default preset, every hotbar slot frame and the utility frame "
                    + "must keep the HUD color role ink.");
            }
            else
            {
                assert(!anyFrameInked,
                    $"T5: under HUD Theme {theme} the color preset does not apply, so no hotbar frame may take the HUD "
                    + "color role ink.");
            }
        }

        // VanillaUiThemePolish.ApplyHud behind RecoloringEnabled(): ApplyHotbar, then the tint walk.
        private static void RecolorPass(Hotbar hotbar)
        {
            if (UiThemeState.CurrentPreset == HudColorPreset.Default)
                return;

            HotbarThemeTargets.Apply(
                hotbar.SlotFrames, hotbar.SlotIcons, hotbar.UtilityFrame, hotbar.UtilityIcon, Attach, Strip);

            foreach (HotbarGraphic graphic in hotbar.All)
            {
                if (HotbarThemeTargets.IsItemArtwork(graphic, hotbar.SlotIcons, hotbar.UtilityIcon))
                    continue;
                if (graphic.RoleInk)
                    continue;
                graphic.Color = UiThemeState.Accent;
            }
        }

        private static void Attach(HotbarGraphic graphic, int slotIndex)
        {
            graphic.RoleInk = true;
        }

        private static void Strip(HotbarGraphic graphic)
        {
            graphic.RoleInk = false;
        }

        private static string Inks(HotbarGraphic[] graphics)
        {
            var parts = new string[graphics.Length];
            for (int i = 0; i < graphics.Length; i++)
                parts[i] = graphics[i].RoleInk.ToString();
            return string.Join(", ", parts);
        }

        private static bool Same(Color a, Color b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        private static string Describe(Color c)
        {
            return $"({c.r:0.###}, {c.g:0.###}, {c.b:0.###}, {c.a:0.###})";
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        /// <summary>One hotbar Graphic: its color and whether the role-ink effect is on it.</summary>
        private sealed class HotbarGraphic
        {
            internal Color Color = Color.white;
            internal bool RoleInk;
        }

        private sealed class Hotbar
        {
            internal readonly HotbarGraphic[] SlotFrames = New(SlotCount, inked: false);
            internal readonly HotbarGraphic[] SlotIcons = New(SlotCount, inked: true);
            internal readonly HotbarGraphic UtilityFrame = new HotbarGraphic();
            internal readonly HotbarGraphic UtilityIcon = new HotbarGraphic { RoleInk = true };

            internal HotbarGraphic[] All
            {
                get
                {
                    var all = new HotbarGraphic[SlotCount * 2 + 2];
                    SlotFrames.CopyTo(all, 0);
                    SlotIcons.CopyTo(all, SlotCount);
                    all[SlotCount * 2] = UtilityFrame;
                    all[SlotCount * 2 + 1] = UtilityIcon;
                    return all;
                }
            }

            private static HotbarGraphic[] New(int count, bool inked)
            {
                var graphics = new HotbarGraphic[count];
                for (int i = 0; i < count; i++)
                    graphics[i] = new HotbarGraphic { RoleInk = inked };
                return graphics;
            }
        }
    }
}
