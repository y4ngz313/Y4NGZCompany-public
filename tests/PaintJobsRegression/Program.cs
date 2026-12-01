using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Assets;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.PaintJobs;
using Object = UnityEngine.Object;
using static Checks;

internal static class Program
{
    private static int _rows;
    private static int Id(string property) => Shader.PropertyToID(property);
    private static readonly string[] Schemes =
    {
        "hazard-orange", "deep-navy", "matte-black", "forest-green", "arctic-white", "crimson-red", "safety-yellow",
    };
    private static readonly string[] Families = { "", "-metal", "-grate" };
    private static readonly Shader Lit = new Shader("HDRP/Lit",
        "_BaseColorMap", "_MaskMap", "_BaseColor", "_NormalMap", "_NormalScale", "_UVBase",
        "_Metallic", "_Smoothness", "_MetallicRemapMin", "_MetallicRemapMax", "_AORemapMin",
        "_AORemapMax", "_SmoothnessRemapMin", "_SmoothnessRemapMax", "_AlphaCutoffEnable",
        "_AlphaCutoff", "_CullMode", "_CullModeForward", "_DoubleSidedEnable", "_EmissiveColor");

    private static void Main()
    {
        Run("apply/remove restores exact slots and leaves shared sources untouched", ExactRestoration);
        Run("donor maps retain original UVs, normals, cutout and culling", DonorChannels);
        Run("repeated apply and scheme cycles share a bounded source cache", SchemeCache);
        Run("each of the eight catalogue levels paints its own scheme's donors in every family", LevelOrder);
        Run("same-name material identities and surviving renderer ownership remain distinct", SourceIdentity);
        Run("array rewrites preserve new originals and resolve owned clones", ArrayRewrites);
        Run("rewrite then removal preserves external slots without a painted reapply", () => DirectRemovalAfterRewrite(0));
        Run("rewrite then Company Standard preserves external slots without a painted reapply", () => DirectRemovalAfterRewrite(1));
        Run("rewrite then target retirement returns only owned slots", RewrittenTargetRetirement);
        Run("retired source caches cannot resurrect destroyed painted materials", RetiredSources);
        Run("destroyed renderers release clones and replacements are discovered", ReplacedRenderers);
        Run("pre-layout handback gives source caches real materials", LayoutSourceLifecycle);
        Run("only exact ship targets and canonical material families are painted", NarrowTargets);
        Run("Wider sibling Wall and Beams material families paint and restore", WiderSiblingWalls);
        foreach (WiderShipSide side in new[] { WiderShipSide.Left, WiderShipSide.Right, WiderShipSide.Both })
        {
            Run("Wider " + side + " active numbered hull paints without admitting numbered lookalikes", () => WiderNumberedHull(side));
            Run("Wider " + side + " paints its root and only that side's walls, then restores them", () => WiderSideHull(side));
        }
        Run("TwoStory null-albedo Rail paints without replacing surface or placeholder identities", TwoStoryRail);
        Run("inactive vanilla and layout geometry remains restorable", InactiveGeometry);
        Run("missing donor family restores vanilla rather than a partial scheme", MissingDonor);
        Run("null scene and Company Standard remove presentation idempotently", NullAndStandard);
        Run("destroyed owned clones recover from their real source", DestroyedClone);
        Run("real layout bracket restores before teardown and paints the replacement ship root", FrameworkLayoutBracket);
        Run("host-effective disable and firing restore materials without erasing retained ownership", FrameworkEffectiveLevel);
        Run("same-name retiring layout cannot hide its replacement during the post-layout pass", OverlappingLayoutRoots);
        Console.WriteLine($"PASS {_rows} PaintJobs lifecycle rows (Unity doubles; native rendering/network unverified)");
    }

    private static void Run(string name, Action row)
    {
        row();
        _rows++;
        Console.WriteLine("PASS " + name);
    }

    private static void SameSlots(Renderer renderer, params Material[] expected)
    {
        Material[] actual = renderer.sharedMaterials;
        Check(actual.Length == expected.Length, "restored material slot count changed");
        for (int i = 0; i < expected.Length; i++)
            Check(ReferenceEquals(actual[i], expected[i]), $"wrong material identity at slot {i}");
    }

    private static Material Original(string name, bool textured = true)
    {
        var material = new Material(Lit) { name = name };
        if (textured) material.SetTexture(Id("_BaseColorMap"), new Texture { name = name + " albedo" });
        material.SetTexture(Id("_NormalMap"), new Texture { name = name + " normal" });
        material.SetTextureScale(Id("_BaseColorMap"), new Vector2(14f, 7f));
        material.SetTextureOffset(Id("_BaseColorMap"), new Vector2(.3f, .7f));
        material.SetTextureScale(Id("_MaskMap"), new Vector2(2f, 3f));
        material.SetTextureOffset(Id("_MaskMap"), new Vector2(.1f, .2f));
        material.SetColor(Id("_BaseColor"), new Color(.9f, .7f, .3f, 1f));
        material.SetColor(Id("_EmissiveColor"), new Color(0f, 0f, 0f, 1f));
        material.SetFloat(Id("_NormalScale"), .42f);
        material.SetFloat(Id("_UVBase"), 2f);
        material.SetFloat(Id("_Metallic"), .35f);
        material.SetFloat(Id("_Smoothness"), .67f);
        material.SetFloat(Id("_AlphaCutoffEnable"), 1f);
        material.SetFloat(Id("_AlphaCutoff"), .57f);
        material.SetFloat(Id("_CullMode"), 2f);
        material.SetFloat(Id("_CullModeForward"), 2f);
        material.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        material.EnableKeyword("_ALPHATEST_ON");
        foreach (string family in new[] { "Metallic", "AO", "Smoothness" })
        {
            material.SetFloat(Id("_" + family + "RemapMin"), .2f);
            material.SetFloat(Id("_" + family + "RemapMax"), .6f);
        }
        return material;
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly GameObject Root = new GameObject("HangarShip");
        internal readonly PaintJobsEffect Effect = new PaintJobsEffect();
        internal readonly AssetBundle Bundle = new AssetBundle();
        internal readonly Material[,] Donors = new Material[Schemes.Length, Families.Length];
        internal RefitEffectContext Context => new RefitEffectContext(false, Root.transform,
            Root.transform.Find("ShipInside")?.gameObject, ShipLayoutType.Vanilla).WithHostEnabled(true);

        internal Fixture()
        {
            SidecarBundle.Bundle = Bundle;
            RefitEffects.WarningSink = _ => { };
            for (int scheme = 0; scheme < Schemes.Length; scheme++)
            {
                for (int family = 0; family < Families.Length; family++)
                {
                    Material donor = Original(Schemes[scheme] + Families[family]);
                    donor.SetTexture(Id("_MaskMap"), new Texture { name = donor.name + " mask" });
                    donor.SetColor(Id("_BaseColor"), Color.white);
                    Donors[scheme, family] = donor;
                    Bundle.Add(Address(scheme, family), donor);
                }
            }
        }
        internal static string Address(int scheme, int family)
            => $"assets/y4ngz/shipsystems/paint/{Schemes[scheme]}{Families[family]}.mat";
        internal GameObject Child(string name, Transform parent = null)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent == null ? Root.transform : parent);
            return child;
        }
        internal MeshRenderer Renderer(string name, Material[] materials, Transform parent = null)
        {
            MeshRenderer renderer = Child(name, parent).AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }
        internal void Apply(int level) => Effect.Apply(level, Context);
        public void Dispose()
        {
            Effect.Apply(0, default);
            RefitEffects.Clear();
            SidecarBundle.Bundle = null;
            RefitEffects.WarningSink = null;
        }
    }

    private static void ExactRestoration()
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material metal = Original("HangarShipRoomMetal");
        Material screen = Original("MonitorScreen");
        Texture hullMap = hull.GetTexture(Id("_BaseColorMap"));
        var renderer = f.Renderer("ShipInside", new[] { hull, metal, screen, null, hull });
        f.Apply(2);
        Material[] painted = renderer.sharedMaterials;
        Check(!ReferenceEquals(painted[0], hull) && !ReferenceEquals(painted[1], metal), "paint did not clone originals");
        Check(ReferenceEquals(painted[0], painted[4]), "duplicate source slots did not share a clone");
        Check(ReferenceEquals(painted[2], screen) && painted[3] == null, "non-target/null slot changed");
        Check(ReferenceEquals(painted[0].GetTexture(Id("_BaseColorMap")), f.Donors[0, 0].GetTexture(Id("_BaseColorMap"))), "hull did not use vinyl donor");
        Check(ReferenceEquals(painted[1].GetTexture(Id("_MaskMap")), f.Donors[0, 1].GetTexture(Id("_MaskMap"))), "metal did not use metal donor mask");
        Check(ReferenceEquals(hull.GetTexture(Id("_BaseColorMap")), hullMap) && !hull.IsKeywordEnabled("_MASKMAP"), "vanilla source was mutated");
        f.Apply(0);
        SameSlots(renderer, hull, metal, screen, null, hull);
        Check(painted[0].DestroyCalls == 1 && painted[1].DestroyCalls == 1, "owned clones not destroyed once");
        Check(hull.DestroyCalls == 0 && metal.DestroyCalls == 0 && f.Donors[0, 0].DestroyCalls == 0, "borrowed materials were destroyed");
        int assignments = renderer.Assignments;
        f.Apply(0);
        Check(renderer.Assignments == assignments && painted[0].DestroyCalls == 1, "repeated remove was not idempotent");
    }

    private static void DonorChannels()
    {
        using var f = new Fixture();
        Material grate = Original("CatwalkGrate");
        var renderer = f.Renderer("CatwalkShip", new[] { grate });
        Material donor = f.Donors[1, 2];
        Texture donorNormal = donor.GetTexture(Id("_NormalMap"));
        f.Apply(3);
        Material painted = renderer.sharedMaterials[0];
        Check(ReferenceEquals(painted.shader, grate.shader), "original shader changed");
        Check(ReferenceEquals(painted.GetTexture(Id("_NormalMap")), grate.GetTexture(Id("_NormalMap"))), "normal map replaced by donor");
        foreach (string property in new[] { "_BaseColorMap", "_MaskMap" })
        {
            Check(ReferenceEquals(painted.GetTexture(Id(property)), donor.GetTexture(Id(property))), "wrong donor map " + property);
            Check(painted.GetTextureScale(Id(property)) == grate.GetTextureScale(Id(property)), "original UV scale changed");
            Check(painted.GetTextureOffset(Id(property)) == grate.GetTextureOffset(Id(property)), "original UV offset changed");
        }
        foreach (string property in new[] { "_NormalScale", "_UVBase", "_AlphaCutoffEnable", "_AlphaCutoff", "_CullMode", "_CullModeForward", "_DoubleSidedEnable" })
            Check(painted.GetFloat(Id(property)) == grate.GetFloat(Id(property)), "original render property changed: " + property);
        Check(painted.IsKeywordEnabled("_NORMALMAP_TANGENT_SPACE") && painted.IsKeywordEnabled("_ALPHATEST_ON"), "original keywords lost");
        Check(painted.IsKeywordEnabled("_MASKMAP") && painted.GetColor(Id("_BaseColor")) == Color.white, "donor maps still tinted or mask disabled");
        foreach (string family in new[] { "Metallic", "AO", "Smoothness" })
        {
            Check(painted.GetFloat(Id("_" + family + "RemapMin")) == 0f, "mask minimum remap not neutral");
            Check(painted.GetFloat(Id("_" + family + "RemapMax")) == 1f, "mask maximum remap not neutral");
        }
        Check(painted.GetFloat(Id("_Metallic")) == 1f && painted.GetFloat(Id("_Smoothness")) == 1f, "map channels not controlling metallic/smoothness");
        Check(painted.GetColor(Id("_EmissiveColor")) == grate.GetColor(Id("_EmissiveColor")), "donor emission copied");
        Check(ReferenceEquals(donor.GetTexture(Id("_NormalMap")), donorNormal) && !donor.IsKeywordEnabled("_MASKMAP"), "donor was mutated");
        var rail = f.Renderer("ShipRails", new[] { Original("CatwalkRailB", textured: false) });
        f.Apply(3);
        Check(rail.sharedMaterials[0].GetColor(Id("_BaseColor")) == Color.white, "yellow rail contaminates selected scheme");
        Check(ReferenceEquals(rail.sharedMaterials[0].GetTexture(Id("_BaseColorMap")), f.Donors[1, 0].GetTexture(Id("_BaseColorMap"))), "untextured rail does not use vinyl donor");
    }

    private static void SchemeCache()
    {
        using var f = new Fixture();
        Material original = Original("HangarShipRoomMetal");
        var inside = f.Renderer("ShipInside", new[] { original, original });
        var hull = f.Renderer("ShipHull", new[] { original });
        int before = Material.CloneCount;
        f.Apply(2);
        Material orange = inside.sharedMaterials[0];
        Check(ReferenceEquals(orange, hull.sharedMaterials[0]), "renderers sharing an original did not share paint");
        int assignments = inside.Assignments + hull.Assignments;
        int loads = f.Bundle.Loads;
        f.Apply(2);
        Check(Material.CloneCount == before + 1 && f.Bundle.Loads == loads, "unchanged Apply allocated clones or reloaded donors");
        Check(inside.Assignments + hull.Assignments == assignments, "unchanged Apply rewrote arrays");
        // Every painted level 2..8 once, then repeated cycles: one clone per scheme per original, never more.
        var schemes = new Material[7];
        for (int level = 2; level <= 8; level++)
        {
            f.Apply(level);
            schemes[level - 2] = inside.sharedMaterials[0];
        }
        for (int i = 0; i < 10; i++)
            for (int level = 2; level <= 8; level++)
                f.Apply(level);
        Check(Material.CloneCount == before + 7, "scheme cycling exceeded seven clones per original");
        f.Apply(2);
        Check(ReferenceEquals(inside.sharedMaterials[0], orange), "returning scheme did not reuse cached material");
        f.Apply(1);
        SameSlots(inside, original, original);
        foreach (Material scheme in schemes)
            Check(scheme.DestroyCalls == 1, "Standard leaked an inactive scheme clone: " + scheme.name);
        f.Apply(2);
        Check(!ReferenceEquals(inside.sharedMaterials[0], orange) && Material.CloneCount == before + 8, "reapply reused a destroyed cache entry");
    }

    private static void LevelOrder()
    {
        // The terminal offers the catalogue's levels by name; each painted level must load its own scheme's donors.
        string[] names =
        {
            "Company Standard", "Hazard Orange", "Deep Navy", "Matte Black",
            "Forest Green", "Arctic White", "Crimson Red", "Safety Yellow",
        };
        Check(ShipUpgradeCatalog.TryGet(ShipUpgradeId.PaintJobs, out ShipUpgradeDefinition definition), "Paint Jobs missing from the catalogue");
        Check(definition.SelectableLevels && definition.MaxLevel == names.Length,
            $"Paint Jobs offers {definition.MaxLevel} levels, expected {names.Length} selectable");
        for (int level = 1; level <= names.Length; level++)
            Check(definition.LevelName(level) == names[level - 1], $"level {level} is named '{definition.LevelName(level)}'");

        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material metal = Original("HangarShipRoomMetal");
        Material grate = Original("CatwalkGrate");
        var inside = f.Renderer("ShipInside", new[] { hull, metal, grate });
        for (int level = 2; level <= 8; level++)
        {
            f.Apply(level);
            Material[] painted = inside.sharedMaterials;
            for (int family = 0; family < 3; family++)
                Check(ReferenceEquals(painted[family].GetTexture(Id("_BaseColorMap")), f.Donors[level - 2, family].GetTexture(Id("_BaseColorMap"))),
                    $"level {level} slot {family} did not use {Fixture.Address(level - 2, family)}");
        }
        f.Apply(9);
        SameSlots(inside, hull, metal, grate);
    }

    private static void SourceIdentity()
    {
        using var f = new Fixture();
        Material first = Original("HangarShipRoomMetal");
        Material second = Original("HangarShipRoomMetal");
        second.SetFloat(Id("_NormalScale"), .93f);
        var inside = f.Renderer("ShipInside", new[] { first, second });
        var hull = f.Renderer("ShipHull", new[] { first });
        f.Apply(2);
        Material firstPaint = inside.sharedMaterials[0];
        Material secondPaint = inside.sharedMaterials[1];
        Check(!ReferenceEquals(firstPaint, secondPaint), "same-name sources were conflated");
        Check(firstPaint.GetFloat(Id("_NormalScale")) == .42f && secondPaint.GetFloat(Id("_NormalScale")) == .93f,
            "source-specific surface properties were conflated");
        Object.Destroy(inside);
        f.Apply(2);
        Check(firstPaint.DestroyCalls == 0 && ReferenceEquals(hull.sharedMaterials[0], firstPaint),
            "one destroyed renderer released a clone still used by another renderer");
        Check(secondPaint.DestroyCalls == 1, "unreferenced same-name source was not released");
        f.Apply(0);
        SameSlots(hull, first);
        Check(firstPaint.DestroyCalls == 1, "last renderer removal did not release its clone");
    }

    private static void ArrayRewrites()
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material floor = Original("HangarShipFloor (Instance) (Clone)");
        Material screen = Original("MonitorScreen");
        var inside = f.Renderer("ShipInside", new[] { hull });
        f.Apply(2);
        Material orange = inside.sharedMaterials[0];
        var layout = f.Child("MelanieShip_LGU");
        var wall = f.Renderer("WallOut", new[] { orange }, layout.transform);
        inside.sharedMaterials = new[] { screen, floor, null, orange };
        f.Apply(3);
        Check(ReferenceEquals(inside.sharedMaterials[3], wall.sharedMaterials[0]), "propagated own clone was treated as a new source");
        Check(ReferenceEquals(inside.sharedMaterials[1].GetTexture(Id("_BaseColorMap")), f.Donors[1, 1].GetTexture(Id("_BaseColorMap"))), "instanced floor family not recognized");
        f.Apply(0);
        SameSlots(inside, screen, floor, null, hull);
        SameSlots(wall, hull);
    }

    private static void DirectRemovalAfterRewrite(int removalLevel)
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material metal = Original("HangarShipRoomMetal");
        Material external = Original("HangarShipHull");
        var inside = f.Renderer("ShipInside", new[] { hull, metal });
        var outside = f.Renderer("ShipHull", new[] { hull });
        f.Apply(2);
        Material[] painted = inside.sharedMaterials;
        inside.sharedMaterials = new[] { painted[1], external, null, painted[0] };
        outside.sharedMaterials = new[] { external, null };
        int outsideAssignments = outside.Assignments;
        f.Apply(removalLevel);
        SameSlots(inside, metal, external, null, hull);
        SameSlots(outside, external, null);
        Check(outside.Assignments == outsideAssignments, "removal rewrote an array with no owned materials");
        Check(painted[0].DestroyCalls == 1 && painted[1].DestroyCalls == 1, "direct removal leaked owned clones");
        Check(external.DestroyCalls == 0 && hull.DestroyCalls == 0 && metal.DestroyCalls == 0,
            "direct removal destroyed borrowed or externally inserted materials");
        f.Apply(0);
        SameSlots(inside, metal, external, null, hull);
    }

    private static void RewrittenTargetRetirement()
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material external = Original("ExternallyInsertedPanel");
        var inside = f.Renderer("ShipInside", new[] { hull });
        f.Apply(2);
        Material owned = inside.sharedMaterials[0];
        inside.sharedMaterials = new[] { external, owned, null };
        inside.transform.SetParent(f.Child("Furniture").transform);
        f.Apply(3);
        SameSlots(inside, external, hull, null);
        Check(owned.DestroyCalls == 1, "target retirement leaked its clone");
        Check(external.DestroyCalls == 0 && hull.DestroyCalls == 0, "target retirement destroyed borrowed materials");
        f.Apply(0);
        SameSlots(inside, external, hull, null);
    }

    private static void RetiredSources()
    {
        using var f = new Fixture();
        Material first = Original("HangarShipHull");
        Material second = Original("HangarShipHull (Instance)");
        var renderer = f.Renderer("ShipInside", new[] { first });
        f.Apply(2);
        Material oldOrange = renderer.sharedMaterials[0];
        f.Apply(3);
        Material oldNavy = renderer.sharedMaterials[0];
        renderer.sharedMaterials = new[] { second };
        f.Apply(3);
        Check(oldOrange.DestroyCalls == 1 && oldNavy.DestroyCalls == 1, "array rewrite retained retired source clones");
        Material secondNavy = renderer.sharedMaterials[0];
        renderer.sharedMaterials = new[] { first };
        f.Apply(2);
        Check(secondNavy.DestroyCalls == 1, "replacement source cache remained alive");
        Check(!ReferenceEquals(renderer.sharedMaterials[0], oldOrange) && renderer.sharedMaterials[0] != null, "restored source resurrected destroyed cached clone");
        f.Apply(0);
        SameSlots(renderer, first);
        Check(first.DestroyCalls == 0 && second.DestroyCalls == 0, "source ownership was stolen");
    }

    private static void ReplacedRenderers()
    {
        using var f = new Fixture();
        Material original = Original("HangarShipHull");
        var renderer = f.Renderer("ShipInside", new[] { original });
        f.Apply(2);
        Material painted = renderer.sharedMaterials[0];
        Object.Destroy(renderer);
        f.Apply(2);
        Check(painted.DestroyCalls == 1, "destroyed renderer retained clone ownership");
        var replacement = renderer.gameObject.AddComponent<MeshRenderer>();
        replacement.sharedMaterials = new[] { original };
        f.Apply(2);
        Check(!ReferenceEquals(replacement.sharedMaterials[0], original) && replacement.sharedMaterials[0] != null, "replacement renderer not painted");
        replacement.transform.SetParent(f.Child("Furniture").transform);
        f.Apply(2);
        SameSlots(replacement, original);
    }

    private static void LayoutSourceLifecycle()
    {
        using var f = new Fixture();
        Material grate = Original("CatwalkGrate");
        Material hull = Original("HangarShipHull");
        var inside = f.Renderer("ShipInside", new[] { hull });
        var catwalk = f.Renderer("CatwalkShip", new[] { grate });
        f.Apply(2);
        Material oldPaint = catwalk.sharedMaterials[0];
        // This is the required S7q call ordering, not a claim that its hooks were exercised.
        f.Apply(0);
        Material restoredSourceCache = catwalk.sharedMaterials[0];
        Check(ReferenceEquals(restoredSourceCache, grate) && oldPaint.DestroyCalls == 1, "layout captured a painted or destroyed source");
        Object.Destroy(catwalk.gameObject);
        var layout = f.Child("MelanieShip_LGU");
        var newCatwalk = f.Renderer("Catwalk0", new[] { restoredSourceCache }, layout.transform);
        f.Apply(4);
        Check(!ReferenceEquals(newCatwalk.sharedMaterials[0], grate), "new layout geometry was not painted");
        f.Apply(0);
        SameSlots(inside, hull);
        SameSlots(newCatwalk, grate);
        Object.Destroy(layout);
        var wider = f.Child("ShipBoth_LGU");
        var recreated = f.Renderer("ship", new[] { restoredSourceCache }, wider.transform);
        f.Apply(3);
        f.Apply(0);
        SameSlots(recreated, grate);
        Check(grate.DestroyCalls == 0, "restored cached source was destroyed during layout recreation");
    }

    private static void NarrowTargets()
    {
        using var f = new Fixture();
        Material canonical = Original("HangarShipRoomMetal");
        var unrelated = f.Renderer("MonitorWall", new[] { canonical });
        var inside = f.Renderer("ShipInside", new[] { canonical });
        var item = f.Renderer("HeldItem", new[] { canonical }, inside.transform);
        var wider = f.Child("ShipBoth_LGU");
        Material lookalike = Original("HangarShipHullScreen");
        Material decorated = Original("CatwalkGrate_Custom");
        Material texturedRail = Original("CatwalkRail");
        Material nonHdrp = Original("HangarShipHull");
        nonHdrp.shader = new Shader("Unlit/Texture", "_BaseColorMap", "_MaskMap");
        var screen = f.Renderer("Screen", new[] { lookalike, decorated, nonHdrp, texturedRail }, wider.transform);
        var wall = f.Renderer("ship", new[] { canonical }, wider.transform);
        var outside = new GameObject("OtherShip");
        var outsideHull = f.Renderer("ShipHull", new[] { canonical }, outside.transform);
        f.Apply(2);
        SameSlots(unrelated, canonical);
        SameSlots(item, canonical);
        SameSlots(screen, lookalike, decorated, nonHdrp, texturedRail);
        SameSlots(outsideHull, canonical);
        Check(!ReferenceEquals(wall.sharedMaterials[0], canonical), "known layout subtree omitted");
        Material replacement = Original("ScreenReplacement");
        inside.sharedMaterials = new[] { replacement };
        f.Apply(2);
        f.Apply(0);
        SameSlots(inside, replacement);
    }

    private static void WiderSiblingWalls()
    {
        using var f = new Fixture();
        // Actual Wider Ship 1.4.3 newship bundle: both siblings' Wall and Beams use
        // HDRP/Lit HangarShipRoomMetal with galvanized-steel albedo and normal maps.
        Material metal = Original("HangarShipRoomMetal");
        Material decoration = Original("Poster");
        var left = f.Child("wall_left");
        var right = f.Child("wall_right");
        var targets = new[]
        {
            f.Renderer("Wall", new[] { metal }, left.transform),
            f.Renderer("Beams", new[] { metal }, left.transform),
            f.Renderer("Wall", new[] { metal }, right.transform),
            f.Renderer("Beams", new[] { metal }, right.transform),
        };
        targets[1].gameObject.SetActive(false);
        targets[3].gameObject.SetActive(false);
        var poster = f.Renderer("Decoration", new[] { decoration }, left.transform);
        var otherRoot = f.Child("wall_left_extra");
        var unrelated = f.Renderer("Wall", new[] { metal }, otherRoot.transform);
        f.Apply(3);
        Material paint = targets[0].sharedMaterials[0];
        foreach (MeshRenderer target in targets)
        {
            Check(!ReferenceEquals(target.sharedMaterials[0], metal), "Wider sibling surface omitted: " + target.name);
            Check(ReferenceEquals(target.sharedMaterials[0].GetTexture(Id("_BaseColorMap")),
                f.Donors[1, 1].GetTexture(Id("_BaseColorMap"))), "Wider sibling did not receive metal-family donor");
        }
        SameSlots(poster, decoration);
        SameSlots(unrelated, metal);
        f.Apply(0);
        foreach (MeshRenderer target in targets) SameSlots(target, metal);
        Check(paint.DestroyCalls == 1 && metal.DestroyCalls == 0, "Wider sibling material ownership was not restored");
    }

    private static void WiderNumberedHull(WiderShipSide side)
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull.002");
        hull.SetTextureScale(Id("_BaseColorMap"), new Vector2(1f, 1f));
        hull.SetTextureOffset(Id("_BaseColorMap"), default);
        hull.SetTexture(Id("_NormalMap"), null);
        Material numberedLookalike = Original("HangarShipHull.003");
        Material suffixedLookalike = Original("HangarShipHull.002_Custom");
        Material placeholder = Original("DefaultHDMaterial");
        // #1904 S2: the hull root and its inside child are named for the built side.
        var wider = f.Child(WiderShipSideRules.RootName(side));
        var inside = f.Child("ShipInside" + side, wider.transform);
        var ship = f.Renderer("ship", new[] { hull, numberedLookalike, suffixedLookalike, placeholder }, inside.transform);
        f.Apply(2);
        Material paint = ship.sharedMaterials[0];
        Check(!ReferenceEquals(paint, hull), "active Wider numbered hull was omitted");
        Check(ReferenceEquals(paint.GetTexture(Id("_BaseColorMap")), f.Donors[0, 0].GetTexture(Id("_BaseColorMap"))),
            "active Wider hull did not receive vinyl donor");
        Check(paint.GetTextureScale(Id("_BaseColorMap")) == new Vector2(1f, 1f)
            && paint.GetTextureOffset(Id("_BaseColorMap")) == default, "Wider hull UVs were replaced");
        Check(paint.GetTexture(Id("_NormalMap")) == null && paint.GetFloat(Id("_CullMode")) == hull.GetFloat(Id("_CullMode")),
            "Wider hull inherited donor normal or culling");
        SameSlots(ship, paint, numberedLookalike, suffixedLookalike, placeholder);
        f.Apply(0);
        SameSlots(ship, hull, numberedLookalike, suffixedLookalike, placeholder);
        Check(paint.DestroyCalls == 1 && hull.DestroyCalls == 0, "Wider hull ownership was not restored");
    }

    // #1904 S2: one Wider build stands under the ship: its side's root and only the inner walls Wider Ship builds for
    // that side. A root whose name only starts with the side's root name is not a hull.
    private static void WiderSideHull(WiderShipSide side)
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull.002");
        Material metal = Original("HangarShipRoomMetal");
        var root = f.Child(WiderShipSideRules.RootName(side));
        MeshRenderer ship = f.Renderer("ship", new[] { hull }, f.Child("ShipInside" + side, root.transform).transform);
        MeshRenderer left = WiderShipSideRules.BuildsLeftWall(side, false)
            ? f.Renderer("Wall", new[] { metal }, f.Child("wall_left").transform) : null;
        MeshRenderer right = WiderShipSideRules.BuildsRightWall(side, false)
            ? f.Renderer("Wall", new[] { metal }, f.Child("wall_right").transform) : null;
        MeshRenderer lookalike = f.Renderer("ship", new[] { hull }, f.Child(WiderShipSideRules.RootName(side) + "_Custom").transform);
        Check((left != null) == (side != WiderShipSide.Right) && (right != null) == (side != WiderShipSide.Left),
            "Wider " + side + " fixture did not build that side's walls");
        f.Apply(3);
        Material paint = ship.sharedMaterials[0];
        Check(!ReferenceEquals(paint, hull), "Wider " + side + " hull root was omitted");
        foreach (MeshRenderer wall in new[] { left, right })
            Check(wall == null || !ReferenceEquals(wall.sharedMaterials[0], metal), "Wider " + side + " inner wall was omitted");
        SameSlots(lookalike, hull);
        f.Apply(0);
        SameSlots(ship, hull);
        foreach (MeshRenderer wall in new[] { left, right })
        {
            if (wall != null)
                SameSlots(wall, metal);
        }
        Check(paint.DestroyCalls == 1 && hull.DestroyCalls == 0 && metal.DestroyCalls == 0,
            "Wider " + side + " material ownership was not restored");
    }

    private static void TwoStoryRail()
    {
        using var f = new Fixture();
        Material rail = Original("Rail", textured: false);
        rail.SetTextureScale(Id("_BaseColorMap"), new Vector2(1f, 1f));
        rail.SetTextureOffset(Id("_BaseColorMap"), default);
        rail.SetTexture(Id("_NormalMap"), null);
        Material texturedRail = Original("Rail");
        Material lookalike = Original("Rail_Custom", textured: false);
        Material wood = Original("Wood0");
        Material rubber = Original("BlackRubber");
        Material glass = Original("Glass");
        Material placeholder = Original("DefaultHDMaterial");
        var layout = f.Child("MelanieShip_LGU");
        var detail = f.Renderer("Detail", new[] { rail, texturedRail, lookalike, wood, rubber, glass, placeholder }, layout.transform);
        var external = f.Renderer("Rail0", new[] { rail });
        f.Apply(3);
        Material paint = detail.sharedMaterials[0];
        Check(!ReferenceEquals(paint, rail), "TwoStory Rail was omitted");
        Check(ReferenceEquals(paint.GetTexture(Id("_BaseColorMap")), f.Donors[1, 0].GetTexture(Id("_BaseColorMap")))
            && paint.GetColor(Id("_BaseColor")) == Color.white, "TwoStory rail did not receive neutral vinyl donor");
        Check(paint.GetTextureScale(Id("_BaseColorMap")) == new Vector2(1f, 1f)
            && paint.GetTextureOffset(Id("_BaseColorMap")) == default, "TwoStory rail UVs were replaced");
        Check(paint.GetTexture(Id("_NormalMap")) == null && paint.GetFloat(Id("_CullMode")) == rail.GetFloat(Id("_CullMode")),
            "TwoStory rail inherited donor normal or culling");
        SameSlots(detail, paint, texturedRail, lookalike, wood, rubber, glass, placeholder);
        SameSlots(external, rail);
        f.Apply(1);
        SameSlots(detail, rail, texturedRail, lookalike, wood, rubber, glass, placeholder);
        Check(paint.DestroyCalls == 1 && rail.DestroyCalls == 0, "TwoStory rail ownership was not restored");
    }

    private static void InactiveGeometry()
    {
        using var f = new Fixture();
        string[] names = { "ShipInside", "ShipHull", "ShipRails", "ShipRailPosts", "CatwalkShip", "CatwalkRailLining", "CatwalkRailLiningB" };
        Material metal = Original("HangarShipRoomMetal");
        var targets = new MeshRenderer[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            targets[i] = f.Renderer(names[i], new[] { metal });
            targets[i].gameObject.SetActive(false);
            targets[i].enabled = false;
        }
        var layout = f.Child("MelanieShip_LGU");
        layout.SetActive(false);
        var floor = f.Renderer("Floor1", new[] { metal }, layout.transform);
        f.Apply(2);
        foreach (MeshRenderer target in targets)
            Check(!ReferenceEquals(target.sharedMaterials[0], metal), "inactive vanilla target omitted: " + target.name);
        Check(!ReferenceEquals(floor.sharedMaterials[0], metal), "inactive layout child omitted");
        f.Apply(0);
        foreach (MeshRenderer target in targets) SameSlots(target, metal);
        SameSlots(floor, metal);
    }

    private static void MissingDonor()
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        Material metal = Original("HangarShipRoomMetal");
        var inside = f.Renderer("ShipInside", new[] { hull, metal });
        f.Apply(2);
        f.Bundle.Add(Fixture.Address(1, 2), null);
        f.Apply(3);
        SameSlots(inside, hull, metal);
        int loads = f.Bundle.Loads;
        f.Apply(3);
        Check(f.Bundle.Loads == loads, "missing donor retried on every Apply");
        f.Apply(4);
        Check(!ReferenceEquals(inside.sharedMaterials[0], hull), "missing scheme poisoned a different valid scheme");
        f.Apply(0);
        SameSlots(inside, hull, metal);
    }

    private static void NullAndStandard()
    {
        using var f = new Fixture();
        Material hull = Original("HangarShipHull");
        var inside = f.Renderer("ShipInside", new[] { hull });
        f.Apply(2);
        Material paint = inside.sharedMaterials[0];
        f.Effect.Apply(2, default);
        SameSlots(inside, hull);
        Check(paint.DestroyCalls == 1, "null context did not release owned paint");
        f.Apply(4);
        f.Apply(1);
        SameSlots(inside, hull);
        int count = Material.CloneCount;
        f.Apply(1);
        f.Effect.Apply(0, default);
        Check(Material.CloneCount == count, "Company Standard allocated paint");
        f.Apply(2);
        f.Apply(9);
        SameSlots(inside, hull);
    }

    private static void DestroyedClone()
    {
        using var f = new Fixture();
        Material original = Original("HangarShipHull");
        var inside = f.Renderer("ShipInside", new[] { original });
        f.Apply(2);
        Material clone = inside.sharedMaterials[0];
        Object.Destroy(clone);
        f.Apply(2);
        Material replacement = inside.sharedMaterials[0];
        Check(replacement != null && !ReferenceEquals(replacement, original) && !ReferenceEquals(replacement, clone), "destroyed owned clone lost its source");
        f.Apply(0);
        SameSlots(inside, original);
    }

    private static void OverlappingLayoutRoots()
    {
        using var f = new Fixture();
        Material original = Original("HangarShipRoomMetal");
        GameObject retired = f.Child("MelanieShip_LGU");
        var oldFloor = f.Renderer("Floor", new[] { original }, retired.transform);
        var ledger = new RefitLedger();
        ledger.SetLevel(ShipUpgradeId.PaintJobs, 3);
        RefitEffects.Register(f.Effect);
        var lifecycle = new RefitEffectLifecycle(ledger, _ => true, () => f.Context);
        lifecycle.AfterLedgerChange(null);
        MeshRenderer replacement = null;
        lifecycle.RunLayoutOperation(() =>
        {
            SameSlots(oldFloor, original);
            // Model the interval before Unity's deferred Destroy flush: the old sibling
            // is inactive but still parented, and Find returns it before the new one.
            retired.SetActive(false);
            GameObject live = f.Child("MelanieShip_LGU");
            replacement = f.Renderer("Floor", new[] { original }, live.transform);
            return true;
        });
        Check(!ReferenceEquals(replacement.sharedMaterials[0], original),
            "retiring same-name layout hid the replacement from the post-layout paint pass");
        Check(ReferenceEquals(replacement.sharedMaterials[0].GetTexture(Id("_BaseColorMap")),
            f.Donors[1, 1].GetTexture(Id("_BaseColorMap"))), "replacement lost the retained scheme");
        Object.Destroy(retired);
        lifecycle.AfterLedgerChange(null);
        f.Apply(0);
        SameSlots(replacement, original);
    }

    private static void FrameworkLayoutBracket()
    {
        using var f = new Fixture();
        Material original = Original("HangarShipHull");
        var before = f.Renderer("ShipInside", new[] { original });
        var ledger = new RefitLedger();
        ledger.SetLevel(ShipUpgradeId.PaintJobs, 2);
        RefitEffects.Register(f.Effect);
        RefitEffectContext current = f.Context;
        var lifecycle = new RefitEffectLifecycle(ledger, _ => true, () => current);
        lifecycle.AfterLedgerChange(null);
        Material oldPaint = before.sharedMaterials[0];
        Check(!ReferenceEquals(oldPaint, original), "initial framework pass did not paint");

        var replacementRoot = new GameObject("ReplacementShip");
        Material replacementSource = Original("HangarShipRoomMetal");
        MeshRenderer after = null;
        lifecycle.RunLayoutOperation(() =>
        {
            SameSlots(before, original);
            Check(oldPaint.DestroyCalls == 1, "layout teardown saw an unreleased paint clone");
            after = f.Renderer("ShipInside", new[] { replacementSource }, replacementRoot.transform);
            current = new RefitEffectContext(false, replacementRoot.transform, after.gameObject,
                ShipLayoutType.TwoStory);
            return true;
        });
        SameSlots(before, original);
        Material newPaint = after.sharedMaterials[0];
        Check(!ReferenceEquals(newPaint, replacementSource), "replacement root was not painted after rebuild");
        Check(ReferenceEquals(newPaint.GetTexture(Id("_BaseColorMap")),
            f.Donors[0, 1].GetTexture(Id("_BaseColorMap"))), "replacement root received the wrong paint family");
        f.Effect.Apply(0, current);
        SameSlots(after, replacementSource);
        Check(newPaint.DestroyCalls == 1, "replacement root paint was not released");
    }

    private static void FrameworkEffectiveLevel()
    {
        foreach (bool isHost in new[] { true, false })
        {
            using var f = new Fixture();
            Material original = Original("HangarShipHull");
            var hull = f.Renderer("ShipHull", new[] { original });
            var ledger = new RefitLedger();
            ledger.SetLevel(ShipUpgradeId.PaintJobs, 4);
            RefitEffects.Register(f.Effect);
            bool hostEnabled = true;
            var lifecycle = new RefitEffectLifecycle(ledger, _ => hostEnabled,
                () => new RefitEffectContext(isHost, f.Root.transform, null, ShipLayoutType.Vanilla));
            lifecycle.AfterLedgerChange(null);
            Material painted = hull.sharedMaterials[0];
            Check(!ReferenceEquals(painted, original), "framework omitted paint with a null ShipInside");

            hostEnabled = false;
            lifecycle.AfterLedgerChange(null);
            SameSlots(hull, original);
            Check(painted.DestroyCalls == 1, "host-disabled paint clone survived");
            Check(ledger.LevelOf(ShipUpgradeId.PaintJobs) == 4, "host disable erased retained paint ownership");

            hostEnabled = true;
            lifecycle.AfterLedgerChange(null);
            Material restoredPaint = hull.sharedMaterials[0];
            Check(!ReferenceEquals(restoredPaint, original), "host re-enable did not restore retained scheme");
            Check(ReferenceEquals(restoredPaint.GetTexture(Id("_BaseColorMap")),
                f.Donors[2, 0].GetTexture(Id("_BaseColorMap"))), "host re-enable selected the wrong scheme");

            ledger.Clear();
            lifecycle.AfterLedgerChange(null);
            SameSlots(hull, original);
            Check(restoredPaint.DestroyCalls == 1, "firing left owned paint alive");
        }
    }
}
