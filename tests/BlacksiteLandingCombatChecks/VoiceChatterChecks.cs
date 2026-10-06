using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #1271 S8: the squad talks over one radio. A call is answered by a different member, the Leader
// takes the Leader's calls and answers everybody else's, boarded members still speak their boarding
// and departure lines, and the ordinary cadence (lock and 20-second cap) still holds for calls.
//
// This fixture builds the real BlacksiteSquadDirector and its one BlacksiteSquadVoiceDirector on six
// real BlacksiteSoldierAI members (Leader, Pointman, Rifleman, Rifleman, Support, RearGuard) and
// drives the production senders. The fixture boundaries are: server identity, the voice authority
// getter, the director lookup, one fake clip per event in ContractAssetLoader's pool table (so the
// pools' contents are not under test here), the network presentation of a line (recorded, not
// played), and the diagnostics sink (captured). Time cannot advance inside one synchronous editor
// frame, so the voice director's private clocks are released by reflection between lines; nothing
// else about the director is written.
//
// The baton-kill KillClear row is in MeleeConnectChecks.cs, which owns the production baton sweep
// fixture; -Check Voice runs it after this file.
public static class BlacksiteVoiceChatterChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float FakeClipSeconds = 1.5f;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static object fixtureDirector;
    private static bool Director(object[] __args, ref bool __result)
    { __args[0] = fixtureDirector; __result = fixtureDirector != null; return false; }

    private static readonly List<string> Lines = new List<string>();
    // Log and LogRateLimited both land here; the rate limit is bypassed so every suppression shows.
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }

    private static readonly List<(object Speaker, string Event)> Presented = new List<(object, string)>();
    private static bool Present(object __instance, object[] __args)
    { Presented.Add((__instance, __args[0].ToString())); return false; }

    private struct RequestRecord
    {
        internal string Event;
        internal object Preferred;
        internal bool Critical;
        internal bool Transition;
        internal int Token;
    }
    private static readonly List<RequestRecord> Requests = new List<RequestRecord>();
    // Recorded, then the production Request runs.
    private static bool RecordRequest(object[] __args)
    {
        Requests.Add(new RequestRecord
        {
            Event = __args[0].ToString(),
            Preferred = __args[1],
            Critical = (bool)__args[2],
            Transition = (bool)__args[3],
            Token = (int)__args[4],
        });
        return true;
    }

    private struct Played
    {
        internal string Event;
        internal int Speaker;
        internal bool Critical;
        internal bool Ambient;
        internal bool Response;
    }
    // The played line's contract: the pre-S8 prefix unchanged, `, response=B` appended before the period.
    private static readonly Regex PlayedLine = new Regex(
        @"^\[UAT\]\[Voice\] event=(?<event>\w+), speaker=(?<speaker>-?\d+), clip=[^,]*, duration=.*?s, critical=(?<critical>True|False), ambient=(?<ambient>True|False), response=(?<response>True|False)\.$");

    private static void Check(bool okay, string why) { if (!okay) throw new Exception("#1271 S8 voice chatter: " + why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
    {
        var method = AccessTools.Method(target.GetType(), name);
        Check(method != null, "missing production member " + target.GetType().Name + "." + name);
        return method.Invoke(target, args);
    }
    private static int IntConstant(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        Check(field != null && field.IsLiteral, "missing production constant " + type.Name + "." + name);
        return Convert.ToInt32(field.GetRawConstantValue());
    }
    private static float FloatConstant(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        Check(field != null && field.IsLiteral, "missing production constant " + type.Name + "." + name);
        return Convert.ToSingle(field.GetRawConstantValue());
    }

    private static List<string> VoiceLines(int since)
        => Lines.Skip(since).Where(l => l.StartsWith("[UAT][Voice]", StringComparison.Ordinal)).ToList();
    private static List<Played> PlayedSince(int since)
    {
        var played = new List<Played>();
        foreach (string line in VoiceLines(since))
        {
            var match = PlayedLine.Match(line);
            if (!match.Success) continue;
            played.Add(new Played
            {
                Event = match.Groups["event"].Value,
                Speaker = int.Parse(match.Groups["speaker"].Value),
                Critical = match.Groups["critical"].Value == "True",
                Ambient = match.Groups["ambient"].Value == "True",
                Response = match.Groups["response"].Value == "True",
            });
        }
        return played;
    }
    private static string Trace(int since) => string.Join(" | ", VoiceLines(since));
    private static Played Single(int since, string voiceEvent, string rule)
    {
        var lines = PlayedSince(since).Where(p => p.Event == voiceEvent).ToList();
        Check(lines.Count == 1, rule + ": expected exactly one played " + voiceEvent + " line, got " + lines.Count + "; trace: " + Trace(since));
        return lines[0];
    }
    private static bool Suppressed(int since, string voiceEvent, string reason)
        => VoiceLines(since).Any(l => l.Contains("event=" + voiceEvent + " suppressed: " + reason + ";"));

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".voicechatter");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var voiceType = assembly.GetType(Ns + "BlacksiteSquadVoiceDirector", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var eventType = assembly.GetType(Ns + "BlacksiteVoiceEvent", true);
        var roleType = assembly.GetType(Ns + "BlacksiteSoldierTacticalRole", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);

        var owned = new List<GameObject>();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix, string what)
        {
            Check(method != null, "missing fixture boundary " + what);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteVoiceChatterChecks), prefix));
            patched.Add(method);
        }
        void PatchOptional(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteVoiceChatterChecks), prefix));
            patched.Add(method);
        }
        object VoiceEvent(string name)
        {
            Check(Enum.GetNames(eventType).Contains(name), "BlacksiteVoiceEvent." + name + " exists");
            return Enum.Parse(eventType, name);
        }

        var clipField = AccessTools.Field(loaderType, "BlacksiteVoiceClips");
        Check(clipField != null, "ContractAssetLoader.BlacksiteVoiceClips exists");
        var clipTable = (IDictionary)clipField.GetValue(null);
        var savedClips = new List<DictionaryEntry>();
        foreach (DictionaryEntry entry in clipTable) savedClips.Add(entry);
        var fakeClips = new List<AudioClip>();
        object director = null;
        Lines.Clear(); Presented.Clear(); Requests.Clear();
        try
        {
            PatchOptional(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            PatchOptional(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            PatchOptional(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            PatchOptional(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip), "EnemyAI.SyncPositionToClients");
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip), "NetworkVariableBase.SetDirty");
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True), "NetworkVariableBase.CanClientWrite");
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True), "BlacksiteSoldierAI.IsServerAuthority");
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director), "BlacksiteSoldierAI.TryGetSquadDirector");
            Patch(AccessTools.PropertyGetter(directorType, "IsServerVoiceAuthority"), nameof(True), "BlacksiteSquadDirector.IsServerVoiceAuthority");
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True), "BlacksiteDiagnostics.Enabled");
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(CaptureLog), "BlacksiteDiagnostics.Log");
            Patch(AccessTools.Method(diagnosticsType, "LogRateLimited"), nameof(CaptureLog), "BlacksiteDiagnostics.LogRateLimited");
            Patch(AccessTools.Method(soldierType, "PresentSquadVoiceServer"), nameof(Present), "BlacksiteSoldierAI.PresentSquadVoiceServer");
            Patch(AccessTools.Method(voiceType, "Request"), nameof(RecordRequest), "BlacksiteSquadVoiceDirector.Request");

            // One fake clip per event, each its own name, so the clip bag and recent-clip history
            // never leave an event without a candidate.
            clipTable.Clear();
            foreach (object value in Enum.GetValues(eventType))
            {
                var clip = AudioClip.Create("voicefixture_" + value, (int)(FakeClipSeconds * 8000), 1, 8000, false);
                fakeClips.Add(clip);
                clipTable[value] = new[] { clip };
            }

            var root = new GameObject("VoiceChatterMission"); owned.Add(root);
            var mission = root.AddComponent(missionType);
            root.AddComponent(shipType);
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { mission }, null);
            fixtureDirector = director;
            var voice = Get(director, "_voiceDirector");
            Check(voice != null, "the squad director owns one voice director");

            string[] roles = { "Leader", "Pointman", "Rifleman", "Rifleman", "Support", "RearGuard" };
            var members = new EnemyAI[roles.Length];
            for (int i = 0; i < roles.Length; i++)
            {
                var go = new GameObject("VoiceMember" + i); owned.Add(go);
                go.transform.position = new Vector3(i * 2f, 0f, 0f);
                var member = (EnemyAI)go.AddComponent(soldierType);
                member.enabled = false;
                var net = member.GetComponent<NetworkObject>() ?? go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(12710 + i));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(12710 + i));
                object role = Enum.Parse(roleType, roles[i]);
                Set(member, "_index", i);
                Set(member, "_tacticalRole", role);
                Set(member, "_combatController", null);
                var spawn = Get(member, "_spawnState");
                var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true);
                Set(state, "MemberIndex", i);
                Set(state, "Equipment", (byte)1);
                Set(state, "TacticalRoleValue", Convert.ToByte(role));
                Set(spawn, "m_InternalValue", state);
                member.isOutside = false; member.isEnemyDead = false;
                members[i] = member;
                Call(director, "RegisterMember", member);
            }
            EnemyAI leader = members[0], pointman = members[1];
            int Index(EnemyAI member) => (int)Prop(member, "MemberIndex");
            int leaderIndex = Index(leader), pointmanIndex = Index(pointman);
            foreach (var member in members)
                Check((bool)Prop(member, "IsEligibleForSquadVoice"), "fixture member " + Index(member) + " starts eligible for squad voice");

            int cap = IntConstant(voiceType, "MaxNoncriticalLinesPerWindow");
            float window = FloatConstant(voiceType, "NoncriticalWindowSeconds");
            var noncriticalStarts = Get(voice, "_noncriticalStarts");
            int Starts() => (int)Prop(noncriticalStarts, "Count");
            void FillCap() { while (Starts() < cap) Call(noncriticalStarts, "Enqueue", Time.time); }
            void ReleaseChannel() => Set(voice, "_channelBusyUntil", Time.time - 1000f);
            void ReleaseOrdinary() => Set(voice, "_nextOrdinaryAt", Time.time - 1f);
            void LockOrdinary(float at) => Set(voice, "_nextOrdinaryAt", at);
            float OrdinaryAt() => (float)Get(voice, "_nextOrdinaryAt");
            void Release()
            {
                ReleaseChannel();
                ReleaseOrdinary();
                // Held far out so no UpdateServer below starts an ambient Patrol it was not asked for.
                Set(voice, "_nextAmbientAt", Time.time + 100000f);
                Call(noncriticalStarts, "Clear");
                Set(voice, "_queued", null);
            }
            object Queued() => Get(voice, "_queued");
            string QueuedEvent() => Queued() == null ? "none" : Get(Queued(), "Event").ToString();
            bool QueuedResponse() => Queued() != null && (bool)Get(Queued(), "Response");
            void Board(EnemyAI member, bool boarded) => Set(member, "_boardedShip", boarded);
            void BoardAll(bool boarded) { foreach (var member in members) Board(member, boarded); }
            var requestVoice = AccessTools.Method(directorType, "RequestVoice");
            Check(requestVoice != null, "BlacksiteSquadDirector.RequestVoice exists");
            void RequestVoice(string voiceEvent, EnemyAI preferred, float volume)
                => requestVoice.Invoke(director, new object[] { VoiceEvent(voiceEvent), preferred, false, false, 0, volume, false, false });
            void UpdateServer() => Call(voice, "UpdateServer");

            // (1) Senders: each production sender requests its event with the designed flags, and
            // the played line carries IsCritical's verdict.
            var caller = members[2];
            var critical = new HashSet<string> { "Pickup", "WitnessSighted", "WitnessTaken", "ObjectiveLost", "ShipDeparting" };
            var senders = new (string Sender, string Event, bool Transition)[]
            {
                ("AnnounceObjectiveSighted", "ObjectiveSighted", true),
                ("AnnounceWitnessSighted", "WitnessSighted", true),
                ("AnnounceWitnessTaken", "WitnessTaken", true),
                ("AnnounceObjectiveTaken", "ObjectiveTaken", true),
                ("AnnounceObjectiveLost", "ObjectiveLost", true),
                ("AnnounceBoarded", "MemberBoarded", false),
                ("AnnounceCargo", "CargoDeposited", true),
                ("AnnouncePickup", "Pickup", false),
                ("ReportDeparture", "ShipDeparting", true),
            };
            var tokens = new HashSet<int>();
            foreach (var sender in senders)
            {
                bool fromDirector = sender.Sender == "ReportDeparture";
                Release(); Requests.Clear();
                int mark = Lines.Count;
                Call(fromDirector ? director : caller, sender.Sender);
                Check(Requests.Count == 1, sender.Sender + " requests exactly one line, got " + Requests.Count);
                var request = Requests[0];
                Check(request.Event == sender.Event, sender.Sender + " requests " + sender.Event + ", requested " + request.Event);
                Check(ReferenceEquals(request.Preferred, fromDirector ? null : caller),
                    sender.Sender + (fromDirector ? " names no preferred speaker" : " names its caller as the preferred speaker"));
                Check(request.Transition == sender.Transition,
                    sender.Sender + " is " + (sender.Transition ? "a one-line-per-occurrence transition" : "a plain request") + ", transition=" + request.Transition);
                if (sender.Transition)
                {
                    Check(request.Token != 0, sender.Sender + " transition carries a non-zero token (RequestVoice assigns NextVoiceTransitionToken for token 0)");
                    Check(tokens.Add(request.Token), sender.Sender + " transition token " + request.Token + " is fresh, not one an earlier occurrence used");
                }
                var line = Single(mark, sender.Event, sender.Sender + " plays on a free channel");
                bool expected = critical.Contains(sender.Event);
                Check(line.Critical == expected, sender.Event + " critical=" + expected + " per BlacksiteVoiceEventRules.IsCritical, played critical=" + line.Critical);
                Check(!line.Response && !line.Ambient, sender.Event + " is a call, not a response or ambient line");
            }

            // (2a) Call and response: the Pointman's MonsterContact is answered by the Leader, and the
            // response neither moves the ordinary lock nor spends the noncritical cap.
            Release();
            int callMark = Lines.Count;
            RequestVoice("MonsterContact", pointman, .84f);
            var contact = Single(callMark, "MonsterContact", "a MonsterContact on a free channel plays at once");
            Check(contact.Speaker == pointmanIndex, "the preferred Pointman speaks his own contact call, speaker=" + contact.Speaker);
            Check(!contact.Response, "the contact is a call: response=False");
            Check(QueuedEvent() == "AcknowledgeContact" && QueuedResponse(),
                "a played contact call queues its AcknowledgeContact response (TryGetResponse), queued=" + QueuedEvent());
            Check(ReferenceEquals(Get(Queued(), "ExcludedSpeaker"), pointman), "the queued response excludes the caller");
            float ordinarySentinel = Time.time + 5000f;
            LockOrdinary(ordinarySentinel);
            int startsBefore = Starts();
            ReleaseChannel();
            int replyMark = Lines.Count;
            UpdateServer();
            var reply = Single(replyMark, "AcknowledgeContact", "UpdateServer plays the queued response once the channel frees");
            Check(reply.Response, "the answer is flagged response=True");
            Check(reply.Speaker != pointmanIndex, "a call is answered by a different member, not the caller");
            Check(reply.Speaker == leaderIndex, "the Leader answers a non-Leader's call, speaker=" + reply.Speaker);
            Check(OrdinaryAt() == ordinarySentinel, "a response does not move _nextOrdinaryAt, now " + OrdinaryAt() + " vs " + ordinarySentinel);
            Check(Starts() == startsBefore, "a response does not spend the noncritical cap: starts " + startsBefore + " -> " + Starts());
            Check(Queued() == null, "a response never queues a second response, queued=" + QueuedEvent());
            Check(Presented.Count >= 2 && ReferenceEquals(Presented[Presented.Count - 1].Speaker, leader),
                "the response is presented on the Leader's own voice source");

            // (2b) A Leader call is answered by somebody else.
            Release();
            callMark = Lines.Count;
            Call(members[3], "AnnouncePickup");
            var pickup = Single(callMark, "Pickup", "the boarding order plays");
            Check(pickup.Speaker == leaderIndex, "IsLeaderCall: the Leader gives the boarding order, speaker=" + pickup.Speaker);
            ReleaseChannel();
            replyMark = Lines.Count;
            UpdateServer();
            var order = Single(replyMark, "AcknowledgeOrder", "the Leader's order is acknowledged");
            Check(order.Response && order.Speaker != leaderIndex, "a Leader call is answered by a non-Leader, speaker=" + order.Speaker);

            // (2c) The response to a noncritical call bypasses the lock and the cap the call obeyed.
            Release();
            callMark = Lines.Count;
            Call(caller, "AnnounceObjectiveTaken");
            var taken = Single(callMark, "ObjectiveTaken", "a noncritical call plays on a free, unlocked channel");
            Check(!taken.Critical, "ObjectiveTaken is noncritical");
            Check(QueuedEvent() == "AcknowledgeOrder" && QueuedResponse(), "ObjectiveTaken queues AcknowledgeOrder, queued=" + QueuedEvent());
            LockOrdinary(ordinarySentinel);
            FillCap();
            startsBefore = Starts();
            ReleaseChannel();
            replyMark = Lines.Count;
            UpdateServer();
            var bypass = Single(replyMark, "AcknowledgeOrder", "a response plays under the ordinary lock and a full noncritical cap");
            Check(bypass.Response && !bypass.Critical, "the answer to a noncritical call is a noncritical response");
            Check(bypass.Speaker != Index(caller), "the answer to a noncritical call is not the caller");
            Check(Starts() == startsBefore && OrdinaryAt() == ordinarySentinel, "and it spends neither the cap nor the lock");

            // (2d) A queued response holds the slot like a busy channel: a plain noncritical call is refused.
            Release();
            Call(caller, "AnnounceObjectiveSighted");
            Check(QueuedEvent() == "AcknowledgeOrder" && QueuedResponse(), "ObjectiveSighted queues AcknowledgeOrder, queued=" + QueuedEvent());
            ReleaseChannel();
            int slotMark = Lines.Count;
            Call(members[4], "AnnounceRaidAction");
            Check(Suppressed(slotMark, "TacticalAction", "channel busy with another queued request"),
                "a plain noncritical call while a response holds the slot is suppressed; trace: " + Trace(slotMark));
            Check(QueuedEvent() == "AcknowledgeOrder" && QueuedResponse(), "the response keeps the slot, queued=" + QueuedEvent());

            // (2e) A critical call replaces a queued response while the channel is busy.
            Set(voice, "_channelBusyUntil", Time.time + 5f);
            slotMark = Lines.Count;
            RequestVoice("PlayerContact", members[1], .84f);
            Check(VoiceLines(slotMark).Any(l => l.Contains("event=PlayerContact replaced queued request")),
                "a critical call logs `replaced queued request` over a queued response; trace: " + Trace(slotMark));
            Check(QueuedEvent() == "PlayerContact" && !QueuedResponse(), "the slot then holds the PlayerContact call, queued=" + QueuedEvent());

            // (2f) A noncritical transition replaces a queued response: its once-only key is already
            // recorded, so refusing it would silence that line for the deployment.
            Release();
            Call(caller, "AnnounceObjectiveSighted");
            Check(QueuedEvent() == "AcknowledgeOrder" && QueuedResponse(), "ObjectiveSighted queues AcknowledgeOrder, queued=" + QueuedEvent());
            ReleaseChannel();
            slotMark = Lines.Count;
            Call(members[4], "AnnounceObjectiveTaken");
            Check(VoiceLines(slotMark).Any(l => l.Contains("event=ObjectiveTaken replaced queued request")),
                "a noncritical transition logs `replaced queued request` over a queued response; trace: " + Trace(slotMark));
            Check(PlayedSince(slotMark).Count == 0, "the transition waits in the slot rather than playing over the response");
            Check(QueuedEvent() == "ObjectiveTaken" && !QueuedResponse(), "the slot then holds the ObjectiveTaken call, queued=" + QueuedEvent());

            // (2g) Nobody left to answer: the response is suppressed with its own reason.
            BoardAll(true); Board(pointman, false);
            Release();
            callMark = Lines.Count;
            RequestVoice("MonsterContact", pointman, .84f);
            Single(callMark, "MonsterContact", "the only unboarded member still calls");
            ReleaseChannel();
            replyMark = Lines.Count;
            UpdateServer();
            Check(PlayedSince(replyMark).All(p => p.Event != "AcknowledgeContact"), "no member answers when only the caller is eligible");
            Check(Suppressed(replyMark, "AcknowledgeContact", "no eligible responder"),
                "the unanswered response logs `no eligible responder`; trace: " + Trace(replyMark));
            BoardAll(false);
            Release();

            // (3) The Pickup fix: the boarding order is critical, so neither the ordinary lock nor a
            // full noncritical cap delays it, and it is the Leader's line whoever raised it.
            Release();
            LockOrdinary(Time.time + 5000f);
            FillCap();
            int pickupMark = Lines.Count;
            int presentedBefore = Presented.Count;
            Call(members[5], "AnnouncePickup");
            var forced = Single(pickupMark, "Pickup", "Pickup plays at once under the ordinary lock and a full cap");
            Check(forced.Critical, "Pickup is critical: critical=True");
            Check(forced.Speaker == leaderIndex, "Pickup raised by the RearGuard is spoken by the Leader, speaker=" + forced.Speaker);
            Check(!Suppressed(pickupMark, "Pickup", "ordinary cadence lock") && !Suppressed(pickupMark, "Pickup", "noncritical 20-second cap"),
                "Pickup is never cadence-suppressed; trace: " + Trace(pickupMark));
            Check(Presented.Count == presentedBefore + 1 && ReferenceEquals(Presented[Presented.Count - 1].Speaker, leader),
                "the Pickup line is presented on the Leader");

            // (4) Boarded: a boarded member speaks his own boarding line; nobody boarded speaks Patrol.
            Release();
            var boarder = members[4];
            Board(boarder, true);
            Check(!(bool)Prop(boarder, "IsEligibleForSquadVoice"), "a boarded member is not eligible for ordinary squad voice");
            Check((bool)Prop(boarder, "IsVoiceCapable"), "a boarded member is still voice-capable");
            int boardMark = Lines.Count;
            Call(boarder, "AnnounceBoarded");
            var boarded = Single(boardMark, "MemberBoarded", "a boarded member's MemberBoarded line plays");
            Check(boarded.Speaker == Index(boarder), "MemberBoarded is spoken by the boarded member himself, speaker=" + boarded.Speaker);
            BoardAll(true);
            Release();
            Set(voice, "_nextAmbientAt", Time.time - 1f);
            int patrolMark = Lines.Count;
            UpdateServer();
            Check(PlayedSince(patrolMark).All(p => p.Event != "Patrol"), "no Patrol line plays with the whole squad aboard");
            Check(Suppressed(patrolMark, "Patrol", "no eligible speaker"),
                "a Patrol request with every member boarded logs `no eligible speaker`; trace: " + Trace(patrolMark));
            BoardAll(false);

            // (5) Fixture round: each new event once, in mission order, through its production sender,
            // with the clock released between lines. The [VoiceFixture] lines are the evidence.
            int roundMark = Lines.Count;
            void Step(object target, string sender, string voiceEvent, string response, int? speaker)
            {
                Release();
                int mark = Lines.Count;
                Call(target, sender);
                var line = Single(mark, voiceEvent, "round: " + sender + " plays " + voiceEvent);
                Check(!line.Response, "round: " + voiceEvent + " is a call");
                if (speaker.HasValue)
                    Check(line.Speaker == speaker.Value, "round: " + voiceEvent + " speaker=" + speaker.Value + ", was " + line.Speaker);
                if (response == null)
                {
                    Check(Queued() == null, "round: " + voiceEvent + " has no response, queued=" + QueuedEvent());
                    return;
                }
                Check(QueuedEvent() == response && QueuedResponse(), "round: " + voiceEvent + " queues " + response + ", queued=" + QueuedEvent());
                ReleaseChannel();
                mark = Lines.Count;
                UpdateServer();
                var answer = Single(mark, response, "round: " + voiceEvent + " is answered");
                Check(answer.Response && answer.Speaker != line.Speaker,
                    "round: " + voiceEvent + " is answered by a different member (" + line.Speaker + " -> " + answer.Speaker + ")");
            }
            Step(members[1], "AnnounceObjectiveSighted", "ObjectiveSighted", "AcknowledgeOrder", leaderIndex);
            Step(members[2], "AnnounceWitnessSighted", "WitnessSighted", "AcknowledgeContact", Index(members[2]));
            Step(members[3], "AnnounceWitnessTaken", "WitnessTaken", "AcknowledgeOrder", Index(members[3]));
            Step(members[3], "AnnounceObjectiveTaken", "ObjectiveTaken", "AcknowledgeOrder", Index(members[3]));
            Step(members[1], "AnnounceObjectiveLost", "ObjectiveLost", null, leaderIndex);
            Board(members[4], true);
            Step(members[4], "AnnounceBoarded", "MemberBoarded", null, Index(members[4]));
            // Departure is spoken aboard: every member is on the hull, and the call and its answer
            // still play (IsSpokenAboard, inherited by the response).
            BoardAll(true);
            Step(director, "ReportDeparture", "ShipDeparting", "AcknowledgeOrder", leaderIndex);
            BoardAll(false);
            foreach (string line in VoiceLines(roundMark)) Debug.Log("[VoiceFixture] " + line);
            var round = PlayedSince(roundMark);
            foreach (string voiceEvent in new[] { "ObjectiveSighted", "WitnessSighted", "WitnessTaken", "ObjectiveTaken", "ObjectiveLost", "MemberBoarded", "ShipDeparting" })
                Check(round.Count(p => p.Event == voiceEvent) == 1, "round: exactly one played " + voiceEvent + " line, got " + round.Count(p => p.Event == voiceEvent));
            Check(round.Count(p => p.Event == "AcknowledgeOrder" && p.Response) == 4, "round: four AcknowledgeOrder responses");
            Check(round.Count(p => p.Event == "AcknowledgeContact" && p.Response) == 1, "round: one AcknowledgeContact response");
            Check(round.All(p => p.Response == (p.Event == "AcknowledgeOrder" || p.Event == "AcknowledgeContact")),
                "round: only Acknowledge* lines are responses");

            // (5b) Calls keep the noncritical cadence: the ordinary lock refuses a second call
            // back to back, and with the lock released each time the cap refuses the one past it.
            Release();
            int cadenceMark = Lines.Count;
            Call(caller, "AnnounceObjectiveTaken");
            Single(cadenceMark, "ObjectiveTaken", "cadence: the first ObjectiveTaken plays");
            ReleaseChannel(); Set(voice, "_queued", null);
            int lockMark = Lines.Count;
            Call(caller, "AnnounceObjectiveTaken");
            Check(PlayedSince(lockMark).Count == 0 && Suppressed(lockMark, "ObjectiveTaken", "ordinary cadence lock"),
                "cadence: a second ObjectiveTaken straight after the first hits `ordinary cadence lock`; trace: " + Trace(lockMark));
            Release();
            for (int k = 0; k < cap; k++)
            {
                ReleaseChannel(); ReleaseOrdinary(); Set(voice, "_queued", null);
                int mark = Lines.Count;
                Call(caller, "AnnounceObjectiveTaken");
                Single(mark, "ObjectiveTaken", "cadence: noncritical call " + (k + 1) + " of " + cap + " inside the window plays");
            }
            ReleaseChannel(); ReleaseOrdinary(); Set(voice, "_queued", null);
            int capMark = Lines.Count;
            Call(caller, "AnnounceObjectiveTaken");
            Check(PlayedSince(capMark).Count == 0 && Suppressed(capMark, "ObjectiveTaken", "noncritical 20-second cap"),
                "cadence: noncritical call " + (cap + 1) + " inside the " + window + " s window hits `noncritical 20-second cap`; trace: " + Trace(capMark));
            foreach (string line in VoiceLines(cadenceMark)) Debug.Log("[VoiceFixture] " + line);

            Debug.Log("PASS voice chatter (#1271 S8): every S8 sender requests its event with the designed transition and "
                + "criticality; a call is answered by a different member (the Leader answers others, a non-Leader answers the "
                + "Leader) without moving the ordinary lock or the " + cap + "-line cap; a queued response holds the slot against "
                + "plain noncritical calls and yields it to a critical call or a transition; Pickup plays at once on the Leader under a full cap; boarded "
                + "members speak MemberBoarded and ShipDeparting while Patrol finds no speaker aboard; and calls still obey the "
                + "ordinary cadence lock and the " + window + " s cap.");
        }
        finally
        {
            if (director != null) Call(director, "Reset");
            fixtureDirector = null;
            foreach (var go in owned) if (go != null) Object.DestroyImmediate(go);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            clipTable.Clear();
            foreach (var entry in savedClips) clipTable[entry.Key] = entry.Value;
            foreach (var clip in fakeClips) if (clip != null) Object.DestroyImmediate(clip);
            owned.Clear(); patched.Clear(); Lines.Clear(); Presented.Clear(); Requests.Clear();
        }
    }
}
