using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using AmmoSource = Y4NGZUI.HotbarAmmoSource<GrabbableObject, UnityEngine.Sprite>;

namespace Y4NGZUI
{
    /// <summary>
    /// The feed point another mod uses to give the Immersive frame hotbar its weapon readout. The object overload keeps
    /// that mod standalone, with no compile-time Y4NGZUI reference: register any object with a public instance method
    /// <c>bool TryGetHotbarAmmo(GrabbableObject item, out int rounds, out int capacity)</c>, true for each of its own
    /// items that has a bar: a gun's rounds, the extinguisher's charge, a running chainsaw's meter in percent (capacity
    /// 100). A true answer beats the stock shotgun and battery rules (<c>VisorHotbarGauge.OfItem</c>). Optional members,
    /// each drawn only when present with the exact signature: <c>bool TryGetHotbarSpare(GrabbableObject item, out int spare)</c>,
    /// <c>bool TryGetHotbarPull(GrabbableObject item, out int landed, out int needed)</c> (a chainsaw waiting to start),
    /// <c>bool TryGetHotbarThrowable(out Sprite icon, out int count, out bool held)</c> and
    /// <c>bool TryGetHotbarKeys(out string reload, out string throwKey)</c>. Each slot's members are asked at most once a
    /// frame, and again when the slot's item changes, the throwable and keys once a frame; each must be cheap and allocate
    /// nothing. The last registration wins and replaces every member; a member that throws has no answer and the
    /// provider stays registered; each member's first throw is logged once.
    /// </summary>
    public static class HotbarAmmoProvider
    {
        /// <summary>The registered provider, read by the hotbar's gauge readers.</summary>
        internal static readonly AmmoSource Source = new AmmoSource(LogFirstThrow);

        /// <summary>
        /// The utility slot's answers, once a frame: the frame's vitals read its ammo; <see cref="OwnsAmmoReadout"/> its ammo
        /// or pull while the utility slot is selected.
        /// </summary>
        internal static readonly HotbarFeedCache<GrabbableObject, Sprite> UtilityFeed =
            new HotbarFeedCache<GrabbableObject, Sprite>(Source, 1, false);

        /// <summary>Makes <paramref name="provider"/> the ammo provider; false, keeping any earlier one, when it lacks the method.</summary>
        public static bool RegisterProvider(object provider)
        {
            if (provider == null)
                return false;

            if (!Source.Register(provider))
            {
                UiPlugin.Log?.LogWarning(
                    $"Rejected hotbar ammo provider {provider.GetType().FullName}: public bool {AmmoSource.MethodName}(GrabbableObject, out int, out int) is missing.");
                return false;
            }

            // Some readout members but not all: one is missing or has another signature, and the frame does not own the readout.
            int bound = Source.BoundMembers;
            int readout = bound & AmmoSource.ReadoutBits;
            string message = $"Registered hotbar ammo provider {provider.GetType().FullName}: bound {Members(bound, true)}; missing or with another signature: {Members(bound, false)}.";
            if (readout != 0 && readout != AmmoSource.ReadoutBits)
                UiPlugin.Log?.LogWarning(message);
            else
                UiPlugin.Log?.LogInfo(message);
            return true;
        }

        /// <summary>Drops <paramref name="provider"/> when it is the registered one.</summary>
        public static void UnregisterProvider(object provider) => Source.Unregister(provider);

        /// <summary>
        /// True while the Immersive frame draws the hotbar with the provider's spare rounds, pull prompt and throwable slot:
        /// the provider binds all four optional members, the frame's hotbar draws them, Y4NGZUI owns the Hotbar, and the
        /// local player is not holding a utility-slot item the provider answers <c>TryGetHotbarAmmo</c> or
        /// <c>TryGetHotbarPull</c> for (the frame draws no readout for that slot; a flashlight there keeps it the frame's).
        /// The HUD's opacity does not enter it (true while faded or hidden). Read on demand, so a theme switch, another mod
        /// taking the Hotbar or an unregister reads false at once. The frame's hotbar reads it on every paint and draws the
        /// readout only while it is true. Per frame the provider is asked at most once per hotbar slot member, once for the
        /// throwable and the labels, once for the utility item's ammo and, while the utility slot is selected, once for its
        /// pull.
        /// </summary>
        public static bool OwnsAmmoReadout() => HotbarReadout.Owns(Source.BindsReadout, UtilityFed());

        internal static void Reset()
        {
            Source.Reset();
            HotbarReadout.Reset();
        }

        // The local player has the utility slot selected and the provider answers ammo or pull for its item, read for this
        // frame through the utility slot's cache: a hit when the vitals already read it, else the one read of the frame.
        private static bool UtilityFed()
        {
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            return player != null && player.currentItemSlot == HotbarViewModel<Sprite>.UtilitySlotIndex
                && UtilityFeed.Feeds(Time.frameCount, 0, player.ItemOnlySlot);
        }

        // The member names whose bit in `bound` is `set`, comma-separated; registration only.
        private static string Members(int bound, bool set)
        {
            var names = new List<string>(AmmoSource.MemberNames.Length);
            for (int i = 0; i < AmmoSource.MemberNames.Length; i++)
            {
                if (((bound & (1 << i)) != 0) == set)
                    names.Add(AmmoSource.MemberNames[i]);
            }

            return names.Count > 0 ? string.Join(", ", names) : "none";
        }

        private static void LogFirstThrow(object provider, string member, Exception thrown) =>
            UiPlugin.Log?.LogWarning(
                $"Hotbar ammo provider {provider.GetType().FullName}.{member} threw ({thrown.GetType().Name}: {thrown.Message}); a throw counts as no answer, and the next one is not reported until a provider registers.");
    }
}
