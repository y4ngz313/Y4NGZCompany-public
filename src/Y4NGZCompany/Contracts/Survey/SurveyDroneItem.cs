using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Assets;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Modules.Net;
namespace Y4NGZCompany.Contracts.Survey
{
    /// <summary>
    /// Guidance and deploy behaviour for a survey beacon. It is on the item prefab, so every peer
    /// runs it on its own copy. The bundled beacon exposes named pivots (<c>Screen_Arrow</c>,
    /// <c>Screen_Ring</c>, <c>Antenna</c>, <c>Leg_1..3</c>). The arrow yaws to the target and
    /// carries the distance colour, the ring carries the floor state, and a beacon dropped in its
    /// target settles upright, folds out its legs, and raises its antenna. Outside the target is
    /// the main entrance; inside it is a survey site.
    /// Each peer detects placement on its own copy; the host's detection publishes the progression
    /// event. Beacons are interchangeable: a beacon at rest in any open site plants that site and
    /// claims it locally, so a second beacon dropped in the same room stays a grabbable spare. A
    /// copy not carried since it spawned waits at rest for this peer's survey sites; a site it then
    /// stands in was planted before this peer joined, so it snaps to the deployed pose without the
    /// sequence or a progression event. A copy this peer met on joining lands without the drop clip
    /// and, once this peer's sites exist, takes its inside flag from where it is, held or lying.
    /// </summary>
    internal class SurveyDroneItem : MonoBehaviour
    {
        private static AudioClip _beepClip;
        private static AudioClip _confirmClip;
        private const string LiftClipAddress = "contracts/survey/survey_deploy_lift.wav";
        private const string ClicksClipAddress = "contracts/survey/survey_deploy_clicks.wav";
        private static AudioClip _liftClip;
        private static AudioClip _clicksClip;
        private static bool _deployClipsLoaded;

        // Cue timings measured from the shipped masters.
        private const float LiftHitSeconds = 0.173f;
        private static readonly float[] ClickOnsetSeconds = { 0.0021f, 0.1331f };
        private const float ClickPulseHoldSeconds = 0.025f;
        private const float ClickPulseDecaySeconds = 0.06f;
        private const float LiftVolume = 0.32f;
        private const float ClicksVolume = 0.25f;
        private const float RingPulseBoost = 3.3f;
        private const float ScreenPulseBoost = 1.4f;

        // The V4 beacon keeps the 126-degree leg sweep and floor datum. Four nested mast
        // stages extend 0.24 m each; older two-stage bundles keep their original strokes.
        // The lift sample hits as the body lifts; clicks and two screen flashes mark the
        // start of the mast rise.
        private const float UprightSeconds = 0.4f;
        private const float LegSeconds = 0.9f;
        private const float MastSeconds = 1.6f;
        private const float LegDeployDegrees = 126f;
        private const float LegLiftMeters = 0.152f;
        private const float Mast1DeployMeters = 0.410f;
        private const float Mast2DeployMeters = 0.400f;
        private const float TipBlinkPeriodSeconds = 2.0f;
        private const float TipBlinkOnSeconds = 0.35f;
        private const float StandbyBreathSeconds = 2.2f;

        private static readonly Color DistanceFar = new Color(1f, 0.15f, 0.05f, 1f);
        private static readonly Color DistanceMid = new Color(1f, 0.75f, 0.1f, 1f);
        private static readonly Color DistanceNear = new Color(0.1f, 1f, 0.25f, 1f);
        private static readonly Color PlacedGreen = new Color(0.15f, 1f, 0.45f, 1f);
        private static readonly Color FloorSame = new Color(0.85f, 0.9f, 1f, 1f);
        private static readonly Color FloorAbove = new Color(0.15f, 0.55f, 1f, 1f);
        private static readonly Color FloorBelow = new Color(0.85f, 0.25f, 1f, 1f);

        // Which local beacon holds which site, so a spare dropped into a planted room is not
        // locked, and so a peer whose own detection lost the race still adopts the right beacon.
        private static readonly Dictionary<int, SurveyDroneItem> Claims = new Dictionary<int, SurveyDroneItem>();

        // Every live beacon, so the round-end removal needs no scene scan.
        private static readonly List<SurveyDroneItem> Live = new List<SurveyDroneItem>();

        // Outside guidance: the main entrance reads as a site this wide.
        private const float EntranceGuideRadius = 3f;
        private const string EntranceGuideLabel = "Main entrance";

        private int _targetIndex = -1;
        // True until this copy is carried or let go, or rests while this peer's survey sites exist.
        private bool _spawnRestPending = true;
        // A copy this peer met on joining, which vanilla gave no inside flag: true until it takes one
        // from where it is.
        private bool _joinedInsidePending;
        // A copy this peer met on joining lands without the drop clip: true until a player lets go of
        // it, which re-arms the clip as vanilla's grab would have.
        private bool _joinedLandingMuted;
        // A beep left the root source's pitch bent; vanilla's drop sound plays through that source.
        private bool _beepPitchBent;
        private bool _placed;
        private float _nextBeepTime;
        private ulong _lastHolderClientId = ulong.MaxValue;
        private GrabbableObject _grabbable;
        private AudioSource _audio;
        private AudioSource _screenAudio;
        private Light _signalLight;
        private ScanNodeProperties _scanNode;

        // Authored pivots.
        private bool _authored;
        private Transform _arrow;
        private Transform _ring;
        private Transform _deployedScreen;
        private Transform[] _masts;
        private Vector3[] _mastRestLocal;
        private Vector3[] _mastAxisLocal;
        private float[] _mastStrokes;
        private Transform _tip;
        private Transform[] _legs;
        private float[] _legSigns;
        private Quaternion _arrowRestLocal;
        private Quaternion[] _legRestLocal;
        private EmissiveSlot _arrowEmissive;
        private EmissiveSlot _ringEmissive;
        private EmissiveSlot _screenEmissive;
        private EmissiveSlot _tipEmissive;
        private EmissiveSlot _deployedEmissive;
        private bool _tipLit;
        private readonly SurveyBeaconCarryPose _carryPose = new SurveyBeaconCarryPose();

        // Deploy sequence. Phase 0 idle, 1 turning upright, 2 legs out and body lifting,
        // 3 mast rising, 4 deployed.
        private int _deployPhase;
        private float _deployStart;
        private bool _liftCuePlayed;
        private float _clickPulseStart = -1f;
        private Quaternion _settleFromRotation;
        private Vector3 _settleFromPosition;
        private Quaternion _settleToRotation;
        private Vector3 _settleToPosition;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private bool _scanNodeWritten;
        private bool _scanNodePlaced;
        private string _scanNodeLabel;

        /// <summary>
        /// One emissive material instance and the colour last written to it, so a static
        /// colour costs nothing per frame.
        /// </summary>
        private struct EmissiveSlot
        {
            public Material Material;
            public bool HasBaseColor;
            public bool HasEmissive;
            public bool HasEmission;
            public bool HasColor;
            public bool Set;
            public Color Color;
            public float Intensity;
            public Color RestEmissive;
            public Color RestEmission;

            public static EmissiveSlot From(Renderer renderer, bool tintBase = true)
            {
                var slot = new EmissiveSlot();
                if (renderer == null)
                    return slot;

                // renderer.material instantiates once; the instance is destroyed in OnDestroy.
                slot.Material = renderer.material;
                if (slot.Material == null)
                    return slot;

                slot.HasBaseColor = tintBase && slot.Material.HasProperty(BaseColorId);
                slot.HasEmissive = slot.Material.HasProperty(EmissiveColorId);
                slot.HasEmission = slot.Material.HasProperty(EmissionColorId);
                slot.HasColor = tintBase && slot.Material.HasProperty(ColorId);
                slot.RestEmissive = slot.HasEmissive ? slot.Material.GetColor(EmissiveColorId) : UnityEngine.Color.clear;
                slot.RestEmission = slot.HasEmission ? slot.Material.GetColor(EmissionColorId) : UnityEngine.Color.clear;
                return slot;
            }

            public void Apply(Color color, float intensity)
            {
                if (Material == null)
                    return;
                if (Set && Color == color && Mathf.Approximately(Intensity, intensity))
                    return;

                Set = true;
                Color = color;
                Intensity = intensity;
                Color dim = color * Mathf.Clamp01(intensity * 0.5f);
                if (HasBaseColor)
                    Material.SetColor(BaseColorId, dim);
                if (HasColor)
                    Material.SetColor(ColorId, dim);
                if (HasEmissive)
                    Material.SetColor(EmissiveColorId, color * intensity);
                if (HasEmission)
                    Material.SetColor(EmissionColorId, color * intensity);
            }

            public void ApplyOverRest(Color add)
            {
                if (Material == null)
                    return;
                if (Set && Color == add)
                    return;

                Set = true;
                Color = add;
                if (HasEmissive)
                    Material.SetColor(EmissiveColorId, RestEmissive + add);
                if (HasEmission)
                    Material.SetColor(EmissionColorId, RestEmission + add);
            }

            public void Release()
            {
                if (Material != null)
                    Destroy(Material);
                Material = null;
            }
        }

        internal void ReleaseForBlacksiteCarry()
        {
            if (_targetIndex >= 0 && Claims.TryGetValue(_targetIndex, out var owner) && owner == this) Claims.Remove(_targetIndex);
            _placed = false; _targetIndex = -1; _deployPhase = 0; _scanNodeWritten = false;
            _clickPulseStart = -1f;
            _liftCuePlayed = false;
            _screenEmissive.ApplyOverRest(Color.clear);
            if (_authored) { ApplyLegPose(0f); ApplyMastPose(0f); }
            if (_grabbable != null) _grabbable.grabbable = true;
        }

        /// <summary>
        /// Every peer, at round end, before <see cref="RemoveAll"/>. Vanilla keeps carried items through
        /// the night and only the carrier's own machine may destroy what its slots hold, so each peer
        /// removes every beacon in its local player's slots through vanilla's owner path; an inventory
        /// mod can put a second one in a pocket. Matched by the beacon item, so the slot scan needs no
        /// component lookup. The slot empties at once, so a second pass finds nothing.
        /// </summary>
        internal static void DestroyLocalPlayerBeacons()
        {
            PlayerControllerB local = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            Item beaconItem = SurveyBeaconItemRegistry.ItemProperties;
            if (local == null || local.ItemSlots == null || beaconItem == null)
                return;

            for (int slot = 0; slot < local.ItemSlots.Length; slot++)
            {
                GrabbableObject carried = local.ItemSlots[slot];
                if (carried == null || carried.itemProperties != beaconItem)
                    continue;

                try
                {
                    local.DestroyItemInSlotAndSync(slot);
                    ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Survey] Removed the Survey beacon in the local player's slot {slot} at round end.");
                }
                catch (Exception e)
                {
                    if (LogGate.Once("Contracted.Survey.carriedBeaconRemoveFailed"))
                    {
                        ContractsBootstrap.Log?.LogWarning(
                            $"[MoonContracts.Survey] Failed removing the Survey beacon in the local player's slot {slot} at round end: {e.GetType().Name}: {e.Message}; " +
                            "the beacon stays after the round; check the log for the despawn error.");
                    }
                }
            }
        }

        /// <summary>
        /// Host-only, at round end after <see cref="DestroyLocalPlayerBeacons"/>. Despawns every live
        /// beacon no player carries, because vanilla keeps in-ship items through the night; a held or
        /// pocketed one is left to its carrier's own machine. A beacon leaves the list once its despawn
        /// is issued, so one whose despawn threw is tried again by the next pass.
        /// </summary>
        internal static void RemoveAll(string reason)
        {
            if (!NetworkRole.IsServerOrNoManager())
                return;

            int removed = 0;
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                SurveyDroneItem beacon = Live[i];
                if (beacon == null || !beacon.gameObject.scene.IsValid())
                {
                    Live.RemoveAt(i);
                    continue;
                }

                GrabbableObject prop = beacon._grabbable != null ? beacon._grabbable : beacon.GetComponent<GrabbableObject>();
                if (prop != null && prop.isHeld)
                    continue;

                try
                {
                    NetworkObject networkObject = beacon.GetComponent<NetworkObject>();
                    if (networkObject != null && networkObject.IsSpawned)
                        networkObject.Despawn(destroy: true);
                    else
                        Destroy(beacon.gameObject);
                    // The object is destroyed only at the end of the frame, so it leaves the list
                    // here: a second pass in the same frame must not despawn it again.
                    Live.RemoveAt(i);
                    removed++;
                }
                catch (Exception e)
                {
                    if (LogGate.Once("Contracted.Survey.beaconRemoveFailed"))
                    {
                        ContractsBootstrap.Log?.LogWarning(
                            $"[MoonContracts.Survey] Failed removing Survey beacon '{beacon.name}' via {reason}: {e.GetType().Name}: {e.Message}; " +
                            "the beacon stays after the round; check the log for the despawn error.");
                    }
                }
            }

            if (removed > 0)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Survey] Removed {removed} Survey beacon(s) via {reason}.");
        }

        private void Awake()
        {
            Live.Add(this);
            _grabbable = GetComponent<GrabbableObject>();
            // NGO spawns every object a joining client meets before it marks that client connected.
            NetworkManager network = NetworkManager.Singleton;
            if (_grabbable != null && network != null && network.IsListening && !network.IsServer && !network.IsConnectedClient)
            {
                _joinedInsidePending = true;
                _joinedLandingMuted = true;
                // Vanilla plays the drop clip on landing only while this is false.
                _grabbable.hasHitGround = true;
            }
        }

        /// <summary>Every peer, on its own copy, before any drop can sound.</summary>
        private void Start()
        {
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            LoadDeployClips();
            SurveyBeaconItemRegistry.EnsureDropSound();
            EnsureVisuals();
            UpdateScanNode();

            // The host spawns its in-ship beacons already landed. A client's copy falls from where
            // Netcode placed it, which Start follows and vanilla's frame-delayed fall comes after, so
            // it lands without the drop clip too. Vanilla's grab re-arms the clip on every peer.
            StartOfRound start = StartOfRound.Instance;
            if (_grabbable != null && !NetworkRole.IsServerOrNotListening()
                && start != null && start.shipBounds != null && start.shipBounds.bounds.Contains(transform.position))
            {
                _grabbable.hasHitGround = true;
            }
        }

        private void Update()
        {
            if (_grabbable != null && _grabbable.isHeld && _grabbable.playerHeldBy != null)
            {
                _lastHolderClientId = _grabbable.playerHeldBy.actualClientId;
                MoonContractState.NoteSurveyBeaconGrabbed();
            }

            bool carried = _grabbable != null
                && (_grabbable.isHeld || _grabbable.isHeldByEnemy || _grabbable.parentObject != null);
            bool atRest = _grabbable != null && !carried
                && (_grabbable.reachedFloorTarget || _grabbable.propBody == null);

            if (_joinedInsidePending && MoonContractState.SurveyTargetsReady)
            {
                // Once, when this peer's sites, and so its dungeon, exist. Later grabs and entrance
                // crossings set the flag.
                _joinedInsidePending = false;
                Transform carrier = _grabbable.parentObject;
                _grabbable.isInFactory = SurveyGuidanceRule.JoinedCopyInFactory(
                    carried: carrier != null,
                    carrierInside: carrier != null && MoonContractState.IsInsideFacilityAt(carrier.position),
                    liesInside: carrier == null && MoonContractState.IsInsideFacilityAt(transform.position));
            }

            if (carried)
            {
                // Vanilla's state governs a carried beacon.
                _spawnRestPending = false;
            }
            else if (_spawnRestPending)
            {
                // A copy not carried since it spawned may be one this peer met on joining. It waits
                // at rest for this peer's survey sites, which also mean the dungeon exists.
                if (atRest && MoonContractState.SurveyTargetsReady)
                {
                    _spawnRestPending = false;
                    PlaceInRestingSite(joined: true);
                }
            }
            else if (!_placed && atRest)
            {
                PlaceInRestingSite(joined: false);
            }

            if (_placed)
                UpdateDeploySequence();

            // Guidance: the site this beacon holds; outside, the main entrance; inside, the
            // nearest open site. The inside flag flips the frame the carrier passes an entrance.
            bool inFactory = _grabbable != null && _grabbable.isInFactory;
            bool entranceKnown = MoonContractState.TryGetSurveyExteriorEntrance(out Vector3 entrance);
            bool openSite = MoonContractState.TryGetNearestOpenSurveyTarget(transform.position, out int nearestOpenIndex);
            SurveyGuide guide = SurveyGuidanceRule.Choose(_placed, inFactory, entranceKnown, openSite);
            if (guide == SurveyGuide.Entrance)
            {
                UpdateSignal(guide, entrance, EntranceGuideRadius, entrance.y);
                UpdateScanNode(EntranceGuideLabel);
            }
            else if (guide == SurveyGuide.Site
                     && MoonContractState.TryGetSurveyTarget(_placed ? _targetIndex : nearestOpenIndex,
                         out Vector3 target, out float radius, out float floorY, out string label, out _))
            {
                UpdateSignal(guide, target, radius, floorY);
                UpdateScanNode(label);
            }
            else
            {
                UpdateSignal(SurveyGuide.None, transform.position, 0f, transform.position.y);
                UpdateScanNode(null);
            }
        }

        /// <summary>
        /// Any open site this beacon rests in becomes its site. If another peer flagged that site
        /// placed before this peer's own detection ran, this beacon still takes it unless another
        /// local beacon already holds it. A <paramref name="joined"/> beacon already stood there when
        /// this peer joined: it snaps deployed, and the site is marked on this peer only, with no
        /// progression event.
        /// </summary>
        private void PlaceInRestingSite(bool joined)
        {
            if (MoonContractState.TryFindSurveyTargetAt(transform.position, placed: false, out int openIndex))
            {
                if (joined)
                    MoonContractState.TryMarkSurveyTargetPlaced(openIndex);
                else
                    MoonContractState.MarkSurveyDronePlaced(openIndex, _lastHolderClientId);
                ClaimAndPlace(openIndex, animate: !joined);
            }
            else if (MoonContractState.TryFindSurveyTargetAt(transform.position, placed: true, out int placedIndex)
                     && !IsClaimedByOther(placedIndex))
            {
                ClaimAndPlace(placedIndex, animate: !joined);
            }
        }

        internal void ApplyHeldPoseAfterVanilla(GrabbableObject item)
        {
            // Called by the GrabbableObject.LateUpdate postfix, after the hand socket write.
            if (_authored && isActiveAndEnabled) _carryPose.Apply(item);
        }

        /// <summary>
        /// Every peer, from vanilla's drop, place and drop-all paths, as a player lets go of an item
        /// and before it falls. Vanilla can apply a joiner's held sync and the holder's drop in one
        /// network batch, so no Update need have seen the copy in hand: a let-go copy counts as
        /// carried, a copy that landed silently on joining plays its next landing clip, and that clip
        /// plays at its own pitch, never a beep's.
        /// </summary>
        internal static void NoteLetGo(GrabbableObject item)
        {
            if (item == null || item.isHeld || !item.TryGetComponent(out SurveyDroneItem beacon))
                return;

            beacon._spawnRestPending = false;
            if (beacon._joinedLandingMuted)
            {
                // Vanilla's sync of an already-held copy re-arms no drop clip; its grab would have.
                beacon._joinedLandingMuted = false;
                item.hasHitGround = false;
            }

            if (beacon._beepPitchBent)
            {
                if (beacon._audio != null)
                    beacon._audio.pitch = 1f;
                beacon._beepPitchBent = false;
            }
        }

        /// <summary>
        /// Every peer, after vanilla's grab RPC wrote the grabber's inside flag onto the item it now
        /// holds. A client's beacon grabbed by another player takes the flag from where that player
        /// holds it instead.
        /// </summary>
        internal static void NoteGrabbedBy(PlayerControllerB grabber)
        {
            if (!SurveyGuidanceRule.RemoteGrabTakesWhereItIs(
                    isServer: NetworkRole.IsServerOrNotListening(),
                    grabberIsLocal: grabber.IsOwner,
                    sitesReady: MoonContractState.SurveyTargetsReady))
            {
                return;
            }

            GrabbableObject item = grabber.currentlyHeldObjectServer;
            if (item == null || item.parentObject == null || !item.TryGetComponent<SurveyDroneItem>(out _))
                return;

            item.isInFactory = MoonContractState.IsInsideFacilityAt(item.parentObject.position);
        }

        private bool IsClaimedByOther(int siteIndex)
        {
            return Claims.TryGetValue(siteIndex, out SurveyDroneItem owner) && owner != null && owner != this;
        }

        private void ClaimAndPlace(int siteIndex, bool animate)
        {
            _targetIndex = siteIndex;
            Claims[siteIndex] = this;
            SetPlacedLocal(animate);
        }

        private void EnsureVisuals()
        {
            if (_audio == null)
            {
                _audio = gameObject.GetComponent<AudioSource>();
                if (_audio == null)
                    _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 1f;
                _audio.volume = 0.35f;
                _audio.maxDistance = 14f;
                _audio.playOnAwake = false;
            }

            if (_signalLight == null)
            {
                var lightObject = new GameObject("SurveySignalLight");
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.localPosition = new Vector3(0f, 0.18f, 0f);
                _signalLight = lightObject.AddComponent<Light>();
                _signalLight.type = LightType.Point;
                _signalLight.range = 1.35f;
                _signalLight.intensity = 1.1f;
            }

            if (!_authored && TryBindAuthoredPivots())
                _authored = true;
        }

        private bool TryBindAuthoredPivots()
        {
            _arrow = SurveyBeaconItemRegistry.FindChildByName(transform, SurveyBeaconItemRegistry.ScreenArrowName);
            if (_arrow == null)
                return false;

            Transform screen = SurveyBeaconItemRegistry.FindChildByName(transform, "Screen_Surface");
            if (screen != null && _screenAudio == null)
            {
                var screenAudioObject = new GameObject("SurveyScreenAudio");
                screenAudioObject.transform.SetParent(screen, false);
                screenAudioObject.transform.localPosition = Vector3.zero;
                _screenAudio = screenAudioObject.AddComponent<AudioSource>();
                if (_audio != null)
                {
                    _screenAudio.spatialBlend = _audio.spatialBlend;
                    _screenAudio.volume = _audio.volume;
                    _screenAudio.minDistance = _audio.minDistance;
                    _screenAudio.maxDistance = _audio.maxDistance;
                    _screenAudio.rolloffMode = _audio.rolloffMode;
                    if (_audio.rolloffMode == AudioRolloffMode.Custom)
                        _screenAudio.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _audio.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
                    _screenAudio.dopplerLevel = _audio.dopplerLevel;
                    _screenAudio.spread = _audio.spread;
                    _screenAudio.priority = _audio.priority;
                    _screenAudio.outputAudioMixerGroup = _audio.outputAudioMixerGroup;
                }
                _screenAudio.playOnAwake = false;
                _screenAudio.loop = false;
                _screenAudio.pitch = 1f;
            }

            _ring = SurveyBeaconItemRegistry.FindChildByName(transform, "Screen_Ring");
            _deployedScreen = SurveyBeaconItemRegistry.FindChildByName(transform, "Screen_Deployed");
            if (_deployedScreen != null)
                _deployedScreen.gameObject.SetActive(false);
            _masts = new Transform[4];
            _mastRestLocal = new Vector3[4];
            _mastAxisLocal = new Vector3[4];
            for (int i = 0; i < _masts.Length; i++)
                _masts[i] = SurveyBeaconItemRegistry.FindChildByName(transform, "Mast_" + (i + 1));
            bool fourStages = _masts[0] != null && _masts[1] != null && _masts[2] != null && _masts[3] != null;
            _mastStrokes = fourStages
                ? new[] { 0.24f, 0.24f, 0.24f, 0.24f }
                : new[] { Mast1DeployMeters, Mast2DeployMeters, 0f, 0f };
            _tip = SurveyBeaconItemRegistry.FindChildByName(transform, "Tip_Light");
            Transform leg1 = SurveyBeaconItemRegistry.FindChildByName(transform, "Leg_1");
            Transform leg2 = SurveyBeaconItemRegistry.FindChildByName(transform, "Leg_2");
            Transform leg3 = SurveyBeaconItemRegistry.FindChildByName(transform, "Leg_3");
            int legCount = (leg1 != null ? 1 : 0) + (leg2 != null ? 1 : 0) + (leg3 != null ? 1 : 0);
            _legs = new Transform[legCount];
            _legSigns = new float[legCount];
            _legRestLocal = new Quaternion[legCount];
            int cursor = 0;
            foreach (Transform leg in new[] { leg1, leg2, leg3 })
            {
                if (leg == null)
                    continue;
                _legs[cursor] = leg;
                // Leg_1/2 are the rear pair and swing -X; Leg_3 is front-centre and swings +X.
                _legSigns[cursor] = leg == leg3 ? 1f : -1f;
                _legRestLocal[cursor] = leg.localRotation;
                cursor++;
            }

            _arrowRestLocal = _arrow.localRotation;
            // Each mast segment extends along the body's up, expressed in its parent's space so
            // the FBX axis convention cannot flip it.
            for (int i = 0; i < _masts.Length; i++)
            {
                Transform mast = _masts[i];
                if (mast == null) continue;
                _mastRestLocal[i] = mast.localPosition;
                _mastAxisLocal[i] = mast.parent != null
                    ? mast.parent.InverseTransformDirection(transform.up).normalized
                    : Vector3.up;
            }

            // Keep V4's dark phosphor substrate; a bright diffuse tint washes out scanlines.
            _arrowEmissive = EmissiveSlot.From(_arrow.GetComponent<Renderer>(), tintBase: _deployedScreen == null);
            _ringEmissive = EmissiveSlot.From(_ring != null ? _ring.GetComponent<Renderer>() : null, tintBase: _deployedScreen == null);
            _screenEmissive = EmissiveSlot.From(screen != null ? screen.GetComponent<Renderer>() : null, tintBase: false);
            _tipEmissive = EmissiveSlot.From(_tip != null ? _tip.GetComponent<Renderer>() : null);
            _tipEmissive.Apply(Color.black, 0f);
            _deployedEmissive = EmissiveSlot.From(_deployedScreen != null ? _deployedScreen.GetComponent<Renderer>() : null, tintBase: false);
            _deployedEmissive.Apply(PlacedGreen, 1.15f);

            // The point light rides the mast tip so the deployed blink comes from the top.
            if (_tip != null && _signalLight != null)
            {
                _signalLight.transform.SetParent(_tip, false);
                _signalLight.transform.localPosition = Vector3.zero;
            }

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Survey] {name}: bound authored pivots (legs={legCount}, fourStageMast={fourStages}, deployedScreen={(_deployedScreen != null)}, tip={(_tip != null)}).");
            return true;
        }

        private void UpdateSignal(SurveyGuide guide, Vector3 target, float radius, float floorY)
        {
            EnsureVisuals();

            Vector3 toTarget = target - (transform.position + Vector3.up * 0.35f);
            float flatDistance = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(target.x, target.z));
            float verticalDelta = floorY - transform.position.y;
            bool wrongFloor = Mathf.Abs(verticalDelta) > 7f;
            bool localHeld = IsHeldByLocalPlayer();
            bool anyHeld = _grabbable != null && _grabbable.isHeld;
            float closeness = Mathf.Clamp01(1f - flatDistance / 55f);

            Color distanceColor;
            if (flatDistance <= radius)
                distanceColor = DistanceNear;
            else if (closeness > 0.55f)
                distanceColor = Color.Lerp(DistanceMid, DistanceNear, (closeness - 0.55f) / 0.45f);
            else
                distanceColor = Color.Lerp(DistanceFar, DistanceMid, closeness / 0.55f);

            Color floorColor = !wrongFloor ? FloorSame : (verticalDelta > 0f ? FloorAbove : FloorBelow);

            if (_authored)
                UpdateAuthoredSignal(toTarget, SurveyGuidanceRule.ShowArrow(guide, anyHeld, flatDistance, radius), distanceColor, floorColor);

            if (guide != SurveyGuide.None && localHeld && !_placed && Time.time >= _nextBeepTime)
            {
                float interval = Mathf.Lerp(1.15f, 0.16f, Mathf.Clamp01(closeness + (flatDistance <= radius ? 0.3f : 0f)));
                _audio.pitch = wrongFloor
                    ? (verticalDelta > 0f ? 1.35f : 0.72f)
                    : Mathf.Lerp(0.85f, 1.25f, closeness);
                _audio.PlayOneShot(GetBeepClip(), wrongFloor ? 0.28f : 0.42f);
                _nextBeepTime = Time.time + interval;
                _beepPitchBent = true;
            }
            else if (_beepPitchBent && !localHeld)
            {
                _audio.pitch = 1f;
                _beepPitchBent = false;
            }
        }

        private void UpdateAuthoredSignal(Vector3 toTarget, bool showArrow, Color distanceColor, Color floorColor)
        {
            // A claimed site is still deploying until phase 4. Peers adopting an already
            // placed beacon snap directly to that phase and get the same confirmation.
            bool showDeployed = _placed && _deployPhase >= 4;
            if (_deployedScreen != null && _deployedScreen.gameObject.activeSelf != showDeployed)
                _deployedScreen.gameObject.SetActive(showDeployed);
            if (_placed)
            {
                // Locked: arrow off, screen ring a static green; once the mast is up the tip
                // light blinks slowly and is the ongoing signal.
                if (_arrow.gameObject.activeSelf)
                    _arrow.gameObject.SetActive(false);
                float pulse = ClickPulseLevel();
                _ringEmissive.Apply(PlacedGreen, 2.2f + RingPulseBoost * pulse);
                _screenEmissive.ApplyOverRest(PlacedGreen * (ScreenPulseBoost * pulse));

                bool lit = _deployPhase >= 4
                    && Mathf.Repeat(Time.time, TipBlinkPeriodSeconds) < TipBlinkOnSeconds;
                if (lit != _tipLit)
                {
                    _tipLit = lit;
                    _tipEmissive.Apply(lit ? PlacedGreen : Color.black, lit ? 4f : 0f);
                    if (_signalLight != null)
                    {
                        _signalLight.color = PlacedGreen;
                        _signalLight.intensity = lit ? 2.2f : 0f;
                        _signalLight.range = 4f;
                    }
                }
                return;
            }

            if (_arrow.gameObject.activeSelf != showArrow)
                _arrow.gameObject.SetActive(showArrow);

            if (showArrow)
            {
                // Yaw the arrow on the screen plane. Its rest pose points "up" the screen, which
                // is the item's up; the target bearing is measured against the item's forward
                // (the screen normal, so the player looking at the screen sees "away from me" as
                // up) and rolled around the screen normal.
                Vector3 flatTarget = new Vector3(toTarget.x, 0f, toTarget.z);
                if (flatTarget.sqrMagnitude > 0.01f)
                {
                    // The bearing in the horizontal plane, measured from the direction the
                    // screen's back faces (away from the reader) toward the reader's right.
                    Vector3 away = -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    if (away.sqrMagnitude < 0.001f)
                        away = Vector3.ProjectOnPlane(transform.up, Vector3.up).normalized;
                    Vector3 rightFlat = Vector3.Cross(Vector3.up, away);
                    float bearing = Mathf.Atan2(Vector3.Dot(flatTarget, rightFlat), Vector3.Dot(flatTarget, away)) * Mathf.Rad2Deg;
                    // The arrow yaws about its local Z. A target to the reader's right needs a
                    // clockwise turn as the reader sees it, which in Unity is a positive angle
                    // about the reader-facing normal (item +Z); negate when the arrow's local Z
                    // points into the body instead.
                    float axisSign = Vector3.Dot(_arrow.forward, transform.forward) >= 0f ? 1f : -1f;
                    _arrow.localRotation = _arrowRestLocal * Quaternion.AngleAxis(axisSign * bearing, Vector3.forward);
                }

                _arrowEmissive.Apply(distanceColor, _deployedScreen != null ? 1.15f : 2.6f);
                _ringEmissive.Apply(floorColor, 1.6f);
                if (_signalLight != null)
                {
                    _signalLight.color = distanceColor;
                    _signalLight.intensity = 1.1f;
                }
            }
            else
            {
                // Standby on the floor: no arrow, the ring breathes so it can be found in the dark.
                float breath = 0.5f + 0.5f * Mathf.Sin(Time.time * (2f * Mathf.PI / StandbyBreathSeconds));
                _ringEmissive.Apply(FloorSame, Mathf.Lerp(0.15f, 0.7f, breath));
                if (_signalLight != null)
                {
                    _signalLight.color = FloorSame;
                    _signalLight.intensity = Mathf.Lerp(0.1f, 0.45f, breath);
                }
            }
        }

        private float ClickPulseLevel()
        {
            if (_clickPulseStart < 0f)
                return 0f;

            float t = Time.time - _clickPulseStart;
            float level = 0f;
            for (int i = 0; i < ClickOnsetSeconds.Length; i++)
            {
                float dt = t - ClickOnsetSeconds[i];
                if (dt < 0f)
                    continue;
                float pulse = dt <= ClickPulseHoldSeconds
                    ? 1f
                    : Mathf.Clamp01(1f - (dt - ClickPulseHoldSeconds) / ClickPulseDecaySeconds);
                level = Mathf.Max(level, pulse);
            }
            if (t > ClickOnsetSeconds[ClickOnsetSeconds.Length - 1] + ClickPulseHoldSeconds + ClickPulseDecaySeconds)
                _clickPulseStart = -1f;
            return level;
        }

        private bool IsHeldByLocalPlayer()
        {
            PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController;
            return _grabbable != null
                && localPlayer != null
                && _grabbable.isHeld
                && !_grabbable.isPocketed
                && _grabbable.playerHeldBy == localPlayer;
        }

        private void OnDestroy()
        {
            Live.Remove(this);
            if (_targetIndex >= 0 && Claims.TryGetValue(_targetIndex, out SurveyDroneItem owner) && owner == this)
                Claims.Remove(_targetIndex);

            _arrowEmissive.Release();
            _ringEmissive.Release();
            _screenEmissive.Release();
            _tipEmissive.Release();
            _deployedEmissive.Release();
        }

        private void SetPlacedLocal(bool animate)
        {
            if (_placed)
                return;
            _placed = true;

            if (_grabbable != null)
            {
                _grabbable.grabbable = false;
                _grabbable.grabbableToEnemies = false;
                _grabbable.EnablePhysics(enable: false);
                if (_grabbable.propBody != null)
                    _grabbable.propBody.isKinematic = true;
            }

            ComputeSettleTargets();
            if (animate)
            {
                _deployPhase = 1;
                _liftCuePlayed = false;
                _deployStart = Time.time;
                LogDeployPhase("upright");
            }
            else
            {
                ApplyLegPose(1f);
                ApplyMastPose(1f);
                transform.rotation = _settleToRotation;
                WriteRestPosition(_settleToPosition);
                _deployPhase = 4;
                LogDeployPhase("snap");
            }
        }

        /// <summary>
        /// Upright with the current yaw, body raised so the deployed legs meet the floor. The
        /// floor is probed straight down from the body centre; a miss keeps the current height.
        /// </summary>
        private void ComputeSettleTargets()
        {
            _settleFromRotation = transform.rotation;
            _settleFromPosition = transform.position;

            Vector3 forwardFlat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forwardFlat.sqrMagnitude < 0.001f)
                forwardFlat = Vector3.ProjectOnPlane(-transform.up, Vector3.up);
            if (forwardFlat.sqrMagnitude < 0.001f)
                forwardFlat = Vector3.forward;
            _settleToRotation = Quaternion.LookRotation(forwardFlat.normalized, Vector3.up);

            _settleToPosition = _settleFromPosition;
            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : Physics.DefaultRaycastLayers;
            if (Physics.Raycast(_settleFromPosition + Vector3.up * 0.05f, Vector3.down, out RaycastHit hit, 1.5f, mask, QueryTriggerInteraction.Ignore))
            {
                float originAboveFloor = -SurveyBeaconItemRegistry.BodyBottomLocalY + LegLiftMeters;
                _settleToPosition = new Vector3(_settleFromPosition.x, hit.point.y + originAboveFloor, _settleFromPosition.z);
            }
        }

        /// <summary>
        /// Moves the root and keeps vanilla in agreement. Once an item has landed,
        /// <c>GrabbableObject.Update</c> writes <c>localPosition = targetFloorPosition</c> every
        /// frame, so a lift written to the transform alone is undone the same frame.
        /// </summary>
        private void WriteRestPosition(Vector3 world)
        {
            transform.position = world;
            if (_grabbable == null)
                return;
            _grabbable.targetFloorPosition = transform.parent != null
                ? transform.parent.InverseTransformPoint(world)
                : world;
            _grabbable.startFallingPosition = _grabbable.targetFloorPosition;
        }

        private void UpdateDeploySequence()
        {
            if (!_authored || _deployPhase == 0 || _deployPhase >= 4)
                return;

            float elapsed = Time.time - _deployStart;
            if (_deployPhase == 1)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / UprightSeconds));
                transform.rotation = Quaternion.Slerp(_settleFromRotation, _settleToRotation, t);
                WriteRestPosition(_settleFromPosition);
                if (!_liftCuePlayed && elapsed >= UprightSeconds - LiftHitSeconds)
                {
                    _liftCuePlayed = true;
                    PlayLiftCue();
                }
                if (elapsed >= UprightSeconds)
                {
                    _deployPhase = 2;
                    _deployStart = Time.time;
                    LogDeployPhase("legs");
                }
                return;
            }

            if (_deployPhase == 2)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / LegSeconds));
                ApplyLegPose(t);
                WriteRestPosition(Vector3.Lerp(_settleFromPosition, _settleToPosition, t));
                if (elapsed >= LegSeconds)
                {
                    _deployPhase = 3;
                    _deployStart = Time.time;
                    PlayClicksCue();
                    LogDeployPhase("mast");
                }
                return;
            }

            float mast = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / MastSeconds));
            ApplyMastPose(mast);
            WriteRestPosition(_settleToPosition);
            if (elapsed >= MastSeconds)
            {
                _deployPhase = 4;
                if (_audio != null)
                {
                    _audio.pitch = 1f;
                    _audio.PlayOneShot(GetConfirmClip(), 0.6f);
                }
                LogDeployPhase("deployed");
                SurveyDeploymentScan.Play(transform);
            }
        }

        private void ApplyLegPose(float t)
        {
            if (_legs == null)
                return;
            for (int i = 0; i < _legs.Length; i++)
            {
                if (_legs[i] == null)
                    continue;
                _legs[i].localRotation = _legRestLocal[i] * Quaternion.AngleAxis(_legSigns[i] * LegDeployDegrees * t, Vector3.right);
            }
        }

        private void ApplyMastPose(float t)
        {
            if (_masts == null) return;
            for (int i = 0; i < _masts.Length; i++)
                if (_masts[i] != null)
                    _masts[i].localPosition = _mastRestLocal[i] + _mastAxisLocal[i] * (_mastStrokes[i] * t);
        }

        private void LogDeployPhase(string phase)
        {
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Survey] {name} deploy {phase}: pos={transform.position:F3} rot={transform.eulerAngles:F1} " +
                $"targetFloor={(_grabbable != null ? _grabbable.targetFloorPosition.ToString("F3") : "n/a")} " +
                $"reachedFloor={(_grabbable != null && _grabbable.reachedFloorTarget)}");
        }

        private void UpdateScanNode(string label = null)
        {
            if (_scanNode == null)
                return;

            if (_scanNodeWritten
                && _scanNodePlaced == _placed
                && string.Equals(_scanNodeLabel, label, StringComparison.Ordinal))
                return;

            _scanNodeWritten = true;
            _scanNodePlaced = _placed;
            _scanNodeLabel = label;

            _scanNode.headerText = "Survey Beacon";
            _scanNode.subText = _placed
                ? "Survey locked"
                : string.IsNullOrWhiteSpace(label)
                    ? "Company survey equipment"
                    : $"Target: {label}";
            _scanNode.scrapValue = 0;
        }

        private static void LoadDeployClips()
        {
            if (_deployClipsLoaded)
                return;
            _deployClipsLoaded = true;
            _liftClip = CompressedContractAudio.Load(LiftClipAddress);
            _clicksClip = CompressedContractAudio.Load(ClicksClipAddress);
            if (_liftClip == null || _clicksClip == null)
            {
                string missing = _liftClip == null
                    ? (_clicksClip == null ? LiftClipAddress + ", " + ClicksClipAddress : LiftClipAddress)
                    : ClicksClipAddress;
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.Survey] Missing deploy audio in {CompressedContractAudio.BundleFileName}: {missing}.");
            }
        }

        // Every peer runs this sequence from its own at-rest detection, so nearby players hear it; nothing is networked.
        private void PlayLiftCue()
        {
            if (_audio != null && _liftClip != null)
            {
                _audio.pitch = 1f;
                _audio.PlayOneShot(_liftClip, LiftVolume);
            }
        }

        private void PlayClicksCue()
        {
            AudioSource source = _screenAudio != null && _screenAudio.isActiveAndEnabled ? _screenAudio : _audio;
            if (source != null && _clicksClip != null)
            {
                source.pitch = 1f;
                source.PlayOneShot(_clicksClip, ClicksVolume);
                _clickPulseStart = Time.time;
            }
        }

        private static AudioClip GetBeepClip()
        {
            if (_beepClip != null)
                return _beepClip;

            const int sampleRate = 22050;
            const float duration = 0.08f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Clamp01(1f - i / (float)samples);
                data[i] = Mathf.Sin(2f * Mathf.PI * 980f * t) * envelope * 0.45f;
            }

            _beepClip = AudioClip.Create("LGU Survey Beacon Beep", samples, 1, sampleRate, stream: false);
            _beepClip.SetData(data, 0);
            return _beepClip;
        }

        /// <summary>Two rising tones, the "locked" confirm played when the link deploys (phase 4).</summary>
        private static AudioClip GetConfirmClip()
        {
            if (_confirmClip != null)
                return _confirmClip;

            const int sampleRate = 22050;
            const float toneSeconds = 0.11f;
            const float gapSeconds = 0.03f;
            int toneSamples = Mathf.CeilToInt(sampleRate * toneSeconds);
            int gapSamples = Mathf.CeilToInt(sampleRate * gapSeconds);
            int samples = toneSamples * 2 + gapSamples;
            float[] data = new float[samples];
            for (int i = 0; i < toneSamples; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Sin(Mathf.PI * i / (float)toneSamples);
                data[i] = Mathf.Sin(2f * Mathf.PI * 740f * t) * envelope * 0.42f;
                data[toneSamples + gapSamples + i] = Mathf.Sin(2f * Mathf.PI * 1108f * t) * envelope * 0.42f;
            }

            _confirmClip = AudioClip.Create("LGU Survey Beacon Confirm", samples, 1, sampleRate, stream: false);
            _confirmClip.SetData(data, 0);
            return _confirmClip;
        }
    }
}
