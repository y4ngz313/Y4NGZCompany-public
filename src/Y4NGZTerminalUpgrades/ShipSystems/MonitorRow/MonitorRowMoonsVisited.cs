using System;
using System.Collections.Generic;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// How many distinct moons this save has landed on. Persisted per save file
    /// through ES3, keyed on <c>GameNetworkManager.currentSaveFileName</c>,
    /// following the ledger QuotaProgressionRegistry already keeps.
    ///
    /// Recorded from the shared flight-phase change rather than from the row's
    /// own tick: the row only ticks when someone is looking at it, and the count
    /// has to follow the save, not the camera.
    ///
    /// The ledger is host state. A client's <c>currentSaveFileName</c> is its own
    /// solo slot, so a client that read or wrote it would show its private count
    /// on the host's wall and grow that private count off the host's landings
    /// (issue #444). Clients keep no ledger at all and render the value the host
    /// replicates through the periodic ship-state snapshot.
    /// </summary>
    internal static class MonitorRowMoonsVisited
    {
        private const string SaveKey = "Y4NGZCompany_MonitorRowMoonsVisited";

        private static readonly HashSet<string> NoLedger = new HashSet<string>(StringComparer.Ordinal);

        private static HashSet<string> _cached;
        private static string _cachedSave;
        private static int _replicatedCount;

        /// <summary>
        /// What the row renders. On the host and in solo that is the ledger; on a
        /// client it is the host's replicated number, which is the only count that
        /// describes the run everyone is actually playing.
        /// </summary>
        internal static int Count => ShipCommandController.IsServerRuntime()
            ? MonitorRowMoonLedger.Count(Load())
            : _replicatedCount;

        /// <summary>
        /// Touchdown is the moment that counts. A route that is selected and
        /// then changed never landed anywhere, and a repeat landing on the same
        /// moon is absorbed by the ledger rather than tested for here.
        ///
        /// Returns true only when the host's count moved, which is the caller's
        /// cue to push the new value out ahead of the next periodic snapshot.
        /// </summary>
        internal static bool OnPhaseChanged(ShipFlightPhase phase)
        {
            // Every peer runs the shared flight-phase poll. Only the host owns the
            // ledger; a client recording here would count landings into its own
            // solo save file.
            if (!ShipCommandController.IsServerRuntime())
                return false;

            if (phase != ShipFlightPhase.Landed)
                return false;

            SelectableLevel level = StartOfRound.Instance?.currentLevel;
            if (level == null)
                return false;

            HashSet<string> ledger = Load();
            string id = MonitorRowMoonLedger.MoonId(level.levelID, level.PlanetName);
            if (!MonitorRowMoonLedger.Record(ledger, id))
                return false;

            Save(ledger);
            TerminalUpgradesBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] First landing on " + id +
                "; moons visited is now " + ledger.Count + " (host authority, broadcasting).");
            return true;
        }

        /// <summary>
        /// The host's count, as carried by the ship-state snapshot. Ignored on the
        /// host itself, which authored the number and must not read its own echo.
        /// </summary>
        internal static void ApplyReplicated(int count)
        {
            if (ShipCommandController.IsServerRuntime())
                return;

            count = Math.Max(0, count);
            if (_replicatedCount == count)
                return;

            _replicatedCount = count;
            TerminalUpgradesBootstrap.Log.LogInfo(
                "[LGUShipSystems.MonitorRow] Applied host moons-visited count " + count + ".");
        }

        /// <summary>Drops the cache so a different save file reloads its own ledger.</summary>
        internal static void Forget()
        {
            _cached = null;
            _cachedSave = null;
            _replicatedCount = 0;
        }

        private static HashSet<string> Load()
        {
            // Never touch a client's save file, not even to read it: the number it
            // holds belongs to that player's solo run, not to this lobby.
            if (!ShipCommandController.IsServerRuntime())
                return NoLedger;

            string saveName = CurrentSaveName();
            if (_cached != null && string.Equals(_cachedSave, saveName, StringComparison.Ordinal))
                return _cached;

            try
            {
                string raw = ES3.Load<string>(SaveKey, saveName, string.Empty);
                _cached = MonitorRowMoonLedger.Parse(raw);
            }
            catch (Exception ex)
            {
                // A fresh save has no key at all, which is not an error; a
                // corrupt one starts from zero rather than taking the row down.
                _cached = new HashSet<string>(StringComparer.Ordinal);
                TerminalUpgradesBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] Moons-visited ledger load failed closed: " +
                    ex.Message);
            }
            _cachedSave = saveName;
            return _cached;
        }

        private static void Save(HashSet<string> ledger)
        {
            // A connected client has no ledger to write, and writing one would
            // resurrect the host's count the next time that player hosts.
            if (!ShipCommandController.IsServerRuntime())
                return;

            _cached = ledger;
            _cachedSave = CurrentSaveName();
            try
            {
                ES3.Save(SaveKey, MonitorRowMoonLedger.Serialize(ledger), _cachedSave);
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log.LogWarning(
                    "[LGUShipSystems.MonitorRow] Moons-visited ledger save failed: " + ex.Message);
            }
        }

        private static string CurrentSaveName()
        {
            return GameNetworkManager.Instance?.currentSaveFileName ?? "unsaved";
        }
    }
}
