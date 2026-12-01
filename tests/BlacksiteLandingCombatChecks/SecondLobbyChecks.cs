using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// Focused -Check SecondLobby, not part of All. NGO keeps NetworkManager.Singleton for the whole game process and builds a
// new CustomMessagingManager on every host or join, so a second lobby is the same NetworkManager with a new messaging
// manager. Each row adds a NetworkManager to an inactive GameObject (its Awake, OnEnable and OnDestroy never run), makes it
// listening and the singleton and gives it a first messaging manager through NGO's own non-public members, calls one
// class's real registration entry point, gives the same NetworkManager a second messaging manager, calls the entry point
// again, and reads the registered names and handlers from each messaging manager's own tables. The fixture manager is
// neither a server nor a connected client, so no row sends a message. Every Contracted member is reached by name. When a
// row ends, NetworkManager.Singleton is back, the NetworkManager is destroyed, and every static field of the classes the
// row names is back at its value, with the entries of an array, list, set or dictionary it holds and the fields of a
// Contracted or Core object it holds. LobbyTableChecks then adds the contract table's rows across a lobby change.
// BlacksiteStateIgnoresAShortMessage adds no NetworkManager: it hands MoonEscalationState's receive handlers host payloads directly.
public static class SecondLobbyChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    internal static readonly MethodInfo SetSingleton = AccessTools.PropertySetter(typeof(NetworkManager), "Singleton");
    internal static readonly MethodInfo SetListening = AccessTools.PropertySetter(typeof(NetworkManager), "IsListening");
    private static readonly MethodInfo SetMessaging = AccessTools.PropertySetter(typeof(NetworkManager), "CustomMessagingManager");
    private static readonly ConstructorInfo NewMessaging =
        AccessTools.Constructor(typeof(CustomMessagingManager), new[] { typeof(NetworkManager) });
    private static readonly FieldInfo NameLookup = AccessTools.Field(typeof(CustomMessagingManager), "m_MessageHandlerNameLookup64");
    private static readonly FieldInfo Handlers = AccessTools.Field(typeof(CustomMessagingManager), "m_NamedMessageHandlers64");

    private static readonly List<string> Failed = new List<string>();

    public static void Run(Assembly assembly)
    {
        if (SetSingleton == null || SetListening == null || SetMessaging == null || NewMessaging == null || NameLookup == null || Handlers == null)
            throw new Exception("SecondLobby fixture: this Unity.Netcode has no Singleton, IsListening or CustomMessagingManager setter, "
                + "no CustomMessagingManager(NetworkManager) constructor or no 64-bit name and handler tables");
        Type quota = assembly.GetType(Shared + "QuotaSyncNetwork", true);
        Type progression = assembly.GetType(Shared + "ContractProgressionNetwork", true);
        Type progressionEvents = assembly.GetType(Shared + "ContractProgressionEvents", true);
        Type contracts = assembly.GetType(Shared + "MoonContractState", true);
        Type escalation = assembly.GetType("Y4NGZCompany.Escalations._Shared.MoonEscalationState", true);
        string[] quotaNames = { "Y4NGZCompany.QuotaRoundEnd.v1", "Y4NGZCompany.QuotaValue.v1" };
        Failed.Clear();
        Row("QuotaHandlersFollowTheMessagingManager", quota, "EnsureNetworkHandlers", quotaNames, quota);
        // The first registration resets the progression ledger and the client replay state, whose round id is cached
        // in ContractProgressionEvents.
        Row("ProgressionHandlersFollowTheMessagingManager", progression, "EnsureNetworkHandlers",
            new[] { "Y4NGZCompany.ContractProgression.v1", "Y4NGZCompany.ContractProgression.Replay.v1" },
            progression, progressionEvents);
        // The assignment registration registers Quota's two handlers too.
        Row("AssignmentAndQuotaHandlersFollowTheMessagingManager", contracts, "TryRegisterAssignmentSnapshotHandler",
            new[] { "Y4NGZCompany.ContractAssignments.v3", "Y4NGZCompany.BlackoutZones.v1", "Y4NGZCompany.BlackoutSurge.v1" }
                .Concat(quotaNames).ToArray(),
            contracts, quota);
        Row("BlacksiteHandlersFollowTheMessagingManager", escalation, "EnsureNetworkHandlers",
            new[] { "lgu.contracts.escalation.blacksite.state", "lgu.contracts.escalation.blacksite.crate.request",
                "lgu.contracts.escalation.blacksite.crate.opened" },
            escalation);
        BlacksiteStateIgnoresAShortMessage(escalation);
        LobbyTableChecks.Run(assembly, Failed);
        if (Failed.Count > 0)
            throw new Exception(string.Join(" | ", Failed));
    }

    // One class's entry point against a first and then a second messaging manager on one NetworkManager. A failure is
    // logged and kept and the next row runs; Run throws once, with every kept failure's text.
    private static void Row(string row, Type owner, string entry, string[] names, params Type[] touched)
    {
        NetworkManager savedSingleton = NetworkManager.Singleton;
        Action restoreStatics = SnapshotStatics(touched, out int recorded);
        string call = owner.Name + "." + entry;
        var host = new GameObject("SecondLobby." + row);
        host.SetActive(false);
        try
        {
            MethodInfo ensure = AccessTools.Method(owner, entry) ?? throw new Exception(call + " does not exist");
            var network = host.AddComponent<NetworkManager>();
            SetListening.Invoke(network, new object[] { true });
            SetSingleton.Invoke(null, new object[] { network });
            CustomMessagingManager first = Lobby(network);
            ensure.Invoke(null, null);
            List<string> missing = Missing(first, names);
            if (missing.Count > 0)
                throw new Exception("on the first messaging manager, " + call + " registered no handler for " + string.Join(", ", missing));
            CustomMessagingManager second = Lobby(network);
            ensure.Invoke(null, null);
            missing = Missing(second, names);
            if (missing.Count > 0)
                throw new Exception("on a second messaging manager of the same NetworkManager, " + call + " registered no handler for "
                    + string.Join(", ", missing));
            Debug.Log("PASS SecondLobby " + row + ": " + call + " registered " + string.Join(", ", names)
                + " on the first and on a second messaging manager of one NetworkManager");
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invoked && invoked.InnerException != null ? invoked.InnerException : ex;
            string failure = "SecondLobby " + row + ": " + (ReferenceEquals(cause, ex) ? ex.Message : call + " threw " + cause);
            Failed.Add(failure);
            Debug.Log("FAIL " + failure);
        }
        finally
        {
            SetSingleton.Invoke(null, new object[] { savedSingleton });
            restoreStatics();
            UnityEngine.Object.DestroyImmediate(host);
            Debug.Log("SecondLobby " + row + ": restored NetworkManager.Singleton and " + recorded + " static fields of "
                + string.Join(", ", touched.Select(type => type.Name)));
        }
    }

    // MoonEscalationState's state and crate-opened handlers, called with payloads from the host's client id: a message that
    // ends before the crate total leaves every state value the client holds as it was, a state message without the appended
    // Stranger target (an older host's) applies with target -1, and a whole one applies with its target. Every static of the
    // class is back when the row ends.
    private static void BlacksiteStateIgnoresAShortMessage(Type escalation)
    {
        const string row = "BlacksiteStateIgnoresAShortMessage";
        Action restoreStatics = SnapshotStatics(new[] { escalation }, out _);
        try
        {
            MethodInfo onState = AccessTools.Method(escalation, "OnReceiveState")
                ?? throw new Exception("MoonEscalationState.OnReceiveState does not exist");
            MethodInfo onCrate = AccessTools.Method(escalation, "OnReceiveCrateOpened")
                ?? throw new Exception("MoonEscalationState.OnReceiveCrateOpened does not exist");
            // The state message's values in the host's write order: the runtime kind, seven flags, the opened and total crate
            // counts and the Stranger target's player index.
            FieldInfo[] fields = new[] { "_runtimeEscalation", "_strangerActive", "_strangerComplete", "_strangerScheduled", "_active",
                    "_landingInProgress", "_complete", "_announcementShown", "_cratesOpened", "_cratesTotal", "_strangerTargetPlayerIndex" }
                .Select(name => AccessTools.Field(escalation, name) ?? throw new Exception("MoonEscalationState." + name + " does not exist"))
                .ToArray();
            // Held: None, no flag, no crate, target 2. Sent: BlacksiteRetrieval, every flag, crates 3 of 4, target 1.
            object[] held = { 1, false, false, false, false, false, false, false, 0, 0, 2 };
            object[] sent = { 4, true, true, true, true, true, true, true, 3, 4, 1 };
            object Value(FieldInfo field) => field.FieldType.IsEnum ? Convert.ToInt32(field.GetValue(null)) : field.GetValue(null);
            string Differences(object[] expected) => string.Join(", ", fields.Where((field, i) => !Equals(Value(field), expected[i]))
                .Select(field => field.Name + "=" + Value(field)));
            void Receive(MethodInfo handler, object[] values, int count)
            {
                using (var writer = new FastBufferWriter(64, Unity.Collections.Allocator.Temp))
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (values[i] is bool flag)
                            writer.WriteValueSafe(flag);
                        else if (values[i] is ulong id)
                            writer.WriteValueSafe(id);
                        else
                            writer.WriteValueSafe((int)values[i]);
                    }
                    using (var reader = new FastBufferReader(writer, Unity.Collections.Allocator.Temp))
                        handler.Invoke(null, new object[] { NetworkManager.ServerClientId, reader });
                }
            }

            for (int i = 0; i < fields.Length; i++)
                fields[i].SetValue(null, fields[i].FieldType.IsEnum ? Enum.ToObject(fields[i].FieldType, held[i]) : held[i]);
            Receive(onState, sent, 9);
            string changed = Differences(held);
            if (changed.Length > 0)
                throw new Exception("a state message that ends before the crate total changed " + changed);
            // The crate-opened message: the crate's network id, then the opened and total crate counts.
            Receive(onCrate, new object[] { 7UL, 3, 4 }, 2);
            changed = Differences(held);
            if (changed.Length > 0)
                throw new Exception("a crate-opened message that ends before the crate total changed " + changed);
            Receive(onState, sent, 10);
            var olderHost = (object[])sent.Clone();
            olderHost[10] = -1;
            changed = Differences(olderHost);
            if (changed.Length > 0)
                throw new Exception("a state message without the Stranger target (an older host's) applied as " + changed);
            Receive(onState, sent, 11);
            changed = Differences(sent);
            if (changed.Length > 0)
                throw new Exception("a whole state message applied as " + changed);
            Debug.Log("PASS SecondLobby " + row + ": a state message and a crate-opened message that end before the crate total "
                + "changed none of the 11 state values; a state message without the Stranger target applied every value with target -1, "
                + "a whole one with target 1");
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invoked && invoked.InnerException != null ? invoked.InnerException : ex;
            string failure = "SecondLobby " + row + ": " + (ReferenceEquals(cause, ex) ? ex.Message : "a receive handler threw " + cause);
            Failed.Add(failure);
            Debug.Log("FAIL " + failure);
        }
        finally
        {
            restoreStatics();
        }
    }

    // What a host or join does to the messaging manager: a new one on the same NetworkManager.
    private static CustomMessagingManager Lobby(NetworkManager network)
    {
        var messaging = (CustomMessagingManager)NewMessaging.Invoke(new object[] { network });
        SetMessaging.Invoke(network, new object[] { messaging });
        if (NetworkManager.Singleton != network || !network.IsListening || network.CustomMessagingManager != messaging
            || network.IsServer || network.IsConnectedClient)
            throw new Exception("the fixture NetworkManager is not the listening, unconnected non-server singleton holding the new messaging manager");
        return messaging;
    }

    // The names the messaging manager's own tables do not map to a handler.
    private static List<string> Missing(CustomMessagingManager messaging, string[] names)
    {
        var lookup = (IDictionary)NameLookup.GetValue(messaging);
        var handlers = (IDictionary)Handlers.GetValue(messaging);
        return names.Where(name => !lookup.Keys.Cast<object>().Any(key => name.Equals(lookup[key]) && handlers[key] != null)).ToList();
    }

    // Every static field the types declare, as it is now, with what Contents records of its value; the returned action
    // puts all of it back. ContractTableChecks restores its fixture's statics with it too.
    internal static Action SnapshotStatics(Type[] types, out int recorded)
    {
        var restores = new List<Action>();
        recorded = 0;
        foreach (Type type in types)
            foreach (FieldInfo field in type.GetFields(AnyStatic))
            {
                if (field.IsLiteral)
                    continue;
                object value = field.GetValue(null);
                Action contents = Contents(value, descend: true);
                if (!field.IsInitOnly)
                    restores.Add(() => field.SetValue(null, value));
                if (contents != null)
                    restores.Add(contents);
                recorded++;
            }
        return () => { foreach (Action restore in restores) restore(); };
    }

    // What a value holds besides its reference: an array's elements, a list's, set's or dictionary's entries and, one
    // level down, the fields of an object a Contracted or Core type defines. Returns what puts them back, or null.
    private static Action Contents(object value, bool descend)
    {
        if (value == null || value is string || value is Delegate || value is UnityEngine.Object || value.GetType().IsValueType)
            return null;
        Type type = value.GetType();
        if (value is Array array)
        {
            var copy = (Array)array.Clone();
            return () => Array.Copy(copy, array, copy.Length);
        }
        if (value is IDictionary dictionary)
        {
            if (dictionary.IsReadOnly)
                return null;
            var entries = new List<DictionaryEntry>();
            IDictionaryEnumerator entry = dictionary.GetEnumerator();
            while (entry.MoveNext())
                entries.Add(entry.Entry);
            return () => { dictionary.Clear(); foreach (DictionaryEntry kept in entries) dictionary.Add(kept.Key, kept.Value); };
        }
        if (value is IList list)
        {
            if (list.IsReadOnly || list.IsFixedSize)
                return null;
            var items = list.Cast<object>().ToList();
            return () => { list.Clear(); foreach (object item in items) list.Add(item); };
        }
        if (type.IsGenericType && type.Namespace == "System.Collections.Generic" && value is IEnumerable set)
        {
            MethodInfo clear = type.GetMethod("Clear", Type.EmptyTypes);
            MethodInfo add = type.GetMethods().FirstOrDefault(method => method.Name == "Add" && method.GetParameters().Length == 1);
            if (clear == null || add == null)
                return null;
            var items = set.Cast<object>().ToList();
            return () => { clear.Invoke(value, null); foreach (object item in items) add.Invoke(value, new[] { item }); };
        }
        string owner = type.Assembly.GetName().Name;
        if (!descend || (owner != "Y4NGZCompany" && owner != "Y4NGZCore"))
            return null;
        var restores = new List<Action>();
        for (Type declaring = type; declaring != null && declaring != typeof(object); declaring = declaring.BaseType)
            foreach (FieldInfo field in declaring.GetFields(AnyInstance))
            {
                object held = field.GetValue(value);
                Action contents = Contents(held, descend: false);
                if (!field.IsInitOnly)
                    restores.Add(() => field.SetValue(value, held));
                if (contents != null)
                    restores.Add(contents);
            }
        return () => { foreach (Action restore in restores) restore(); };
    }
}
