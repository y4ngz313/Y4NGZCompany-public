using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

// ScanNodes check (-Check ScanNodes, needs -cctvAssembly): every Contracted and LethalCCTV scan node, built or
// reconfigured by its production producer, against the scan policy table. The expected numbers are literals,
// never read from ScanNodePolicy, so a table regression fails here as well as a producer that bypasses it.
// What the fixture owns: stand-in parents under one inactive holder (nothing it builds wakes); the
// attachable-subclass redirect of GameObject.AddComponent(Type) for imported Assembly-CSharp components (the
// CctvSpawnChecks seam, so production AddComponent<ScanNodeProperties>() returns a FixtureScanNode); sentinel
// values on every ScanNodeProperties attached here (maxRange 99, minRange 99, no line of sight, nodeType 7,
// creatureScanID 5), so a field production does not write fails; the DawnLib registration skips; stand-in
// visuals for the slag ingot and the stun baton in place of their bundles; and, on the reconfiguration rows,
// the pre-seeded node (sentinels, layer 0) with its trigger collider. Every static a row writes (the baton
// and ingot registries, their asset caches, the logs) is snapshotted first and restored after the group, and
// only objects created during the group are destroyed. Every range, line of sight, node type, creature id and
// layer asserted is production's write.
public static class ScanNodePolicyChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Co = "Y4NGZCompany.";
    // Vanilla nodeType values: point of interest, danger, scrap.
    private const int PointOfInterest = 0, Danger = 1, Scrap = 2;
    private static readonly Dictionary<Type, Type> Attachable = new Dictionary<Type, Type>
    {
        { typeof(ScanNodeProperties), typeof(FixtureScanNode) },
        { typeof(PhysicsProp), typeof(WasteFixturePhysicsProp) },
        { typeof(Shovel), typeof(ScanFixtureShovel) },
        { typeof(EnemyAICollisionDetect), typeof(FixtureCollision) },
    };
    private static readonly List<string> Failures = new List<string>();
    private static GameObject _holder;
    private static int _rows;

    private static void AttachableComponent(ref Type __0)
    {
        if (__0 != null && Attachable.TryGetValue(__0, out Type attachable))
            __0 = attachable;
    }

    private static void SentinelScanNode(Component __result)
    {
        if (__result is FixtureScanNode node)
            Sentinel(node);
    }

    private static bool Skip() => false;

    // Production's BepInEx warnings reach the Unity log, so a producer that bails out says why.
    private static void Relay(object[] __args) => Debug.Log("[ScanNodes log " + __args[0] + "] " + __args[1]);

    private static void Sentinel(ScanNodeProperties node)
    {
        node.maxRange = 99;
        node.minRange = 99;
        node.requiresLineOfSight = false;
        node.nodeType = 7;
        node.creatureScanID = 5;
    }

    public static int Run(Assembly company, Assembly cctv)
    {
        if (cctv == null)
            throw new ArgumentException("-Check ScanNodes needs -cctvAssembly with the candidate LethalCCTV.dll (RunNative.ps1 -CctvAssembly); it never loads a deployed profile copy.");
        string cctvCopy = Path.GetFullPath(Path.Combine(Application.dataPath, "../fixture/LethalCCTV.dll"));
        if (!string.Equals(Path.GetFullPath(cctv.Location), cctvCopy, StringComparison.OrdinalIgnoreCase))
            throw new Exception("ScanNodes: LethalCCTV loaded from " + cctv.Location + ", not the candidate's fixture copy " + cctvCopy);
        Debug.Log("ScanNodes inputs: company=" + company.Location + " cctv=" + cctv.Location + " <= " + BlacksiteHandoffChecks.CctvCandidate
            + " sha256=" + Sha(BlacksiteHandoffChecks.CctvCandidate) + " core=" + Assembly.Load("Y4NGZCore").Location);

        // The tags and layers the producers assign, as WasteDisposalChecks names them.
        var tags = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var list = tags.FindProperty("tags");
        foreach (string tag in new[] { "PhysicsProp", "InteractTrigger", "DoNotSet", "Enemy" })
        {
            if (Enumerable.Range(0, list.arraySize).Any(i => list.GetArrayElementAtIndex(i).stringValue == tag)) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = tag;
        }
        tags.FindProperty("layers").GetArrayElementAtIndex(6).stringValue = "Props";
        tags.FindProperty("layers").GetArrayElementAtIndex(22).stringValue = "ScanNode";
        tags.ApplyModifiedPropertiesWithoutUndo();

        Type T(Assembly source, string name) => source.GetType(Co + name, true);
        var harmony = new Harmony("y4ngz.scan-node-policy-fixture");
        var bepinex = Assembly.Load("BepInEx");
        var logSource = bepinex.GetType("BepInEx.Logging.ManualLogSource", true);
        var contracts = T(company, "Bootstrap.ContractsBootstrap");
        var bundy = T(company, "Bootstrap.BundyPlugin");
        FieldInfo contractsLog = AccessTools.Field(contracts, "Log"), bundyLog = AccessTools.Field(bundy, "Log");
        object savedContractsLog = contractsLog.GetValue(null), savedBundyLog = bundyLog.GetValue(null);
        var created = new List<UnityEngine.Object>();
        _holder = new GameObject("ScanNodePolicyFixture");
        _holder.SetActive(false);
        Failures.Clear();
        _rows = 0;
        var restore = new List<Action>();
        try
        {
            harmony.Patch(AccessTools.Method(typeof(GameObject), "AddComponent", new[] { typeof(Type) }),
                prefix: new HarmonyMethod(typeof(ScanNodePolicyChecks), nameof(AttachableComponent)),
                postfix: new HarmonyMethod(typeof(ScanNodePolicyChecks), nameof(SentinelScanNode)));
            var dawn = Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Core.Compat.DawnLibCompat", true);
            foreach (string method in new[] { "RegisterNetworkPrefab", "RegisterItem", "FixMixerGroups" })
                harmony.Patch(AccessTools.Method(dawn, method), prefix: new HarmonyMethod(typeof(ScanNodePolicyChecks), nameof(Skip)));
            harmony.Patch(logSource.GetMethods(Members).Single(m => m.Name == "Log" && m.GetParameters().Length == 2),
                postfix: new HarmonyMethod(typeof(ScanNodePolicyChecks), nameof(Relay)));
            if (savedContractsLog == null) contractsLog.SetValue(null, Activator.CreateInstance(logSource, "ScanNodes.Contracts"));
            if (savedBundyLog == null) bundyLog.SetValue(null, Activator.CreateInstance(logSource, "ScanNodes.Bundy"));

            // Bundy: the new-child branch, then an authored child on layer 0 the producer must move to the scan layer.
            var bundyScan = Method(bundy, "EnsureScanNode", typeof(GameObject), typeof(string), typeof(string));
            Row("Bundy (BundyPlugin.EnsureScanNode, new child)", 32, 1, Danger, () =>
            {
                var prefab = Parent("BundyChainsaw");
                bundyScan.Invoke(null, new object[] { prefab, "BUNDY", "fixture" });
                return Single(prefab);
            });
            Row("Bundy (BundyPlugin.EnsureScanNode, existing child on layer 0)", 32, 1, Danger, () =>
            {
                var prefab = Parent("BundyChainsawAuthored");
                var seeded = Seeded(prefab, "ScanNode", sphere: false);
                bundyScan.Invoke(null, new object[] { prefab, "BUNDY", "fixture" });
                return Same(Single(prefab), seeded);
            });
            // The shipped Stranger prefab keeps its Rigidbody on the root, so the scan node needs a body of its own.
            string strangerHeader = StaticString(bundy, "StrangerScanHeader"), strangerSub = StaticString(bundy, "StrangerScanSubText");
            Row("Bundy (authored child under root Rigidbody, The Stranger label)", 32, 1, Danger, () =>
            {
                var prefab = StrangerStandIn("BundyChainsawStranger", triggerBox: true);
                bundyScan.Invoke(null, new object[] { prefab, strangerHeader, strangerSub });
                return StrangerNode(prefab, strangerHeader, strangerSub);
            });
            Row("Bundy (authored child without a collider under root Rigidbody)", 32, 1, Danger, () =>
            {
                var prefab = StrangerStandIn("BundyChainsawStrangerBare", triggerBox: false);
                bundyScan.Invoke(null, new object[] { prefab, strangerHeader, strangerSub });
                return StrangerNode(prefab, strangerHeader, strangerSub);
            });

            Row("Pest lever (PestControlTrapAssembler.BuildLeverScanNode)", 20, 1, PointOfInterest, () =>
            {
                var host = Parent("PestTrapLever");
                Method(T(company, "Contracts.PestControl.PestControlTrapAssembler"), "BuildLeverScanNode", typeof(Transform)).Invoke(null, new object[] { host.transform });
                return Single(host);
            });
            Row("Drill prefab (BreachDrillItemRegistry.SetupScanNode)", 13, 1, PointOfInterest, () =>
            {
                var root = Parent("BreachDrillPrefab");
                Method(T(company, "Contracts.ShadowRaid.BreachDrillItemRegistry"), "SetupScanNode", typeof(GameObject), typeof(BoxCollider))
                    .Invoke(null, new object[] { root, Pickup(root) });
                return Single(root);
            });
            var drill = T(company, "Contracts.ShadowRaid.BreachDrillItem");
            Row("Drill runtime (BreachDrillItem.UpdateScanNode, sentinel node)", 13, 1, PointOfInterest, () =>
            {
                var host = Parent("BreachDrill");
                var item = host.AddComponent(drill);
                var seeded = Seeded(host, "ScanNode", sphere: false);
                Set(item, "_scanNode", seeded);
                Set(item, "_displayName", "SHADOW RAID DRILL");
                Set(item, "_scanNodeStaticsApplied", false);
                Method(drill, "UpdateScanNode").Invoke(item, null);
                return Same(Single(host), seeded);
            });
            Row("Hard drive (BreachHardDriveItemRegistry.SetupScanNode, scrapValue 200)", 13, 1, PointOfInterest, () =>
            {
                var root = Parent("BreachHardDrivePrefab");
                Method(T(company, "Contracts.ShadowRaid.BreachHardDriveItemRegistry"), "SetupScanNode", typeof(GameObject), typeof(BoxCollider))
                    .Invoke(null, new object[] { root, Pickup(root) });
                return Single(root);
            }, scrap: 200);
            var crate = T(company, "Contracts.ShadowRaid.ShadowRaidCargoCrate");
            Row("Military cache (ShadowRaidCargoCrate.BuildScanNode)", 20, 1, PointOfInterest, () =>
            {
                var host = Parent("ShadowRaidCargoCrate");
                Method(crate, "BuildScanNode").Invoke(host.AddComponent(crate), null);
                return Single(host);
            });
            Row("Survey beacon (SurveyBeaconItemRegistry.SetupScanNode)", 13, 1, PointOfInterest, () =>
            {
                var root = Parent("SurveyBeaconPrefab");
                Method(T(company, "Contracts.Survey.SurveyBeaconItemRegistry"), "SetupScanNode", typeof(GameObject), typeof(BoxCollider))
                    .Invoke(null, new object[] { root, Pickup(root) });
                return Single(root);
            });

            // The slag ingot node is built inline in EnsureRegistered; its bundle visual and icon are stand-ins.
            // A registered ingot returns early, so the registration is cleared and creation really runs.
            var ingotAssets = T(company, "Contracts.WasteDisposal.ContractSlagIngotAssets");
            var ingot = T(company, "Contracts.WasteDisposal.ContractSlagIngotItemRegistry");
            foreach (string field in new[] { "_attempted", "_visual", "_icon" }) restore.Add(Keep(ingotAssets, field));
            restore.Add(Keep(ingot, "_attempted"));
            restore.Add(KeepProperty(ingot, "Prefab"));
            restore.Add(KeepProperty(ingot, "ItemProperties"));
            Row("Slag ingot (ContractSlagIngotItemRegistry.EnsureRegistered, stand-in visual)", 13, 1, Scrap, () =>
            {
                var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.name = "SlagIngotStandInVisual";
                visual.transform.SetParent(_holder.transform, false);
                var icon = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.zero);
                created.Add(icon);
                StaticSet(ingotAssets, "_attempted", true);
                StaticSet(ingotAssets, "_visual", visual);
                StaticSet(ingotAssets, "_icon", icon);
                StaticSet(ingot, "_attempted", false);
                PropertySet(ingot, "Prefab", null);
                PropertySet(ingot, "ItemProperties", null);
                if (!(bool)Method(ingot, "EnsureRegistered").Invoke(null, null))
                    throw new Exception("EnsureRegistered returned false (see its logged error above)");
                var prefab = (GameObject)AccessTools.Property(ingot, "Prefab").GetValue(null);
                created.Add(prefab);
                created.Add((UnityEngine.Object)AccessTools.Property(ingot, "ItemProperties").GetValue(null));
                return Single(prefab);
            });
            Row("Incinerator (WasteDisposalIncineratorVisualAdapter.BuildScanNode)", 20, 1, PointOfInterest, () =>
            {
                var host = Parent("WasteDisposalIncinerator");
                Method(T(company, "Contracts.WasteDisposal.WasteDisposalIncineratorVisualAdapter"), "BuildScanNode", typeof(Transform), typeof(Transform))
                    .Invoke(null, new object[] { host.transform, null });
                return Single(host);
            });
            Row("Whistleblower (WhistleblowerEnemyRegistry.EnsureScanNode)", 32, 1, PointOfInterest, () =>
            {
                var prefab = Parent("Whistleblower");
                Method(T(company, "Contracts.Whistleblower.WhistleblowerEnemyRegistry"), "EnsureScanNode", typeof(GameObject)).Invoke(null, new object[] { prefab });
                return Single(prefab);
            });

            var loader = T(company, "Contracts._Shared.ContractAssetLoader");
            Row("Payload cart (ContractAssetLoader.PreparePayloadCartPrefab, stand-in prefab)", 20, 1, PointOfInterest, () =>
            {
                var prefab = Parent("PayloadCart");
                Method(loader, "PreparePayloadCartPrefab", typeof(GameObject)).Invoke(null, new object[] { prefab });
                return Single(prefab);
            });
            // The bundle prefab preparers run on a stand-in prefab; a preparer that throws fails its row.
            Row("Seraphim prefab (ContractAssetLoader.PrepareSeraphimPrefab, stand-in prefab)", 64, 1, Danger, () =>
            {
                var prefab = Parent("CultSeraphim");
                Method(loader, "PrepareSeraphimPrefab", typeof(GameObject)).Invoke(null, new object[] { prefab });
                return Single(prefab);
            });
            var cultistRole = T(company, "Escalations.Congregation.CultistRole");
            var prepareCultist = Method(loader, "PrepareCultistPrefab", typeof(GameObject), typeof(string), typeof(EnemyType), typeof(RuntimeAnimatorController), cultistRole);
            foreach (string cultist in new[] { "White", "Red", "Black" })
                Row("Cultist prefab " + cultist + " (ContractAssetLoader.PrepareCultistPrefab, stand-in prefab)", 32, 1, Danger, () =>
                {
                    var prefab = Parent("Cultist" + cultist);
                    prepareCultist.Invoke(null, new object[] { prefab, "Cultist" + cultist, null, null, Enum.Parse(cultistRole, cultist) });
                    return Single(prefab);
                });

            var seraphim = T(company, "Escalations.Congregation.SeraphimEnemyAI");
            var configureSeraphim = Method(seraphim, "ConfigureSeraphimScanNode", typeof(ScanNodeProperties), typeof(bool));
            foreach (bool preserveHeader in new[] { false, true })
                Row("Seraphim runtime (SeraphimEnemyAI.ConfigureSeraphimScanNode preserveHeader=" + Lower(preserveHeader) + ", sentinel node)", 64, 1, Danger, () =>
                {
                    var host = Parent("SeraphimRuntime");
                    var seeded = Seeded(host, "SeraphimScanNode", sphere: true);
                    configureSeraphim.Invoke(null, new object[] { seeded, preserveHeader });
                    return Same(Single(host), seeded);
                });
            var congregant = T(company, "Escalations.Congregation.CongregantAI");
            foreach (string cultist in new[] { "White", "Red", "Black" })
                Row("Cultist runtime " + cultist + " (CongregantAI.ConfigureScanNode, sentinel node)", 32, 1, Danger, () =>
                {
                    var host = Parent("CongregantRuntime" + cultist);
                    var ai = host.AddComponent(congregant);
                    ((Behaviour)ai).enabled = false;
                    Set(ai, "_role", Enum.Parse(cultistRole, cultist));
                    var seeded = Seeded(host, "CultistScanNode", sphere: false);
                    Method(congregant, "ConfigureScanNode", typeof(ScanNodeProperties)).Invoke(ai, new object[] { seeded });
                    return Same(Single(host), seeded);
                });
            Row("Side-objective fallback (SideObjectiveScanPins.CreateNode)", 20, 1, PointOfInterest, () =>
            {
                var subject = Parent("SideObjectiveSubject");
                Method(T(company, "Contracts._Shared.SideObjectiveScanPins"), "CreateNode", typeof(Transform), typeof(Vector3), typeof(string), typeof(string))
                    .Invoke(null, new object[] { subject.transform, new Vector3(0f, 1f, 0f), "SIDE OBJECTIVE", "fixture" });
                return Single(subject);
            });

            // The baton node is built inline in Register; the bundle visual is a stand-in in its asset cache.
            // Register returns early while a DroppedBaton exists, so it is cleared and creation really runs.
            var equipment = T(company, "Escalations.BlacksiteRetrieval.BlacksiteEquipmentAssets");
            var equipmentCache = (IDictionary)AccessTools.Field(equipment, "Assets").GetValue(null);
            var equipmentMissing = (ICollection<string>)AccessTools.Field(equipment, "Missing").GetValue(null);
            restore.Add(Keep(equipment, "_attempted"));
            restore.Add(Keep(equipment, "_bundle"));
            restore.Add(KeepProperty(equipment, "DroppedBaton"));
            restore.Add(KeepEntries(equipmentCache));
            restore.Add(KeepEntries(equipmentMissing));
            Row("Stun baton (BlacksiteEquipmentAssets.Register, stand-in visual)", 13, 1, Scrap, () =>
            {
                var visual = new GameObject("BlacksiteBatonStandInVisual");
                visual.transform.SetParent(_holder.transform, false);
                equipmentCache.Clear();
                equipmentCache["BlacksiteBaton_Visual"] = visual;
                equipmentMissing.Clear();
                StaticSet(equipment, "_attempted", true);
                StaticSet(equipment, "_bundle", null);
                PropertySet(equipment, "DroppedBaton", null);
                Method(equipment, "Register").Invoke(null, null);
                var baton = (GameObject)AccessTools.Property(equipment, "DroppedBaton").GetValue(null);
                if (baton == null) throw new Exception("Register built no DroppedBaton");
                created.Add(baton);
                var shovel = baton.GetComponent<Shovel>();
                if (shovel != null && shovel.itemProperties != null) created.Add(shovel.itemProperties);
                return Single(baton);
            });
            var soldier = T(company, "Escalations.BlacksiteRetrieval.BlacksiteSoldierAI");
            Row("Soldier (BlacksiteSoldierAI.EnsureScanNode)", 32, 1, Danger, () =>
            {
                var host = Parent("BlacksiteSoldier");
                var ai = host.AddComponent(soldier);
                ((Behaviour)ai).enabled = false;
                Method(soldier, "EnsureScanNode").Invoke(ai, null);
                return Single(host);
            });
            Row("Congregation loot (CongregationLoot.AddScanNode)", 13, 1, Scrap, () =>
            {
                var root = Parent("CongregationKnifeLoot");
                Method(T(company, "Escalations.Congregation.CongregationLoot"), "AddScanNode", typeof(Transform), typeof(BoxCollider), typeof(string))
                    .Invoke(null, new object[] { root.transform, Pickup(root), "Congregation knife" });
                return Single(root);
            });

            var camera = T(cctv, "Facility.Cameras.CCTVCamera");
            Row("CCTV camera (CCTVCamera.EnsureCameraScanNode)", 8, 0, PointOfInterest, () =>
            {
                var host = Parent("CCTVCamera");
                Method(camera, "EnsureCameraScanNode").Invoke(host.AddComponent(camera), null);
                return Single(host);
            });
            var stash = T(cctv, "Facility.Stash.CompanyStashController");
            Row("Company Stash (CompanyStashController.EnsureScanNodes)", 20, 1, PointOfInterest, () =>
            {
                var host = Parent("CompanyStash");
                Method(stash, "EnsureScanNodes").Invoke(host.AddComponent(stash), null);
                return Single(host);
            });
            Row("CCTV access button (CCTVAccessButton.BuildScanNode)", 8, 0, PointOfInterest, () =>
            {
                var clone = Parent("LethalCCTV_AccessButton");
                Method(T(cctv, "ShipSystems.Surveillance.CCTVAccessButton"), "BuildScanNode", typeof(GameObject)).Invoke(null, new object[] { clone });
                return Single(clone);
            });
            Row("Sticky note (CCTVStickyNoteItem.BuildScanNode)", 13, 1, PointOfInterest, () =>
            {
                var root = Parent("Y4NGZ_CCTV_StickyNote");
                Method(T(cctv, "ShipSystems.Surveillance.CCTVStickyNoteItem"), "BuildScanNode", typeof(GameObject), typeof(BoxCollider))
                    .Invoke(null, new object[] { root, Pickup(root) });
                return Single(root);
            });
            Row("Security Drone (SecurityDroneAssets.AddDroneScanNode, root Rigidbody, vanilla scan resolution)", 15, 1, Danger, () =>
            {
                var prefab = Parent("SecurityDrone");
                prefab.layer = 19;
                prefab.AddComponent<Rigidbody>().isKinematic = true;
                Method(T(cctv, "Facility.Security.Drone.SecurityDroneAssets"), "AddDroneScanNode", typeof(GameObject)).Invoke(null, new object[] { prefab });
                ScanNodeProperties node = Single(prefab);
                // First, so a node without its own Rigidbody fails on the resolution itself rather than on a structural proxy.
                RequireVanillaScanResolution(prefab, node);
                if (node.headerText != "Security Drone")
                    throw new Exception("the scan header is \"" + node.headerText + "\", expected \"Security Drone\"");
                return node;
            });
            Row("Drone Core (SecurityDroneAssets.AddDroneCoreScanNode, root Rigidbody, vanilla scan resolution)", 13, 1, Scrap, () =>
            {
                var prefab = Parent("SecurityDroneCore");
                prefab.layer = 6;
                prefab.AddComponent<Rigidbody>().isKinematic = true;
                Method(T(cctv, "Facility.Security.Drone.SecurityDroneAssets"), "AddDroneCoreScanNode", typeof(GameObject), typeof(Bounds))
                    .Invoke(null, new object[] { prefab, new Bounds(new Vector3(0f, .15f, 0f), Vector3.one * .3f) });
                ScanNodeProperties node = Single(prefab);
                // First, so a node without its own Rigidbody fails on the resolution itself rather than on a structural proxy.
                RequireVanillaScanResolution(prefab, node);
                if (node.headerText != "Drone Core")
                    throw new Exception("the scan header is \"" + node.headerText + "\", expected \"Drone Core\"");
                return node;
            });

            if (Failures.Count > 0)
                throw new Exception("ScanNodes: " + Failures.Count + " of " + _rows + " rows do not match the scan policy table: " + string.Join("; ", Failures));
            Debug.Log("PASS ScanNodes (#1702 S18): " + _rows + " rows, every scan node at its policy range, line of sight, node type, creature id -1, the ScanNode layer and a trigger collider");
            return _rows;
        }
        finally
        {
            harmony.UnpatchSelf();
            foreach (var item in created) if (item != null) UnityEngine.Object.DestroyImmediate(item);
            UnityEngine.Object.DestroyImmediate(_holder);
            for (int i = restore.Count - 1; i >= 0; i--) restore[i]();
            contractsLog.SetValue(null, savedContractsLog);
            bundyLog.SetValue(null, savedBundyLog);
        }
    }

    private static void Row(string label, int max, int min, int type, Func<ScanNodeProperties> build, int? scrap = null)
    {
        _rows++;
        int layer = LayerMask.NameToLayer("ScanNode");
        if (layer < 0) layer = 22;
        string line;
        try
        {
            ScanNodeProperties node = build();
            var colliders = node.GetComponents<Collider>().Where(c => c is BoxCollider || c is SphereCollider).ToArray();
            bool trigger = colliders.Any(c => c.enabled && c.isTrigger) && colliders.All(c => !c.enabled || c.isTrigger);
            bool pass = node.maxRange == max && node.minRange == min && node.requiresLineOfSight && node.nodeType == type
                && node.creatureScanID == -1 && node.gameObject.layer == layer && trigger && (scrap == null || node.scrapValue == scrap.Value);
            line = "SCANROW " + label + " max=" + node.maxRange + " min=" + node.minRange + " los=" + Lower(node.requiresLineOfSight)
                + " type=" + node.nodeType + " creature=" + node.creatureScanID + " layer=" + node.gameObject.layer + " trigger=" + Lower(trigger)
                + (scrap != null ? " scrap=" + node.scrapValue : "")
                + (pass ? " PASS" : " FAIL (expected max=" + max + " min=" + min + " los=true type=" + type + " creature=-1 layer=" + layer
                    + " trigger=true" + (scrap != null ? " scrap=" + scrap.Value : "") + ")");
            if (!pass) Failures.Add(label);
        }
        catch (Exception error)
        {
            line = "SCANROW " + label + " error=" + Describe(error) + " FAIL";
            Failures.Add(label);
        }
        Debug.Log(line);
    }

    private static GameObject Parent(string name)
    {
        var parent = new GameObject(name);
        parent.transform.SetParent(_holder.transform, false);
        return parent;
    }

    // The shipped Stranger prefab. The root (layer 19) carries a kinematic Rigidbody and a solid capsule; its
    // ScanNode child (layer 22, local 0,1.5,0) has a trigger box and no ScanNodeProperties, or no collider at all.
    private static GameObject StrangerStandIn(string name, bool triggerBox)
    {
        var root = Parent(name);
        root.layer = 19;
        var rootBody = root.AddComponent<Rigidbody>();
        rootBody.isKinematic = true;
        var capsule = root.AddComponent<CapsuleCollider>();
        capsule.isTrigger = false;
        capsule.center = new Vector3(0f, 1f, 0f);
        capsule.radius = .5f;
        capsule.height = 2f;
        var child = new GameObject("ScanNode");
        child.transform.SetParent(root.transform, false);
        child.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        child.layer = 22;
        if (triggerBox)
        {
            var box = child.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(.6f, .6f, .6f);
        }
        return root;
    }

    // The producer's own writes on a Stranger stand-in: the D4 label, no sub line, an active node that kept its place
    // under the root, and a Rigidbody of its own (the root's body would otherwise take every hit's transform).
    private static ScanNodeProperties StrangerNode(GameObject prefab, string header, string sub)
    {
        ScanNodeProperties node = Single(prefab);
        // First, so a node without its own Rigidbody fails on the resolution itself rather than on a structural proxy.
        RequireVanillaScanResolution(prefab, node);
        if (node.headerText != "The Stranger" || header != "The Stranger")
            throw new Exception("the scan header is \"" + node.headerText + "\" (constant \"" + header + "\"), expected \"The Stranger\"");
        if (!string.IsNullOrEmpty(node.subText) || !string.IsNullOrEmpty(sub))
            throw new Exception("the scan sub line is \"" + node.subText + "\" (constant \"" + sub + "\"), expected empty");
        if (!node.gameObject.activeSelf)
            throw new Exception("the ScanNode is inactive");
        if (node.transform.parent != prefab.transform || node.transform.localPosition != new Vector3(0f, 1.5f, 0f))
            throw new Exception("the ScanNode moved from local (0, 1.5, 0) under the prefab root");
        var body = node.GetComponent<Rigidbody>();
        if (body == null || !body.isKinematic || body.useGravity)
            throw new Exception("the ScanNode has no Rigidbody of its own that is kinematic without gravity"
                + (body != null ? " (isKinematic=" + Lower(body.isKinematic) + " useGravity=" + Lower(body.useGravity) + ")" : ""));
        return node;
    }

    // Vanilla HUDManager.AssignNewNodes: Physics.SphereCastNonAlloc(new Ray(cam + fwd * 20, fwd), 20, hits, 80, 1 << 22), then
    // hit.transform.gameObject.GetComponent<ScanNodeProperties>(). hit.transform is the attached Rigidbody's transform, so a
    // node under a Rigidbody root resolves to the root, which carries no ScanNodeProperties. The stand-in leaves the inactive
    // holder, far from every other fixture, for the cast and goes back after it.
    private static void RequireVanillaScanResolution(GameObject prefab, ScanNodeProperties node)
    {
        Transform root = prefab.transform, holder = root.parent;
        try
        {
            root.SetParent(null, false);
            root.position = new Vector3(3000f, 3000f, 3000f);
            prefab.SetActive(true);
            Physics.SyncTransforms();
            Vector3 forward = Vector3.forward, camera = node.transform.position - forward * 6f;
            var hits = new RaycastHit[13];
            int count = Physics.SphereCastNonAlloc(new Ray(camera + forward * 20f, forward), 20f, hits, 80f, 1 << 22);
            var resolved = new List<string>();
            for (int i = 0; i < count; i++)
            {
                Transform hit = hits[i].transform;
                var found = hit.GetComponent<ScanNodeProperties>();
                if (found == node) return;
                resolved.Add("'" + hit.name + "' (" + (hit == root ? "root" : hit == node.transform ? "node" : "other")
                    + ", " + (found != null ? "a different ScanNodeProperties" : "no ScanNodeProperties") + ")");
            }
            Collider nodeCollider = node.GetComponent<Collider>();
            throw new Exception("scan resolution: " + count + " hit(s); hit.transform -> "
                + (resolved.Count > 0 ? string.Join(", ", resolved) : "nothing")
                + "; node collider " + (nodeCollider == null ? "missing"
                    : "attachedRigidbody=" + (nodeCollider.attachedRigidbody != null ? "'" + nodeCollider.attachedRigidbody.name + "'" : "none")));
        }
        finally
        {
            prefab.SetActive(false);
            root.SetParent(holder, false);
        }
    }

    private static string StaticString(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        if (field == null) throw new MissingFieldException(type.Name, name);
        return (string)field.GetValue(null);
    }

    private static BoxCollider Pickup(GameObject root)
    {
        var pickup = root.AddComponent<BoxCollider>();
        pickup.center = new Vector3(0f, .3f, 0f);
        pickup.size = new Vector3(.4f, .5f, .6f);
        return pickup;
    }

    private static ScanNodeProperties Seeded(GameObject parent, string name, bool sphere)
    {
        var host = new GameObject(name);
        host.transform.SetParent(parent.transform, false);
        host.layer = 0;
        Collider collider = sphere ? (Collider)host.AddComponent<SphereCollider>() : host.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        var node = host.AddComponent<FixtureScanNode>();
        Sentinel(node);
        return node;
    }

    private static ScanNodeProperties Single(GameObject root)
    {
        var nodes = root.GetComponentsInChildren<ScanNodeProperties>(true);
        if (nodes.Length != 1)
            throw new Exception(root.name + " carries " + nodes.Length + " ScanNodeProperties after the producer ran (expected 1)");
        return nodes[0];
    }

    private static ScanNodeProperties Same(ScanNodeProperties found, ScanNodeProperties seeded)
    {
        if (found != seeded)
            throw new Exception("the producer replaced the pre-seeded node " + seeded.name + " instead of reconfiguring it");
        return found;
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        var method = AccessTools.Method(type, name, parameters);
        if (method == null)
            throw new MissingMethodException("the candidate has no " + type.Name + "." + name + "(" + string.Join(", ", parameters.Select(p => p.Name)) + ")");
        return method;
    }

    private static void Set(object target, string name, object value)
    {
        var field = AccessTools.Field(target.GetType(), name);
        if (field == null) throw new MissingFieldException(target.GetType().Name, name);
        field.SetValue(target, value);
    }

    private static void StaticSet(Type type, string name, object value)
    {
        var field = AccessTools.Field(type, name);
        if (field == null) throw new MissingFieldException(type.Name, name);
        field.SetValue(null, value);
    }

    private static void PropertySet(Type type, string name, object value)
    {
        var setter = AccessTools.PropertySetter(type, name);
        if (setter == null) throw new MissingMemberException(type.Name, name);
        setter.Invoke(null, new[] { value });
    }

    // A static's value now; the returned action writes it back.
    private static Action Keep(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        if (field == null) throw new MissingFieldException(type.Name, name);
        object saved = field.GetValue(null);
        return () => field.SetValue(null, saved);
    }

    private static Action KeepProperty(Type type, string name)
    {
        var property = AccessTools.Property(type, name);
        if (property == null) throw new MissingMemberException(type.Name, name);
        object saved = property.GetValue(null);
        return () => PropertySet(type, name, saved);
    }

    private static Action KeepEntries(IDictionary cache)
    {
        var saved = cache.Keys.Cast<object>().Select(key => new DictionaryEntry(key, cache[key])).ToList();
        return () =>
        {
            cache.Clear();
            foreach (var entry in saved) cache[entry.Key] = entry.Value;
        };
    }

    private static Action KeepEntries(ICollection<string> names)
    {
        var saved = names.ToList();
        return () =>
        {
            names.Clear();
            foreach (string name in saved) names.Add(name);
        };
    }

    private static string Lower(bool value) => value ? "true" : "false";

    private static string Describe(Exception error)
    {
        while (error is TargetInvocationException && error.InnerException != null)
            error = error.InnerException;
        string frame = (error.StackTrace ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        return error.GetType().Name + ": " + error.Message + (frame != null ? " @ " + frame : "");
    }

    private static string Sha(string path)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
    }
}
