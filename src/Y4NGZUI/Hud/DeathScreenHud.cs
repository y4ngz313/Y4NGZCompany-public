using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// The game side of the death screen (<see cref="DeathScreenPresenter"/>) and the death cue (<see cref="DeathScreenCue"/>).
    /// The <c>KillPlayer</c> patch arms them on the local player's own live call, the screen only while Y4NGZUI owns it, and
    /// stages the held items; the postfix plays the cue and confirms the death and starts the screen, or drops the staging
    /// when the death was refused. The tick places the death layer and steps the presenter while it plays; the disconnect
    /// reset (<see cref="GameplayUiSessionPatches"/>) stops both, and a round's reset the cue. Client-local: it reads this
    /// peer's own player and HUD, keeps no networked state and sends nothing. One field read while idle.
    /// </summary>
    internal static class DeathScreenHud
    {
        // Vanilla's four item slots and the item-only slot.
        private const int ExtraSlots = 1;

        private static readonly DeathScreenCapture Capture = new DeathScreenCapture();
        private static readonly DeathScreenPresenter Presenter = new DeathScreenPresenter(Capture, Warn);
        private static readonly HudDeathLog DeathLog = new HudDeathLog();
        private static readonly Func<object, bool> StillHeldCheck = StillHeld;
        private static bool _installed;

        /// <summary>Called once from <c>UiPlugin.Awake</c>, after <see cref="LoadingScreenHud.Install"/>.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "DeathScreen",
                Uninstall);
            // A theme switch stops a playing screen in its own call; so does Hairline unregistering at teardown.
            Presenter.Install();
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "DeathScreen",
                Tick);
            try
            {
                harmony.PatchAll(typeof(DeathScreenPatches));
            }
            catch (Exception e)
            {
                Warn("Death screen patch failed; vanilla's death text stays: " + e.Message);
            }
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            Presenter.Uninstall();
            Presenter.Stop();
        }

        /// <summary>
        /// The <c>KillPlayer</c> prefix: for the local player's live owner call the death cue arms, and while Y4NGZUI owns the
        /// surface the screen too, staging each held item (identity and frozen data) and the cause.
        /// </summary>
        internal static DeathScreenArm Arm(PlayerControllerB player, int cause)
        {
            if (!_installed || player == null)
                return DeathScreenArm.None;

            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            if (!DeathScreenTrigger.Arms(local != null && ReferenceEquals(player, local), player.IsOwner, player.isPlayerDead))
                return DeathScreenArm.None;
            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeathScreen))
                return DeathScreenArm.Cue;

            GrabbableObject[] slots = player.ItemSlots;
            int count = slots != null ? slots.Length : 0;
            Capture.BeginStage(cause, count + ExtraSlots);
            for (int i = 0; i < count; i++)
                Stage(slots[i]);
            Stage(player.ItemOnlySlot);
            return DeathScreenArm.CueAndScreen;
        }

        /// <summary>The postfix of a call the prefix armed (<paramref name="arm"/>): the death cue when the player is dead after it under Hairline or Immersive.</summary>
        internal static void Cue(DeathScreenArm arm, bool isDeadAfter) =>
            DeathScreenCue.Play(HudThemeAudio.Out, arm, isDeadAfter, HudThemePackages.Active?.Theme ?? HudTheme.Vanilla);

        /// <summary>The revive (a round's reset): the death cue stops.</summary>
        internal static void StopCue() => DeathScreenCue.Stop(HudThemeAudio.Out);

        /// <summary>
        /// The postfix of an armed call whose player is dead after it: confirms the staged items, writes the suit log, places
        /// the layer and starts the presenter on vanilla's death screen node.
        /// </summary>
        internal static void Died(PlayerControllerB player)
        {
            if (!_installed)
                return;

            Capture.Confirm();
            StartOfRound round = StartOfRound.Instance;
            TimeOfDay time = TimeOfDay.Instance;
            int cause = Capture.ActiveCause;
            DeathLog.Begin(
                player.playerUsername,
                round != null && round.gameStats != null ? round.gameStats.daysSpent : 0,
                round != null && round.currentLevel != null ? round.currentLevel.PlanetName : null,
                time != null ? HudDeathLog.FormatClock(time.normalizedTimeOfDay, time.numberOfHours) : null,
                cause,
                Enum.IsDefined(typeof(CauseOfDeath), cause) ? ((CauseOfDeath)cause).ToString() : null);

            HUDManager hud = HUDManager.Instance;
            // The host the prefab's parent resolves to: built now if the HUD has none yet.
            GameplayHudHost host = hud != null ? GameplayHudHost.Ensure(hud) : null;
            GameplayHudHost.PlaceDeathLayer();
            Transform stockRoot = hud != null && hud.gameOverAnimator != null ? hud.gameOverAnimator.transform : null;
            Presenter.Died(DeathLog, Time.time, stockRoot, host != null ? host.DeathLayer : null, host);
        }

        /// <summary>The postfix of an armed call whose player still lives: the death was refused, so the staging goes at once.</summary>
        internal static void Unconfirmed() => Capture.Unconfirmed();

        /// <summary>A patch body threw: the screen stops, every captured item is dropped and vanilla's death screen shows.</summary>
        internal static void Fault(Exception e)
        {
            Presenter.Stop();
            Warn("Death screen stopped after an error; vanilla's death screen shows: " + e.Message);
        }

        /// <summary>Leaving a lobby: the screen stops, every captured item is dropped and the death cue stops.</summary>
        internal static void Reset()
        {
            Presenter.Stop();
            StopCue();
        }

        private static void Tick()
        {
            if (!Presenter.Playing)
                return;

            GameplayHudHost.PlaceDeathLayer();
            PlayerControllerB local = LocalPlayer();
            Presenter.Tick(Time.time, local != null && local.isPlayerDead, GameplayHudHost.Instance, StillHeldCheck);
        }

        private static void Stage(GrabbableObject item)
        {
            Item properties = item != null ? item.itemProperties : null;
            if (properties == null)
                return;

            var body = item as RagdollGrabbableObject;
            PlayerControllerB owner = body != null && body.ragdoll != null ? body.ragdoll.playerScript : null;
            Capture.Stage(item, HudDeathItem.From(
                properties.itemName, properties.isScrap, item.scrapValue, body != null, owner != null ? owner.playerUsername : null));
        }

        // A captured item is kept when the dead local player still holds that same object, by reference identity.
        private static bool StillHeld(object reference)
        {
            PlayerControllerB local = LocalPlayer();
            if (local == null || reference == null)
                return false;

            GrabbableObject[] slots = local.ItemSlots;
            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (ReferenceEquals(slots[i], reference))
                        return true;
                }
            }
            return ReferenceEquals(local.ItemOnlySlot, reference);
        }

        private static PlayerControllerB LocalPlayer()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            return network != null ? network.localPlayerController : null;
        }

        private static void Warn(string message) => UiPlugin.Log?.LogWarning("[Y4NGZUI] " + message);
    }
}
