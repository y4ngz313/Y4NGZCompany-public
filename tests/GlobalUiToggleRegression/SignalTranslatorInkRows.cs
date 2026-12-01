using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The stock signal translator text's ink (<see cref="StockRoleInk.TrySignalTranslatorInk"/>) under each HUD theme and
    /// colour preset, driven through Core's real theme publisher and package registry. The text's own writes are
    /// engine-side; <see cref="Sync"/> and <see cref="OnThemeChanged"/> replay VanillaUiThemePolish's
    /// ApplySignalTranslatorInk and OnThemeChanged over the real <see cref="StockRoleInk.StockSnapshots{TTarget}"/>,
    /// subscribed to the real <see cref="HudThemePackages.Changed"/> and <see cref="UiThemeState.ThemeChanged"/>. Its in-game
    /// result is human verification.
    /// </summary>
    internal static class SignalTranslatorInkRows
    {
        private static readonly Color StockColor = new Color(0.2f, 1f, 0.3f, 0.8f);

        private static readonly HudColorPreset[] Presets =
        {
            HudColorPreset.Default,
            HudColorPreset.Green,
            HudColorPreset.Blue,
            HudColorPreset.Signal,
            HudColorPreset.Mint,
        };

        private static StockRoleInk.StockSnapshots<Text> _snapshots;
        private static Text _text;

        internal static void Run(Action<bool, string> assert)
        {
            TestThemePackages.InstallCustomThemes();
            TestThemePackages.InstallImmersive();
            try
            {
                ImmersiveTakesTheFrameInkWhateverThePreset(assert);
                VanillaKeepsThePresetAccentAndHairlineTheStockColor(assert);
                SwitchesFollowTheThemeAndLeaveNothingBehind(assert);
            }
            finally
            {
                Stop();
                UiThemeState.ResetForTests();
            }
        }

        private static void ImmersiveTakesTheFrameInkWhateverThePreset(Action<bool, string> assert)
        {
            foreach (HudColorPreset preset in Presets)
            {
                Start(preset);
                UiThemeState.PublishHudTheme(HudTheme.Immersive);

                Color frame = ImmersiveStyle.Frame;
                assert(Exact(_text.Color, new Color(frame.r, frame.g, frame.b, StockColor.a)),
                    $"SI-1: under Immersive with colour preset {preset} the signal translator text must be the frame's ink "
                    + $"{nameof(ImmersiveStyle)}.{nameof(ImmersiveStyle.Frame)} {Show(frame)} at the text's own alpha (shows {Show(_text.Color)}).");
                Stop();
            }
        }

        private static void VanillaKeepsThePresetAccentAndHairlineTheStockColor(Action<bool, string> assert)
        {
            foreach (HudColorPreset preset in Presets)
            {
                Start(preset);
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                Color expected = Expected(HudTheme.Vanilla, preset);
                assert(Exact(_text.Color, expected),
                    $"SI-2: under Vanilla with colour preset {preset} the signal translator text must be "
                    + $"{(preset == HudColorPreset.Default ? "its stock color" : "the preset's Accent at its own alpha")} {Show(expected)} (shows {Show(_text.Color)}).");

                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                assert(Exact(_text.Color, StockColor),
                    $"SI-3: under Hairline (colour preset {preset} configured) the signal translator text must be its stock color "
                    + $"{Show(StockColor)} (shows {Show(_text.Color)}).");
                Stop();
            }
        }

        private static void SwitchesFollowTheThemeAndLeaveNothingBehind(Action<bool, string> assert)
        {
            HudTheme[] route =
            {
                HudTheme.Immersive, HudTheme.Vanilla, HudTheme.Immersive, HudTheme.Hairline, HudTheme.Immersive,
                HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Vanilla, HudTheme.Immersive,
            };

            foreach (HudColorPreset preset in Presets)
            {
                Start(preset);
                foreach (HudTheme theme in route)
                {
                    UiThemeState.PublishHudTheme(theme);
                    Color expected = Expected(theme, preset);
                    assert(Exact(_text.Color, expected),
                        $"SI-4: switching to {theme} under colour preset {preset} the signal translator text must show "
                        + $"{Show(expected)} (shows {Show(_text.Color)}).");

                    bool inked = theme == HudTheme.Immersive || (theme == HudTheme.Vanilla && StockTintPolicy.Tints(preset));
                    assert(inked == _snapshots.TryGet(_text.Id, _text, out _),
                        $"SI-4: switching to {theme} under colour preset {preset} the text must "
                        + $"{(inked ? "hold" : "hold no")} stock snapshot (an override left behind outlives the theme).");
                }

                // The theme change that moves the effective preset, then the preset change itself.
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                UiThemeState.Publish(HudColorPreset.Default);
                assert(Exact(_text.Color, StockColor) && !_snapshots.TryGet(_text.Id, _text, out _),
                    $"SI-4: after the route under {preset}, Vanilla with colour preset Vanilla must show the stock color "
                    + $"{Show(StockColor)} and hold no snapshot (shows {Show(_text.Color)}).");
                Stop();
            }
        }

        // The color the text must show: the frame's ink under Immersive, the preset's Accent under Vanilla with a
        // tinting preset, otherwise the stock color; each at the text's own alpha.
        private static Color Expected(HudTheme theme, HudColorPreset preset)
        {
            Color rgb;
            if (theme == HudTheme.Immersive)
                rgb = ImmersiveStyle.Frame;
            else if (theme == HudTheme.Vanilla && StockTintPolicy.Tints(preset))
                rgb = UiPalette.For(UiThemeState.ThemeForPreset(preset)).Accent;
            else
                rgb = StockColor;
            return new Color(rgb.r, rgb.g, rgb.b, StockColor.a);
        }

        private static void Start(HudColorPreset preset)
        {
            UiThemeState.ResetForTests();
            _snapshots = new StockRoleInk.StockSnapshots<Text>();
            _text = new Text(7, StockColor);
            UiThemeState.ThemeChanged += OnThemeChanged;
            HudThemePackages.Changed += Sync;
            UiThemeState.Publish(preset);
        }

        private static void Stop()
        {
            HudThemePackages.Changed -= Sync;
            UiThemeState.ThemeChanged -= OnThemeChanged;
        }

        // VanillaUiThemePolish.OnThemeChanged: a preset that tints nothing restores every captured color first.
        private static void OnThemeChanged(HudColorPreset preset)
        {
            if (!StockTintPolicy.Tints(preset))
            {
                foreach (StockRoleInk.StockSnapshots<Text>.Snapshot snapshot in _snapshots.All)
                    snapshot.Target.Color = snapshot.Stock;
                _snapshots.Clear();
            }

            Sync();
        }

        // VanillaUiThemePolish.ApplySignalTranslatorInk: the real chooser, the real snapshot store; the palette is the one
        // UiTheme.Palette forwards (UiThemeState.Palette).
        private static void Sync()
        {
            HudTheme active = HudThemePackages.Active?.Theme ?? HudTheme.Vanilla;
            bool recoloring = StockTintPolicy.Tints(UiThemeState.CurrentPreset);
            if (StockRoleInk.TrySignalTranslatorInk(recoloring, active, UiThemeState.Palette, out Color ink))
            {
                Color tinted = _snapshots.Tint(_text.Id, _text, _text.Color, ink, out StockRoleInk.StockSnapshots<Text>.Snapshot snapshot);
                if (_text.Color != tinted)
                    _text.Color = tinted;
                snapshot.Written = _text.Color;
                return;
            }

            if (_snapshots.TryGet(_text.Id, _text, out StockRoleInk.StockSnapshots<Text>.Snapshot held))
            {
                _text.Color = held.Stock;
                _snapshots.Remove(_text.Id);
            }
        }

        private static bool Exact(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static string Show(Color color) => $"({color.r:0.000}, {color.g:0.000}, {color.b:0.000}, {color.a:0.000})";

        private sealed class Text
        {
            internal readonly int Id;
            internal Color Color;

            internal Text(int id, Color color)
            {
                Id = id;
                Color = color;
            }
        }
    }
}
