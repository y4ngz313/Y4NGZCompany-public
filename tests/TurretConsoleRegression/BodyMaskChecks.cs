using System;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 F6 R96: the local player's body stays out of the focused console view and every field
    // goes back as another writer left it once the camera is handed back.
    internal static class BodyMaskChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-F6-R96", "FocusedViewHidesLocalBody", FocusedViewHidesLocalBody),
        };

        private const int Off = 0;
        private const int On = 1;
        private const int ShadowsOnly = 3;

        // Vanilla's owner state (PlayerControllerB.Update): body ShadowsOnly, arms on; the LODs On.
        private static TurretConsoleBodyState OwnerState()
        {
            return new TurretConsoleBodyState { ArmsEnabled = true, BodyShadow = ShadowsOnly, Lod1Shadow = On, Lod2Shadow = On };
        }

        private static void FocusedViewHidesLocalBody()
        {
            var mask = new TurretConsoleBodyMask();
            Check.That(!mask.Hidden, "a fresh mask is not hidden");

            // Hide masks the arms and all three renderers.
            TurretConsoleBodyState masked = mask.Hide(OwnerState());
            Check.That(mask.Hidden, "Hide marks the mask hidden");
            AssertState(masked, false, ShadowsOnly, ShadowsOnly, ShadowsOnly, "Hide from the owner state");

            // Another writer showed the body mid-focus: the next frame masks it again and still
            // restores the owner state saved by the first call.
            TurretConsoleBodyState reshown = masked;
            reshown.BodyShadow = On;
            reshown.ArmsEnabled = true;
            TurretConsoleBodyState remasked = mask.Hide(reshown);
            AssertState(remasked, false, ShadowsOnly, ShadowsOnly, ShadowsOnly, "second Hide re-masks a re-shown body");

            TurretConsoleBodyState back = mask.Restore(remasked, true);
            Check.That(!mask.Hidden, "Restore clears Hidden");
            AssertState(back, true, ShadowsOnly, On, On, "Restore returns the owner state saved by the first Hide");

            // A LOD another writer turned off while hidden keeps that value; the rest returns.
            mask.Hide(OwnerState());
            TurretConsoleBodyState lodOff = new TurretConsoleBodyState
            {
                ArmsEnabled = false,
                BodyShadow = ShadowsOnly,
                Lod1Shadow = Off,
                Lod2Shadow = ShadowsOnly,
            };
            AssertState(mask.Restore(lodOff, true), true, ShadowsOnly, Off, On, "a LOD changed by another writer stays");

            // The player died while focused: vanilla owns the arms, the console leaves them off.
            mask.Hide(OwnerState());
            TurretConsoleBodyState dead = mask.Restore(masked, false);
            AssertState(dead, false, ShadowsOnly, On, On, "Restore without arms permission leaves the arms off");

            // Restore without a Hide changes nothing, even from a state that looks masked.
            TurretConsoleBodyState input = new TurretConsoleBodyState
            {
                ArmsEnabled = false,
                BodyShadow = ShadowsOnly,
                Lod1Shadow = ShadowsOnly,
                Lod2Shadow = Off,
            };
            AssertState(mask.Restore(input, true), false, ShadowsOnly, ShadowsOnly, Off, "Restore when not hidden returns the input");
        }

        private static void AssertState(TurretConsoleBodyState actual, bool arms, int body, int lod1, int lod2, string label)
        {
            Check.Equal(arms, actual.ArmsEnabled, label + ": arms");
            Check.Equal(body, actual.BodyShadow, label + ": body shadow");
            Check.Equal(lod1, actual.Lod1Shadow, label + ": LOD1 shadow");
            Check.Equal(lod2, actual.Lod2Shadow, label + ": LOD2 shadow");
        }
    }
}
