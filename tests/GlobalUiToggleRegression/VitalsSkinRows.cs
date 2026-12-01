using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 S11: vitals ownership and theme-switch order, without a Unity HUD.
    /// #1523 (S3): the controller's Vitals slot binding under a prefab-shaped renderer and the stand-down.
    /// </summary>
    internal static class VitalsSkinRows
    {
        private static readonly HudColorPreset[] Presets = Enum.GetValues<HudColorPreset>();

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ResetTheme();
                VanillaStaysStock(assert);
                HotSwitchOrder(assert);
                LookStatePaths(assert);
            }
            finally
            {
                ResetTheme();
            }
        }

        // The controller is built only while Y4NGZUI owns Vitals: Vanilla gives Vitals to the stock HUD.
        private static void VanillaStaysStock(Action<bool, string> assert)
        {
            ResetTheme();
            foreach (HudColorPreset preset in Presets)
            {
                UiThemeState.Publish(preset);
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock
                    && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                    "VS2 Vanilla/" + preset + ": stock owns Vitals.");
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals),
                    "VS2 Hairline/" + preset + ": returning to an owned theme gives Vitals back to Y4NGZUI.");
            }
        }

        // #1523 (T1): the controller re-syncs its Vitals slot on HudThemePackages.Changed, so that event must
        // follow the Vitals ownership change and see the new owner and theme.
        private static void HotSwitchOrder(Action<bool, string> assert)
        {
            ResetTheme();
            UiThemeState.Publish(HudColorPreset.Blue);
            HudSurfaceOwnership.Resolve();
            var events = new List<string>();
            HudSurfaceOwner lastOwner = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals);
            HudSurfaceOwner ownerAtChange = lastOwner;
            HudTheme themeAtChange = UiThemeState.CurrentHudTheme;
            Action onOwnership = () =>
            {
                HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals);
                if (owner != lastOwner)
                    events.Add("owner");
                lastOwner = owner;
            };
            Action onPackages = () =>
            {
                events.Add("packages");
                ownerAtChange = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals);
                themeAtChange = UiThemeState.CurrentHudTheme;
            };
            HudSurfaceOwnership.OwnershipChanged += onOwnership;
            HudThemePackages.Changed += onPackages;
            try
            {
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                assert(OwnerBeforePackages(events) && ownerAtChange == HudSurfaceOwner.Y4ngzUi
                    && themeAtChange == HudTheme.Hairline,
                    "VS3 Vanilla->Hairline: Vitals ownership precedes one HudThemePackages.Changed, whose reader sees Hairline.");

                events.Clear();
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                assert(OwnerBeforePackages(events) && ownerAtChange == HudSurfaceOwner.Stock
                    && themeAtChange == HudTheme.Vanilla,
                    "VS3 Hairline->Vanilla: Vitals returns to Stock before one HudThemePackages.Changed.");

                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                events.Clear();
                UiThemeState.Publish(HudColorPreset.Green);
                assert(events.Count == 0,
                    "VS3 Hairline Blue->Green: a preset change moves no Vitals owner and raises no HudThemePackages.Changed.");
            }
            finally
            {
                HudSurfaceOwnership.OwnershipChanged -= onOwnership;
                HudThemePackages.Changed -= onPackages;
            }
        }

        // #1523 (S3): the controller's Vitals slot over the real theme slot, driven in the controller's order (the
        // package listener, then the bind).
        private static void LookStatePaths(Action<bool, string> assert)
        {
            try
            {
                OutsideRendererBindsTheStockRoot(assert);
            }
            finally
            {
                ResetTheme();
                HudThemePackages.ResetForTests();
                // Later rows publish Hairline: restore the suite's stub package.
                TestThemePackages.InstallCustomThemes();
            }
        }

        // #1523 (S3): a Vitals prefab draws on the theme canvas and claims the stock itself, so its slot binds the
        // stock root; the stand-down's release disposes that attachment.
        private static void OutsideRendererBindsTheStockRoot(Action<bool, string> assert)
        {
            LookRig rig = LookRig.Install();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            rig.Bind();
            assert(rig.OutsideAttaches == 1 && ReferenceEquals(rig.OutsideAttachRoot, rig.StockRoot)
                && rig.State.Attachment != null,
                "VS7d bind under an outside renderer: the slot binds the stock root once and holds its attachment.");
            rig.State.ReleaseTheme();
            HudThemePackages.Changed -= rig.State.SyncTheme;
            assert(rig.OutsideDisposals == 1 && rig.State.Attachment == null,
                "VS7d release: the stand-down unbind disposes the outside attachment.");
        }

        private static bool OwnerBeforePackages(List<string> events) =>
            events.Count == 2 && events[0] == "owner" && events[1] == "packages";

        private static void ResetTheme()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        /// <summary>
        /// The controller's side of the Vitals slot: the real state over a stub sink and stock root, with a Hairline
        /// package registered.
        /// </summary>
        private sealed class LookRig
        {
            private LookRig()
            {
                State = new VitalsLookState(Sink);
                Sink.Outside = StockRoot;
            }

            internal LookSink Sink { get; } = new LookSink();
            internal VitalsLookState State { get; }

            // #1523 (S3): the stock player-info root an outside renderer binds, and what it saw there.
            internal Transform StockRoot { get; } = new Transform();
            internal Transform OutsideAttachRoot { get; set; }
            internal int OutsideAttaches { get; set; }
            internal int OutsideDisposals { get; set; }

            internal static LookRig Install()
            {
                ResetTheme();
                HudThemePackages.ResetForTests();
                var rig = new LookRig();
                HudThemePackages.Register(new VitalsPackage(HudTheme.Hairline, rig));
                return rig;
            }

            // The controller's Initialize order: the package listener, then the bind.
            internal void Bind()
            {
                HudThemePackages.Changed += State.SyncTheme;
                State.Bind();
            }
        }

        /// <summary>The engine half of <see cref="VitalsLookState"/>: the stock root for a prefab-shaped renderer.</summary>
        private sealed class LookSink : IVitalsLookSink
        {
            // #1523 (S3): the controller binds the stock root for a prefab renderer, here the outside stub.
            internal Transform Outside { get; set; }

            public Transform OutsideRoot(HudSurfaceRenderer renderer) => renderer is OutsideRenderer ? Outside : null;
        }

        /// <summary>Shaped like a theme package: one cached Vitals renderer.</summary>
        private sealed class VitalsPackage : HudThemePackage
        {
            private readonly HudRendererCache _renderers;

            internal VitalsPackage(HudTheme theme, LookRig rig)
                : base(theme, theme.ToString())
            {
                var map = new Dictionary<HudSurface, Func<HudSurfaceRenderer>>
                {
                    { HudSurface.Vitals, () => new OutsideRenderer(rig) },
                };
                _renderers = new HudRendererCache(map);
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers.Get(surface);
        }

        /// <summary>Shaped like a prefab renderer: it claims the root it is bound to.</summary>
        private sealed class OutsideRenderer : HudSurfaceRenderer
        {
            private readonly LookRig _rig;

            internal OutsideRenderer(LookRig rig)
            {
                _rig = rig;
            }

            public override HudSurfaceAttachment Attach(Transform root)
            {
                _rig.OutsideAttaches++;
                _rig.OutsideAttachRoot = root;
                return new OutsideAttachment(_rig);
            }
        }

        private sealed class OutsideAttachment : HudSurfaceAttachment
        {
            private readonly LookRig _rig;

            internal OutsideAttachment(LookRig rig)
            {
                _rig = rig;
            }

            public override void Dispose() => _rig.OutsideDisposals++;
        }
    }
}
