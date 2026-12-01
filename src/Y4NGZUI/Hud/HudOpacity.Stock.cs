using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    // #1882 (R2b): HUD opacity on the seven stock elements' targets, the Vanilla theme's always-on HUD and any stock
    // element a theme leaves to vanilla. Every writer of a stock target multiplies the value it writes by the element's
    // factor f (m, or 1 for the element whose group holds vanilla's playing planet intro card): vanilla's own writes
    // (Land), the idle fade's push, Minimal, the chat's idle override and the compass's Always pin. So every value stored
    // for an element carries f, whoever wrote it. When f changes (a change of m, the intro card starting or ending in the
    // element's group, a new HUD starting below 1) the element's live target, its group's displayed alpha and what a hold
    // saved for it are rescaled by f_new / f_old in one step (Rescale), and each owner goes on writing its absolute value
    // × f on its own tick. Engine-light
    // (HUDElement, Transform and the suppression registry), so HudCoreCompatibilityRegression links it;
    // HudOpacity.Install.cs is the plugin-only wiring.
    internal static partial class HudOpacity
    {
        // HUDManager's seven elements, in VanillaHudElementAlpha's capture order.
        private const int StockCount = 7;

        // A rescaled value can sit a few ulps off the value × f a writer would store (Carries).
        private const float RescaleSlack = 1e-6f;

        // The element whose group holds vanilla's playing planet intro card; null when no card plays, and always null
        // at m == 1, where it would change nothing.
        private static HUDElement _exempt;

        // The factor the values stored for the current HUD's stock elements carry, in StockAt's order.
        private static readonly float[] Carried = { 1f, 1f, 1f, 1f, 1f, 1f, 1f };

        /// <summary>
        /// Counts the rescales (Rescale). An owner that compares a value it stored by equality tells from it whether a
        /// rescale moved that value since (<see cref="Carries"/>).
        /// </summary>
        internal static int Rescales { get; private set; }

        /// <summary>
        /// <paramref name="alpha"/> × m for a stock element's target; <paramref name="alpha"/> itself at m == 1 and for
        /// the element whose group holds vanilla's playing planet intro card.
        /// </summary>
        internal static float Apply(HUDElement element, float alpha) =>
            _multiplier == Max || Exempt(element) ? alpha : alpha * _multiplier;

        /// <summary>
        /// A target found on a stock element (a value it shows) without m: <paramref name="shown"/> itself at m == 1 and
        /// for the intro card's element. m is never below <see cref="Min"/> × <see cref="DropoutMin"/>, so the division is
        /// finite.
        /// </summary>
        internal static float Remove(HUDElement element, float shown) =>
            _multiplier == Max || Exempt(element) ? shown : shown / _multiplier;

        /// <summary>
        /// Whether <paramref name="target"/> is what a writer stored for <paramref name="raw"/> on
        /// <paramref name="element"/>: <paramref name="raw"/> × f exactly or, when <paramref name="rescaled"/> (a rescale
        /// since the writer last stored it, <see cref="Rescales"/>), within the few ulps a rescale leaves.
        /// </summary>
        internal static bool Carries(HUDElement element, float target, float raw, bool rescaled)
        {
            float stored = Apply(element, raw);
            return target == stored || rescaled && Math.Abs(target - stored) <= RescaleSlack;
        }

        /// <summary>
        /// What a stock element shows for vanilla's intent recorded in <paramref name="recorded"/>: the idle fade's value
        /// with m. While nothing is recorded for it, <paramref name="fallback"/> (a target without m) with today's m.
        /// </summary>
        internal static float Shown(HUDElement element, IReadOnlyDictionary<HUDElement, float> recorded, float fallback) =>
            Apply(element, element != null && recorded != null && recorded.TryGetValue(element, out float intent)
                ? HudIdleFade.Effective(element, intent)
                : fallback);

        /// <summary>
        /// Vanilla's own store lands: <paramref name="effective"/>, vanilla's float through the idle fade, with m on the
        /// live target and on every holder's snapshot of it, so a release hands back what the element shows.
        /// </summary>
        internal static void Land(HUDElement element, float effective)
        {
            float shown = Apply(element, effective);
            element.targetAlpha = shown;
            // #1523 (S3): a holder hiding the element zeroes the live target again on its next re-assert.
            HudSuppressionRegistry.UpdateHeldTarget(element, shown);
        }

        /// <summary>
        /// The setting changed: stores it and rescales every stock element of <paramref name="hud"/> whose factor changed,
        /// and the groups a Y4NGZUI writer multiplies by m (HudOpacity.Carriers.cs), with what holds saved for them, at
        /// once. Back at 1 each value is what it was without HUD opacity. Nothing is written when m is unchanged.
        /// </summary>
        internal static bool Set(float value, HUDManager hud)
        {
            float before = _multiplier;
            return Store(value) && Rescaled(before, hud);
        }

        /// <summary>
        /// The hit dip moved (<c>HudHitFlicker</c>: each frame of a dip, then back to 1): stores it and rescales what
        /// carries m as <see cref="Set"/> does, so vanilla's lerp, the idle fade and every hold run between values that
        /// carry the dip, and a dip back at 1 leaves m on the setting. Nothing is written when m is unchanged.
        /// </summary>
        internal static bool SetDip(float dip, HUDManager hud)
        {
            float before = _multiplier;
            return StoreDip(dip) && Rescaled(before, hud);
        }

        /// <summary>
        /// The insanity HUD dropout's faulty bulb moved (<c>HudDropout</c>: each frame of a stock-route lead-in, then back to
        /// 1): stores it and rescales what carries m as <see cref="SetDip"/> does; m takes the lower of the dip and this
        /// factor, so a hit during the lead-in never stacks on it, and a factor back at 1 leaves m on the setting times the
        /// dip. Nothing is written when m is unchanged.
        /// </summary>
        internal static bool SetDropout(float factor, HUDManager hud)
        {
            float before = _multiplier;
            return StoreDropout(factor) && Rescaled(before, hud);
        }

        /// <summary>
        /// The stock route's fear flicker moved (<c>HudFlicker</c>: each step of a dip, then back to 1): stores it and
        /// rescales what carries m as <see cref="SetDip"/> does; m takes the lowest of the dip, the dropout factor and this
        /// factor, so none stacks on another, and a factor back at 1 leaves m on the setting times the others. Nothing is
        /// written when m is unchanged.
        /// </summary>
        internal static bool SetFlicker(float factor, HUDManager hud)
        {
            float before = _multiplier;
            return StoreFlicker(factor) && Rescaled(before, hud);
        }

        // m moved from before: the intro card's exemption, every stock element whose factor changed and the groups a
        // Y4NGZUI writer multiplies by m.
        private static bool Rescaled(float before, HUDManager hud)
        {
            _exempt = _multiplier == Max ? null : IntroElement(hud);
            RescaleAll(hud);
            // m is never below Min × DropoutMin, so the ratio is finite.
            ScaleCarriers(null, _multiplier / before);
            return true;
        }

        /// <summary>
        /// A new HUD's elements were just captured (HUDManager.Start, before anything writes them): their targets are
        /// vanilla's own, factor 1, and below 1 each takes m. Nothing is written at m == 1.
        /// </summary>
        internal static void Started(HUDManager hud)
        {
            for (int slot = 0; slot < StockCount; slot++)
                Carried[slot] = Max;
            _exempt = _multiplier == Max ? null : IntroElement(hud);
            RescaleAll(hud);
        }

        /// <summary>
        /// One frame: when vanilla's planet intro starts playing inside a stock element's group, that element's factor
        /// becomes 1 for the clip, and m again when it ends or leaves the group. Returns at once at m == 1.
        /// Allocation-free.
        /// </summary>
        internal static void Frame(HUDManager hud)
        {
            if (_multiplier == Max)
                return;

            HUDElement exempt = IntroElement(hud);
            if (ReferenceEquals(exempt, _exempt))
                return;

            _exempt = exempt;
            RescaleAll(hud);
        }

        private static bool Exempt(HUDElement element) => element != null && ReferenceEquals(element, _exempt);

        // Each stock element whose factor changed is rescaled from the factor its values carry to the current one.
        private static void RescaleAll(HUDManager hud)
        {
            if (hud == null)
                return;

            for (int slot = 0; slot < StockCount; slot++)
            {
                HUDElement element = StockAt(hud, slot);
                if (element == null)
                    continue;

                float carried = Carried[slot];
                float factor = Apply(element, Max);
                if (factor == carried)
                    continue;

                Carried[slot] = factor;
                // m is never below Min × DropoutMin, so a carried factor is never 0; were it, there is no ratio to take.
                if (carried > 0f)
                    Rescale(element, factor / carried);
            }
        }

        // The element's live target, then its group through ScaleGroup (HudOpacity.Carriers.cs, the step every change of
        // a group's factor takes): its displayed alpha (so vanilla's lerp and a fade in flight run between values that
        // both carry the new factor, and a hold capturing the group mid-lerp saves one that does) and what a hold saved
        // for it (its group's saved alpha, the saved target when the hold carries the element, a running fade-in's
        // destination), times ratio inside 0..1, and the same for the groups mirroring its group. Nothing else: owners
        // keep writing their absolute values × f on their own ticks. A hidden group shows 0, which stays 0, or a fade
        // toward its hold's target, which still lands.
        private static void Rescale(HUDElement element, float ratio)
        {
            float target = element.targetAlpha;
            float scaled = Mathf.Clamp01(target * ratio);
            if (scaled != target)
                element.targetAlpha = scaled;
            ScaleGroup(element.canvasGroup, ratio);
            ScaleCarriers(element, ratio);
            Rescales++;
        }

        // The stock element whose group holds vanilla's planet intro card while its clip plays (PlayerInfo's
        // TopLeftCorner under the Vanilla theme); null when no clip plays or a theme holds the card in its own layer.
        private static HUDElement IntroElement(HUDManager hud)
        {
            if (PlanetCardPresenter.PlayingIntro(hud) == 0)
                return null;

            Transform card = hud.planetIntroAnimator.transform;
            for (int slot = 0; slot < StockCount; slot++)
            {
                HUDElement element = StockAt(hud, slot);
                if (element != null && element.canvasGroup != null && card.IsChildOf(element.canvasGroup.transform))
                    return element;
            }
            return null;
        }

        private static HUDElement StockAt(HUDManager hud, int slot)
        {
            switch (slot)
            {
                case 0: return hud.Inventory;
                case 1: return hud.Chat;
                case 2: return hud.PlayerInfo;
                case 3: return hud.Tooltips;
                case 4: return hud.InstabilityCounter;
                case 5: return hud.Clock;
                default: return hud.Compass;
            }
        }
    }
}
