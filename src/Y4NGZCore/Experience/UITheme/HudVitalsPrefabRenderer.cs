using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;
using VitalsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.VitalsPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.Vitals"/> with the theme's Vitals prefab (#1523).</summary>
    public sealed class HudVitalsPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>Instantiates <see cref="HudPrefabContract.Vitals"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudVitalsPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Vitals, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudVitalsPrefabAttachment(binding);
    }

    /// <summary>
    /// The bound Vitals prefab (#1523).
    ///
    /// <para><b>Push-to-talk (#1523 wave 1).</b> While the instance lives and the prefab authors the optional
    /// <c>Mic</c>, vanilla's own push-to-talk icon (<c>HUDManager.PTTIcon</c>) is hidden through
    /// <see cref="HudSuppressionRegistry.SuppressObject"/>: its GameObject goes inactive, so vanilla's
    /// <c>enabled</c> writes keep landing and reading back. Every <see cref="HudPrefabAttachment.Refresh"/>
    /// re-asserts the hide (and takes it once the HUD exists); dispose hands it back as it was, also after the HUD
    /// was destroyed. Without <c>Mic</c> the stock icon is never touched.</para>
    /// </summary>
    internal sealed class HudVitalsPrefabAttachment : HudPrefabAttachment, IHudVitalsView
    {
        // The danger tick marks any injury: v6 sheet 31 draws it at 62 HP. Vanilla's CriticalHit (below 20)
        // is a separate cue the consumer forwards.
        private const int FullHealth = 100;

        // Every Vitals attachment hiding a push-to-talk icon: two that hide the same one hand it back with the last.
        private static readonly List<HudVitalsPrefabAttachment> PushToTalkHolders = new List<HudVitalsPrefabAttachment>();

        private readonly Image _ring;
        private readonly Image _damage;
        private readonly TextMeshProUGUI _hpText;
        private readonly Image _hpTick;
        private readonly TextMeshProUGUI _weight;
        private readonly CanvasGroup _battery;
        private readonly Image _batteryMeter;
        private readonly TextMeshProUGUI _batteryPct;
        private readonly CanvasGroup _utility;
        private readonly Image _utilityIcon;
        // Null when the theme leaves out the optional Mic; SetMic then writes nothing and the stock icon stays.
        private readonly Image _mic;

        private int _hp = int.MinValue;
        private float _sprintFill = float.NaN;
        private float _damageFill = float.NaN;
        private float _batteryFill = float.NaN;
        private string _weightText;
        private string _batteryText;
        private Sprite _utilitySprite;
        private bool _utilitySpriteKnown;
        private int _micShown = -1;
        // The stock push-to-talk icon this attachment hides; null while it hides none.
        private GameObject _pushToTalk;

        internal HudVitalsPrefabAttachment(HudPrefabBinding binding)
            : base(binding)
        {
            _ring = binding.Require<Image>(VitalsPath.Ring);
            binding.Require<Image>(VitalsPath.Silhouette);
            _damage = binding.Require<Image>(VitalsPath.SilhouetteFill);
            // The root Animator's SmallHit and CriticalHit play the flash; nothing here writes it.
            binding.Optional<Image>(VitalsPath.HitFlash);
            _mic = binding.Optional<Image>(VitalsPath.Mic);
            _hpText = binding.RequireText(VitalsPath.HpText);
            _hpTick = binding.Require<Image>(VitalsPath.HpTick);
            _weight = binding.RequireText(VitalsPath.WeightText);
            binding.Require<RectTransform>(VitalsPath.Battery);
            _battery = binding.Require<CanvasGroup>(VitalsPath.Battery);
            _batteryMeter = binding.Require<Image>(VitalsPath.BatteryMeter);
            _batteryPct = binding.RequireText(VitalsPath.BatteryPct);
            binding.Require<RectTransform>(VitalsPath.Utility);
            _utility = binding.Require<CanvasGroup>(VitalsPath.Utility);
            _utilityIcon = binding.Require<Image>(VitalsPath.UtilityIcon);
        }

        public void SetHealth(int hp)
        {
            if (hp == _hp || !Alive)
                return;
            _hp = hp;
            _hpText.text = hp.ToString(CultureInfo.InvariantCulture) + " HP";
            _hpTick.enabled = hp < FullHealth;
        }

        public void SetSprint(float fill) => WriteFill(_ring, ref _sprintFill, fill);

        public void SetDamage(float missing) => WriteFill(_damage, ref _damageFill, missing);

        public void SetWeight(string text) => WriteText(_weight, ref _weightText, text);

        public void SetBattery(bool shown, float fill, string pct)
        {
            WriteAlpha(_battery, shown ? 1f : 0f);
            WriteFill(_batteryMeter, ref _batteryFill, fill);
            WriteText(_batteryPct, ref _batteryText, pct);
        }

        public void SetUtility(bool shown, Sprite icon)
        {
            WriteAlpha(_utility, shown ? 1f : 0f);
            WriteSprite(_utilityIcon, ref _utilitySprite, ref _utilitySpriteKnown, icon);
        }

        public void SetMic(bool on) => WriteEnabled(_mic, ref _micShown, on);

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Damage:
                case HudMotionCue.SmallHit:
                    Trigger(Param.SmallHit);
                    break;
                case HudMotionCue.CriticalHit:
                    Trigger(Param.CriticalHit);
                    break;
                case HudMotionCue.HealFromCritical:
                    Trigger(Param.HealFromCritical);
                    break;
                case HudMotionCue.GetItem:
                    Trigger(Param.GetItem);
                    break;
                case HudMotionCue.BlinkOn:
                    SetBool(Param.Blink, true);
                    break;
                case HudMotionCue.BlinkOff:
                    SetBool(Param.Blink, false);
                    break;
            }
        }

        // Takes the stock icon once the HUD has one and re-hides it after anything raised it; hands it back
        // once the instance is gone. Allocation-free once held.
        protected override void ClaimOtherStock(Transform root)
        {
            if ((object)_mic == null)
                return;
            if (!Alive)
            {
                ReleaseOtherStock();
                return;
            }

            HUDManager hud = HUDManager.Instance;
            Image icon = hud != null ? hud.PTTIcon : null;
            if (icon == null)
                return;

            GameObject pushToTalk = icon.gameObject;
            if (!ReferenceEquals(pushToTalk, _pushToTalk))
            {
                // A rebuilt HUD brings a new icon: the old one (if it still exists) goes back first.
                ReleaseOtherStock();
                _pushToTalk = pushToTalk;
                PushToTalkHolders.Add(this);
                HudSuppressionRegistry.SuppressObject(pushToTalk, HudSuppressionHolders.PrefabTheme);
            }
            else if (pushToTalk.activeSelf)
            {
                HudSuppressionRegistry.SuppressObject(pushToTalk, HudSuppressionHolders.PrefabTheme);
            }
        }

        protected override void ReleaseOtherStock()
        {
            GameObject pushToTalk = _pushToTalk;
            if ((object)pushToTalk == null)
                return;
            _pushToTalk = null;
            PushToTalkHolders.Remove(this);

            // Another Vitals attachment still hides this icon: it hands it back later.
            for (int i = 0; i < PushToTalkHolders.Count; i++)
            {
                if (ReferenceEquals(PushToTalkHolders[i]._pushToTalk, pushToTalk))
                    return;
            }

            if (pushToTalk != null)
            {
                HudSuppressionRegistry.ReleaseObject(pushToTalk, HudSuppressionHolders.PrefabTheme);
                return;
            }

            // Destroyed with the HUD: the registry's Release refuses a dead object, so the theme's object claims
            // (these icons are its only ones) are dropped holder-wide and every live one is hidden again.
            HudSuppressionRegistry.ReleaseAllObjects(HudSuppressionHolders.PrefabTheme);
            for (int i = 0; i < PushToTalkHolders.Count; i++)
            {
                GameObject held = PushToTalkHolders[i]._pushToTalk;
                if (held != null)
                    HudSuppressionRegistry.SuppressObject(held, HudSuppressionHolders.PrefabTheme);
            }
        }
    }
}
