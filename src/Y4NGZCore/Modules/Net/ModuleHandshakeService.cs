using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Lifecycle;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// The runtime half of the module handshake: every Y4NGZ plugin publishes its module id and
    /// protocol revision here at <c>Awake</c>, and this exchanges those manifests with every peer
    /// at the start of each lobby.
    ///
    /// <para><b>Why it lives in Y4NGZCore.</b> The thing being checked is the <em>set</em> of
    /// installed plugins, which no single feature assembly can know. Core is also the only
    /// assembly every plugin already references, so a plugin added later joins the handshake with
    /// one <see cref="Publish"/> call and no new dependency. Core still declares no RPC and no
    /// <c>NetworkBehaviour</c> — this uses <see cref="CustomMessagingManager"/> only, so the
    /// "Y4NGZCore is not netcode-patched" property is unchanged.</para>
    ///
    /// <para><b>Lifecycle.</b> Registration rides <see cref="NamedMessageRegistration"/>, the one
    /// copy of the #435 latch, so the handlers re-attach in the second lobby of a session exactly
    /// like every other Y4NGZ named message. Per-session state — who has announced, which
    /// deadlines are armed, what has already been reported — is cleared from that latch's
    /// <c>Registered</c>/<c>Unregistering</c> events rather than from a disconnect patch, because
    /// the latch is the only thing that observes a messaging manager being replaced.</para>
    ///
    /// <para><b>Silence is an answer, and it is the fail-safe one.</b> A peer that never announces
    /// is a peer with no Y4NGZ plugins, and after <see cref="SilenceTimeoutSeconds"/> it is
    /// reported as exactly that. Nothing here waits forever, and nothing here treats "I heard
    /// nothing" as "everything matched".</para>
    /// </summary>
    public static class ModuleHandshakeService
    {
        /// <summary>
        /// How long a peer may stay silent before it is reported as having no Y4NGZ modules.
        /// Generous: it has to cover a client that is still loading the level when it connects.
        /// </summary>
        public const float SilenceTimeoutSeconds = 20f;

        private static readonly List<ModuleManifestEntry> _published = new List<ModuleManifestEntry>();

        /// <summary>Clients (host side) that have announced this session.</summary>
        private static readonly HashSet<ulong> _announced = new HashSet<ulong>();

        /// <summary>Client id → the time by which it must have announced (host side).</summary>
        private static readonly Dictionary<ulong, float> _silenceDeadlines = new Dictionary<ulong, float>();

        /// <summary>Findings already reported this session, so a per-frame sweep says each thing once.</summary>
        private static readonly HashSet<string> _reported = new HashSet<string>(StringComparer.Ordinal);

        private static readonly List<ulong> _sweepScratch = new List<ulong>();

        private static NamedMessageRegistration _registration;
        private static ModuleManifest _localManifest = ModuleManifest.Empty;
        private static bool _tickArmed;

        /// <summary>Client side: the deadline for the host's verdict, or -1 when not waiting.</summary>
        private static float _verdictDeadline = -1f;

        /// <summary>
        /// Client side: true once this session's announce has actually been sent, so the two entry
        /// points that can start the exchange cannot both send it.
        /// </summary>
        private static bool _announceSent;

        /// <summary>True once this side has been told to leave; stops repeat reporting.</summary>
        private static bool _rejected;

        /// <summary>
        /// Optional seam for the on-screen notice, so the engine call is not hard-wired here and
        /// an off-engine harness can observe it. Bound by <see cref="EnsureDefaultNotice"/> to
        /// <c>HUDManager.DisplayTip</c>; a caller may replace it.
        /// </summary>
        public static Action<string, string, bool> NoticeSink { get; set; }

        /// <summary>What this machine will advertise. Rebuilt on every <see cref="Publish"/>.</summary>
        public static ModuleManifest LocalManifest => _localManifest;

        /// <summary>
        /// Declare one module's presence and protocol revision. Call from the plugin's
        /// <c>Awake</c>, before anything can join.
        ///
        /// <para>Idempotent per id: publishing the same id twice replaces the earlier entry rather
        /// than duplicating it, so a plugin that re-initialises does not advertise itself twice.
        /// The first call also registers this service's per-frame pump into
        /// <see cref="ModuleTickRegistry"/> under <see cref="ModuleHarmonyIds.Core"/> — Core's
        /// own owner id, not the caller's, because the handshake must outlive any one feature
        /// plugin's teardown and must not be swept out with it.</para>
        /// </summary>
        public static void Publish(string moduleId, int protocolRevision, string version)
        {
            var entry = new ModuleManifestEntry(moduleId, protocolRevision, version);
            if (!entry.IsValid)
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Publish ignored: blank module id.");
                return;
            }

            for (int i = _published.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_published[i].ModuleId, entry.ModuleId, StringComparison.Ordinal))
                    _published.RemoveAt(i);
            }

            _published.Add(entry);
            _localManifest = ModuleManifest.Create(_published);

            ArmTick();
        }

        private static void ArmTick()
        {
            if (_tickArmed)
                return;

            _tickArmed = ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Core,
                ModuleTickOrder.ModuleHandshake,
                "ModuleHandshakeService",
                Tick);
        }

        private static NamedMessageRegistration Registration
        {
            get
            {
                if (_registration != null)
                    return _registration;

                _registration = new NamedMessageRegistration(
                    "module handshake",
                    new NamedMessageHandler(ModuleHandshakeMessages.AnnounceMessage, OnAnnounce),
                    new NamedMessageHandler(ModuleHandshakeMessages.VerdictMessage, OnVerdict));

                _registration.Registered += OnRegistered;
                _registration.Unregistering += OnUnregistering;
                return _registration;
            }
        }

        /// <summary>
        /// Keeps the handshake handlers bound to the live messaging manager, and ages out peers
        /// that never answered. Safe to call every frame; pumped from
        /// <see cref="ModuleTickRegistry"/>.
        /// </summary>
        public static void Tick()
        {
            NamedMessageRegistration registration = Registration;
            registration.EnsureRegistered();

            // Reading IsRegistered is what releases a stale latch when a session ends without
            // anyone calling EnsureRegistered again — see NamedMessageRegistration.IsRegistered.
            if (!registration.IsRegistered)
                return;

            SweepSilentPeers();
        }

        /// <summary>
        /// The latch has attached the handlers to a live messaging manager. Subscribe to the
        /// connection callbacks and, on a client, start the exchange if approval already happened.
        ///
        /// <para><b>#613 task 2.2 (V2) — why the announce is NOT sent from here.</b> The first
        /// implementation sent it the moment the latch landed, and it never arrived. Verified
        /// against NGO 1.12's IL: <c>NetworkManager.StartClient</c> sets <c>IsListening</c> from
        /// the transport before any approval, and a <c>CustomMessagingManager</c> exists
        /// immediately, so this callback runs while the client is still connecting. And
        /// <c>NetworkMessageManager.SendMessage</c> calls <c>GetMessageVersion(type, clientId)</c>,
        /// which returns <c>-1</c> for a client with no entry in
        /// <c>m_PerClientMessageVersions</c> and makes the send loop <c>continue</c> — returning
        /// 0, throwing nothing, and logging nothing below <c>LogLevel.Developer</c>. Those
        /// per-client versions are written by <c>ConnectionApprovedMessage.Handle</c>, which then
        /// sets <c>IsConnectedClient = true</c> and raises
        /// <c>NetworkManager.OnClientConnectedCallback</c>. So the send is deliverable from that
        /// callback and silently discarded before it — and there was no retry, so every lobby
        /// produced false "module not installed" reports on both sides and the fatal path was
        /// unreachable.</para>
        ///
        /// <para>Both entry points are needed. The latch normally lands first (the tick runs from
        /// frame 0 and the messaging manager exists as soon as the transport starts), in which
        /// case the callback drives the announce. But a plugin initialised late, or a rehost
        /// approved before this service's first tick, leaves the latch landing on an
        /// already-connected client — hence the <c>IsConnectedClient</c> branch below.</para>
        /// </summary>
        private static void OnRegistered(NetworkManager network)
        {
            ResetSessionState();
            EnsureDefaultNotice();

            if (network == null)
                return;

            // Subscribed for both roles and unsubscribed in OnUnregistering, so nothing leaks
            // across a lobby boundary. OnClientConnected branches on the role itself.
            network.OnClientConnectedCallback += OnClientConnected;
            network.OnClientDisconnectCallback += OnClientDisconnected;

            if (network.IsServer)
            {
                // Anyone already connected when the latch landed — the host's own client, and any
                // peer that beat this registration — gets a deadline too, so the sweep covers them.
                IReadOnlyList<ulong> connected = network.ConnectedClientsIds;
                for (int i = 0; i < connected.Count; i++)
                    ArmSilenceDeadline(network, connected[i]);

                return;
            }

            if (network.IsClient && network.IsConnectedClient)
                BeginClientHandshake(network);
        }

        private static void OnUnregistering(NetworkManager network)
        {
            // Unsubscribed symmetrically with OnRegistered. NetworkManager.Singleton outlives a
            // lobby, so a subscription left behind here would fire in the NEXT one.
            if (!ReferenceEquals(network, null) && network != null)
            {
                network.OnClientConnectedCallback -= OnClientConnected;
                network.OnClientDisconnectCallback -= OnClientDisconnected;
            }

            ResetSessionState();
        }

        /// <summary>
        /// Everything this service remembers that belongs to one lobby. #608's reconnect
        /// discipline: a second lobby must re-run the whole handshake and must be able to report
        /// the same finding again, so the dedupe set is per-session, not per-process.
        /// </summary>
        private static void ResetSessionState()
        {
            _announced.Clear();
            _silenceDeadlines.Clear();
            _reported.Clear();
            _sweepScratch.Clear();
            _verdictDeadline = -1f;
            _rejected = false;
            _announceSent = false;
        }

        /// <summary>
        /// A peer finished connecting. On the host that means "start waiting for its announce"; on
        /// a client it means "we are approved, and a send will now actually be delivered".
        /// </summary>
        private static void OnClientConnected(ulong clientId)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null)
                return;

            if (network.IsServer)
            {
                ArmSilenceDeadline(network, clientId);
                return;
            }

            BeginClientHandshake(network);
        }

        private static void ArmSilenceDeadline(NetworkManager network, ulong clientId)
        {
            // The host's own client never announces to itself, and comparing a manifest with
            // itself would report nothing anyway.
            if (clientId == network.LocalClientId)
                return;

            if (_announced.Contains(clientId))
                return;

            _silenceDeadlines[clientId] = Time.realtimeSinceStartup + SilenceTimeoutSeconds;
        }

        /// <summary>
        /// Client side: announce, and start the clock on the host's reply.
        ///
        /// <para>Idempotent. On this NGO version <c>OnClientConnectedCallback</c> fires exactly
        /// once on a client — a peer connecting elsewhere raises <c>OnPeerConnectedCallback</c>
        /// instead, verified in <c>ClientConnectedMessage.Handle</c> — but this is also reachable
        /// from <see cref="OnRegistered"/>, and the two must not both send.</para>
        /// </summary>
        private static void BeginClientHandshake(NetworkManager network)
        {
            if (_announceSent)
                return;

            _announceSent = true;
            _verdictDeadline = Time.realtimeSinceStartup + SilenceTimeoutSeconds;
            SendAnnounce(network);
        }

        private static void OnClientDisconnected(ulong clientId)
        {
            _announced.Remove(clientId);
            _silenceDeadlines.Remove(clientId);
        }

        private static void SweepSilentPeers()
        {
            float now = Time.realtimeSinceStartup;

            if (_silenceDeadlines.Count > 0)
            {
                _sweepScratch.Clear();
                foreach (KeyValuePair<ulong, float> pair in _silenceDeadlines)
                {
                    if (now >= pair.Value)
                        _sweepScratch.Add(pair.Key);
                }

                for (int i = 0; i < _sweepScratch.Count; i++)
                {
                    ulong clientId = _sweepScratch[i];
                    _silenceDeadlines.Remove(clientId);

                    // Compared against an empty manifest rather than special-cased, so silence and
                    // an explicitly empty announce produce the same FINDINGS. The REPORT is marked
                    // silence-driven, because they are not the same fact — see ReportFindings.
                    // HOST side: log-only. A vanilla joiner is a supported configuration and is
                    // the commonest source of silence; a popup per joiner would be noise on the
                    // one screen that must stay readable.
                    ReportFindings(
                        ModuleHandshake.Evaluate(_localManifest, ModuleManifest.Empty),
                        $"client {clientId}",
                        "that player",
                        fromSilence: true,
                        silenceAffectsLocalPlayer: false);
                }
            }

            if (_verdictDeadline >= 0f && now >= _verdictDeadline)
            {
                _verdictDeadline = -1f;

                // CLIENT side: shown. A silent host may be running systems this machine cannot
                // see, which is the local player's problem and worth one tip.
                ReportFindings(
                    ModuleHandshake.Evaluate(_localManifest, ModuleManifest.Empty),
                    "host",
                    "the host",
                    fromSilence: true,
                    silenceAffectsLocalPlayer: true);
            }
        }

        private static void SendAnnounce(NetworkManager network)
        {
            string payload = _localManifest.Encode();
            Send(network, ModuleHandshakeMessages.AnnounceMessage, NetworkManager.ServerClientId, payload);
        }

        private static void OnAnnounce(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsServer)
                return;

            string payload = ReadString(reader);
            ModuleManifest remote = ModuleManifest.Decode(payload);

            _announced.Add(senderClientId);
            _silenceDeadlines.Remove(senderClientId);

            IReadOnlyList<ModuleHandshakeFinding> findings =
                ModuleHandshake.Evaluate(_localManifest, remote);

            if (ModuleHandshake.TryGetFatal(findings, out ModuleHandshakeFinding fatal))
            {
                // The sentence the kicked player reads, written from the host's chair: "the host"
                // is us, "you" is them.
                string reason = ModuleHandshakeMessages.Describe(
                    fatal, ModuleIds.DisplayName(fatal.ModuleId), "the host", "you");

                CoreDiagnostics.Log?.LogError(
                    $"{ModuleHandshakeMessages.LogPrefix} Rejecting client {senderClientId}: {reason}");

                // Verdict first, disconnect second, and the order is load-bearing. Verified
                // against NGO 1.12's IL: DisconnectClient(id, reason) queues its own
                // DisconnectReasonMessage and then calls DisconnectRemoteClient, whose FIRST
                // statement is MessageManager.ProcessSendQueues() - so the verdict queued on the
                // line above is flushed to the client in that same pass, before the transport
                // closes. Sending it after the disconnect would drop it.
                //
                // NGO's own reason string is the primary channel: MenuManager.Start renders
                // NetworkManager.Singleton.DisconnectReason verbatim, and DisconnectReason is
                // cleared only in NetworkConnectionManager.Initialize (not Shutdown), so it
                // survives to the main menu. The verdict is the second channel - it lets the
                // client log the module by name and set disconnectionReasonMessage itself.
                SendVerdict(
                    network, senderClientId, ModuleHandshakeEnvelope.CodeReject, fatal.ModuleId, reason);

                try
                {
                    network.DisconnectClient(senderClientId, reason);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        $"{ModuleHandshakeMessages.LogPrefix} DisconnectClient({senderClientId}) failed: "
                        + $"{ex.GetType().Name}: {ex.Message}");
                }

                return;
            }

            SendVerdict(
                network, senderClientId, ModuleHandshakeEnvelope.CodeOk, string.Empty, string.Empty);
            ReportFindings(findings, $"client {senderClientId}", "that player", fromSilence: false);
        }

        /// <summary>
        /// Frames and sends one verdict. The framing lives in
        /// <see cref="ModuleHandshakeEnvelope"/> — plain BCL, and executed by
        /// <c>tests/ModuleHandshakeRegression</c> — because getting it wrong here is silent: the
        /// first version of this method built the envelope with the same separator the manifest
        /// uses internally, so the manifest field always arrived truncated to its first fragment
        /// and every client evaluated the host as having no modules.
        /// </summary>
        private static void SendVerdict(
            NetworkManager network, ulong clientId, int code, string moduleId, string text)
        {
            string payload = ModuleHandshakeEnvelope.Encode(
                code, moduleId, text, _localManifest.Encode());

            Send(network, ModuleHandshakeMessages.VerdictMessage, clientId, payload);
        }

        private static void OnVerdict(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || network.IsServer)
                return;

            _verdictDeadline = -1f;

            string payload = ReadString(reader);
            if (!ModuleHandshakeEnvelope.TryDecode(
                    payload, out int code, out _, out string text, out ModuleManifest hostManifest))
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Unframed verdict payload ignored.");
                return;
            }

            if (code == ModuleHandshakeEnvelope.CodeReject)
            {
                if (_rejected)
                    return;
                _rejected = true;

                CoreDiagnostics.Log?.LogError(
                    $"{ModuleHandshakeMessages.LogPrefix} The host refused this connection: {text}");

                // Belt and braces for the menu text. NGO's own DisconnectReasonMessage is what
                // MenuManager.Start normally renders (it reads NetworkManager.DisconnectReason,
                // which survives Shutdown and is only cleared on the next session's Initialize).
                // disconnectionReasonMessage is the other slot MenuManager reads, and setting it
                // costs nothing if the first one already arrived.
                TrySetMenuDisconnectMessage(text);
                Notify("CONNECTION REFUSED", text, warning: true);
                return;
            }

            // Not fatal, but the host may still be missing something this client has, or vice
            // versa. Evaluated locally from the host manifest that rode along, so the client
            // reports the pair from its own side rather than only echoing the host's view.
            ReportFindings(
                ModuleHandshake.Evaluate(_localManifest, hostManifest),
                "host",
                "the host",
                fromSilence: false);
        }

        /// <summary>
        /// Logs and shows each finding once per session. The key includes the verdict so a module
        /// that goes from missing to mismatched between lobbies is reported again.
        ///
        /// <para><b><paramref name="fromSilence"/> changes what the message may claim
        /// (#613 task 2.2, V2).</b> An announce that arrives and lists no modules is evidence the
        /// peer has none. A peer that never announced is <em>not</em>: it may have no Y4NGZ
        /// plugins, or it may be running a pre-split build that predates the handshake and
        /// therefore never answers — a monolith peer <em>does</em> have Ship Systems, so
        /// "not installed for that player" would be flatly false. The two cases are
        /// indistinguishable on the wire (a build that does not implement a message cannot be
        /// told from one that chose not to send it), so the report states the ambiguity instead of
        /// picking a side.</para>
        /// </summary>
        private static void ReportFindings(
            IReadOnlyList<ModuleHandshakeFinding> findings,
            string peerKey,
            string remoteLabel,
            bool fromSilence,
            bool silenceAffectsLocalPlayer = false)
        {
            if (findings == null || findings.Count == 0)
                return;

            if (fromSilence)
            {
                // ONE line per silent peer, not one per module: every finding here would repeat
                // the same unprovable claim, and the findings list is used only to establish that
                // there was something worth saying. Keyed separately from the announce-driven
                // reports so a peer that answers late is still reported on its own evidence.
                if (!_reported.Add(peerKey + "/silent"))
                    return;

                string silence = SilenceText(remoteLabel);
                CoreDiagnostics.Log?.LogWarning(
                    $"{ModuleHandshakeMessages.LogPrefix} {peerKey}: {silence}");

                // On the HOST this is log-only, and that is the point of the flag. A vanilla
                // player joining a modded lobby is a supported configuration and the single most
                // likely cause of silence, so popping a MOD MISMATCH tip on the host's screen for
                // every such joiner would train the host to ignore the one notice that matters.
                // On the client the same silence IS the local player's problem - the host may be
                // running systems this machine cannot see - so there it is shown.
                if (silenceAffectsLocalPlayer)
                    Notify("MOD MISMATCH", silence, warning: true);

                return;
            }

            for (int i = 0; i < findings.Count; i++)
            {
                ModuleHandshakeFinding finding = findings[i];
                string key = peerKey + "/" + finding.ModuleId + "/" + (int)finding.Verdict;
                if (!_reported.Add(key))
                    continue;

                string text = ModuleHandshakeMessages.Describe(
                    finding, ModuleIds.DisplayName(finding.ModuleId), "you", remoteLabel);
                CoreDiagnostics.Log?.LogWarning(
                    $"{ModuleHandshakeMessages.LogPrefix} {peerKey}: {text}");

                // Only the local player's own gap is worth a tip on their screen. A host does not
                // need a popup for every client's mod list, and LocalMissingModule is by
                // definition a gap on this machine whichever role it is playing.
                if (finding.Verdict == ModuleHandshakeVerdict.LocalMissingModule)
                    Notify("MOD MISMATCH", text, warning: true);
            }
        }

        /// <summary>
        /// One sentence per silent peer, stated once — the findings list is only used to decide
        /// that there was something to say at all, because every one of them would repeat the
        /// same unprovable claim.
        /// </summary>
        private static string SilenceText(string remoteLabel)
        {
            string who = string.IsNullOrWhiteSpace(remoteLabel) ? "the other side" : remoteLabel.Trim();
            return $"{who} announced no Y4NGZ modules: either none are installed, or it is a "
                + "pre-split build that predates this check. The two cannot be told apart, so "
                + "systems on either side may behave differently for each of you.";
        }

        private static void Send(NetworkManager network, string messageName, ulong clientId, string payload)
        {
            if (network == null || network.CustomMessagingManager == null)
                return;

            byte[] bytes = Encoding.UTF8.GetBytes(payload ?? string.Empty);

            // sizeof(int) for the length prefix plus the payload; FastBufferWriter is fixed-size,
            // so the capacity has to be right the first time.
            var writer = new FastBufferWriter(sizeof(int) + bytes.Length, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(bytes.Length);
                if (bytes.Length > 0)
                    writer.WriteBytesSafe(bytes, bytes.Length);

                network.CustomMessagingManager.SendNamedMessage(
                    messageName, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Sending '{messageName}' failed: "
                    + $"{ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                writer.Dispose();
            }
        }

        private static string ReadString(FastBufferReader reader)
        {
            try
            {
                reader.ReadValueSafe(out int length);
                if (length <= 0 || length > 8192)
                    return string.Empty;

                var bytes = new byte[length];
                reader.ReadBytesSafe(ref bytes, length);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Unreadable handshake payload: "
                    + $"{ex.GetType().Name}: {ex.Message}");
                return string.Empty;
            }
        }

        private static void TrySetMenuDisconnectMessage(string text)
        {
            try
            {
                GameNetworkManager gnm = GameNetworkManager.Instance;
                if (gnm != null && !string.IsNullOrWhiteSpace(text))
                    gnm.disconnectionReasonMessage = text;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Could not set the menu disconnect message: "
                    + $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void EnsureDefaultNotice()
        {
            if (NoticeSink != null)
                return;

            NoticeSink = static (header, body, warning) =>
            {
                // Unity fake-null: HUDManager.Instance is null in the menu and on teardown, and
                // the operator is the check that catches a destroyed one.
                HUDManager hud = HUDManager.Instance;
                if (hud == null)
                    return;

                hud.DisplayTip(header, body, warning);
            };
        }

        private static void Notify(string header, string body, bool warning)
        {
            try
            {
                NoticeSink?.Invoke(header, body, warning);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.Warn(
                    $"{ModuleHandshakeMessages.LogPrefix} Notice sink failed: "
                    + $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>
        /// Test hook: forget every publication, latch and per-session fact.
        ///
        /// <para><b>Detach before dropping the registration (#613 task 2.2, V2).</b> Nulling
        /// <c>_registration</c> first would abandon a latch that still holds two handlers on a
        /// live <c>CustomMessagingManager</c> and two subscriptions on a
        /// <c>NetworkManager</c> that outlives the reset — the next
        /// <see cref="Publish"/>/<see cref="Tick"/> pair would then build a second registration and
        /// register the same wire names again, and the orphaned one's
        /// <c>OnClientConnectedCallback</c> would keep firing into state this method just
        /// cleared. <see cref="NamedMessageRegistration.Detach"/> is idempotent and raises
        /// <c>Unregistering</c>, which is what releases those subscriptions.</para>
        /// </summary>
        public static void ResetForTests()
        {
            _registration?.Detach();

            _published.Clear();
            _localManifest = ModuleManifest.Empty;
            _registration = null;
            _tickArmed = false;
            NoticeSink = null;
            ResetSessionState();
        }
    }
}
