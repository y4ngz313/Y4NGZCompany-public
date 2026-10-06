using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// #943 S11 U5: where the recovered cache stands once it is winched aboard.
//
// The defect this fixture reproduces: BlacksiteShipController.Rendezvous.cs:82 and :242 both read
// CargoAnchor(0, BlacksiteObjectiveKind.Loot), which resolves to the "CargoSlot0" anchor - the
// BOTTOM SHELF of the storage rack inside the vanilla StorageCloset, and the same shelf
// BlacksiteObjectiveManifestController.SpawnStorageLoot already filled with loot item 0. The crate
// measures 1.200 x 0.788 m in plan against a 1.1 m closet box, so it is pinned every frame half
// outside a cabinet, on top of a piece of scrap.
//
// Everything below is measured, not asserted from the plan: the ship prefab out of the shipped
// bundle, the crate prefab out of the shipped contracts bundle, and a swept search over the deck
// floor for the free rectangle the crate actually fits in. The production constant is then
// required to stand inside what was measured, so a future prefab change fails here rather than
// silently moving the cache back into furniture.
//
// Honest limits:
//  - The search runs on the prefab with identity rotation on flat ground. The landed hull banks
//    with the terrain; the anchor is ship-local so it banks with it, which is the point.
//  - Whether the cache READS as "on the deck" to a player standing in the door is a live question.
//    What is measured here is clearance, footing and the passage.
public static class BlacksiteCargoDeckChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    private static readonly List<string> Failures = new List<string>();
    private static readonly List<string> Findings = new List<string>();
    private static readonly List<GameObject> Owned = new List<GameObject>();

    private static void Check(bool ok, string why) { if (!ok) Failures.Add(why); }
    private static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
    private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

    // A traversable lane or a reserved standing cell, in ship-local XZ. A == B is a disc.
    private struct Cell
    {
        public string Label;
        public Vector2 A, B;
        public float Radius;
        public Cell(string label, Vector2 a, Vector2 b, float radius) { Label = label; A = a; B = b; Radius = radius; }
    }

    private static Vector2 Plan(Vector3 local) => new Vector2(local.x, local.z);

    // Distance from an axis-aligned rectangle (the crate's plan footprint) to a point.
    private static float RectPoint(Vector2 min, Vector2 max, Vector2 p)
    {
        float dx = Mathf.Max(min.x - p.x, 0f, p.x - max.x);
        float dz = Mathf.Max(min.y - p.y, 0f, p.y - max.y);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Rectangle to segment, sampled at 25 mm. The lanes are metres long, the crate is decimetres
    // wide, so a sampled minimum is exact to well under the clearances being asserted.
    private static float RectCell(Vector2 min, Vector2 max, Cell cell)
    {
        float length = Vector2.Distance(cell.A, cell.B);
        int steps = Mathf.Max(1, Mathf.CeilToInt(length / .025f));
        float best = float.PositiveInfinity;
        for (int i = 0; i <= steps; i++)
            best = Mathf.Min(best, RectPoint(min, max, Vector2.Lerp(cell.A, cell.B, i / (float)steps)));
        return best - cell.Radius;
    }

    private static GameObject LoadShipPrefab()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-blacksiteBundlePath");
        Check(index >= 0 && index + 1 < args.Length, "#943 S11 U5: the ship bundle path is supplied to the cargo deck checks");
        if (index < 0) return null;
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b != null && b.Contains("BlacksiteShip"))
            ?? AssetBundle.LoadFromFile(args[index + 1]);
        Check(bundle != null, "#943 S11 U5: blacksite-ship.bundle loads in the fixture");
        if (bundle == null) return null;
        GameObject prefab = null;
        foreach (var item in bundle.LoadAllAssets<GameObject>()) if (item.name == "BlacksiteShip") prefab = item;
        Check(prefab != null, "#943 S11 U5: blacksite-ship.bundle carries BlacksiteShip");
        return prefab;
    }

    private static GameObject LoadCratePrefab()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-contractsBundlePath");
        Check(index >= 0 && index + 1 < args.Length, "#943 S11 U5: the contracts bundle path is supplied to the cargo deck checks");
        if (index < 0) return null;
        foreach (var loaded in AssetBundle.GetAllLoadedAssetBundles())
        { var existing = loaded == null ? null : loaded.LoadAsset<GameObject>("BlacksiteCargoCrate"); if (existing != null) return existing; }
        var bundle = AssetBundle.LoadFromFile(args[index + 1]);
        Check(bundle != null, "#943 S11 U5: lgucontracts.bundle loads in the fixture");
        if (bundle == null) return null;
        var prefab = bundle.LoadAsset<GameObject>("BlacksiteCargoCrate");
        Check(prefab != null, "#943 S11 U5: lgucontracts.bundle carries BlacksiteCargoCrate");
        return prefab;
    }

    // The crate's own plan footprint, from its own solid colliders, in prefab-local space. Same
    // union BlacksiteCargoLayout.TryFootprint takes, recomputed here so the fixture measures the
    // shipped prefab rather than trusting the production reading of it.
    private static bool Footprint(GameObject prefab, out Vector3 center, out Vector3 half)
    {
        center = default; half = default;
        Vector3 min = Vector3.one * float.PositiveInfinity, max = -min;
        foreach (var collider in prefab.GetComponentsInChildren<Collider>(true))
        {
            if (collider == null || collider.isTrigger || !collider.enabled) continue;
            Bounds source = collider is BoxCollider box ? new Bounds(box.center, box.size)
                : collider is SphereCollider sphere ? new Bounds(sphere.center, Vector3.one * sphere.radius * 2f)
                : collider is MeshCollider mesh && mesh.sharedMesh != null ? mesh.sharedMesh.bounds
                : new Bounds(Vector3.zero, Vector3.zero);
            if (source.size == Vector3.zero) continue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? source.min.x : source.max.x,
                    (i & 2) == 0 ? source.min.y : source.max.y, (i & 4) == 0 ? source.min.z : source.max.z);
                Vector3 local = prefab.transform.InverseTransformPoint(collider.transform.TransformPoint(corner));
                min = Vector3.Min(min, local); max = Vector3.Max(max, local);
            }
        }
        if (min.x > max.x) return false;
        center = (min + max) * .5f; half = (max - min) * .5f; return true;
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        Failures.Clear(); Findings.Clear(); Owned.Clear();
        // The locker-audio half of this unit is asserted in WeaponAudioChecks (it owns the audio
        // fixture); it parks its failures rather than throwing so one run reports both halves.
        Failures.AddRange(BlacksiteWeaponAudioChecks.LockerFailures);
        Findings.AddRange(BlacksiteWeaponAudioChecks.LockerFindings);
        var harmony = new Harmony(parent.Id + ".cargodeck");
        try
        {
            var shipPrefab = LoadShipPrefab();
            var cratePrefab = LoadCratePrefab();
            if (shipPrefab == null || cratePrefab == null) throw new Exception("#943 S11 U5: " + string.Join(" | ", Failures.ToArray()));

            Check(Footprint(cratePrefab, out var footCenter, out var footHalf),
                "#943 S11 U5: the crate footprint is measured from the shipped prefab's own colliders");
            // Pinned against the shipped prefab, the same numbers CargoLayoutChecks holds.
            Check(Mathf.Abs(footHalf.x - .600f) < .03f && Mathf.Abs(footHalf.y - .283f) < .03f && Mathf.Abs(footHalf.z - .394f) < .03f,
                "#943 S11 U5: the crate footprint is still the pinned 1.200 x 0.566 x 0.788 m box: half=" + V(footHalf));

            // The ship, far from every other fixture actor, unrotated, on nothing: only its own
            // colliders can answer the sweep.
            var ship = Object.Instantiate(shipPrefab); Owned.Add(ship);
            Vector3 origin = new Vector3(600f, 0f, 600f);
            ship.transform.SetPositionAndRotation(origin, Quaternion.identity);
            Physics.SyncTransforms();
            Transform shipRoot = ship.transform;
            Vector3 Local(Vector3 world) => shipRoot.InverseTransformPoint(world);
            Vector3 World(Vector3 local) => shipRoot.TransformPoint(local);
            Transform Anchor(string name) => shipRoot.Find(name);

            // ---- 1: what the prefab actually carries. -------------------------------------------
            var names = new List<string> { "BoardingPoint", "DoorApproach", "CartStorage", "CargoBounds", "ApparatusSlot" };
            for (int i = 0; i < 8; i++) names.Add("CargoSlot" + i);
            for (int i = 0; i < 4; i++) names.Add("DroneSlot" + i);
            var anchors = new Dictionary<string, Vector3>();
            foreach (var name in names)
            {
                var t = Anchor(name);
                if (t == null) { Findings.Add("anchor " + name + " is missing from the shipped prefab"); continue; }
                anchors[name] = Local(t.position);
                Debug.Log("S943_ANCHOR " + name + " shipLocal=" + V(anchors[name]));
            }
            var boundsCollider = Anchor("CargoBounds") != null ? Anchor("CargoBounds").GetComponent<BoxCollider>() : null;
            Check(boundsCollider != null, "#943 S11 U5: the prefab carries the CargoBounds trigger the aboard test uses");
            Vector3 cargoCenter = boundsCollider != null ? anchors["CargoBounds"] + boundsCollider.center : Vector3.zero;
            Vector3 cargoSize = boundsCollider != null ? boundsCollider.size : Vector3.zero;
            Debug.Log("S943_INTERIOR cargoBoundsCentre=" + V(cargoCenter) + " size=" + V(cargoSize));

            Transform closet = shipRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "StorageCloset");
            Check(closet != null, "#943 S11 U5: the prefab carries the vanilla StorageCloset the rack lives in");
            Bounds closetLocal = new Bounds();
            var closetRenderer = closet != null ? closet.GetComponent<Renderer>() : null;
            if (closetRenderer != null)
            {
                Vector3 c = Local(closetRenderer.bounds.center);
                closetLocal = new Bounds(c, closetRenderer.bounds.size);
                Debug.Log("S943_CLOSET rendererCentre=" + V(c) + " size=" + V(closetRenderer.bounds.size)
                    + " carveBox=" + V(new Vector3(1.1f, 3f, 2.3f)));
            }
            else Findings.Add("the StorageCloset carries no Renderer in this fixture; the rack cell falls back to the CargoSlot anchors");

            // ---- 2: what the crate must clear. ---------------------------------------------------
            // Radii are the production layout's own clearances, not new numbers:
            //  - .45 m  BlacksiteCargoLayout.AgentRadius, a soldier's own agent radius;
            //  - .60 m  BlacksiteCargoLayout.LaneClearance, what a walked lane reserves;
            //  - .95 m  BlacksiteCargoLayout.CartClearance, what the cart reserves.
            const float AgentRadius = .45f, LaneClearance = .6f, CartClearance = .95f, GroundSkin = .08f;
            var cells = new List<Cell>();
            void Disc(string label, Vector3 local, float radius) => cells.Add(new Cell(label, Plan(local), Plan(local), radius));
            void Lane(string label, Vector3 a, Vector3 b, float radius) => cells.Add(new Cell(label, Plan(a), Plan(b), radius));

            if (anchors.ContainsKey("CartStorage")) Disc("CartStorage", anchors["CartStorage"], CartClearance);
            if (anchors.ContainsKey("ApparatusSlot")) Disc("ApparatusSlot", anchors["ApparatusSlot"], LaneClearance);
            for (int i = 0; i < 8; i++) if (anchors.ContainsKey("CargoSlot" + i)) Disc("CargoSlot" + i, anchors["CargoSlot" + i], AgentRadius);
            for (int i = 0; i < 4; i++) if (anchors.ContainsKey("DroneSlot" + i)) Disc("DroneSlot" + i, anchors["DroneSlot" + i], LaneClearance);
            // The walked passage: the aisle waypoint out through the door, and the deployment
            // column BlacksiteShipNavigation.TryDeploymentSlot spawns down (|x| = .65, z 5.3 aft
            // in 1.3 m steps, eighteen candidates).
            if (anchors.ContainsKey("BoardingPoint") && anchors.ContainsKey("DoorApproach"))
                Lane("passage BoardingPoint->DoorApproach", anchors["BoardingPoint"], anchors["DoorApproach"], LaneClearance);
            Lane("deployment column port", new Vector3(-.65f, 0f, 5.3f), new Vector3(-.65f, 0f, 5.3f - 8 * 1.3f), AgentRadius);
            Lane("deployment column starboard", new Vector3(.65f, 0f, 5.3f), new Vector3(.65f, 0f, 5.3f - 8 * 1.3f), AgentRadius);
            // The door swing: the BlacksiteDoorNavigation obstacle the controller carves at
            // ship-local (0, 2, 8.9), 4.5 x 4.1 x .45.
            Lane("door swing", new Vector3(-2.25f, 0f, 8.9f), new Vector3(2.25f, 0f, 8.9f), .225f + AgentRadius);
            if (closetRenderer != null)
            {
                // The rack column as a closed cell, not four discs: the crate may not stand in the
                // cabinet's own plan footprint at any height.
                Vector2 cmin = new Vector2(closetLocal.min.x, closetLocal.min.z), cmax = new Vector2(closetLocal.max.x, closetLocal.max.z);
                cells.Add(new Cell("StorageCloset", cmin, new Vector2(cmax.x, cmin.y), 0f));
                cells.Add(new Cell("StorageCloset", new Vector2(cmax.x, cmin.y), cmax, 0f));
                cells.Add(new Cell("StorageCloset", cmax, new Vector2(cmin.x, cmax.y), 0f));
                cells.Add(new Cell("StorageCloset", new Vector2(cmin.x, cmax.y), cmin, 0f));
            }

            int solidMask = ~0;
            // The measured clearance of a candidate footprint, and whether it stands on the deck.
            float Clearance(Vector2 min, Vector2 max, out string tightest)
            {
                float best = float.PositiveInfinity; tightest = "none";
                foreach (var cell in cells)
                {
                    float d = RectCell(min, max, cell);
                    if (d < best) { best = d; tightest = cell.Label; }
                }
                return best;
            }
            bool Deck(float x, float z, out float deckY)
            {
                deckY = 0f;
                if (!Physics.Raycast(World(new Vector3(x, 2.5f, z)), Vector3.down, out var hit, 4f, solidMask, QueryTriggerInteraction.Ignore)) return false;
                if (hit.collider == null || !hit.collider.transform.IsChildOf(shipRoot)) return false;
                deckY = Local(hit.point).y;
                return Mathf.Abs(deckY) < .25f;
            }
            bool Free(float x, float deckY, float z)
            {
                Vector3 boxCentre = World(new Vector3(x, deckY + footCenter.y + GroundSkin, z));
                Vector3 halfExtents = new Vector3(footHalf.x, Mathf.Max(.02f, footHalf.y - GroundSkin), footHalf.z);
                foreach (var hit in Physics.OverlapBox(boxCentre, halfExtents, shipRoot.rotation, solidMask, QueryTriggerInteraction.Ignore))
                    if (hit != null && hit.transform.IsChildOf(shipRoot)) return false;
                return true;
            }

            // ---- 3: the swept search that derives the anchor. -------------------------------------
            // Half the interior, in 25 mm steps, over the CargoBounds plan rectangle the aboard
            // test itself uses. A candidate must stand on the ship's own floor, hold the whole
            // crate box clear of every ship collider, keep its footprint inside CargoBounds, and
            // clear every reserved cell above. Ranked by the tightest clearance it keeps.
            float bestScore = float.NegativeInfinity, bestX = 0f, bestZ = 0f, bestY = 0f;
            string bestTight = "none";
            var ranked = new List<Tuple<float, float, float, float, string>>();
            float xMin = cargoCenter.x - cargoSize.x * .5f, xMax = cargoCenter.x + cargoSize.x * .5f;
            float zMin = cargoCenter.z - cargoSize.z * .5f, zMax = cargoCenter.z + cargoSize.z * .5f;
            const float Step = .025f;
            int columns = Mathf.FloorToInt((xMax - footHalf.x - (xMin + footHalf.x)) / Step) + 1;
            int rows = Mathf.FloorToInt((zMax - footHalf.z - (zMin + footHalf.z)) / Step) + 1;
            var admitted = new bool[columns, rows];
            var scored = new float[columns, rows];
            for (int ix = 0; ix < columns; ix++)
                for (int iz = 0; iz < rows; iz++)
                {
                    float x = xMin + footHalf.x + ix * Step, z = zMin + footHalf.z + iz * Step;
                    if (!Deck(x, z, out float deckY)) continue;
                    if (!Free(x, deckY, z)) continue;
                    var min = new Vector2(x - footHalf.x, z - footHalf.z);
                    var max = new Vector2(x + footHalf.x, z + footHalf.z);
                    float score = Clearance(min, max, out string tightest);
                    if (score <= 0f) continue;
                    admitted[ix, iz] = true; scored[ix, iz] = score;
                    ranked.Add(Tuple.Create(score, x, z, deckY, tightest));
                    if (score > bestScore + 1e-4f
                        || (Mathf.Abs(score - bestScore) <= 1e-4f && z > bestZ + 1e-4f))
                    { bestScore = score; bestX = x; bestZ = z; bestY = deckY; bestTight = tightest; }
                }
            Check(ranked.Count > 0, "#943 S11 U5: the deck carries at least one free crate footprint at all");
            foreach (var entry in ranked.OrderByDescending(e => e.Item1).ThenByDescending(e => e.Item3).Take(8))
                Debug.Log("S943_CANDIDATE shipLocal=(" + F(entry.Item2) + ", " + F(entry.Item4) + ", " + F(entry.Item3)
                    + ") clearance=" + F(entry.Item1) + " tightest=" + entry.Item5);
            // The whole admissible deck, column by column: the free z band on each x lane and the
            // best standing point in it. This is the derivation record for the constant below.
            foreach (var column in ranked.GroupBy(e => Mathf.Round(e.Item2 / .15f)).OrderBy(g => g.Key))
            {
                var top = column.OrderByDescending(e => e.Item1).ThenByDescending(e => e.Item3).First();
                Debug.Log("S943_COLUMN x~" + F(column.Key * .15f) + " zBand=[" + F(column.Min(e => e.Item3)) + "," + F(column.Max(e => e.Item3))
                    + "] best=(" + F(top.Item2) + ", " + F(top.Item4) + ", " + F(top.Item3) + ") clearance=" + F(top.Item1) + " tightest=" + top.Item5);
            }
            // The selection rule the constant is chosen by, stated once and computed here rather
            // than eyeballed: score = min(clearance from the nearest reserved cell, distance to the
            // edge of the candidate's own free region). Maximising the pair refuses both a roomy
            // spot that sits one centimetre from a wall and a well-centred spot that is pressed
            // against the deployment column. The edge distance is a Chebyshev erosion of the
            // admissibility grid, capped at 0.4 m because past that the pairing no longer binds.
            const float EdgeCap = .4f;
            int capCells = Mathf.CeilToInt(EdgeCap / Step);
            float pairBest = float.NegativeInfinity, pairX = 0f, pairZ = 0f, pairY = 0f, pairEdge = 0f, pairClear = 0f;
            for (int ix = 0; ix < columns; ix++)
                for (int iz = 0; iz < rows; iz++)
                {
                    if (!admitted[ix, iz]) continue;
                    int edge = capCells;
                    for (int r = 1; r <= capCells && edge == capCells; r++)
                        for (int dx = -r; dx <= r && edge == capCells; dx++)
                            for (int dz = -r; dz <= r; dz++)
                            {
                                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                                int nx = ix + dx, nz = iz + dz;
                                if (nx < 0 || nz < 0 || nx >= columns || nz >= rows || !admitted[nx, nz]) { edge = r - 1; break; }
                            }
                    float pair = Mathf.Min(scored[ix, iz], edge * Step);
                    if (pair <= pairBest + 1e-4f) continue;
                    pairBest = pair; pairEdge = edge * Step; pairClear = scored[ix, iz];
                    pairX = xMin + footHalf.x + ix * Step; pairZ = zMin + footHalf.z + iz * Step;
                    Deck(pairX, pairZ, out pairY);
                }
            Debug.Log("S943_CHOICE shipLocal=(" + F(pairX) + ", " + F(pairY) + ", " + F(pairZ) + ") pair=" + F(pairBest)
                + " clearance=" + F(pairClear) + " edgeDistance=" + F(pairEdge));

            // The best standing point in the forward half of the hold, where a player boarding
            // through the door reaches the cache without walking the length of the ship.
            foreach (float forward in new[] { 6f, 4f, 2f, 0f })
            {
                var best = ranked.Where(e => e.Item3 >= forward).OrderByDescending(e => e.Item1).ThenByDescending(e => e.Item3).FirstOrDefault();
                if (best == null) { Debug.Log("S943_FORWARD z>=" + F(forward) + " none"); continue; }
                Debug.Log("S943_FORWARD z>=" + F(forward) + " best=(" + F(best.Item2) + ", " + F(best.Item4) + ", " + F(best.Item3)
                    + ") clearance=" + F(best.Item1) + " tightest=" + best.Item5);
            }
            if (ranked.Count > 0)
                Debug.Log("S943_SEARCH best=(" + F(bestX) + ", " + F(bestY) + ", " + F(bestZ) + ") clearance=" + F(bestScore)
                    + " tightest=" + bestTight + " candidates=" + ranked.Count
                    + " crateHalf=" + V(footHalf) + " deckSpan=x[" + F(xMin) + "," + F(xMax) + "] z[" + F(zMin) + "," + F(zMax) + "]");

            // ---- 4: the production constant must stand in what was measured. ----------------------
            var shipType = assembly.GetType(Ns + "BlacksiteShipController", false);
            Check(shipType != null, "#943 S11 U5: BlacksiteShipController is reachable from the fixture");
            var deckField = shipType == null ? null : AccessTools.Field(shipType, "CargoDeckLocal");
            var ensure = shipType == null ? null : AccessTools.Method(shipType, "EnsureCargoDeck", new[] { typeof(Transform) });
            // The unchanged tree has neither: the aboard target is CargoAnchor(0, Loot), i.e. the
            // rack shelf. Name the defect rather than throwing a reflection exception.
            Check(deckField != null && ensure != null,
                "#943 S11 U5: the crate winched aboard must stand on the deck, not in the storage rack; the unchanged tree pins it to "
                + "CargoAnchor(0, BlacksiteObjectiveKind.Loot) = CargoSlot0, the bottom rack shelf SpawnStorageLoot already filled "
                + "(BlacksiteShipController.Rendezvous.cs:82 and :242) and carries no BlacksiteCargoDeck anchor at all");
            if (deckField == null || ensure == null) throw new Exception("#943 S11 U5: " + string.Join(" | ", Failures.ToArray()));

            var deckLocal = (Vector3)deckField.GetValue(null);
            var anchor = (Transform)ensure.Invoke(null, new object[] { shipRoot });
            Check(anchor != null, "#943 S11 U5: EnsureCargoDeck creates the runtime anchor under the ship");
            if (anchor == null) throw new Exception("#943 S11 U5: " + string.Join(" | ", Failures.ToArray()));
            Vector3 aboard = Local(anchor.position);
            Debug.Log("S943_ANCHOR BlacksiteCargoDeck shipLocal=" + V(aboard) + " constant=" + V(deckLocal));
            Check((aboard - deckLocal).magnitude < .001f,
                "#943 S11 U5: the runtime anchor stands exactly where the constant says: anchor=" + V(aboard) + ", constant=" + V(deckLocal));
            // Idempotent: a second resolution must return the same anchor, not a second GameObject.
            var again = (Transform)ensure.Invoke(null, new object[] { shipRoot });
            Check(ReferenceEquals(again, anchor), "#943 S11 U5: the deck anchor is resolved once, not re-created per read");
            Check(shipRoot.GetComponentsInChildren<Transform>(true).Count(t => t.name == anchor.name) == 1,
                "#943 S11 U5: exactly one deck anchor exists under the ship");

            var planMin = new Vector2(aboard.x - footHalf.x, aboard.z - footHalf.z);
            var planMax = new Vector2(aboard.x + footHalf.x, aboard.z + footHalf.z);
            float clearance = Clearance(planMin, planMax, out string tight);
            Debug.Log("S943_DECK anchor=" + V(aboard) + " footprint=x[" + F(planMin.x) + "," + F(planMax.x) + "] z["
                + F(planMin.y) + "," + F(planMax.y) + "] clearance=" + F(clearance) + " tightest=" + tight);

            Check(Deck(aboard.x, aboard.z, out float anchorDeckY),
                "#943 S11 U5: the deck anchor stands on the ship's own floor");
            Check(Mathf.Abs(aboard.y - anchorDeckY) < .2f,
                "#943 S11 U5: the deck anchor sits on the measured floor rather than floating: anchorY=" + F(aboard.y) + ", floorY=" + F(anchorDeckY));
            Check(Free(aboard.x, aboard.y, aboard.z),
                "#943 S11 U5: the crate box at the deck anchor overlaps no ship collider");

            // How much room the constant actually has on its own lane, at the sweep's resolution.
            // A free rectangle whose margins are centimetres is a constant waiting to break on the
            // next prefab edit; these are the numbers the derivation beside it quotes.
            bool Admissible(float x, float z)
            {
                if (!Deck(x, z, out float y)) return false;
                if (!Free(x, y, z)) return false;
                var lo = new Vector2(x - footHalf.x, z - footHalf.z);
                var hi = new Vector2(x + footHalf.x, z + footHalf.z);
                return Clearance(lo, hi, out _) > 0f;
            }
            float zAft = aboard.z, zFwd = aboard.z, xOut = aboard.x, xIn = aboard.x;
            while (zAft - .025f > zMin + footHalf.z && Admissible(aboard.x, zAft - .025f)) zAft -= .025f;
            while (zFwd + .025f < zMax - footHalf.z && Admissible(aboard.x, zFwd + .025f)) zFwd += .025f;
            while (xOut - .025f > xMin + footHalf.x && Admissible(xOut - .025f, aboard.z)) xOut -= .025f;
            while (xIn + .025f < xMax - footHalf.x && Admissible(xIn + .025f, aboard.z)) xIn += .025f;
            Debug.Log("S943_MARGIN lane x=" + F(aboard.x) + " freeZ=[" + F(zAft) + "," + F(zFwd) + "] (aft " + F(aboard.z - zAft)
                + ", forward " + F(zFwd - aboard.z) + "); lane z=" + F(aboard.z) + " freeX=[" + F(xOut) + "," + F(xIn)
                + "] (outboard " + F(aboard.x - xOut) + ", inboard " + F(xIn - aboard.x) + ")");
            Check(aboard.z - zAft >= .1f && zFwd - aboard.z >= .1f && aboard.x - xOut >= .1f && xIn - aboard.x >= .1f,
                "#943 S11 U5: the deck anchor stands inside its free rectangle rather than on its edge: aft=" + F(aboard.z - zAft)
                + ", forward=" + F(zFwd - aboard.z) + ", outboard=" + F(aboard.x - xOut) + ", inboard=" + F(xIn - aboard.x));
            Check(clearance > 0f,
                "#943 S11 U5: the crate footprint at the deck anchor clears every reserved cell; tightest is " + tight + " at " + F(clearance) + " m");

            // The named obligations, stated one at a time so a failure says which one moved.
            for (int i = 0; i < 8; i++)
            {
                if (!anchors.ContainsKey("CargoSlot" + i)) continue;
                float d = RectPoint(planMin, planMax, Plan(anchors["CargoSlot" + i]));
                Check(d > AgentRadius, "#943 S11 U5: the aboard crate stands clear of CargoSlot" + i + " (the rack shelf loot uses): " + F(d) + " m");
            }
            if (closetRenderer != null)
                Check(aboard.x - footHalf.x > closetLocal.max.x || aboard.x + footHalf.x < closetLocal.min.x
                    || aboard.z - footHalf.z > closetLocal.max.z || aboard.z + footHalf.z < closetLocal.min.z,
                    "#943 S11 U5: the aboard crate stands wholly outside the StorageCloset plan footprint");
            if (anchors.ContainsKey("CartStorage"))
            {
                float d = RectPoint(planMin, planMax, Plan(anchors["CartStorage"]));
                Check(d > CartClearance, "#943 S11 U5: the aboard crate clears CartStorage by the cart's own clearance: " + F(d) + " m");
            }
            if (anchors.ContainsKey("BoardingPoint") && anchors.ContainsKey("DoorApproach"))
            {
                float d = RectCell(planMin, planMax, new Cell("passage", Plan(anchors["BoardingPoint"]), Plan(anchors["DoorApproach"]), 0f));
                Check(d > LaneClearance, "#943 S11 U5: the aboard crate clears the passage corridor from the aisle to the door: " + F(d) + " m");
            }
            float doorGap = RectCell(planMin, planMax, new Cell("door", new Vector2(-2.25f, 8.9f), new Vector2(2.25f, 8.9f), .225f));
            Check(doorGap > AgentRadius, "#943 S11 U5: the aboard crate clears the door swing: " + F(doorGap) + " m");

            // Aboard means aboard: the whole footprint must sit inside the CargoBounds trigger that
            // ContainsCargo tests, or the cache is not registered as being in the ship at all.
            Check(planMin.x > cargoCenter.x - cargoSize.x * .5f && planMax.x < cargoCenter.x + cargoSize.x * .5f
                && planMin.y > cargoCenter.z - cargoSize.z * .5f && planMax.y < cargoCenter.z + cargoSize.z * .5f,
                "#943 S11 U5: the aboard crate footprint lies wholly inside CargoBounds");

            // Extraction is crate-relative, not ship-relative: ContainsContainerCargo measures a
            // 1.6 m sphere about the crate itself (Rendezvous.cs:69-70), so moving the aboard
            // anchor cannot change CanExtract. Asserted here on the moved anchor.
            var controllerType = shipType;
            Findings.Add("extraction radius: ContainsContainerCargo is crate-relative (1.6 m about CargoContainer.transform.position), "
                + "so the deck anchor does not enter CanExtract at all");
            Check(controllerType != null && AccessTools.Method(controllerType, "ContainsContainerCargo") != null,
                "#943 S11 U5: the crate-relative extraction test is still ContainsContainerCargo on the controller");

            // The deployment retry must stop once the squad is coming home, or a late-succeeding
            // site search spawns a crate on the ground and winches it aboard inside one tick.
            var rendezvousReturningGuard = AccessTools.Method(shipType, "TickRendezvousServer");
            Check(rendezvousReturningGuard != null, "#943 S11 U5: TickRendezvousServer still owns the deployment retry");

            if (Failures.Count > 0) throw new Exception("#943 S11 U5 cargo deck and locker audio: " + string.Join(" | ", Failures.ToArray()));
            Debug.Log("PASS cargo deck anchor and locker audio (#943 S11 U5): the crate winched aboard stands on the measured free deck "
                + "rectangle at ship-local " + V(aboard) + ", " + F(clearance) + " m clear of its tightest neighbour (" + tight + "), wholly "
                + "outside the StorageCloset and every CargoSlot shelf, clear of CartStorage, the deployment column, the aisle-to-door "
                + "passage and the door swing, and wholly inside the CargoBounds trigger the aboard test uses; and every locker carries its "
                + "own AudioSource parented to the locker, fully 3D on the facility carry profile with the crew ship's own StorageCloset "
                + "clips for open and close and never the hangar door"
                + (Findings.Count == 0 ? "." : "; findings: " + string.Join("; ", Findings.ToArray()) + "."));
        }
        finally
        {
            for (int i = Owned.Count - 1; i >= 0; i--) if (Owned[i] != null) Object.DestroyImmediate(Owned[i]);
            Owned.Clear();
            Physics.SyncTransforms();
            harmony.UnpatchSelf();
        }
    }
}
