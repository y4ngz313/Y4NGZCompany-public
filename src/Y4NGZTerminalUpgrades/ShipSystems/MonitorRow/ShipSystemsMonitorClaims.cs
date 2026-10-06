// ShipSystemsMonitorClaims.cs — #610. Which monitor-wall materials Ship Systems
// is already driving, and the Core registration that lets anyone ask without
// naming Ship Systems.
//
// The list moved here from TakeoverManager, where it had been living because the
// takeover was its first consumer. It never belonged to the takeover: every name
// in it is a Ship Systems artefact — the power display's material and render
// texture, and the monitor row's per-face materials and strip render texture —
// created and owned by this feature. Registering it from the takeover's
// bootstrap made the answer depend on the takeover being enabled and its asset
// bundle loading, so with Monitor Takeover switched off in config the ceremony's
// camera-monitor binding would be told "nothing is claimed" and would paint over
// the row's own faces. The predicate must be true whenever the materials exist,
// which is whenever Ship Systems is enabled.

using System;
using UnityEngine;
using Y4NGZCore.Modules.Monitor;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    internal static class ShipSystemsMonitorClaims
    {
        /// <summary>
        /// Ship Systems' owner ID in the Core claim-probe registry. Appears in claim
        /// diagnostics; stable, so keep it.
        /// </summary>
        internal const string OwnerId = "Y4NGZCompany:ShipSystems";

        private static bool _probeRegistered;

        /// <summary>
        /// Publishes <see cref="IsClaimOwnedMaterial"/> to <see cref="MonitorClaimProbes"/>.
        /// Idempotent; called from <c>TerminalUpgradesBootstrap.Initialize</c> as soon as Ship
        /// Systems is known to be enabled and before any consumer can scan the wall.
        ///
        /// <para>Registration is plugin-lifetime state, not per-session: the predicate is a pure
        /// function of a material's name and its main texture's name, holds no references and
        /// has nothing to forget between lobbies. A disconnect must <b>not</b> unregister it, or
        /// the next lobby's first wall scan would paint over claim-owned faces.</para>
        /// </summary>
        internal static void EnsureProbeRegistered()
        {
            if (_probeRegistered)
                return;

            _probeRegistered = MonitorClaimProbes.Register(
                OwnerId,
                target => target is Material material && IsClaimOwnedMaterial(material));
        }

        /// <summary>
        /// True for a material Ship Systems is already driving through its own claim handoff.
        ///
        /// <para>Two consumers apply this exclusion when they scan the monitor wall — the
        /// takeover's screen detection and the ceremony's camera-monitor binding — and two
        /// hand-maintained copies of the list would drift apart. Painting a claim-owned material
        /// double-owns it: the scanner saves the claim's output as the "original" and then
        /// fights the owner, which reasserts every frame.</para>
        ///
        /// <para>The four names are load-bearing and appear in other projects.
        /// <c>LGUShipSystems_PowerMonitorRT</c> in particular is matched by literal name in
        /// LethalCCTV's OpenBodyCams compatibility, so none of them may be renamed.</para>
        /// </summary>
        internal static bool IsClaimOwnedMaterial(Material material)
        {
            if (material == null) return false;

            string materialName = material.name ?? string.Empty;
            if (materialName.IndexOf("LGUShipPower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                materialName.IndexOf("LGUShipSystems_MonitorRowFace", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            Texture main = null;
            try { main = material.mainTexture; } catch { }
            string textureName = main != null ? main.name ?? string.Empty : string.Empty;
            return string.Equals(textureName, "LGUShipSystems_PowerMonitorRT", StringComparison.Ordinal) ||
                   string.Equals(textureName, "LGUShipSystems_MonitorRowStripRT", StringComparison.Ordinal);
        }
    }
}
