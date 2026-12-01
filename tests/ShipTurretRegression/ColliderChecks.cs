using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1760 W14-D: the collider recipe ShipTurret.BuildVisual turns into Room-layer BoxCollider children on each wall gun's
    // model (both guns take the same prefab and recipe). This is a recipe row, not a spawned-object row: the harness cannot
    // instantiate Unity objects, so the layer, the non-trigger flag and the parenting under each mount are proven in game.
    // #1760 W14-F: the root is the wall plate's back-face centre on the hull, +Z out of it; the expected numbers are the
    // bracket's part bounds in docs/assets/32-ship-turret-asset.md, Mount point.
    internal static class ColliderChecks
    {
        private const float Eps = 0.001f;

        internal static void EachGunsColliderProxiesCoverBracketAndGun()
        {
            ShipTurretRigContract.ColliderProxy[] proxies = ShipTurretRigContract.ColliderProxies;
            Check.Equal(8, ShipTurretRigContract.RoomLayerFallback, "the Room layer fallback is layer 8, as the console probe uses");

            var expectedParents = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["BracketPlate"] = ShipTurretRigContract.RootPath,
                ["BracketArm"] = ShipTurretRigContract.RootPath,
                ["BracketPost"] = ShipTurretRigContract.RootPath,
                ["BracketBrace"] = ShipTurretRigContract.RootPath,
                ["YawRing"] = ShipTurretRigContract.YawPivotPath,
                ["Housing"] = ShipTurretRigContract.GunPath,
                ["Barrels"] = ShipTurretRigContract.GunPath,
            };
            var required = new HashSet<string>(ShipTurretRigContract.RequiredNodePaths, StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (ShipTurretRigContract.ColliderProxy proxy in proxies)
            {
                Check.That(names.Add(proxy.Name), "proxy names are unique: " + proxy.Name);
                Check.That(expectedParents.ContainsKey(proxy.Name), "unexpected proxy " + proxy.Name + ": the recipe is the bracket plate, arm, post and brace, yaw ring, housing and barrels");
                Check.Equal(expectedParents[proxy.Name], proxy.ParentPath, proxy.Name + ": parent node");
                Check.That(proxy.ParentPath == ShipTurretRigContract.RootPath || required.Contains(proxy.ParentPath),
                    proxy.Name + ": its parent must be the model root or a required node, so both build paths have it");
                Check.That(proxy.SizeX > 0f && proxy.SizeY > 0f && proxy.SizeZ > 0f, proxy.Name + ": every box side is positive");
            }

            foreach (string name in expectedParents.Keys)
                Check.That(names.Contains(name), "the recipe must have the " + name + " proxy");
            foreach (string gone in new[] { "Base", "Mast", "Telescope" })
                Check.That(!names.Contains(gone), "the old pedestal's " + gone + " proxy must be gone");

            ShipTurretRigContract.ColliderProxy plate = Proxy("BracketPlate");
            ShipTurretRigContract.ColliderProxy arm = Proxy("BracketArm");
            ShipTurretRigContract.ColliderProxy post = Proxy("BracketPost");
            ShipTurretRigContract.ColliderProxy brace = Proxy("BracketBrace");
            ShipTurretRigContract.ColliderProxy ring = Proxy("YawRing");
            ShipTurretRigContract.ColliderProxy housing = Proxy("Housing");
            ShipTurretRigContract.ColliderProxy barrels = Proxy("Barrels");

            Check.Near(0.54f, housing.SizeX, 0.02f, "the housing is within 0.02 of the authored 0.54 m wide");
            Check.Near(0.44f, housing.SizeY, 0.02f, "the housing is within 0.02 of the authored 0.44 m tall");
            Check.Near(0.59f, housing.SizeZ, 0.02f, "the housing is within 0.02 of the authored 0.59 m long");

            // The yaw axis stands 0.60 out of the hull with the pivot 0.42 above the plate centre (the W14-F bracket).
            Offset pivot = Origin(ShipTurretRigContract.YawPivotPath);
            Check.Near(0f, pivot.x, Eps, "the yaw pivot is on the plate's centre line");
            Check.Near(0.42f, pivot.y, Eps, "the yaw pivot is 0.42 above the plate centre");
            Check.Near(0.60f, pivot.z, Eps, "the yaw axis is 0.60 out of the hull");

            // The plate: 0.60 x 0.72 x 0.035, centred on the root, its back face flush on the hull.
            AssertBox(plate, -0.30f, 0.30f, -0.36f, 0.36f, 0f, 0.035f, "the wall plate");
            // The arm box: the knee arm, collar, bearing cap and seat, from the plate's face past the cap to the yaw pivot.
            AssertBox(arm, -0.20f, 0.20f, 0.15f, 0.42f, 0.035f, 0.80f, "the arm (knee arm, collar, cap and seat)");
            // The bearing post: 0.15 square on the yaw axis, from Y 0.02 up to the pivot.
            AssertBox(post, -0.075f, 0.075f, 0.02f, 0.42f, 0.525f, 0.675f, "the bearing post");
            // The 45-degree brace under the arm, by its bounds: X +-0.09, Y -0.25 at the plate up to the arm's 0.15 underside at Z 0.43.
            AssertBox(brace, -0.09f, 0.09f, -0.25f, 0.15f, 0.035f, 0.43f, "the brace");
            Check.Near(pivot.y, pivot.y + Bottom(ring), Eps, "the yaw ring sits on the pivot");
            Check.Near(Top(arm), pivot.y + Bottom(ring), Eps, "the yaw ring rests on the bracket's seat with no gap");

            // The barrel box starts inside the housing and ends at the muzzle.
            float muzzleZ = Origin(ShipTurretRigContract.MuzzlePath).z - Origin(ShipTurretRigContract.GunPath).z;
            Check.Near(muzzleZ, barrels.CenterZ + barrels.SizeZ / 2f, Eps, "the barrel box ends at the muzzle Z");
            Check.That(barrels.CenterZ - barrels.SizeZ / 2f <= housing.CenterZ + housing.SizeZ / 2f, "the barrel box starts inside the housing");

            // Aim (0, 0): every box inside the authored envelope (X +-0.302, Y -0.36..1.06, Z 0..1.90), so none enters the hull.
            foreach (ShipTurretRigContract.ColliderProxy proxy in proxies)
            {
                Offset o = Origin(proxy.ParentPath);
                Check.That(o.x + proxy.CenterX - proxy.SizeX / 2f >= -0.302f - Eps && o.x + proxy.CenterX + proxy.SizeX / 2f <= 0.302f + Eps,
                    proxy.Name + ": inside the envelope in X");
                Check.That(o.y + proxy.CenterY - proxy.SizeY / 2f >= -0.36f - Eps && o.y + proxy.CenterY + proxy.SizeY / 2f <= 1.06f + Eps,
                    proxy.Name + ": inside the envelope in Y");
                Check.That(o.z + proxy.CenterZ - proxy.SizeZ / 2f >= -Eps && o.z + proxy.CenterZ + proxy.SizeZ / 2f <= 1.90f + Eps,
                    proxy.Name + ": inside the envelope in Z, never behind the hull face");
            }
        }

        // A root-local bracket box against its authored bounds.
        private static void AssertBox(ShipTurretRigContract.ColliderProxy box, float minX, float maxX, float minY, float maxY, float minZ, float maxZ, string label)
        {
            Check.Near(minX, box.CenterX - box.SizeX / 2f, Eps, label + ": min X");
            Check.Near(maxX, box.CenterX + box.SizeX / 2f, Eps, label + ": max X");
            Check.Near(minY, Bottom(box), Eps, label + ": min Y");
            Check.Near(maxY, Top(box), Eps, label + ": max Y");
            Check.Near(minZ, box.CenterZ - box.SizeZ / 2f, Eps, label + ": min Z");
            Check.Near(maxZ, box.CenterZ + box.SizeZ / 2f, Eps, label + ": max Z");
        }

        private static ShipTurretRigContract.ColliderProxy Proxy(string name)
        {
            foreach (ShipTurretRigContract.ColliderProxy proxy in ShipTurretRigContract.ColliderProxies)
            {
                if (proxy.Name == name)
                    return proxy;
            }

            throw new CheckFailedException("the recipe has no proxy " + name);
        }

        // Local Y of a box's top / bottom in its parent's frame.
        private static float Top(ShipTurretRigContract.ColliderProxy proxy)
        {
            return proxy.CenterY + proxy.SizeY / 2f;
        }

        private static float Bottom(ShipTurretRigContract.ColliderProxy proxy)
        {
            return proxy.CenterY - proxy.SizeY / 2f;
        }

        private struct Offset
        {
            internal float x, y, z;
        }

        // The node's origin in ShipTurret space: the stand-in's local positions summed down the path (every ancestor has unit
        // scale and identity rotation, which the contract states for the prefab too). The model root is the origin.
        private static Offset Origin(string path)
        {
            var origin = new Offset();
            if (path == ShipTurretRigContract.RootPath)
                return origin;

            string prefix = null;
            foreach (string segment in path.Split('/'))
            {
                prefix = prefix == null ? segment : prefix + "/" + segment;
                ShipTurretRigContract.FallbackPart part = default;
                bool found = false;
                foreach (ShipTurretRigContract.FallbackPart candidate in ShipTurretRigContract.FallbackParts)
                {
                    if (candidate.Path == prefix)
                    {
                        part = candidate;
                        found = true;
                        break;
                    }
                }

                if (!found)
                    throw new CheckFailedException("the stand-in has no part " + prefix);
                if (Math.Abs(part.ScaleX - 1f) > Eps || Math.Abs(part.ScaleY - 1f) > Eps || Math.Abs(part.ScaleZ - 1f) > Eps)
                    throw new CheckFailedException(prefix + " has a non-unit scale, so a proxy under it would inherit it");
                origin.x += part.PosX;
                origin.y += part.PosY;
                origin.z += part.PosZ;
            }

            return origin;
        }
    }
}
