using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Unity.Netcode;
using UnityEngine;

// Part of -Check SecondLobby, run from LobbyTableChecks.Run inside ContractTableChecks' fixture on its default config and
// first seed tuple. Contracted's rolled effect packages (MoonContractState.EffectRolls, one roll per level) across the
// events that end or keep them: a host's table read fills the store through GetContractEffectSummaryForLevel, the next
// lobby's StartOfRound.Awake empties it and releases the landed key, a route lock keeps a level's roll through an orbit's
// pass and an unlocked level's goes, a contract turned off for the round drops its roll, the round's landed level keeps its
// roll through a config edit until the next orbit's pass, a listening client stores nothing, and a package holding xp is
// rolled only while Y4NGZUpgrades can pay reward XP. Every row binds the reward and penalty lists on scratch config entries
// and every static the rows change is back afterwards: ContractsBootstrap's two list entries here, ContractEffectRuntime's
// reward XP bridge in its row, MoonContractState's and the other Contracted classes' statics by LobbyTableChecks' snapshot.
public static class EffectRollChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const string Reason = "EffectRollChecks";
    private const string FirstList = "credits:11|credits:22";
    private const string EditedList = "credits:33|credits:44";

    private static readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
    private static List<string> failed;
    private static Type[] touched;
    private static Func<int> nextLobby;
    private static object noContract, rewardDirection, xpKind;
    private static FieldInfo effectRolls, landedKey, assignments, lockedAssignments, cycleKey, seed, rewardField, penaltyField, rewardXp;
    private static MethodInfo getContract, getRolled, summary, prime, disable, lockContract, rollPlan;
    private static ConstructorInfo rewardXpBridge;
    private static PropertyInfo rollTier, planEffects;
    private static FieldInfo effectKind;

    private static SelectableLevel[] Levels => ContractTableChecks.round.levels;
    private static IDictionary Rolls => (IDictionary)effectRolls.GetValue(null);
    private static int Landed => (int)landedKey.GetValue(null);

    // startNextLobby wakes the next lobby's StartOfRound with every StartOfRoundPatches Awake prefix and returns how many ran.
    internal static void Run(Assembly assembly, List<string> failures, Type[] restored, Func<int> startNextLobby)
    {
        failed = failures;
        touched = restored;
        nextLobby = startNextLobby;
        Assembly core = Assembly.Load("Y4NGZCore");
        Type state = assembly.GetType(Shared + "MoonContractState", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        Type rollType = assembly.GetType(Shared + "ContractEffectRoll", true);
        Type direction = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectDirection", true);
        Type contract = assembly.GetType(Shared + "MoonContractType", true);
        rewardDirection = Enum.Parse(direction, "Reward");
        noContract = Enum.Parse(contract, "None");
        effectRolls = ContractTableChecks.Field(state, "EffectRolls");
        landedKey = ContractTableChecks.Field(state, "_landedEffectRollKey");
        assignments = ContractTableChecks.Field(state, "Assignments");
        lockedAssignments = ContractTableChecks.Field(state, "LockedAssignments");
        cycleKey = ContractTableChecks.Field(state, "_assignmentCycleKey");
        seed = ContractTableChecks.Field(state, "_assignmentSeed");
        rewardField = ContractTableChecks.Field(bootstrap, "ContractRewardEffectsByTier");
        penaltyField = ContractTableChecks.Field(bootstrap, "ContractPenaltyEffectsByTier");
        getContract = ContractTableChecks.Method(state, "GetContractForLevel", typeof(SelectableLevel));
        getRolled = ContractTableChecks.Method(state, "GetRolledEffects", typeof(SelectableLevel));
        summary = ContractTableChecks.Method(state, "GetContractEffectSummaryForLevel", typeof(SelectableLevel), direction);
        prime = ContractTableChecks.Method(state, "PrimeCurrentContractForRound");
        disable = ContractTableChecks.Method(state, "DisableCurrentContractForRound", contract, typeof(string));
        lockContract = ContractTableChecks.Method(state, "LockContractForLevel", typeof(int), typeof(string));
        rollPlan = ContractTableChecks.Method(rollType, "Plan", direction, typeof(bool), typeof(int).MakeByRefType());
        rollTier = rollType.GetProperty("Tier", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMemberException(rollType.FullName, "Tier");
        rewardXp = ContractTableChecks.Field(assembly.GetType(Shared + "ContractEffectRuntime", true), "_rewardXp");
        Type bridge = assembly.GetType(Shared + "ContractRewardXpBridge", true);
        rewardXpBridge = bridge.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(Func<Type>), typeof(Action<string>), typeof(Action<Exception>) }, null)
            ?? throw new MissingMethodException(bridge.FullName, ".ctor");
        Type plan = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectPlan", true);
        planEffects = plan.GetProperty("Effects", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMemberException(plan.FullName, "Effects");
        Type effect = core.GetType("Y4NGZCore.Modules.Quota.ContractEffect", true);
        effectKind = effect.GetField("Kind", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingFieldException(effect.FullName, "Kind");
        xpKind = Enum.Parse(core.GetType("Y4NGZCore.Modules.Quota.ContractEffectKind", true), "Xp");

        Row("EffectRollsEndWithTheLobby", EffectRollsEndWithTheLobby);
        Row("RouteLockKeepsTheEffectRoll", RouteLockKeepsTheEffectRoll);
        Row("DisabledContractDropsItsEffectRoll", DisabledContractDropsItsEffectRoll);
        Row("LandedRollIgnoresAConfigEdit", LandedRollIgnoresAConfigEdit);
        Row("NewOrbitRollsTheLandedLevelAgain", NewOrbitRollsTheLandedLevelAgain);
        Row("ClientNeverRolls", ClientNeverRolls);
        Row("XpPackageRollsOnlyWhileUpgradesCanPay", XpPackageRollsOnlyWhileUpgradesCanPay);
    }

    // A failure is logged and kept and the next row runs; SecondLobbyChecks throws once, with every kept failure's text.
    private static void Row(string row, Func<string> body)
    {
        NetworkManager savedSingleton = NetworkManager.Singleton;
        SelectableLevel savedLevel = ContractTableChecks.round.currentLevel;
        int savedSeed = ContractTableChecks.round.randomMapSeed;
        object savedReward = rewardField.GetValue(null), savedPenalty = penaltyField.GetValue(null);
        Action restoreStatics = SecondLobbyChecks.SnapshotStatics(touched, out int recorded);
        try
        {
            Debug.Log("PASS SecondLobby " + row + ": " + body());
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invoked && invoked.InnerException != null ? invoked.InnerException : ex;
            string failure = "SecondLobby " + row + ": " + (cause.GetType() == typeof(Exception) ? cause.Message : cause.ToString());
            failed.Add(failure);
            Debug.Log("FAIL " + failure);
        }
        finally
        {
            SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { savedSingleton });
            ContractTableChecks.round.currentLevel = savedLevel;
            ContractTableChecks.round.randomMapSeed = savedSeed;
            rewardField.SetValue(null, savedReward);
            penaltyField.SetValue(null, savedPenalty);
            restoreStatics();
            foreach (UnityEngine.Object item in Owned)
                if (item != null)
                    UnityEngine.Object.DestroyImmediate(item);
            Owned.Clear();
            Debug.Log("SecondLobby " + row + ": restored NetworkManager.Singleton, the fixture round's level and seed, ContractsBootstrap's "
                + "reward and penalty lists and " + recorded + " static fields of " + string.Join(", ", touched.Select(type => type.Name)));
        }
    }

    // A host's roll fills the store, one roll for every level that holds a contract, and a landed level is held; the next
    // lobby's StartOfRound.Awake leaves no roll and no landed key.
    private static string EffectRollsEndWithTheLobby()
    {
        List<int> assigned = HostRound();
        foreach (SelectableLevel level in Levels)
            Summary(level);
        if (Rolls.Count != assigned.Count)
            throw new Exception("the host's summary reads rolled " + Rolls.Count + " level(s) for " + assigned.Count + " level(s) with a contract");
        ContractTableChecks.round.currentLevel = Levels[assigned[0]];
        prime.Invoke(null, null);
        if (Landed != assigned[0])
            throw new Exception("PrimeCurrentContractForRound landed key " + Landed + ", not the current level's " + assigned[0]);
        int stored = Rolls.Count;
        int hooks = nextLobby();
        if (Rolls.Count > 0 || Landed != -1)
            throw new Exception("after the next lobby's StartOfRound.Awake (" + hooks + " StartOfRoundPatches prefix(es) ran) the store holds "
                + Rolls.Count + " roll(s) and the landed key is " + Landed);
        return stored + " roll(s) and the landed key " + assigned[0] + " were gone after the next lobby's StartOfRound.Awake (" + hooks
            + " StartOfRoundPatches prefix(es) ran)";
    }

    // A locked level keeps its roll through an orbit's pass that keeps locks; an unlocked level's roll is dropped, and the
    // read after the pass gives the locked level's stored roll, not a new one.
    private static string RouteLockKeepsTheEffectRoll()
    {
        List<int> assigned = HostRound();
        int locked = assigned[0], unlocked = assigned[1];
        Summary(Levels[locked]);
        Summary(Levels[unlocked]);
        object lockedRoll = Rolls[locked];
        if (lockedRoll == null || Rolls[unlocked] == null)
            throw new Exception("the summary reads of levels " + locked + " and " + unlocked + " stored no roll");
        if (!(bool)lockContract.Invoke(null, new object[] { locked, Reason + " route" }))
            throw new Exception("LockContractForLevel(" + locked + ") locked nothing");
        ContractTableChecks.Roll(Reason + " keep locks", clearLocks: false);
        if (!Rolls.Contains(locked) || !ReferenceEquals(Rolls[locked], lockedRoll))
            throw new Exception("the pass that keeps locks dropped or replaced the locked level " + locked + "'s roll");
        if (Rolls.Contains(unlocked))
            throw new Exception("the pass that keeps locks left the unlocked level " + unlocked + "'s roll in the store");
        Summary(Levels[locked]);
        if (!ReferenceEquals(Rolls[locked], lockedRoll))
            throw new Exception("the read after the pass rolled the locked level " + locked + " again");
        return "level " + locked + " was route-locked and kept its roll through a pass that keeps locks, read again as the same roll; unlocked level "
            + unlocked + "'s roll was dropped";
    }

    // A contract turned off for the round: the current level's assignment reads None and its roll is gone, while another
    // level's roll stays.
    private static string DisabledContractDropsItsEffectRoll()
    {
        List<int> assigned = HostRound();
        int current = assigned[0], other = assigned[1];
        Summary(Levels[current]);
        Summary(Levels[other]);
        if (!Rolls.Contains(current) || !Rolls.Contains(other))
            throw new Exception("the summary reads of levels " + current + " and " + other + " stored no roll");
        ContractTableChecks.round.currentLevel = Levels[current];
        object contract = getContract.Invoke(null, new object[] { Levels[current] });
        if (!(bool)disable.Invoke(null, new[] { contract, Reason + " disable" }))
            throw new Exception("DisableCurrentContractForRound(" + contract + ") disabled nothing");
        Summary(Levels[current]);
        if (Rolls.Contains(current))
            throw new Exception("level " + current + " still holds a roll after its " + contract + " contract was disabled for the round");
        if (!Rolls.Contains(other))
            throw new Exception("disabling level " + current + "'s contract dropped level " + other + "'s roll");
        return "level " + current + "'s " + contract + " contract was disabled for the round and its roll was gone after a read; level " + other
            + "'s roll stayed";
    }

    // A config edit after the round started changes neither the landed level's roll nor its shown text, while an unlanded
    // level rolls again from the edited list (so the edit does reach the table).
    private static string LandedRollIgnoresAConfigEdit()
    {
        PrimedRound(out int landed, out int other, out object landedRoll, out object otherRoll, out string shown);
        BindLists(EditedList);
        string after = Summary(Levels[landed]);
        object read = getRolled.Invoke(null, new object[] { Levels[landed] });
        if (!ReferenceEquals(read, landedRoll) || !ReferenceEquals(Rolls[landed], landedRoll))
            throw new Exception("after a config edit the landed level " + landed + " reads another roll");
        if (!ReferenceEquals(RewardPlan(read), RewardPlan(landedRoll)) || after != shown)
            throw new Exception("after a config edit the landed level " + landed + " shows '" + after + "', not '" + shown + "'");
        Summary(Levels[other]);
        if (ReferenceEquals(Rolls[other], otherRoll))
            throw new Exception("the config edit left the unlanded level " + other + "'s roll as it was, so this row proves nothing");
        return "after the config edit level " + landed + " (landed) kept its roll and its text '" + shown + "', and level " + other
            + " (not landed) rolled the edited list";
    }

    // The next orbit's pass clears the landed key, and the landed level reads a new roll from the list as it is then.
    private static string NewOrbitRollsTheLandedLevelAgain()
    {
        PrimedRound(out int landed, out int other, out object landedRoll, out _, out _);
        BindLists(EditedList);
        ContractTableChecks.Roll(Reason + " new orbit", clearLocks: true);
        if (Landed != -1)
            throw new Exception("the new orbit's pass left the landed key at " + Landed);
        if (Rolls.Contains(landed))
            throw new Exception("the new orbit's pass left the landed level " + landed + "'s roll in the store");
        if (getContract.Invoke(null, new object[] { Levels[landed] }).ToString() == "None")
            throw new Exception("the new orbit's pass left the landed level " + landed + " without a contract, so it holds no roll");
        Summary(Levels[landed]);
        object again = Rolls[landed];
        if (again == null || ReferenceEquals(again, landedRoll))
            throw new Exception("the landed level " + landed + " reads its old roll after the new orbit's pass");
        if (ReferenceEquals(RewardPlan(again), RewardPlan(landedRoll)))
            throw new Exception("the landed level " + landed + "'s new roll holds the old roll's package, not one of the edited list");
        return "the new orbit's pass cleared the landed key, and level " + landed + " read a new roll holding a package of the edited list";
    }

    // A listening client has the host's table but never rolls: a summary read stores nothing and the roll read is null.
    private static string ClientNeverRolls()
    {
        List<int> assigned = HostRound();
        Rolls.Clear();
        ListeningClient();
        foreach (int index in assigned)
        {
            Summary(Levels[index]);
            if (getRolled.Invoke(null, new object[] { Levels[index] }) != null)
                throw new Exception("the client read a roll for level " + index);
        }
        if (Rolls.Count > 0)
            throw new Exception("the client's summary reads stored " + Rolls.Count + " roll(s)");
        return "the client's summary reads of " + assigned.Count + " level(s) with a contract stored no roll";
    }

    // The fixture's levels carry no riskLevel, so every one reads tier '\0' and only the all-tier list reaches them: the
    // row sets the first contract level to D and every other level to S, and puts every level's riskLevel back after.
    // The bound reward list gives D one package without xp and the all-tier list (S here) one holding xp. With
    // ContractEffectRuntime's bridge bound to a stand-in that answers no, no level's roll holds xp; answering yes, the
    // D level keeps its roll instance and every S level rolls the xp package.
    private static string XpPackageRollsOnlyWhileUpgradesCanPay()
    {
        const char plain = 'D', xpTier = 'S';
        List<int> assigned = HostRound();
        int keeper = assigned[0];
        List<int> xpLevels = assigned.Where(index => index != keeper).ToList();
        string[] savedRisk = Levels.Select(level => level.riskLevel).ToArray();
        object savedBridge = rewardXp.GetValue(null);
        var callbacks = new List<string>();
        try
        {
            for (int i = 0; i < Levels.Length; i++)
                Levels[i].riskLevel = (i == keeper ? plain : xpTier).ToString();
            rewardXp.SetValue(null, rewardXpBridge.Invoke(new object[]
            {
                (Func<Type>)(() => typeof(StandInProgressionApi)),
                (Action<string>)(member => callbacks.Add("shape changed: " + member)),
                (Action<Exception>)(ex => callbacks.Add("pay check failed: " + ex.Message)),
            }));
            StandInProgressionApi.Answer = false;
            BindLists(plain + "=credits:9;xp:500,credits:7");
            foreach (int index in assigned)
                Summary(Levels[index]);
            foreach (int index in assigned)
            {
                char expected = index == keeper ? plain : xpTier;
                if (Tier(index) != expected)
                    throw new Exception("level " + index + " rolled under tier " + Shown(Tier(index)) + ", not " + Shown(expected)
                        + ", after its riskLevel was set to '" + Levels[index].riskLevel + "'");
                if (HoldsXp(RollOf(index)))
                    throw new Exception("with the bridge answering no, level " + index + " (tier " + Shown(Tier(index)) + ") rolled the xp package");
            }
            object kept = RollOf(keeper);

            StandInProgressionApi.Answer = true;
            foreach (int index in assigned)
                Summary(Levels[index]);
            if (!ReferenceEquals(RollOf(keeper), kept))
                throw new Exception("level " + keeper + " (tier " + Shown(plain) + ", no xp) rolled again when the bridge answered yes");
            foreach (int index in xpLevels)
                if (!HoldsXp(RollOf(index)))
                    throw new Exception("with the bridge answering yes, level " + index + " (tier " + Shown(Tier(index)) + ") did not roll the xp package");
            if (callbacks.Count > 0)
                throw new Exception("the stand-in bridge reported " + string.Join("; ", callbacks));
            return "answering no, none of " + assigned.Count + " level(s) rolled xp; answering yes, level " + keeper + " (tier "
                + Shown(plain) + ") kept its roll and " + xpLevels.Count + " level(s) of tier " + Shown(xpTier) + " rolled the xp package";
        }
        finally
        {
            for (int i = 0; i < savedRisk.Length; i++)
                Levels[i].riskLevel = savedRisk[i];
            rewardXp.SetValue(null, savedBridge);
            StandInProgressionApi.Answer = false;
        }
    }

    // The host's table rolled on the first seed tuple with the scratch lists bound and an empty store; the levels that
    // hold a contract, in order. At least two, so a row can set one against another.
    private static List<int> HostRound()
    {
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { null });
        ContractTableChecks.SetInputs(ContractTableChecks.QuotaStates[0], ContractTableChecks.MapSeeds[0], ContractTableChecks.SaveNames[0]);
        ((IDictionary)assignments.GetValue(null)).Clear();
        ((IDictionary)lockedAssignments.GetValue(null)).Clear();
        Rolls.Clear();
        landedKey.SetValue(null, -1);
        cycleKey.SetValue(null, int.MinValue);
        seed.SetValue(null, int.MinValue);
        BindLists(FirstList);
        ContractTableChecks.Roll(Reason + " host round", clearLocks: true);
        var assigned = new List<int>();
        for (int i = 0; i < Levels.Length; i++)
            if (getContract.Invoke(null, new object[] { Levels[i] }).ToString() != noContract.ToString())
                assigned.Add(i);
        if (assigned.Count < 2)
            throw new Exception("the default table on the first seed tuple holds a contract on " + assigned.Count + " level(s); the row needs two");
        return assigned;
    }

    // HostRound with the round primed on its first level, so that level's roll is frozen, and a second level rolled.
    private static void PrimedRound(out int landed, out int other, out object landedRoll, out object otherRoll, out string shown)
    {
        List<int> assigned = HostRound();
        landed = assigned[0];
        other = assigned[1];
        ContractTableChecks.round.currentLevel = Levels[landed];
        shown = Summary(Levels[landed]);
        Summary(Levels[other]);
        prime.Invoke(null, null);
        if (Landed != landed)
            throw new Exception("PrimeCurrentContractForRound landed key " + Landed + ", not the current level's " + landed);
        landedRoll = Rolls[landed];
        otherRoll = Rolls[other];
        if (landedRoll == null || otherRoll == null)
            throw new Exception("the summary reads of levels " + landed + " and " + other + " stored no roll");
    }

    private static void BindLists(string reward)
    {
        rewardField.SetValue(null, Bind("reward", "Reward Effects By Risk", reward));
        penaltyField.SetValue(null, Bind("penalty", "Penalty Effects By Risk", "quota_percent:10"));
    }

    private static ConfigEntry<string> Bind(string name, string key, string text)
    {
        var file = new ConfigFile(Path.Combine(Application.temporaryCachePath, "effect-roll-" + name + "-native.cfg"), false)
            { SaveOnConfigSet = false };
        return file.Bind("Contracts", key, text, "The fixture's effect list.");
    }

    private static string Summary(SelectableLevel level) => (string)summary.Invoke(null, new[] { level, rewardDirection });

    private static object RewardPlan(object roll) => rollPlan.Invoke(roll, new object[] { rewardDirection, false, 0 });

    // The stored roll of level index; a level without one fails the row by name rather than through a null target.
    private static object RollOf(int index) =>
        Rolls[index] ?? throw new Exception("level " + index + " holds no roll after a summary read");

    private static char Tier(int index) => (char)rollTier.GetValue(RollOf(index));

    // A tier as a failure text shows it: a letter quoted, anything else (the '\0' of an empty riskLevel) as its code.
    private static string Shown(char tier) => char.IsLetter(tier) ? "'" + tier + "'" : "(int)" + (int)tier;

    private static bool HoldsXp(object roll)
    {
        object plan = RewardPlan(roll);
        foreach (object effect in (IEnumerable)planEffects.GetValue(plan))
            if (effectKind.GetValue(effect).Equals(xpKind))
                return true;
        return false;
    }

    private static void ListeningClient()
    {
        var host = new GameObject("EffectRoll.Client");
        host.SetActive(false);
        Owned.Add(host);
        var network = host.AddComponent<NetworkManager>();
        SecondLobbyChecks.SetListening.Invoke(network, new object[] { true });
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { network });
        if (network.IsServer || !network.IsListening)
            throw new Exception("the fixture NetworkManager is not a listening non-server");
    }

    // Y4NGZUpgrades' reward XP capability as ContractRewardXpBridge reads it, answering what the row sets.
    public static class StandInProgressionApi
    {
        public const int ContractRewardXpVersion = 1;
        internal static bool Answer;

        public static bool CanAwardContractRewardXp() => Answer;
    }
}
