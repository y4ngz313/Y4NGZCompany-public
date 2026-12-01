using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace ScanRendererRegression
{
    /// <summary>
    /// The scan flash (vanilla's wave: the <c>ScanSphere</c> decal and its <c>ScanVolume</c> bloom and vignette) in the
    /// Immersive frame's ink. Every row runs the real <see cref="ScanWaveTint"/> over the v81 wave's colours and strengths in
    /// stubs, and all but the pure checks run it under the real controller with an overlay that mirrors
    /// <c>ScanOverlay</c>'s wave seam (see <see cref="WaveOverlay"/>). VS-F1: under the Immersive owner the flash takes the
    /// markers' ink with each colour's stock alpha and the bloom's stock peak, once, and later frames and pings write nothing.
    /// VS-F2: every hand-back (theme Vanilla, Scan Off, a scan mod loading, teardown) gives back the exact stock values in the
    /// call that hands back. VS-F3: a switch to Hairline writes Hairline's white over the stock originals, never over the ink.
    /// VS-F4: a rebuilt HUD's flash is handed back with the old HUD, captured again and inked; a destroyed flash is never
    /// written. VS-F5: with a scan mod owning Scan, under Vanilla or with Scan Off the flash is never written. Each failure
    /// message starts with its row id.
    /// </summary>
    internal static class VisorScanFlashRows
    {
        // v81 PingScan_performed: an idle timer sits at or below -1 and an accepted ping sets it to 0.3.
        private const float IdlePing = -1.2f;
        private const float AcceptedPing = 0.3f;

        // The bloom under each ink (HDRP: strength 2^0.431 - 1 = 0.348; the stock tint's peak gain 13.44, so a peak of 4.68).
        // The markers' ink #BEE5FB has a peak gain of 1.3045: it asks log2(1 + 4.68 / 1.3045) = 2.198, stored 1 by the 0..1
        // clamp, and the dirt makes up 4.68 / 1.3045: 352.08 -> 1263.01. White (gain 1) asks 2.506 and its dirt is 1647.64.
        private const float VisorAsked = 2.19764f;
        private const float VisorDirt = 1263.005f;
        private const float HairlineDirt = 1647.64f;

        internal static void Run()
        {
            Program.Row("VS-F1", VisorInkUnderImmersive);
            Program.Row("VS-F2", HandBacksRestoreStock);
            Program.Row("VS-F3", HairlineSwitchInksFromStock);
            Program.Row("VS-F4", RebuiltHudCapturesAgain);
            Program.Row("VS-F5", OtherOwnersNeverTouch);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static bool Close(float value, float expected, float tolerance) => Math.Abs(value - expected) <= tolerance;

        // The markers' and labels' ink, read where they read it.
        private static Color MarkerInk => ImmersiveStyle.Frame;

        // The model view takes the visor ink, a Scan prefab view Hairline's white, anything else none; one bind inks the wave
        // with each colour's stock alpha and the bloom raised to the stock peak; the same ink again writes nothing; frames and
        // pings after the bind write nothing; an unclamped intensity reaches the full match with the dirt unchanged.
        private static void VisorInkUnderImmersive()
        {
            Color? model = ScanWaveTint.InkFor(new VisorView(), false);
            Check(model.HasValue && model.Value.Equals(MarkerInk) && ScanWaveTint.InkFor(new VisorView(), true) == Color.white
                && ScanWaveTint.InkFor(new object(), false) == null && ScanWaveTint.InkFor(null, false) == null,
                "VS-F1: a model view must take the markers' ink #BEE5FB, a Scan prefab view white, and any other attachment or none no ink.");

            using (var r = new FlashRun())
            {
                ScanSurfaceRole role = r.Step(r.Fixture);
                Check(role == ScanSurfaceRole.Rendered && r.Wave.Inked(MarkerInk),
                    $"VS-F1: under the Immersive owner the flash must take the markers' ink with each colour's stock alpha (decal {Wave.SphereStock.a}); got sphere {r.Wave.Sphere.Value}, bloom {r.Wave.Bloom.Value}, vignette {r.Wave.Vignette.Value}.");
                Check(r.Wave.Intensity.Value == 1f && Close(r.Wave.Dirt.Value, VisorDirt, 0.05f),
                    $"VS-F1: the inked bloom must store intensity 1 and dirt {VisorDirt} (the stock peak 4.68 over the ink's gain 1.3045), got {r.Wave.Intensity.Value} and {r.Wave.Dirt.Value}.");

                int writes = r.Wave.Writes;
                r.Step(r.Fixture);
                r.Ping();
                r.Step(r.Fixture);
                r.Step(r.Fixture);
                Check(r.Wave.Writes == writes && r.Wave.Inked(MarkerInk),
                    $"VS-F1: frames and a ping under the ink must write nothing ({r.Wave.Writes - writes} writes).");
                r.Overlay.Tint.Follow(ScanWaveTint.VisorInk);
                Check(r.Wave.Writes == writes, "VS-F1: following the same ink again must write nothing.");
            }

            var open = new Wave(float.MaxValue);
            var tint = new ScanWaveTint();
            tint.Retarget(open.Colors);
            tint.Follow(ScanWaveTint.VisorInk);
            Check(Close(open.Intensity.Value, VisorAsked, 0.0005f) && Close(open.Dirt.Value, Wave.DirtStock, 0.05f),
                $"VS-F1: an unclamped intensity must reach log2(1 + 4.68 / 1.3045) = {VisorAsked} with the dirt unchanged, got {open.Intensity.Value} and {open.Dirt.Value}.");
        }

        // Each hand-back path, from a flash inked under the Immersive owner: in the call that hands back, the exact stock
        // colours, intensity and dirt; then, where the game goes on (every path but teardown), frames and a ping write nothing.
        private static void HandBacksRestoreStock()
        {
            HandBack("a switch to Vanilla", true, r => UiThemeState.PublishHudTheme(HudTheme.Vanilla));
            HandBack("Scan Off", true, r =>
            {
                HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Scan ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
                HudSurfaceOwnership.Resolve();
            });
            HandBack("a scan mod loading", true, r =>
            {
                r.Stage.Loaded.Add(ScanKnownOwnerRegistration.BetterItemScanGuid);
                HudSurfaceOwnership.Resolve();
            });
            HandBack("teardown", false, r => r.Controller.Shutdown());
        }

        private static void HandBack(string path, bool gameGoesOn, Action<FlashRun> handBack)
        {
            using (var r = new FlashRun())
            {
                r.Step(r.Fixture);
                Check(r.Wave.Inked(MarkerInk), $"VS-F2 ({path}): precondition: the flash carries the ink.");

                handBack(r);
                Check(r.Wave.Stock && r.Overlay.Hides == 1,
                    $"VS-F2: {path} must give the flash its exact stock colours, intensity and dirt in the call that hands back (hides {r.Overlay.Hides}); got sphere {r.Wave.Sphere.Value}, intensity {r.Wave.Intensity.Value}, dirt {r.Wave.Dirt.Value}.");
                if (!gameGoesOn)
                    return;

                int writes = r.Wave.Writes;
                r.Step(r.Fixture);
                r.Ping();
                r.Step(r.Fixture);
                Check(r.Wave.Writes == writes && r.Wave.Stock, $"VS-F2: after {path} frames and a ping must not touch the flash.");
            }
        }

        // Immersive to Hairline mid-scan: Hairline's white with the stock alphas and the bloom raised from the stock values
        // (not from the ink), in the publish call; back to Immersive, the visor ink with the same strengths as a first bind;
        // then Vanilla, the exact stock values.
        private static void HairlineSwitchInksFromStock()
        {
            using (var r = new FlashRun())
            {
                r.Step(r.Fixture);
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                Check(r.Wave.Inked(Color.white) && r.Wave.Intensity.Value == 1f && Close(r.Wave.Dirt.Value, HairlineDirt, 0.05f),
                    $"VS-F3: a switch to Hairline must write Hairline's white over the stock originals in the publish call (dirt {HairlineDirt}); got sphere {r.Wave.Sphere.Value}, dirt {r.Wave.Dirt.Value}.");

                r.Step(r.Fixture);
                UiThemeState.PublishHudTheme(HudTheme.Immersive);
                Check(r.Wave.Inked(MarkerInk) && r.Wave.Intensity.Value == 1f && Close(r.Wave.Dirt.Value, VisorDirt, 0.05f),
                    $"VS-F3: back under Immersive the flash must carry the visor ink with the first bind's strengths, got dirt {r.Wave.Dirt.Value}.");

                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                Check(r.Wave.Stock,
                    $"VS-F3: the hand-back after Immersive, Hairline and Immersive must write the exact stock values, got sphere {r.Wave.Sphere.Value}, bloom {r.Wave.Bloom.Value}, intensity {r.Wave.Intensity.Value}, dirt {r.Wave.Dirt.Value}.");
            }
        }

        // The HUD destroyed with its scene: its LateUpdate hands the flash back; a new HUD drawing the same shared material and
        // profile captures the stock values again and inks them, and its hand-back is exact. A flash destroyed under the ink is
        // never written again (a theme switch, the HUD going away), and the new HUD's own flash is inked.
        private static void RebuiltHudCapturesAgain()
        {
            using (var r = new FlashRun())
            {
                r.Step(r.Fixture);
                UnityEngine.Object.Destroy(r.Fixture.Hud);
                UnityEngine.Object.FlushDestroyed();
                r.Controller.LateTick();
                Check(r.Wave.Stock && r.Overlay.Hides == 1,
                    $"VS-F4: the HUD going away must give the flash its exact stock values in that LateUpdate (hides {r.Overlay.Hides}).");

                var next = new HudFixture(13);
                r.Overlay.Waves[next.Hud] = r.Wave.Colors;
                r.Step(next);
                Check(r.Wave.Inked(MarkerInk) && r.Wave.Intensity.Value == 1f && Close(r.Wave.Dirt.Value, VisorDirt, 0.05f),
                    "VS-F4: a rebuilt HUD's flash must be captured again and carry the visor ink.");

                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                Check(r.Wave.Stock, "VS-F4: the rebuilt HUD's hand-back must write the exact stock values, never the ink read as an original.");
            }

            using (var r = new FlashRun())
            {
                r.Step(r.Fixture);
                r.Wave.Kill();
                int writes = r.Wave.Writes;
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                UiThemeState.PublishHudTheme(HudTheme.Immersive);
                UnityEngine.Object.Destroy(r.Fixture.Hud);
                UnityEngine.Object.FlushDestroyed();
                r.Controller.LateTick();
                Check(r.Wave.Writes == writes, $"VS-F4: a destroyed flash must never be written ({r.Wave.Writes - writes} writes).");

                var next = new HudFixture(13);
                var fresh = new Wave(1f);
                r.Overlay.Waves[next.Hud] = fresh.Colors;
                r.Step(next);
                Check(fresh.Inked(MarkerInk) && r.Wave.Writes == writes,
                    "VS-F4: the new HUD's own flash must carry the visor ink and the destroyed one stay untouched.");
            }
        }

        // A scan mod owning Scan from the start (each registered GUID), the Vanilla theme, and Scan Off under Immersive: frames
        // and pings never write the flash.
        private static void OtherOwnersNeverTouch()
        {
            foreach (string scanMod in new[] { ScanKnownOwnerRegistration.BetterItemScanGuid, ScanKnownOwnerRegistration.ScanTweaksGuid })
                Untouched($"{scanMod} owning Scan", HudTheme.Immersive, scanMod, false);
            Untouched("the Vanilla theme", HudTheme.Vanilla, null, false);
            Untouched("Scan Off under Immersive", HudTheme.Immersive, null, true);
        }

        private static void Untouched(string owner, HudTheme theme, string scanMod, bool scanOff)
        {
            using (var r = new FlashRun(theme, scanMod))
            {
                if (scanOff)
                {
                    HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Scan ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
                    HudSurfaceOwnership.Resolve();
                }

                r.Step(r.Fixture);
                r.Ping();
                r.Step(r.Fixture);
                r.Step(r.Fixture);
                Check(r.Wave.Writes == 0 && r.Wave.Stock && r.Overlay.Shows == 0,
                    $"VS-F5: with {owner} the flash must never be written (writes {r.Wave.Writes}, shows {r.Overlay.Shows}).");
            }
        }

        // The real controller over a fresh scenario's fixture and Core state (the scenario's own controller stays idle), with
        // Immersive's package registered (rendering Scan) and the wave overlay below holding the v81 wave of the fixture's HUD.
        // Disposing tears the controller down and unregisters the package.
        private sealed class FlashRun : IDisposable
        {
            private readonly ImmersivePackage _package = new ImmersivePackage();
            internal readonly Scenario Stage;
            internal readonly WaveOverlay Overlay = new WaveOverlay();
            internal readonly ScanSurfaceController Controller;
            internal readonly Wave Wave = new Wave(1f);

            internal FlashRun(HudTheme theme = HudTheme.Immersive, string scanMod = null)
            {
                HudThemePackages.Register(_package);
                Stage = Scenario.Start(theme, 13, scanMod != null ? new[] { scanMod } : new string[0]);
                Overlay.Waves[Stage.Fixture.Hud] = Wave.Colors;
                Controller = new ScanSurfaceController(Overlay, () => { });
                Controller.Subscribe();
            }

            internal HudFixture Fixture => Stage.Fixture;

            /// <summary>One game frame on <paramref name="fixture"/>'s HUD: the UpdateScanNodes postfix, the overlay's LateUpdate, the deferred destroys.</summary>
            internal ScanSurfaceRole Step(HudFixture fixture)
            {
                ScanSurfaceRole role = Controller.OnUpdateScanNodes(fixture.Hud);
                Controller.LateTick();
                UnityEngine.Object.FlushDestroyed();
                return role;
            }

            internal void Ping() => Controller.OnScanPinged(Fixture.Hud, IdlePing, AcceptedPing);

            public void Dispose()
            {
                Controller.Shutdown();
                HudThemePackages.Unregister(_package);
            }
        }

        /// <summary>
        /// <c>ScanOverlay</c>'s wave seam with its Unity half left out. Show resolves a new HUD's wave (<c>Retarget</c>) and
        /// follows the slot's attachment, then binds the slot (subscribing to package changes) and syncs; Present syncs; Hide
        /// and Destroy unbind and sync; a package change re-resolves the attachment and syncs. A sync follows the wave only when
        /// the attachment changed, as <c>SyncPrefabView</c> does, through <see cref="ScanWaveTint.InkFor"/>. The slot's
        /// attachment is the active package's: the frame's model view under Immersive, a Scan prefab view under Hairline (the
        /// shipped Hairline package's; the suite's stub draws nothing), none under Vanilla.
        /// </summary>
        private sealed class WaveOverlay : IScanOverlay
        {
            internal readonly ScanWaveTint Tint = new ScanWaveTint();
            internal readonly Dictionary<HUDManager, IScanWaveColor[]> Waves = new Dictionary<HUDManager, IScanWaveColor[]>();
            internal int Shows;
            internal int Hides;
            private readonly VisorView _visor = new VisorView();
            private readonly object _prefab = new object();
            private readonly Action _onPackagesChanged;
            private HUDManager _waveHud;
            private object _attachment;
            private object _drawer;
            private bool _bound;

            internal WaveOverlay()
            {
                _onPackagesChanged = OnPackagesChanged;
            }

            public int DrawnSlotCount => int.MaxValue;

            public bool Show(HUDManager hud)
            {
                Shows++;
                if (!ReferenceEquals(hud, _waveHud))
                {
                    _waveHud = hud;
                    Tint.Retarget(Waves.TryGetValue(hud, out IScanWaveColor[] wave) ? wave : null);
                    Follow();
                }

                if (!_bound)
                {
                    HudThemePackages.Changed += _onPackagesChanged;
                    _bound = true;
                }
                _attachment = Resolve();
                Sync();
                return true;
            }

            public void Present(ScanViewModel model) => Sync();

            public void Hide()
            {
                Hides++;
                Release();
            }

            public void PlayWave()
            {
            }

            public void Destroy() => Release();

            private void Release()
            {
                _attachment = null;
                Sync();
                if (!_bound)
                    return;
                HudThemePackages.Changed -= _onPackagesChanged;
                _bound = false;
            }

            private void OnPackagesChanged()
            {
                _attachment = Resolve();
                Sync();
            }

            private object Resolve()
            {
                HudThemePackage active = HudThemePackages.Active;
                HudTheme theme = active != null ? active.Theme : HudTheme.Vanilla;
                return theme == HudTheme.Immersive ? _visor : theme == HudTheme.Hairline ? _prefab : null;
            }

            private void Sync()
            {
                if (!ReferenceEquals(_attachment, _drawer))
                    Follow();
            }

            private void Follow()
            {
                _drawer = _attachment;
                Tint.Follow(ScanWaveTint.InkFor(_attachment, ReferenceEquals(_attachment, _prefab)));
            }
        }

        // The v81 wave (level3): ScanSphere's _BaseColor, ScanVolume's Bloom.tint with its intensity (a 0..1 parameter in the
        // game) and lens dirt, and Vignette.color.
        private sealed class Wave
        {
            internal static readonly Color SphereStock = new Color(0f, 0.049999647f, 1f, 0.2627451f);
            internal static readonly Color BloomStock = new Color(0.10276699f, 0f, 1f, 1f);
            internal static readonly Color VignetteStock = new Color(0f, 0.5943396f, 0.3027058f, 1f);
            internal const float IntensityStock = 0.431f;
            internal const float DirtStock = 352.08f;

            internal readonly Paint Sphere = new Paint(SphereStock);
            internal readonly Paint Bloom = new Paint(BloomStock);
            internal readonly Paint Vignette = new Paint(VignetteStock);
            internal readonly Strength Intensity;
            internal readonly Strength Dirt = new Strength(DirtStock, float.MaxValue);
            internal readonly IScanWaveColor[] Colors;

            /// <param name="intensityMax">The intensity parameter's ceiling: 1 as the game's, or none.</param>
            internal Wave(float intensityMax)
            {
                Intensity = new Strength(IntensityStock, intensityMax);
                Bloom.BloomIntensity = Intensity;
                Bloom.BloomDirt = Dirt;
                Colors = new IScanWaveColor[] { Sphere, Bloom, Vignette };
            }

            internal int Writes => Sphere.Writes + Bloom.Writes + Vignette.Writes + Intensity.Writes + Dirt.Writes;

            /// <summary>Every colour and strength exactly as the game ships it.</summary>
            internal bool Stock => Sphere.Value.Equals(SphereStock) && Bloom.Value.Equals(BloomStock) && Vignette.Value.Equals(VignetteStock)
                && Intensity.Value.Equals(IntensityStock) && Dirt.Value.Equals(DirtStock);

            /// <summary>Every colour in <paramref name="ink"/>'s RGB with its own stock alpha.</summary>
            internal bool Inked(Color ink) =>
                Sphere.Value.Equals(new Color(ink.r, ink.g, ink.b, SphereStock.a)) && Bloom.Value.Equals(new Color(ink.r, ink.g, ink.b, BloomStock.a))
                && Vignette.Value.Equals(new Color(ink.r, ink.g, ink.b, VignetteStock.a));

            /// <summary>The scene that held the wave is gone.</summary>
            internal void Kill()
            {
                Sphere.Alive = Bloom.Alive = Vignette.Alive = false;
                Intensity.Alive = Dirt.Alive = false;
            }
        }

        /// <summary>One wave colour: the material property or volume parameter as the tint sees it.</summary>
        private sealed class Paint : IScanWaveColor
        {
            internal Color Value;
            internal int Writes;

            internal Paint(Color value)
            {
                Value = value;
            }

            public bool Alive { get; set; } = true;

            public IScanWaveValue BloomIntensity { get; set; }

            public IScanWaveValue BloomDirt { get; set; }

            public Color Read() => Value;

            public void Write(Color color)
            {
                Value = color;
                Writes++;
            }
        }

        /// <summary>One bloom strength: a float parameter whose setter clamps to its ceiling.</summary>
        private sealed class Strength : IScanWaveValue
        {
            private readonly float _max;
            internal float Value;
            internal int Writes;

            internal Strength(float value, float max)
            {
                Value = value;
                _max = max;
            }

            public bool Alive { get; set; } = true;

            public float Read() => Value;

            public void Write(float value)
            {
                Value = Math.Min(value, _max);
                Writes++;
            }
        }

        // The frame's scan attachment as the wave sees it: a model view.
        private sealed class VisorView : IScanModelView
        {
            public void Present(ScanViewModel model)
            {
            }
        }

        // Immersive's package as the frame's: available, rendering Scan.
        private sealed class ImmersivePackage : HudThemePackage
        {
            private readonly HudSurfaceRenderer _scan = new FrameScan();

            internal ImmersivePackage()
                : base(HudTheme.Immersive, "Immersive")
            {
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => surface == HudSurface.Scan ? _scan : null;
        }

        // The frame's scan renderer as Core sees it; the controller never reaches its attachment off engine.
        private sealed class FrameScan : HudSurfaceRenderer
        {
            public override HudSurfaceAttachment Attach(Transform root) => null;
        }
    }
}
