using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 S7e: row R28, the named-node rig contract with the turret asset. #1760 W14-D: the base art (Pillar, Telescope)
    // is optional; the stand-in hangs on the W14-F wall bracket, its root flush on the hull and +Z out of it.
    internal static class RigContractChecks
    {
        internal static void RigContract()
        {
            ShipTurretRigContract.FallbackPart[] parts = ShipTurretRigContract.FallbackParts;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ShipTurretRigContract.FallbackPart part in parts)
            {
                Check.That(!string.IsNullOrEmpty(part.Path), "every stand-in part needs a path");
                Check.That(!seen.Contains(part.Path), "the stand-in lists " + part.Path + " twice");
                int slash = part.Path.LastIndexOf('/');
                if (slash >= 0)
                    Check.That(seen.Contains(part.Path.Substring(0, slash)),
                        "the stand-in must list the parent of " + part.Path + " before it");
                seen.Add(part.Path);
            }

            foreach (string required in ShipTurretRigContract.RequiredNodePaths)
                Check.That(seen.Contains(required), "the stand-in must contain the required node " + required);

            string[] contract =
            {
                "YawPivot", "YawPivot/YawRing", "YawPivot/PitchPivot", "YawPivot/PitchPivot/Gun",
                "YawPivot/PitchPivot/Muzzle", "YawPivot/PitchPivot/Camera", "YawPivot/PitchPivot/StatusLamp",
            };
            Check.Equal(string.Join(",", contract), string.Join(",", ShipTurretRigContract.RequiredNodePaths),
                "the rig requires exactly the yaw pivot, ring, pitch pivot, gun, muzzle, camera and status lamp, in that order");
            foreach (string optional in new[] { "Pillar", "Pillar/Telescope", "Pillar/Mast", "Bracket" })
                Check.That(Array.IndexOf(ShipTurretRigContract.RequiredNodePaths, optional) < 0, optional + " is base art, never required");

            List<string> none = ShipTurretRigContract.FindMissingNodes(path => NodeExists(seen, path));
            Check.Equal(0, none.Count, "a node set built from the stand-in must report no missing nodes");

            var withoutPitch = new HashSet<string>(seen, StringComparer.Ordinal);
            withoutPitch.Remove(ShipTurretRigContract.PitchPivotPath);
            List<string> missing = ShipTurretRigContract.FindMissingNodes(path => NodeExists(withoutPitch, path));
            string[] expected =
            {
                ShipTurretRigContract.PitchPivotPath,
                ShipTurretRigContract.GunPath,
                ShipTurretRigContract.MuzzlePath,
                ShipTurretRigContract.CameraPath,
                ShipTurretRigContract.StatusLampPath,
            };
            Check.Equal(string.Join(",", expected), string.Join(",", missing),
                "without YawPivot/PitchPivot the missing nodes must be PitchPivot, Gun, Muzzle, Camera, StatusLamp in contract order");

            List<string> all = ShipTurretRigContract.FindMissingNodes(null);
            Check.Equal(string.Join(",", ShipTurretRigContract.RequiredNodePaths), string.Join(",", all),
                "a null predicate must report every required node in contract order");

            Check.That(ShipTurretRigContract.IsPaintMaterialName("M_ShipTurret_Paint"), "M_ShipTurret_Paint is a paint material");
            Check.That(ShipTurretRigContract.IsPaintMaterialName("M_ShipTurret_Paint_Housing"), "a name starting with the paint prefix is a paint material");
            Check.That(!ShipTurretRigContract.IsPaintMaterialName("M_ShipTurret_Metal"), "the metal material is never paint");
            Check.That(!ShipTurretRigContract.IsPaintMaterialName("m_shipturret_paint"), "the paint prefix match is case-sensitive");
            Check.That(!ShipTurretRigContract.IsPaintMaterialName(null), "a null material name is not paint");

            ShipTurretRigContract.FallbackPart muzzle = Find(parts, ShipTurretRigContract.MuzzlePath);
            ShipTurretRigContract.FallbackPart camera = Find(parts, ShipTurretRigContract.CameraPath);
            Check.That(muzzle.PosZ > 0f, "the stand-in Muzzle must sit in front of PitchPivot (+Z)");
            Check.That(camera.PosZ > 0f, "the stand-in Camera must sit in front of PitchPivot (+Z) so the gun housing is behind it");
            // The stand-in's bracket boxes hang on the hull face and carry the gun out to its yaw pivot: no floating gun, and
            // nothing behind the hull.
            ShipTurretRigContract.FallbackPart pivot = Find(parts, ShipTurretRigContract.YawPivotPath);
            Check.Near(0f, pivot.PosX, 1e-6f, "the stand-in's yaw pivot is on the plate's centre line");
            Check.Near(0.42f, pivot.PosY, 1e-6f, "the stand-in's yaw pivot is 0.42 above the plate centre, as the W14-F bracket's");
            Check.Near(0.60f, pivot.PosZ, 1e-6f, "the stand-in's yaw axis is 0.60 out of the hull, as the W14-F bracket's");
            float bracketBack = float.MaxValue;
            float bracketTop = float.MinValue;
            int bracketBoxes = 0;
            foreach (ShipTurretRigContract.FallbackPart part in parts)
            {
                Check.That(!part.Path.StartsWith("Pillar", StringComparison.Ordinal), "the stand-in has no pillar or telescope: " + part.Path);
                if (!part.Path.StartsWith("Bracket/", StringComparison.Ordinal))
                    continue;
                Check.Equal(ShipTurretRigContract.FallbackShape.Box, part.Shape, "the stand-in bracket part " + part.Path + " is a box");
                Check.Equal(ShipTurretRigContract.FallbackMaterial.Metal, part.Material, "the stand-in bracket part " + part.Path + " is metal");
                bracketBack = Math.Min(bracketBack, part.PosZ - part.ScaleZ / 2f);
                bracketTop = Math.Max(bracketTop, part.PosY + part.ScaleY / 2f);
                bracketBoxes++;

                // What the stand-in shows is what collides: its box is the root proxy of the same name.
                string proxyName = ShipTurretRigContract.BracketProxyPrefix + part.Path.Substring("Bracket/".Length);
                bool matched = false;
                foreach (ShipTurretRigContract.ColliderProxy proxy in ShipTurretRigContract.ColliderProxies)
                {
                    if (proxy.Name != proxyName)
                        continue;
                    matched = proxy.ParentPath == ShipTurretRigContract.RootPath
                        && proxy.CenterX == part.PosX && proxy.CenterY == part.PosY && proxy.CenterZ == part.PosZ
                        && proxy.SizeX == part.ScaleX && proxy.SizeY == part.ScaleY && proxy.SizeZ == part.ScaleZ;
                }

                Check.That(matched, "the stand-in bracket part " + part.Path + " must be the root proxy " + proxyName + ", same box");
            }

            Check.Equal(4, bracketBoxes, "the stand-in bracket is the plate, arm, post and brace");
            Check.Near(0f, bracketBack, 1e-4f, "the stand-in bracket must sit flush on the hull face, never behind it");
            Check.Near(pivot.PosY, bracketTop, 1e-4f, "the stand-in bracket must reach the yaw pivot");
            Check.Equal(ShipTurretRigContract.FallbackMaterial.Paint, Find(parts, "YawPivot/PitchPivot/Gun/Housing").Material, "the stand-in Housing takes the paint");
            Check.Equal(ShipTurretRigContract.FallbackMaterial.Metal, Find(parts, "YawPivot/PitchPivot/Gun/BarrelLeft").Material, "the stand-in left barrel is metal");
            Check.Equal(ShipTurretRigContract.FallbackMaterial.Metal, Find(parts, "YawPivot/PitchPivot/Gun/BarrelRight").Material, "the stand-in right barrel is metal");
            Check.Equal(ShipTurretRigContract.FallbackMaterial.Lamp, Find(parts, ShipTurretRigContract.StatusLampPath).Material, "the stand-in StatusLamp uses the lamp material");
        }

        // A node exists only when it and every ancestor exist, like Transform.Find on a real hierarchy.
        private static bool NodeExists(HashSet<string> nodes, string path)
        {
            for (string current = path; ; )
            {
                if (!nodes.Contains(current))
                    return false;
                int slash = current.LastIndexOf('/');
                if (slash < 0)
                    return true;
                current = current.Substring(0, slash);
            }
        }

        private static ShipTurretRigContract.FallbackPart Find(ShipTurretRigContract.FallbackPart[] parts, string path)
        {
            foreach (ShipTurretRigContract.FallbackPart part in parts)
            {
                if (part.Path == path)
                    return part;
            }

            throw new CheckFailedException("the stand-in has no part " + path);
        }
    }
}
