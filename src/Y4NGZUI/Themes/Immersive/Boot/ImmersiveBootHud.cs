using System;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The game side of the Immersive boot line (<see cref="ImmersiveBootDriver"/> over
    /// <see cref="ImmersiveBootLinePresenter"/>) and of the frame's turn-on. A <c>HUDManager.Start</c> postfix arms the
    /// turn-on and, under the Immersive theme, binds vanilla's <c>SystemsOnline</c> object; a relay on that object reports
    /// its <c>OnEnable</c>, the activation vanilla's <c>SpawnUI</c> clip makes, and its <c>OnDisable</c>. One per-frame
    /// <see cref="ModuleTickRegistry"/> tick, registered at install, steps the line while it is drawn and is one bool read
    /// otherwise. Client-local, and it sends nothing.
    /// </summary>
    internal static class ImmersiveBootHud
    {
        private static readonly ImmersiveBootDriver Driver = new ImmersiveBootDriver(
            new ImmersiveBootLinePresenter(
                () => HudThemePackages.Active is ImmersiveThemePackage && ImmersiveFrame.Draws,
                () => LoadingScreenHud.Drawing,
                VisorFrameBootLine.Open,
                HairlineBootLine.Label,
                UiPlugin.Version,
                line => UiPlugin.Log?.LogInfo(line)),
            line => UiPlugin.Log?.LogWarning(line));

        private static readonly Action ThemeChangedHandler = OnThemeChanged;
        private static ImmersiveBootRelay _relay;
        private static bool _installed;
        private static bool _missingLogged;

        /// <summary>Called once from <c>UiPlugin.Awake</c>.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "ImmersiveBootLine",
                Uninstall);
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "ImmersiveBootLine",
                Tick);
            HudThemePackages.Changed += ThemeChangedHandler;
            if (harmony == null)
                return;

            try
            {
                harmony.PatchAll(typeof(ImmersiveBootHudStartPatch));
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(ImmersiveBootHudStartPatch)} was not applied "
                    + $"({e.GetType().Name}: {e.Message}); the frame has no turn-on and vanilla's boot line stays.");
            }
        }

        /// <summary>Ends the drawn boot line at once and hands vanilla's back (the loading text shows); safe when nothing is drawn.</summary>
        internal static void End() => Driver.LoadingShown();

        internal static void OnHudStart(HUDManager hud)
        {
            try
            {
                VisorTurnOn.Arm(Time.time);
                Transform stock = null;
                if (HudThemePackages.Active is ImmersiveThemePackage)
                {
                    Transform container = hud != null && hud.HUDContainer != null ? hud.HUDContainer.transform : null;
                    stock = container != null ? container.Find(HairlineBootLineHud.SystemsOnlinePath) : null;
                    if (stock == null && !_missingLogged)
                    {
                        _missingLogged = true;
                        UiPlugin.Log?.LogWarning($"[Y4NGZUI] Immersive boot line: HUDContainer/{HairlineBootLineHud.SystemsOnlinePath} "
                            + "was not found; vanilla's boot line is left as it is.");
                    }
                }

                Bind(stock);
                if (stock != null)
                    UiPlugin.Log?.LogInfo("[Y4NGZUI] Immersive boot line bound at the HUD start, "
                        + Time.time.ToString("0.00", CultureInfo.InvariantCulture) + " s (Time.time).");
            }
            catch (Exception e)
            {
                Driver.Fail(e);
            }
        }

        /// <summary>The stock object turned on: the line draws if it may, and the tick steps it from then on.</summary>
        internal static void OnStockEnabled() => Driver.Activated(Time.time);

        /// <summary>The stock object turned off or is being destroyed.</summary>
        internal static void OnStockDisabled() => Driver.Deactivated();

        // The same object again changes nothing; another one's line ends and its relay goes before the new object's comes.
        private static void Bind(Transform stock)
        {
            if (!Driver.Bind(stock))
                return;

            DropRelay();
            if (stock != null)
                _relay = ImmersiveBootRelay.Attach(stock.gameObject);
        }

        private static void DropRelay()
        {
            ImmersiveBootRelay relay = _relay;
            _relay = null;
            if (relay == null)
                return;

            relay.Unbind();
            UnityEngine.Object.Destroy(relay);
        }

        private static void Tick() => Driver.Step(Time.time);

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HudThemePackages.Changed -= ThemeChangedHandler;
            try
            {
                Bind(null);
            }
            catch (Exception e)
            {
                Driver.Fail(e);
            }
            finally
            {
                VisorTurnOn.Reset();
            }
        }

        private static void OnThemeChanged()
        {
            try
            {
                VisorTurnOn.ThemeChanged();
                Driver.ThemeChanged();
                if (!(HudThemePackages.Active is ImmersiveThemePackage))
                    Bind(null);
            }
            catch (Exception e)
            {
                Driver.Fail(e);
            }
        }
    }

    /// <summary>
    /// Reports the stock <c>SystemsOnline</c> object's <c>OnEnable</c> and <c>OnDisable</c> to <see cref="ImmersiveBootHud"/>.
    /// A private, non-serialized field keeps an Instantiate copy inert, and <see cref="Unbind"/> stops a retired relay at
    /// once, as <c>Destroy</c> only lands at the end of the frame.
    /// </summary>
    internal sealed class ImmersiveBootRelay : MonoBehaviour
    {
        private bool _bound;

        // AddComponent's OnEnable runs before Attach binds the field; that first call does nothing.
        internal static ImmersiveBootRelay Attach(GameObject stockObject)
        {
            ImmersiveBootRelay relay = stockObject.AddComponent<ImmersiveBootRelay>();
            relay._bound = true;
            return relay;
        }

        internal void Unbind() => _bound = false;

        private void OnEnable()
        {
            if (_bound)
                ImmersiveBootHud.OnStockEnabled();
        }

        private void OnDisable()
        {
            if (_bound)
                ImmersiveBootHud.OnStockDisabled();
        }
    }

    /// <summary><c>private void HUDManager.Start()</c>: the HUD's objects exist, so the turn-on arms and the boot line binds here.</summary>
    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class ImmersiveBootHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance) => ImmersiveBootHud.OnHudStart(__instance);
    }
}
