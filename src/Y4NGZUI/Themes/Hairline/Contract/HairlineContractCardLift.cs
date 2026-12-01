using UnityEngine;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 S10: the card prefab's alpha under Contracted. Contracted shows, fades and hides the card through
    /// <c>Y4NGZ_ContractHud</c>'s CanvasGroup alpha (built at 0, the 0.5 s fade-out, the result card's fade in
    /// and out), and that group hangs under vanilla's <c>IngamePlayerHUD</c> group (0.7 at rest). The prefab
    /// root's authored <c>ignoreParentGroups</c> would skip both, so the instance's root group stops ignoring
    /// its parents (the instance is the theme's own and goes with it) and <c>Y4NGZ_ContractHud</c>'s group
    /// ignores vanilla's instead, tracked in the restore ledger as S6 did: the card keeps Contracted's fade and
    /// draws at full strength, and Dispose hands Contracted its own value back.
    /// </summary>
    internal sealed class HairlineContractCardLift : IHairlineCardLift
    {
        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        private int _failuresReported;

        private HairlineContractCardLift()
        {
        }

        /// <summary>Lifts the instance that holds <paramref name="dock"/> under <paramref name="card"/>.</summary>
        internal static HairlineContractCardLift Attach(Transform card, Transform dock)
        {
            var lift = new HairlineContractCardLift();
            CanvasGroup own = InstanceGroup(card, dock);
            if (own != null)
                own.ignoreParentGroups = false;
            else
                UiPlugin.Log?.LogWarning("[Y4NGZUI] Hairline contract card found no prefab root CanvasGroup; the card ignores Contracted's fade.");

            CanvasGroup hud = HairlineContractLook.ContractHudGroup(card);
            if (hud != null)
            {
                HairlineContractLook.TrackIgnoreParentGroups(lift._ledger, hud,
                    () => hud.ignoreParentGroups,
                    value => hud.ignoreParentGroups = value,
                    () => hud != null);
            }
            else
            {
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Hairline contract card found no {HairlineContractLook.ContractHudRoot} CanvasGroup above {HairlineContractLook.CardRoot}; the card keeps the vanilla HUD's alpha.");
            }
            lift.ReportFailures();
            return lift;
        }

        public void Reapply()
        {
            _ledger.ReapplyAll();
            ReportFailures();
        }

        public void Release()
        {
            _ledger.RestoreAll();
            ReportFailures();
        }

        // The child of the card root that holds the dock: the prefab instance.
        private static CanvasGroup InstanceGroup(Transform card, Transform dock)
        {
            for (Transform node = dock; node != null; node = node.parent)
            {
                if (node.parent == card)
                    return node.GetComponent<CanvasGroup>();
            }
            return null;
        }

        private void ReportFailures() =>
            HairlineContractChrome.WarnLedgerFailures(_ledger, ref _failuresReported, "contract card");
    }
}
