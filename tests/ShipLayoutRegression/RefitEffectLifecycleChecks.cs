using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1525 S7q rule 2: each row drives RefitEffectLifecycle the way ShipCommandController does
    // for one event and checks the exact levels and contexts an effect receives.
    internal static class RefitEffectLifecycleChecks
    {
        private static readonly ShipUpgradeId EffectId = (ShipUpgradeId)90;
        private static readonly ShipUpgradeId MaxedId = (ShipUpgradeId)91;
        private static readonly ShipUpgradeId QuotaLockedId = (ShipUpgradeId)92;
        private static readonly Func<ShipUpgradeId, bool> AllOffered = _ => true;

        internal static void Run()
        {
            GrantWithoutRebuildAppliesOnce();
            LeverRefitBracketsTheRebuild();
            HostCleanLoadBracketsOnlyARebuild();
            ClientSnapshotBracketsOnlyABuild();
            FiringAndDisconnectApplyZeroOnce();
            DisabledUpgradeRunsAtZeroOnEveryPeer();
            ClientSessionInvalidatesLocalEffects();
            Console.WriteLine("Refit effect lifecycle regression checks passed (7 rows).");
        }

        // SetRefitLevel for an upgrade that changes no layout.
        private static void GrantWithoutRebuildAppliesOnce()
        {
            const string row = "[S7q-E1] GrantWithoutRebuildAppliesOnce";
            using var scope = new EffectScope(Upgrade(EffectId, 3));
            var ship = new FakeShip();
            var ledger = new RefitLedger();
            var effects = new RefitEffectLifecycle(ledger, AllOffered, () => ship.Context(isHost: true));

            ledger.SetLevel(EffectId, 2);
            effects.AfterLedgerChange(null);

            Sequence(scope.Effect.Levels, new[] { 2 }, row + ": a grant with no layout change must apply the new level exactly once.");
        }

        // SetRefitLevel queues a structural refit; the lever's RunLocalRefit rebuilds under the blackout.
        private static void LeverRefitBracketsTheRebuild()
        {
            const string row = "[S7q-E2] LeverRefitBracketsTheRebuild";
            using var scope = new EffectScope(Upgrade(EffectId, 3));
            var ship = new FakeShip();
            var ledger = new RefitLedger();
            var effects = new RefitEffectLifecycle(ledger, AllOffered, () => ship.Context(isHost: true));

            ledger.SetLevel(EffectId, 2);
            effects.AfterLedgerChange(null);
            bool built = effects.RunLayoutOperation(() => ship.Rebuild(ShipLayoutType.Wider, succeed: true));

            Assert(built, row + ": the bracket must return the guarded call's result.");
            Sequence(scope.Effect.Levels, new[] { 2, 0, 2 },
                row + ": a queued refit must apply once at the grant, then 0 before the lever rebuild and the level once after it.");
            RefitEffectContext zeroPass = scope.Effect.Contexts[1];
            RefitEffectContext postPass = scope.Effect.Contexts[2];
            Assert(zeroPass.LayoutType == ShipLayoutType.Vanilla && zeroPass.ShipInside == null,
                row + ": the zero pass must see the layout about to be replaced (Vanilla, no ShipInside yet).");
            Assert(postPass.LayoutType == ShipLayoutType.Wider && postPass.ShipInside != null
                   && ReferenceEquals(postPass.ShipInside, ship.Inside) && ReferenceEquals(postPass.ShipRoot, ship.Root),
                row + ": the post pass must see a context read after the rebuild: Wider and its new ShipInside.");
            Assert(postPass.IsHost && postPass.HostEnabled, row + ": the host's post pass must carry IsHost and the offered flag.");
        }

        // ApplyOwnedLayoutAtAwake (and its Start retry): the save load runs no pass of its own; the
        // owned layout's bracket is the only one, and a Vanilla target gets one current pass.
        private static void HostCleanLoadBracketsOnlyARebuild()
        {
            const string row = "[S7q-E3] HostCleanLoadBracketsOnlyARebuild";
            using var scope = new EffectScope(Upgrade(EffectId, 3));

            var ship = new FakeShip();
            var ledger = new RefitLedger();
            var effects = new RefitEffectLifecycle(ledger, AllOffered, () => ship.Context(isHost: true));
            ledger.SetLevel(EffectId, 2);
            effects.AfterLedgerChange(() => CleanLoadLayout(effects, ship, ShipLayoutType.Wider));
            Sequence(scope.Effect.Levels, new[] { 0, 2 },
                row + ": a clean load that builds an owned structural refit must apply only its bracket, 0 then the level.");
            Assert(scope.Effect.Contexts[1].LayoutType == ShipLayoutType.Wider,
                row + ": the clean load's post pass must see the built layout.");

            scope.Effect.Reset();
            var vanillaShip = new FakeShip();
            var vanillaLedger = new RefitLedger();
            var vanillaEffects = new RefitEffectLifecycle(vanillaLedger, AllOffered, () => vanillaShip.Context(isHost: true));
            vanillaLedger.SetLevel(EffectId, 2);
            vanillaEffects.AfterLedgerChange(() => CleanLoadLayout(vanillaEffects, vanillaShip, ShipLayoutType.Vanilla));
            Sequence(scope.Effect.Levels, new[] { 2 },
                row + ": a clean load with a Vanilla target must apply the level exactly once.");
        }

        // OnReceiveRefitState: the snapshot replaces the ledger, then ApplyReplicatedLayout builds the
        // host's layout now or later (slow tick, orbit edge).
        private static void ClientSnapshotBracketsOnlyABuild()
        {
            const string row = "[S7q-E4] ClientSnapshotBracketsOnlyABuild";
            using var scope = new EffectScope(Upgrade(EffectId, 3));
            var host = new RefitLedger();
            host.SetLevel(EffectId, 2);
            RefitStateMessage snapshot = Snapshot(host, AllOffered, ShipLayoutType.Wider, row);

            var ship = new FakeShip();
            var client = new RefitLedger();
            var effects = new RefitEffectLifecycle(client, AllOffered, () => ship.Context(isHost: false));
            client.ReplaceWith(snapshot.Owned);
            effects.AfterLedgerChange(() => effects.RunLayoutOperation(() => ship.Rebuild(snapshot.Applied, succeed: true)));
            Sequence(scope.Effect.Levels, new[] { 0, 2 },
                row + ": a snapshot that builds the host's layout now must apply only the build's bracket.");
            Assert(scope.Effect.Contexts[1].LayoutType == ShipLayoutType.Wider && scope.Effect.Contexts[1].ShipInside != null
                   && !scope.Effect.Contexts[1].IsHost,
                row + ": the client's post pass must see the replicated layout and its ShipInside.");

            // Already applied, Vanilla, off orbit, scene not ready or a refit running: nothing builds now.
            scope.Effect.Reset();
            client.ReplaceWith(snapshot.Owned);
            effects.AfterLedgerChange(() => { });
            Sequence(scope.Effect.Levels, new[] { 2 },
                row + ": a snapshot that builds nothing now must apply the level exactly once.");

            // Late join: the first build fails, the slow tick retries it outside any snapshot.
            scope.Effect.Reset();
            var joinShip = new FakeShip();
            var joining = new RefitLedger();
            var joinEffects = new RefitEffectLifecycle(joining, AllOffered, () => joinShip.Context(isHost: false));
            joining.ReplaceWith(snapshot.Owned);
            joinEffects.AfterLedgerChange(() => joinEffects.RunLayoutOperation(() => joinShip.Rebuild(snapshot.Applied, succeed: false)));
            joinEffects.RunLayoutOperation(() => joinShip.Rebuild(snapshot.Applied, succeed: true));
            Sequence(scope.Effect.Levels, new[] { 0, 2, 0, 2 },
                row + ": a failed build must still re-apply the level after it, and the retry must bracket again.");
            Assert(scope.Effect.Contexts[1].LayoutType == ShipLayoutType.Vanilla,
                row + ": the pass after a failed build must see the geometry that is left (Vanilla).");
            RefitEffectContext final = scope.Effect.Contexts[scope.Effect.Contexts.Count - 1];
            Assert(final.LayoutType == ShipLayoutType.Wider && final.ShipInside != null,
                row + ": a late joiner must end with the host's level on its built layout.");

            // A guarded call that throws still re-attaches the effects and reaches the caller.
            scope.Effect.Reset();
            bool propagated = false;
            try
            {
                joinEffects.RunLayoutOperation(() => throw new InvalidOperationException("Regression rebuild failed."));
            }
            catch (InvalidOperationException)
            {
                propagated = true;
            }
            Assert(propagated, row + ": a throwing layout call's exception must reach the caller.");
            Sequence(scope.Effect.Levels, new[] { 0, 2 },
                row + ": a throwing layout call must still be followed by the level pass.");
        }

        // OnSavedGameValuesReset (host) and OnDisconnected (any peer): the ledger empties, nothing rebuilds.
        private static void FiringAndDisconnectApplyZeroOnce()
        {
            const string row = "[S7q-E5] FiringAndDisconnectApplyZeroOnce";
            using var scope = new EffectScope(Upgrade(EffectId, 3));
            var ship = new FakeShip();
            var host = new RefitLedger();
            var hostEffects = new RefitEffectLifecycle(host, AllOffered, () => ship.Context(isHost: true));
            host.SetLevel(EffectId, 2);
            RefitStateMessage snapshot = Snapshot(host, AllOffered, ShipLayoutType.Vanilla, row);

            host.Clear();
            hostEffects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 0 }, row + ": firing must apply level 0 exactly once.");

            scope.Effect.Reset();
            var client = new RefitLedger();
            var clientEffects = new RefitEffectLifecycle(client, AllOffered, () => ship.Context(isHost: false));
            client.ReplaceWith(snapshot.Owned);
            clientEffects.ClearLedger();
            Sequence(scope.Effect.Levels, new[] { 0 }, row + ": a disconnect must apply level 0 exactly once.");
        }

        // The production clear operation used at client entry/disconnect must revoke cached
        // effects before an independent FuelState can arrive. Controller invocation is not linked.
        internal static void ClientSessionInvalidatesLocalEffects()
        {
            const string row = "[S7e-E7] ClientSessionInvalidatesLocalEffects";
            using var scope = new EffectScope(Upgrade(EffectId, 3));
            var ship = new FakeShip();
            var ledger = new RefitLedger();
            bool isHost = true;
            RefitStateMessage hostMirror = null;
            var effects = new RefitEffectLifecycle(ledger,
                id => isHost || (hostMirror != null && hostMirror.TryGetOffer(id, out _)),
                () => ship.Context(isHost));
            ledger.SetLevel(EffectId, 2);
            effects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 2 }, row + ": the offline save must first apply its owned level.");

            isHost = false;
            hostMirror = null;
            Assert(effects.ClearLedger(), row + ": entering a client session must remove the local ledger.");
            Assert(ledger.LevelOf(EffectId) == 0, row + ": the client must not retain local ownership.");
            Sequence(scope.Effect.Levels, new[] { 2, 0 },
                row + ": client ledger clear must invalidate the previous authority before FuelState.");
            RefitEffectContext cleared = scope.Effect.Contexts[1];
            Assert(!cleared.IsHost && !cleared.HostEnabled,
                row + ": the zero pass must use the new client context with no host offers.");

            Assert(!effects.ClearLedger(), row + ": clearing an empty ledger must report no ownership change.");
            Sequence(scope.Effect.Levels, new[] { 2, 0, 0 },
                row + ": an already-empty client ledger must still invalidate cached effects exactly once.");

            var newHost = new RefitLedger();
            newHost.SetLevel(EffectId, 1);
            hostMirror = Snapshot(newHost, AllOffered, ShipLayoutType.Vanilla, row);
            ledger.ReplaceWith(hostMirror.Owned);
            effects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 2, 0, 0, 1 },
                row + ": the first refit snapshot must apply the new host's level, not the offline level.");
            Assert(!scope.Effect.Contexts[3].IsHost && scope.Effect.Contexts[3].HostEnabled,
                row + ": the first refit snapshot must carry the new host's offered flag.");
        }

        // The effect runs at the host-effective level: the owned level while the host offers the
        // upgrade, else 0, on the host (its Enabled key) and on clients (the host's offers).
        private static void DisabledUpgradeRunsAtZeroOnEveryPeer()
        {
            const string row = "[S7q-E6] DisabledUpgradeRunsAtZeroOnEveryPeer";
            ShipUpgradeDefinition maxed = Upgrade(MaxedId, 1);
            ShipUpgradeDefinition quotaLocked = Upgrade(QuotaLockedId, 2);
            using var scope = new EffectScope(Upgrade(EffectId, 3), maxed, quotaLocked);
            var maxedEffect = new RecordingEffect(MaxedId);
            var quotaLockedEffect = new RecordingEffect(QuotaLockedId);
            RefitEffects.Register(maxedEffect);
            RefitEffects.Register(quotaLockedEffect);

            // The host's config: Enabled keys and installed mods, the controller's IsOfferedByHost.
            var enabledKeys = new Dictionary<ShipUpgradeId, bool> { [EffectId] = false, [MaxedId] = true, [QuotaLockedId] = true };
            Func<ShipUpgradeId, bool> enabledKey = id => enabledKeys.TryGetValue(id, out bool on) && on;
            Func<ShipUpgradeId, bool> modInstalled = _ => true;
            Func<ShipUpgradeId, bool> hostOffers = id => enabledKey(id) && modInstalled(id);

            var ship = new FakeShip();
            var host = new RefitLedger();
            host.SetLevel(EffectId, 2);
            host.SetLevel(MaxedId, 1);
            host.SetLevel(QuotaLockedId, 1);
            var hostEffects = new RefitEffectLifecycle(host, hostOffers, () => ship.Context(isHost: true));

            hostEffects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 0 }, row + ": a host-disabled upgrade's effect must run at level 0 on the host.");
            Assert(!scope.Effect.Contexts[0].HostEnabled, row + ": the host's context must say the upgrade is not offered.");
            Assert(host.LevelOf(EffectId) == 2, row + ": disabling must not change the host's owned level.");

            hostEffects.RunLayoutOperation(() => ship.Rebuild(ShipLayoutType.Wider, succeed: true));
            Assert(!scope.Effect.Contexts[1].HostEnabled && maxedEffect.Contexts[1].HostEnabled,
                row + ": the zero pass must carry each upgrade's real offered flag.");

            var client = new RefitLedger();
            RefitStateMessage disabledSnapshot = Snapshot(host, enabledKey, ShipLayoutType.Vanilla, row);
            Func<ShipUpgradeId, bool> clientOffers = id => disabledSnapshot.TryGetOffer(id, out _);
            var clientEffects = new RefitEffectLifecycle(client, clientOffers, () => ship.Context(isHost: false));
            scope.Effect.Reset();
            client.ReplaceWith(disabledSnapshot.Owned);
            clientEffects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 0 },
                row + ": a client must run the host-disabled upgrade at level 0 from the host's offers.");
            Assert(!scope.Effect.Contexts[0].HostEnabled && client.LevelOf(EffectId) == 2,
                row + ": the client's context must say not offered while its ledger keeps level 2.");

            enabledKeys[EffectId] = true;
            scope.Effect.Reset();
            hostEffects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 2 }, row + ": re-enabling must run the effect at the owned level on the host.");
            Assert(scope.Effect.Contexts[0].HostEnabled, row + ": the host's context must say the upgrade is offered again.");

            RefitStateMessage enabledSnapshot = Snapshot(host, enabledKey, ShipLayoutType.Vanilla, row);
            var rejoined = new RefitLedger();
            var rejoinedEffects = new RefitEffectLifecycle(
                rejoined, id => enabledSnapshot.TryGetOffer(id, out _), () => ship.Context(isHost: false));
            scope.Effect.Reset();
            maxedEffect.Reset();
            quotaLockedEffect.Reset();
            rejoined.ReplaceWith(enabledSnapshot.Owned);
            rejoinedEffects.AfterLedgerChange(null);
            Sequence(scope.Effect.Levels, new[] { 2 }, row + ": a client must run the re-enabled upgrade at the owned level.");

            // Owned at MaxLevel, or behind a quota gate: not buyable, still offered, so still running.
            Assert(!RefitPurchaseRules.IsRequestableLevel(maxed, 1, 2), row + ": the maxed upgrade must have no level left to buy.");
            Assert(RefitPurchaseRules.Evaluate(new RefitPurchaseContext(
                       upgrade: QuotaLockedId, enabled: true, quotaUnlocked: false, inOrbit: true, modInstalled: true,
                       currentLevel: 1, requestedLevel: 2, terminalPresent: true, cost: 0, credits: 0))
                   != ShipUpgradePurchaseResult.Success,
                row + ": the quota-locked upgrade must not be buyable.");
            Assert(enabledSnapshot.TryGetOffer(MaxedId, out _) && enabledSnapshot.TryGetOffer(QuotaLockedId, out _),
                row + ": the host must still offer an upgrade owned at MaxLevel and a quota-locked one.");
            Sequence(maxedEffect.Levels, new[] { 1 }, row + ": a maxed upgrade's effect must keep running at its level on a client.");
            Sequence(quotaLockedEffect.Levels, new[] { 1 }, row + ": a quota-locked upgrade's effect must keep running at its level on a client.");
            Assert(maxedEffect.Contexts[0].HostEnabled && quotaLockedEffect.Contexts[0].HostEnabled,
                row + ": a maxed or quota-locked upgrade must count as offered.");
        }

        // TryApplyOwnedLayoutAtCleanLoad: a Vanilla target builds nothing.
        private static bool CleanLoadLayout(RefitEffectLifecycle effects, FakeShip ship, ShipLayoutType target)
        {
            return target == ShipLayoutType.Vanilla
                || effects.RunLayoutOperation(() => ship.Rebuild(target, succeed: true));
        }

        // The host's RefitState through the production offers, wire encoding and decoding.
        private static RefitStateMessage Snapshot(
            RefitLedger host, Func<ShipUpgradeId, bool> enabledKey, ShipLayoutType applied, string row)
        {
            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(enabledKey, _ => true, _ => 400);
            int[] wire = RefitStateMessage.FromHost(host, offers, applied, applied, false, false).ToWire();
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage message), row + ": the host snapshot must decode.");
            return message;
        }

        private static ShipUpgradeDefinition Upgrade(ShipUpgradeId id, int maxLevel)
        {
            return new ShipUpgradeDefinition(
                id, "TEST REFIT", "Regression refit.", string.Empty, "T", "Test Refit " + (int)id, 400, maxLevel: maxLevel);
        }

        private static void Sequence(IReadOnlyList<int> actual, int[] expected, string message)
        {
            bool same = actual.Count == expected.Length;
            for (int i = 0; same && i < expected.Length; i++)
                same = actual[i] == expected[i];
            if (!same)
                throw new InvalidOperationException(message + "\nExpected: [" + string.Join(", ", expected) + "]\nActual: [" + string.Join(", ", actual) + "]");
        }

        // The live ship as the controller's context factory reads it. Rebuild stands in for
        // ShipLayoutManager.TryApplyLayoutWithSafeguards: success brings a new layout and ShipInside.
        private sealed class FakeShip
        {
            public readonly Transform Root = new Transform();
            public ShipLayoutType Layout = ShipLayoutType.Vanilla;
            public GameObject Inside;

            public RefitEffectContext Context(bool isHost) => new RefitEffectContext(isHost, Root, Inside, Layout);

            public bool Rebuild(ShipLayoutType target, bool succeed)
            {
                if (!succeed)
                    return false;

                Layout = target;
                Inside = new GameObject();
                return true;
            }
        }

        private sealed class RecordingEffect : IRefitEffect
        {
            public RecordingEffect(ShipUpgradeId id)
            {
                Id = id;
            }

            public ShipUpgradeId Id { get; }
            public List<int> Levels { get; } = new List<int>();
            public List<RefitEffectContext> Contexts { get; } = new List<RefitEffectContext>();

            public void Apply(int level, RefitEffectContext context)
            {
                Levels.Add(level);
                Contexts.Add(context);
            }

            public void Reset()
            {
                Levels.Clear();
                Contexts.Clear();
            }
        }

        // The test catalogue and one recording effect for its first entry; restores both on dispose.
        private sealed class EffectScope : IDisposable
        {
            private readonly IDisposable _catalog;

            public EffectScope(params ShipUpgradeDefinition[] definitions)
            {
                _catalog = ShipUpgradeCatalog.OverrideForTests(definitions);
                RefitEffects.Clear();
                Effect = new RecordingEffect(definitions[0].Id);
                RefitEffects.Register(Effect);
            }

            public RecordingEffect Effect { get; }

            public void Dispose()
            {
                RefitEffects.Clear();
                _catalog.Dispose();
            }
        }
    }
}
