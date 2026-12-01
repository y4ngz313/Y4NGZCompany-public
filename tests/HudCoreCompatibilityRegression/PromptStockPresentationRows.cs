using System;
using System.Collections.Generic;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1523 P1: the control-tips claim over the stock tip lines and the hold meter's fill, over the real suppression registry
// and Unity's refusal of a second CanvasGroup on one GameObject. The fixture is vanilla's shape with a foreign group on the
// fill: HoldInteraction carries vanilla's fade group (HUDManager.holdInteractionCanvasGroup), its child MeterFill carries a
// group another mod added first (Lethal CCTV's focus dimming) and the fill Image. Every message starts with its row id (PS1:).
internal static class PromptStockPresentationRows
{
    private const string CantAdd = "Can't add component";
    private const float Epsilon = 1e-5f;

    internal static void Run(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        try
        {
            ClaimSwitchesTheFillAndAddsGroupsOnlyToFreshTips(check);
            ClaimsAreResolvedOncePerBind(check);
            ReleaseGivesBackOnlyWhatTheClaimTook(check);
            TheRingReadsTheFillThroughTheVanillaFade(check);
        }
        finally
        {
            HudSuppressionRegistry.ReleaseAll(PromptStockPresentation.SuppressionHolder);
            UiPlugin.Log = null;
            // The hand-back's recolour hook is plugin-only; none installed here, so a release only restores.
            StockHudHandback.PresetTint = null;
        }
        check(HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "PS5: no row may leave a suppression of the control-tips holder behind.");
    }

    // (a) A fill that already carries a CanvasGroup is hidden by its graphic, not by a second group; fresh tips get their own.
    private static void ClaimSwitchesTheFillAndAddsGroupsOnlyToFreshTips(Action<bool, string> check)
    {
        var f = new Fixture(fillDisabled: false, tipCount: 2, refusingLast: false);
        try
        {
            int foreignWrites = f.Foreign.AlphaWrites;
            int fadeWrites = f.Fade.AlphaWrites;
            f.Presentation.Sync(f.Hud, true);

            check(f.GroupCount(f.Fill) == 1 && ReferenceEquals(f.Fill.GetComponent<CanvasGroup>(), f.Foreign) && !f.Fill.enabled,
                "PS1: claiming the hold meter must leave MeterFill with exactly its one foreign CanvasGroup and turn the fill graphic off.");
            check(Near(f.Foreign.alpha, 1f) && f.Foreign.AlphaWrites == foreignWrites && !HudSuppressionRegistry.IsSuppressed(f.Foreign)
                && Near(f.Fade.alpha, 0.7f) && f.Fade.AlphaWrites == fadeWrites && !HudSuppressionRegistry.IsSuppressed(f.Fade),
                "PS1: the claim must never suppress or write the foreign group or vanilla's hold fade group.");
            check(f.CantAddLines() == 0,
                "PS1: claiming the hold meter must record no \"Can't add component\" refusal.");
            bool tipsOwn = true;
            foreach (TextMeshProUGUI tip in f.Tips)
            {
                CanvasGroup group = tip.GetComponent<CanvasGroup>();
                tipsOwn &= f.GroupCount(tip) == 1 && (object)group != null && HudSuppressionRegistry.IsSuppressed(group)
                    && Near(group.alpha, 0f) && tip.enabled;
            }
            check(tipsOwn,
                "PS1: each tip line on a GameObject without a group must get exactly one CanvasGroup of our own, suppressed to alpha 0, with its graphic left on.");
        }
        finally
        {
            f.Dispose();
        }
    }

    // (b) No source retries an add every frame; a source Unity refuses is logged once and left alone.
    private static void ClaimsAreResolvedOncePerBind(Action<bool, string> check)
    {
        var lines = new List<string>();
        var log = new ManualLogSource("PromptStockPresentationRows");
        log.LogEvent += (sender, args) =>
        {
            if (args.Level == LogLevel.Info)
                lines.Add(args.Data?.ToString());
        };
        UiPlugin.Log = log;
        var f = new Fixture(fillDisabled: false, tipCount: 3, refusingLast: true);
        try
        {
            for (int frame = 0; frame < 5; frame++)
                f.Presentation.Sync(f.Hud, true);

            check(f.Meter.AddComponentAttempts == 0 && !f.Fill.enabled && f.CantAddLines() == 0,
                "PS2: five frames of claim must never call AddComponent on MeterFill, must keep the fill off and record no \"Can't add component\" refusal.");
            bool oncePerTip = true;
            for (int i = 0; i < 2; i++)
            {
                TextMeshProUGUI tip = f.Tips[i];
                oncePerTip &= tip.gameObject.AddComponentAttempts == 1
                    && HudSuppressionRegistry.HolderCount(tip.GetComponent<CanvasGroup>()) == 1;
            }
            check(oncePerTip,
                "PS2: each fresh tip line must see exactly one AddComponent over five frames and carry one holder on its group.");
            TextMeshProUGUI refused = f.Tips[2];
            int named = 0;
            foreach (string line in lines)
            {
                if (line != null && line.Contains(refused.name))
                    named++;
            }
            check(refused.gameObject.AddComponentAttempts == 1 && lines.Count == 1 && named == 1
                && refused.enabled && (object)refused.GetComponent<CanvasGroup>() == null,
                $"PS2: a tip line Unity refuses a group on must see one AddComponent over five frames, log exactly one Info line naming it and stay untouched (attempts {refused.gameObject.AddComponentAttempts}, info lines {lines.Count}, naming it {named}).");
        }
        finally
        {
            f.Dispose();
            UiPlugin.Log = null;
        }
    }

    // (c) Release gives back only what the claim took; a graphic that was already off stays off; Reset keeps the foreign group.
    private static void ReleaseGivesBackOnlyWhatTheClaimTook(Action<bool, string> check)
    {
        var f = new Fixture(fillDisabled: false, tipCount: 2, refusingLast: false);
        try
        {
            int foreignWrites = f.Foreign.AlphaWrites;
            f.Presentation.Sync(f.Hud, true);
            f.Fill.color = new Color(0.9f, 0.9f, 0.9f, 1f);
            f.Presentation.Sync(f.Hud, false);

            check(f.Fill.enabled && SameColor(f.Fill.color, Fixture.FillColor),
                "PS3: releasing the claim must turn the fill graphic back on and restore its stock colour.");
            bool tipsBack = true;
            foreach (TextMeshProUGUI tip in f.Tips)
            {
                CanvasGroup group = tip.GetComponent<CanvasGroup>();
                tipsBack &= (object)group != null && !HudSuppressionRegistry.IsSuppressed(group) && Near(group.alpha, 1f);
            }
            check(tipsBack && ReferenceEquals(f.Fill.GetComponent<CanvasGroup>(), f.Foreign) && Near(f.Foreign.alpha, 1f)
                && f.Foreign.AlphaWrites == foreignWrites && !HudSuppressionRegistry.IsSuppressed(f.Foreign)
                && HudSuppressionRegistry.SuppressedGroupCount == f.GroupsBefore,
                "PS3: releasing the claim must hand the tip groups back at alpha 1, leave the foreign group untouched and leave no suppression behind.");

            f.Presentation.Sync(f.Hud, true);
            f.Presentation.Reset();
            bool tipGroupsGone = true;
            foreach (TextMeshProUGUI tip in f.Tips)
                tipGroupsGone &= (object)tip.GetComponent<CanvasGroup>() == null;
            check(tipGroupsGone && f.Fill.enabled && (object)f.Foreign != null
                && ReferenceEquals(f.Fill.GetComponent<CanvasGroup>(), f.Foreign) && Near(f.Foreign.alpha, 1f)
                && HudSuppressionRegistry.SuppressedGroupCount == f.GroupsBefore,
                "PS3: Reset must destroy the tip groups we added, hand the fill back on and keep the foreign group on MeterFill.");
        }
        finally
        {
            f.Dispose();
        }

        var off = new Fixture(fillDisabled: true, tipCount: 2, refusingLast: false);
        try
        {
            off.Presentation.Sync(off.Hud, true);
            bool offWhileClaimed = !off.Fill.enabled;
            off.Presentation.Sync(off.Hud, false);
            check(offWhileClaimed && !off.Fill.enabled,
                "PS3: a fill graphic that was off before the claim must stay off after the release.");
        }
        finally
        {
            off.Dispose();
        }
    }

    // (d) The themed ring keeps the vanilla-animated alpha although the stock fill graphic is off.
    private static void TheRingReadsTheFillThroughTheVanillaFade(Action<bool, string> check)
    {
        var f = new Fixture(fillDisabled: false, tipCount: 2, refusingLast: false);
        try
        {
            f.Presentation.Sync(f.Hud, true);
            f.Hud.holdFillAmount = 0.4f;
            f.Fill.fillAmount = 0.4f;
            float fade = f.Presentation.HoldSourceAlpha(f.Hud, f.Root.transform);
            f.Foreign.alpha = 0.5f;
            float dimmed = f.Presentation.HoldSourceAlpha(f.Hud, f.Root.transform);
            HoldRingSample sample = HoldRingSource.Sample(f.Hud, true, true, dimmed);
            check(Near(fade, 0.7f) && Near(dimmed, 0.35f)
                && sample.Visible && Near(sample.Alpha, dimmed) && Near(sample.Fill, 0.4f),
                $"PS4: while the claim holds the fill graphic off, the ring must still sample vanilla's fade alpha times the foreign group's (fade {fade}, dimmed {dimmed}, sample alpha {sample.Alpha}, fill {sample.Fill}).");
        }
        finally
        {
            f.Dispose();
        }

        var off = new Fixture(fillDisabled: true, tipCount: 2, refusingLast: false);
        try
        {
            off.Presentation.Sync(off.Hud, true);
            off.Hud.holdFillAmount = 0.4f;
            off.Fill.fillAmount = 0.4f;
            float alpha = off.Presentation.HoldSourceAlpha(off.Hud, off.Root.transform);
            HoldRingSample sample = HoldRingSource.Sample(off.Hud, true, true, alpha);
            check(Near(alpha, 0f) && !sample.Visible,
                "PS4: a fill someone else disabled before the claim must read alpha 0 and hide the ring.");
        }
        finally
        {
            off.Dispose();
        }
    }

    private static bool Near(float value, float expected) => Math.Abs(value - expected) < Epsilon;

    private static bool SameColor(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    private sealed class Fixture
    {
        internal static readonly Color FillColor = new Color(0.2f, 0.4f, 0.6f, 1f);

        internal readonly GameObject Root = new GameObject("HUD");
        internal readonly GameObject Meter = new GameObject("MeterFill");
        internal readonly CanvasGroup Fade;
        internal readonly CanvasGroup Foreign;
        internal readonly Image Fill;
        internal readonly TextMeshProUGUI[] Tips;
        internal readonly HUDManager Hud;
        internal readonly PromptStockPresentation Presentation = new PromptStockPresentation();
        internal readonly int GroupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        private readonly int _logStart = Debug.Errors.Count;

        internal Fixture(bool fillDisabled, int tipCount, bool refusingLast)
        {
            var hold = new GameObject("HoldInteraction");
            hold.transform.SetParent(Root.transform, false);
            Fade = hold.AddComponent<CanvasGroup>();
            Fade.alpha = 0.7f;
            Meter.transform.SetParent(hold.transform, false);
            // A group another mod added to MeterFill first; the fill Image follows it.
            Foreign = Meter.AddComponent<CanvasGroup>();
            Fill = Meter.AddComponent<Image>();
            Fill.color = FillColor;
            Fill.enabled = !fillDisabled;

            Tips = new TextMeshProUGUI[tipCount];
            for (int i = 0; i < tipCount; i++)
            {
                bool refuses = refusingLast && i == tipCount - 1;
                var line = new GameObject(refuses ? "RefusedTip" : "ControlTip" + i);
                line.transform.SetParent(Root.transform, false);
                Tips[i] = line.AddComponent<TextMeshProUGUI>();
                line.RefuseAddComponent = refuses;
                line.AddComponentAttempts = 0;
            }
            Meter.AddComponentAttempts = 0;
            Hud = new HUDManager
            {
                controlTipLines = Tips,
                holdInteractionFillAmount = Fill,
                holdInteractionCanvasGroup = Fade,
            };
            Foreign.AlphaWrites = 0;
            Fade.AlphaWrites = 0;
        }

        internal int GroupCount(Component component)
        {
            var groups = new List<CanvasGroup>();
            component.GetComponents(groups);
            return groups.Count;
        }

        internal int CantAddLines()
        {
            int count = 0;
            for (int i = _logStart; i < Debug.Errors.Count; i++)
            {
                if (Debug.Errors[i] != null && Debug.Errors[i].Contains(CantAdd))
                    count++;
            }
            return count;
        }

        internal void Dispose()
        {
            Presentation.Reset();
            HudSuppressionRegistry.ReleaseAll(PromptStockPresentation.SuppressionHolder);
        }
    }
}
