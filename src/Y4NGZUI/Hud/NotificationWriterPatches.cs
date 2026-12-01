using System.Reflection;
using HarmonyLib;

namespace Y4NGZUI
{
    // #1523 (S4): the vanilla notification writers the queue mirrors. Every patch is a postfix at
    // priority Last, so vanilla and any other mod have written the stock panel (and vanilla has
    // decided whether a tip is accepted) before the renderer reads anything. Nothing here can
    // change what vanilla does: there is no prefix, and the tip policy is observed, never decided.
    // Signatures checked against the v81 decompile of HUDManager (DisplayTip 3203, CanTipDisplay
    // 3284, DisplayGlobalNotification 2117, DisplayStatusEffect 3197).
    //
    // The two private targets are resolved by name, so a game update that renames one leaves that
    // lane on the stock panel (NotificationRenderer.Install skips the patch, warns once, and never
    // hides the stock object it cannot mirror) instead of failing the whole install.

    /// <summary>
    /// <c>private bool CanTipDisplay(bool isWarning, bool useSave, string prefsKey)</c>: its only
    /// caller is DisplayTip, whose postfix consumes the observed answer.
    /// </summary>
    [HarmonyPatch]
    internal static class NotificationCanTipDisplayPatch
    {
        internal static readonly MethodInfo Target = AccessTools.Method(
            typeof(HUDManager), "CanTipDisplay", new[] { typeof(bool), typeof(bool), typeof(string) });

        [HarmonyTargetMethod]
        private static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(bool __result)
        {
            NotificationRenderer.ObserveTipPolicy(__result);
        }
    }

    /// <summary>
    /// <c>public void DisplayTip(string headerText, string bodyText, bool isWarning = false,
    /// bool useSave = false, string prefsKey = "LC_Tip1")</c>.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayTip),
        new[] { typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(string) })]
    internal static class NotificationDisplayTipPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance, string headerText, string bodyText, bool isWarning, bool __runOriginal)
        {
            NotificationRenderer.OnTip(headerText, bodyText, isWarning, __runOriginal);

            // The stock tip tint that used to be its own DisplayTip patch, folded in (one patch per
            // writer). While Y4NGZUI owns Notifications the stock panel is hidden and the card
            // paints itself.
            if (!StatusTextCoverageGate.NotificationQueueActive)
                VanillaUiThemePolish.ApplyTipsNow(__instance);
        }
    }

    /// <summary><c>private void DisplayGlobalNotification(string displayText)</c>, run on host and clients alike.</summary>
    [HarmonyPatch]
    internal static class NotificationDisplayGlobalNotificationPatch
    {
        internal static readonly MethodInfo Target = AccessTools.Method(
            typeof(HUDManager), "DisplayGlobalNotification", new[] { typeof(string) });

        [HarmonyTargetMethod]
        private static MethodBase TargetMethod()
        {
            return Target;
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(string displayText, bool __runOriginal)
        {
            // A prefix that skipped vanilla wrote no stock text, so there is nothing to mirror.
            if (__runOriginal)
                NotificationRenderer.OnGlobal(displayText);
        }
    }

    /// <summary><c>public void DisplayStatusEffect(string statusEffect)</c>.</summary>
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayStatusEffect), new[] { typeof(string) })]
    internal static class NotificationDisplayStatusEffectPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(string statusEffect, bool __runOriginal)
        {
            if (__runOriginal)
                NotificationRenderer.OnStatus(statusEffect);
        }
    }

    /// <summary>
    /// <c>private void HUDManager.Start()</c>. Last, so it sees the ownership NativePlayerHudStartPatch
    /// resolved.
    /// </summary>
    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class NotificationHudStartPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HUDManager __instance)
        {
            NotificationRenderer.Ensure(__instance);
        }
    }
}
