using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H1): the Hairline gameplay package off-engine. Unconditional registration, Vanilla never theming,
    /// the theme slot's attach and dispose order across hot switches, the edges that turn polled state
    /// into one motion cue per trigger, and the retained shared formatting and compass alignment run for
    /// real. The real package's renderers need Unity, so a recording package shaped like
    /// <c>HairlineThemePackage</c> (one cached renderer per H1 surface) stands in for it.
    /// </summary>
    internal static class HairlineGameplayRows
    {
        private static readonly HudSurface[] GameplaySurfaces =
        {
            HudSurface.Vitals, HudSurface.Hotbar, HudSurface.UtilitySlot, HudSurface.Clock,
            HudSurface.Compass, HudSurface.Chat, HudSurface.ControlTips,
        };

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                HairlineRegistersUnconditionally(assert);
                RefusedDuplicateIsNotRegistered(assert);
                ThemeSlotBindsOnlyForAnOwnedRenderedView(assert);
                VanillaNeverThemesAGameplaySurface(assert);
                HotSwitchDisposesBeforeItAttaches(assert);
                UnregisterReleasesTheAttachment(assert);
                DestroyedRootIsReleasedAndNotReattached(assert);
                SelectPlaysOncePerSwitch(assert);
                HandsFullPlaysOncePerEdge(assert);
                RendererCacheKeepsOneInstancePerSurface(assert);
                ClockTextFollowsVanillaOnOneLine(assert);
                EasingIsClampedToItsEndpoints(assert);
                CompassCaretReadsTheFacingLetter(assert);
            }
            finally
            {
                Reset();
                // Later rows publish Hairline: restore the suite's stub package.
                TestThemePackages.InstallCustomThemes();
            }
        }

        private static void HairlineRegistersUnconditionally(Action<bool, string> assert)
        {
            Reset();
            int created = 0;
            Func<HudThemePackage> create = () =>
            {
                created++;
                return new GameplayPackage(new AttachJournal());
            };

            HudThemePackage registered = create();
            bool accepted = HudThemePackages.Register(registered);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(accepted && created == 1 && HudThemePackages.IsAvailable(HudTheme.Hairline)
                && ReferenceEquals(HudThemePackages.Active, registered) && UiThemeState.CurrentHudTheme == HudTheme.Hairline,
                "H6-G2: Hairline registers with no flag, so publishing Hairline makes its package active and the current theme.");

            // The plugin's real order: the saved theme is requested at config bind, before the package registers.
            Reset();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            bool beforeRegistration = UiThemeState.CurrentHudTheme == HudTheme.Vanilla;
            HudThemePackage atStartup = create();
            assert(beforeRegistration && HudThemePackages.Register(atStartup) && UiThemeState.CurrentHudTheme == HudTheme.Hairline
                && HudThemePackages.Unregister(atStartup) && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && NoGameplayRenderer(),
                "H6-G2: a saved Hairline must apply when the package registers after the theme was requested, and teardown's unregister must fall back to Vanilla with no gameplay renderer.");
        }

        private static void RefusedDuplicateIsNotRegistered(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            var first = new GameplayPackage(journal);
            bool firstAccepted = HudThemePackages.Register(first);
            bool secondAccepted = HudThemePackages.Register(new GameplayPackage(journal));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(firstAccepted && !secondAccepted && ReferenceEquals(HudThemePackages.Active, first)
                && UiThemeState.CurrentHudTheme == HudTheme.Hairline,
                "H6-G4: a refused second registration must return false, so only one teardown is added, and must leave the first package active.");
        }

        private static void ThemeSlotBindsOnlyForAnOwnedRenderedView(Action<bool, string> assert)
        {
            HudSurfaceOwner ours = HudSurfaceOwner.Y4ngzUi;
            assert(PromptPresentationPolicy.BindsThemeSlot(ours, true, true),
                "H1-G4: a theme slot must bind while Y4NGZUI owns the surface, its view exists and the theme renders it.");
            assert(!PromptPresentationPolicy.BindsThemeSlot(HudSurfaceOwner.Stock, true, true),
                "H1-G4: a theme slot must not bind while the stock HUD owns the surface (Vanilla, or coverage Off).");
            assert(!PromptPresentationPolicy.BindsThemeSlot(HudSurfaceOwner.ThirdParty("LethalHUD"), true, true),
                "H1-G4: a theme slot must not bind a surface yielded to a third-party owner.");
            assert(!PromptPresentationPolicy.BindsThemeSlot(ours, false, true),
                "H1-G4: a theme slot must not bind before its view exists.");
            assert(!PromptPresentationPolicy.BindsThemeSlot(ours, true, false),
                "H1-G4: a theme slot must not bind while the active theme has no renderer for the surface.");
        }

        private static void VanillaNeverThemesAGameplaySurface(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            var package = new GameplayPackage(journal);
            HudThemePackages.Register(package);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            bool rendersUnderHairline = true;
            foreach (HudSurface surface in GameplaySurfaces)
            {
                rendersUnderHairline &= HudThemePackages.RendererFor(surface) != null
                    && HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Y4ngzUi;
            }
            assert(rendersUnderHairline,
                "H1-G5: precondition: under Hairline the package must render and Y4NGZUI own every gameplay surface.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            HudThemePackages.Unregister(package);
            var slots = new HudSurfaceSlot[GameplaySurfaces.Length];
            for (int i = 0; i < GameplaySurfaces.Length; i++)
            {
                HudSurface surface = GameplaySurfaces[i];
                HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(surface);
                bool renders = HudThemePackages.RendererFor(surface) != null;
                assert(owner.Kind != HudSurfaceOwnerKind.Y4ngzUi && !renders
                    && !PromptPresentationPolicy.BindsThemeSlot(owner, true, renders),
                    $"H1-G5: under Vanilla {surface} must resolve a stock owner and no renderer, so its theme slot never binds.");
                // Even a consumer that binds regardless must stay unthemed.
                var slot = new HudSurfaceSlot(surface);
                slots[i] = slot;
                HudThemePackages.Changed += () => slot.SyncIfChanged();
                slot.Bind(new Transform());
            }

            // A registry change under Vanilla (the Hairline package registers again) re-syncs every slot.
            HudThemePackages.Register(package);
            bool themed = false;
            foreach (HudSurfaceSlot bound in slots)
            {
                bound.SyncIfChanged();
                bound.Refresh();
                themed |= bound.IsThemed;
                bound.Unbind();
            }
            assert(!themed && journal.Attaches == 0,
                "H1-G5: under Vanilla a bound gameplay slot must stay unthemed: no renderer may attach.");
        }

        private static void HotSwitchDisposesBeforeItAttaches(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            HudThemePackages.Register(new GameplayPackage(journal));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var slot = new HudSurfaceSlot(HudSurface.Clock);
            HudThemePackages.Changed += () => slot.SyncIfChanged();
            var root = new Transform();
            slot.Bind(root);
            var first = slot.Attachment as RecordingAttachment;
            assert(first != null && journal.Attaches == 1 && ReferenceEquals(first.Root, root),
                "H1-G6: binding under Hairline must attach the surface's renderer once to the consumer's root.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(!slot.IsThemed && first != null && first.Disposals == 1 && journal.Live == 0 && journal.Attaches == 1,
                "H1-G6: Hairline->Vanilla must dispose the attachment exactly once and attach nothing.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var second = slot.Attachment as RecordingAttachment;
            assert(second != null && !ReferenceEquals(second, first) && ReferenceEquals(second.Root, root)
                && first != null && first.Disposals == 1 && second.Disposals == 0,
                "H1-G6: Vanilla->Hairline must attach one new attachment to the same root and never dispose the old one again.");
            assert(journal.Order == "A1 D1 A2" && journal.AttachedWhileLive == 0 && journal.MaxLive == 1,
                $"H1-G6: a hot switch must dispose before it attaches, with at most one live attachment (order {journal.Order}).");
            slot.Unbind();
        }

        private static void UnregisterReleasesTheAttachment(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            var package = new GameplayPackage(journal);
            HudThemePackages.Register(package);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var slot = new HudSurfaceSlot(HudSurface.Vitals);
            HudThemePackages.Changed += () => slot.SyncIfChanged();
            slot.Bind(new Transform());
            var attached = slot.Attachment as RecordingAttachment;

            HudThemePackages.Unregister(package);
            assert(attached != null && !slot.IsThemed && attached.Disposals == 1 && journal.Live == 0
                && UiThemeState.CurrentHudTheme == HudTheme.Vanilla,
                "H1-G7: unregistering the package (plugin teardown) must dispose the live attachment once and leave the slot unthemed.");

            HudThemePackages.Register(package);
            var again = slot.Attachment as RecordingAttachment;
            slot.Unbind();
            assert(again != null && !ReferenceEquals(again, attached) && again.Disposals == 1
                && attached != null && attached.Disposals == 1 && journal.Order == "A1 D1 A2 D2",
                $"H1-G7: re-registering must attach once more, and Unbind must dispose it once (order {journal.Order}).");
        }

        private static void DestroyedRootIsReleasedAndNotReattached(Action<bool, string> assert)
        {
            Reset();
            var journal = new AttachJournal();
            HudThemePackages.Register(new GameplayPackage(journal));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            var slot = new HudSurfaceSlot(HudSurface.Compass);
            HudThemePackages.Changed += () => slot.SyncIfChanged();
            var root = new Transform();
            slot.Bind(root);
            var first = slot.Attachment as RecordingAttachment;

            UnityEngine.Object.DestroyImmediate(root);
            bool released = slot.SyncIfChanged(); // the consumer's per-frame poll
            assert(released && !slot.IsThemed && (object)slot.Root == null && first != null && first.Disposals == 1
                && journal.Live == 0,
                "H1-G8: a destroyed root must release its attachment once on the next poll and forget the root.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            slot.Refresh();
            assert(!slot.IsThemed && journal.Attaches == 1 && first != null && first.Disposals == 1,
                "H1-G8: after a destroyed root is released, theme switches must attach nothing until the consumer binds a live root.");

            var live = new Transform();
            slot.Bind(live);
            var second = slot.Attachment as RecordingAttachment;
            assert(second != null && ReferenceEquals(second.Root, live) && journal.Attaches == 2,
                "H1-G8: binding a live root after a destroyed one must attach to the live root.");
            slot.Unbind();
        }

        private static void SelectPlaysOncePerSwitch(Action<bool, string> assert)
        {
            var cues = new HotbarSelectCues();
            HotbarSelectCue primed = cues.Step(0, false, HotbarWriter.Switch);
            HotbarSelectCue toSecond = cues.Step(1, false, HotbarWriter.Switch);
            HotbarSelectCue repeat = cues.Step(1, false, HotbarWriter.Switch);
            assert(primed == HotbarSelectCue.None && toSecond == HotbarSelectCue.Row && repeat == HotbarSelectCue.None,
                "H1-G9: Select must only prime on the first paint, play Row once on a switch 0->1 and nothing on a repeated paint.");

            foreach (HotbarWriter reader in new[] { HotbarWriter.Frame, HotbarWriter.Drop, HotbarWriter.Place })
            {
                var read = new HotbarSelectCues();
                read.Step(0, false, HotbarWriter.Switch);
                HotbarSelectCue seen = read.Step(2, false, reader);
                HotbarSelectCue next = read.Step(2, false, HotbarWriter.Switch);
                assert(seen == HotbarSelectCue.None && next == HotbarSelectCue.None,
                    $"H1-G9: a selection change seen in a {reader} read must only be recorded, and the following Switch must not replay it.");
            }

            var both = new HotbarSelectCues();
            both.Step(1, false, HotbarWriter.Switch);
            HotbarSelectCue toUtility = both.Step(-1, true, HotbarWriter.Switch);
            HotbarSelectCue toRow = both.Step(3, false, HotbarWriter.Grab);
            const HotbarSelectCue RowAndUtility = HotbarSelectCue.Row | HotbarSelectCue.Utility;
            assert(toUtility == RowAndUtility && toRow == RowAndUtility,
                "H1-G9: a move between the row and the utility slot must play Select once on both surfaces.");
        }

        private static void HandsFullPlaysOncePerEdge(Action<bool, string> assert)
        {
            var notice = new HudCueEdge();
            int first = notice.Step(true);
            int steady = notice.Step(true);
            int fall = notice.Step(false);
            int steadyOff = notice.Step(false);
            int rise = notice.Step(true);
            assert(first == 0 && steady == 0 && fall == -1 && steadyOff == 0 && rise == 1,
                "H1-G10: HANDS FULL must play nothing on the first sample, Hide once per fall, Show once per rise and nothing while steady.");

            notice = default;
            int reprimed = notice.Step(false);
            int afterReprime = notice.Step(true);
            assert(reprimed == 0 && afterReprime == 1,
                "H1-G10: assigning default must re-prime, so a rebuilt view's first sample plays nothing.");
        }

        private static void RendererCacheKeepsOneInstancePerSurface(Action<bool, string> assert)
        {
            int made = 0;
            int asked = 0;
            var journal = new AttachJournal();
            var cache = new HudRendererCache(new Dictionary<HudSurface, Func<HudSurfaceRenderer>>
            {
                [HudSurface.Clock] = () =>
                {
                    made++;
                    return new RecordingRenderer(journal);
                },
                [HudSurface.Chat] = () =>
                {
                    asked++;
                    return null;
                },
            });

            HudSurfaceRenderer first = cache.Get(HudSurface.Clock);
            HudSurfaceRenderer again = cache.Get(HudSurface.Clock);
            assert(first != null && ReferenceEquals(first, again) && made == 1,
                "H1-G13: the cache must make one renderer per surface and hand the same instance back, so re-reading the package never forces a re-attach.");
            assert(cache.Get(HudSurface.Chat) == null && cache.Get(HudSurface.Chat) == null && asked == 2,
                "H1-G13: a factory that returned null must not be cached, so the next read asks it again.");
            assert(cache.Get(HudSurface.Compass) == null && cache.Get((HudSurface)HudSurfaces.Count) == null,
                "H1-G13: an unmapped or undefined surface must have no renderer.");
        }

        private static void ClockTextFollowsVanillaOnOneLine(Action<bool, string> assert)
        {
            assert(HairlineClockFormat.FormatTime(0.998f, 18f) == "11:57 PM"
                && HairlineClockFormat.FormatTime(1079.5f / 1080f, 18f) == "11:59 PM",
                "H1-G14: the default departure 0.998 of an 18-hour day must read 11:57 PM, and the last minute 11:59 PM.");
            assert(HairlineClockFormat.FormatTime(1f, 18f) == "12:00 AM" && HairlineClockFormat.FormatTime(1.1f, 18f) == "12:00 AM",
                "H1-G14: from 24:00 on the time must read 12:00 AM, as vanilla's clock does.");
            assert(HairlineClockFormat.FormatTime(0f, 18f) == "6:00 AM" && HairlineClockFormat.FormatTime(-0.1f, 18f) == "6:00 AM"
                && HairlineClockFormat.FormatTime(6f / 18f, 18f) == "12:00 PM",
                "H1-G14: the day must start at 6:00 AM (a negative time included) and read 12:00 PM at noon.");
            assert(HairlineClockFormat.FormatTime(float.NaN, 18f) == string.Empty
                && HairlineClockFormat.FormatTime(0.5f, 0f) == string.Empty
                && HairlineClockFormat.FormatTime(0.5f, -18f) == string.Empty,
                "H1-G14: a NaN time or a day with no hours must format as empty.");
            assert(HairlineClockFormat.DepartureLine("11:57 PM", false) == "LEAVES 11:57 PM"
                && HairlineClockFormat.DepartureLine("11:57 PM", true) == "\u26A0 LEAVES 11:57 PM"
                && HairlineClockFormat.DepartureLine(string.Empty, true) == string.Empty
                && HairlineClockFormat.DepartureLine(null, false) == string.Empty,
                "H1-G14: the departure line must read LEAVES <time>, take the warning prefix only while leaving, and be empty without a time.");
            assert(HairlineClockFormat.OneLine("7:42\nAM") == "7:42 AM" && HairlineClockFormat.OneLine("12:00 \n AM") == "12:00 AM"
                && HairlineClockFormat.OneLine(null) == string.Empty,
                "H1-G14: vanilla's two-line clock text must read as one line with single spaces.");
        }

        private static void EasingIsClampedToItsEndpoints(Action<bool, string> assert)
        {
            foreach (HudEase ease in Enum.GetValues<HudEase>())
            {
                assert(HudEasing.Evaluate(ease, 0f) == 0f && HudEasing.Evaluate(ease, 1f) == 1f,
                    $"H1-G17: {ease} must start at exactly 0 and end at exactly 1.");
                assert(HudEasing.Evaluate(ease, -0.5f) == 0f && HudEasing.Evaluate(ease, float.NaN) == 0f
                    && HudEasing.Evaluate(ease, 1.5f) == 1f,
                    $"H1-G17: {ease} must clamp a time before the start (and NaN) to 0 and past the end to 1.");
            }
        }

        private static void CompassCaretReadsTheFacingLetter(Action<bool, string> assert)
        {
            // Vanilla's compassUI art: where N, E, S and W sit across its width, measured off the texture.
            float[] letterU = { 0.2244f, 0.4755f, 0.7261f, 0.9773f };
            const float compassOffset = -0.237f;
            // The strip's scale the row measures the miss at: 266 px per quarter turn at 1080p.
            const float pxPerTurn = 4f * 266f;
            float shift = HairlineCompassLayout.ReadingShiftTurns(compassOffset);
            bool underCaret = true;
            float worst = 0f;
            for (int k = 0; k < letterU.Length; k++)
            {
                // HUDManager.cs:1764 puts yaw / 360 + compassOffset + 0.5 at the strip's centre; the
                // attachment slides the strip by minus the reading shift, and the caret is the centre.
                float centreU = k * 0.25f + compassOffset + 0.5f;
                float offPx = WrapTurn(letterU[k] - centreU - shift) * pxPerTurn;
                worst = Math.Max(worst, Math.Abs(offPx));
                underCaret &= Math.Abs(offPx) <= 2f;
            }
            assert(underCaret && Nearly(shift, -0.0372f, 0.0005f),
                $"H1-G20: facing N, E, S and W must put that letter within 2 px of the compass caret (worst {worst:F1} px), "
                + $"which takes a {shift:F4} turn slide of vanilla's strip, not -0.0372.");
            assert(HairlineCompassLayout.ReadingShiftTurns(float.NaN) == 0f
                && Nearly(HairlineCompassLayout.ReadingShiftTurns(compassOffset + 1f), shift, 0.0001f),
                "H1-G20: the reading shift must ignore a whole turn of compassOffset and be 0 for a NaN offset.");
        }

        private static float WrapTurn(float turns) => turns - (float)Math.Floor(turns + 0.5f);

        private static bool NoGameplayRenderer()
        {
            foreach (HudSurface surface in GameplaySurfaces)
            {
                if (HudThemePackages.RendererFor(surface) != null)
                    return false;
            }
            return true;
        }

        private static bool Nearly(float actual, float expected, float tolerance = 0.001f) =>
            Math.Abs(actual - expected) <= tolerance;

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
        }

        /// <summary>Every attach and dispose across one package's recording attachments, in order.</summary>
        private sealed class AttachJournal
        {
            private readonly List<string> _events = new List<string>();

            internal int Attaches { get; private set; }
            internal int Live { get; private set; }
            internal int MaxLive { get; private set; }
            internal int AttachedWhileLive { get; private set; }
            internal string Order => string.Join(" ", _events);

            internal int Attached()
            {
                if (Live > 0)
                    AttachedWhileLive++;
                Attaches++;
                Live++;
                MaxLive = Math.Max(MaxLive, Live);
                _events.Add("A" + Attaches);
                return Attaches;
            }

            internal void Disposed(int id, bool first)
            {
                if (first)
                    Live--;
                _events.Add("D" + id);
            }
        }

        /// <summary>Shaped like <c>HairlineThemePackage</c>: one cached renderer per H1 gameplay surface.</summary>
        private sealed class GameplayPackage : HudThemePackage
        {
            private readonly HudRendererCache _renderers;

            internal GameplayPackage(AttachJournal journal)
                : base(HudTheme.Hairline, "Hairline")
            {
                var map = new Dictionary<HudSurface, Func<HudSurfaceRenderer>>();
                foreach (HudSurface surface in GameplaySurfaces)
                    map.Add(surface, () => new RecordingRenderer(journal));
                _renderers = new HudRendererCache(map);
            }

            public override bool IsAvailable => true;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers.Get(surface);
        }

        private sealed class RecordingRenderer : HudSurfaceRenderer
        {
            private readonly AttachJournal _journal;

            internal RecordingRenderer(AttachJournal journal)
            {
                _journal = journal;
            }

            public override HudSurfaceAttachment Attach(Transform root) =>
                new RecordingAttachment(root, _journal, _journal.Attached());
        }

        private sealed class RecordingAttachment : HudSurfaceAttachment
        {
            private readonly AttachJournal _journal;
            private readonly int _id;

            internal RecordingAttachment(Transform root, AttachJournal journal, int id)
            {
                Root = root;
                _journal = journal;
                _id = id;
            }

            internal Transform Root { get; }
            internal int Disposals { get; private set; }

            public override void Dispose()
            {
                Disposals++;
                _journal.Disposed(_id, Disposals == 1);
            }
        }
    }
}
