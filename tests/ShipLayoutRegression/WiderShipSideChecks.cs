using System;
using System.Linq;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    /// <summary>
    /// #1904 S2: the Wider Ship refit builds the side the host set in Wider Ship's own config, and
    /// every machine builds that side. These rows pin the pure side rules and the side's place on
    /// the RefitState / RefitTransition wire (protocol revision 14).
    /// </summary>
    internal static class WiderShipSideChecks
    {
        private static readonly ShipLayoutType[] Layouts =
        {
            ShipLayoutType.Vanilla, ShipLayoutType.Wider, ShipLayoutType.TwoStory, ShipLayoutType.WiderAndTwoStory,
        };

        private static readonly WiderShipSide[] Sides = { WiderShipSide.Left, WiderShipSide.Right, WiderShipSide.Both };

        internal static void Run()
        {
            int failed = 0;
            failed += RunRow(nameof(CheckSideValuesMatchWiderShipConfigAndUnknownReadsAsBoth), CheckSideValuesMatchWiderShipConfigAndUnknownReadsAsBoth);
            failed += RunRow(nameof(CheckOnlyWiderKeepsTheConfiguredSide), CheckOnlyWiderKeepsTheConfiguredSide);
            failed += RunRow(nameof(CheckFaceIsExtendedOnlyByItsSideOrBoth), CheckFaceIsExtendedOnlyByItsSideOrBoth);
            failed += RunRow(nameof(CheckFixtureOnUnextendedFaceTakesItsVanillaPlace), CheckFixtureOnUnextendedFaceTakesItsVanillaPlace);
            failed += RunRow(nameof(CheckInnerWallsFollowTheSide), CheckInnerWallsFollowTheSide);
            failed += RunRow(nameof(CheckHullAssetsAndCustomPostersNamesFollowTheSide), CheckHullAssetsAndCustomPostersNamesFollowTheSide);
            failed += RunRow(nameof(CheckRefitStateCarriesTheHostSideAfterItsCountedInts), CheckRefitStateCarriesTheHostSideAfterItsCountedInts);
            failed += RunRow(nameof(CheckRefitStateWithoutASideReadsAsBoth), CheckRefitStateWithoutASideReadsAsBoth);
            failed += RunRow(nameof(CheckRefitTransitionCarriesTheSideAfterItsLayout), CheckRefitTransitionCarriesTheSideAfterItsLayout);
            failed += RunRow(nameof(CheckSideAloneNeverMakesARefitDue), CheckSideAloneNeverMakesARefitDue);
            if (failed > 0)
            {
                throw new InvalidOperationException($"Wider Ship side regression checks failed ({failed} of 10 rows).");
            }

            Console.WriteLine("Wider Ship side regression checks passed (10 rows).");
        }

        private static int RunRow(string rowName, Action row)
        {
            try
            {
                row();
                return 0;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("FAIL " + ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + rowName + ": " + ex.GetType().Name + ": " + ex.Message);
            }

            return 1;
        }

        // Wider Ship 1.4.3's own enum is Side { Left, Right, Both }: its config value and the wire
        // carry the same number.
        private static void CheckSideValuesMatchWiderShipConfigAndUnknownReadsAsBoth()
        {
            const string row = nameof(CheckSideValuesMatchWiderShipConfigAndUnknownReadsAsBoth);
            Assert((int)WiderShipSide.Left == 0 && (int)WiderShipSide.Right == 1 && (int)WiderShipSide.Both == 2,
                row + ": the side values must be Wider Ship's Side values (Left 0, Right 1, Both 2).");
            Assert(WiderShipSideRules.FromRaw(0) == WiderShipSide.Left, row + ": raw 0 must read as Left.");
            Assert(WiderShipSideRules.FromRaw(1) == WiderShipSide.Right, row + ": raw 1 must read as Right.");
            Assert(WiderShipSideRules.FromRaw(2) == WiderShipSide.Both, row + ": raw 2 must read as Both.");
            foreach (int raw in new[] { -1, 3, 255, int.MinValue, int.MaxValue })
            {
                Assert(WiderShipSideRules.FromRaw(raw) == WiderShipSide.Both,
                    row + ": an unknown raw side " + raw + " must read as Both.");
            }
        }

        // 2 Story Ship has no one-side wider hull, so the combined layout is always Both.
        private static void CheckOnlyWiderKeepsTheConfiguredSide()
        {
            const string row = nameof(CheckOnlyWiderKeepsTheConfiguredSide);
            foreach (WiderShipSide side in Sides)
            {
                Assert(WiderShipSideRules.Effective(ShipLayoutType.Wider, side) == side,
                    row + ": Wider must build the configured side " + side + ".");
                Assert(WiderShipSideRules.Effective(ShipLayoutType.WiderAndTwoStory, side) == WiderShipSide.Both,
                    row + ": WiderAndTwoStory must build Both whatever the configured side (" + side + ").");
                Assert(WiderShipSideRules.Effective(ShipLayoutType.Vanilla, side) == WiderShipSide.Both
                       && WiderShipSideRules.Effective(ShipLayoutType.TwoStory, side) == WiderShipSide.Both,
                    row + ": a layout without the Wider hull must report Both (" + side + ").");
            }

            Assert(WiderShipSideRules.Effective(ShipLayoutType.Wider, (WiderShipSide)7) == WiderShipSide.Both,
                row + ": an unknown configured side must build Both.");
        }

        private static void CheckFaceIsExtendedOnlyByItsSideOrBoth()
        {
            const string row = nameof(CheckFaceIsExtendedOnlyByItsSideOrBoth);
            AssertExtends(ShipLayoutType.Wider, WiderShipSide.Left, true, false, row);
            AssertExtends(ShipLayoutType.Wider, WiderShipSide.Right, false, true, row);
            AssertExtends(ShipLayoutType.Wider, WiderShipSide.Both, true, true, row);
            AssertExtends(ShipLayoutType.WiderAndTwoStory, WiderShipSide.Both, true, true, row);
            foreach (WiderShipSide side in Sides)
            {
                AssertExtends(ShipLayoutType.Vanilla, side, false, false, row);
                AssertExtends(ShipLayoutType.TwoStory, side, false, false, row);
            }
        }

        private static void CheckFixtureOnUnextendedFaceTakesItsVanillaPlace()
        {
            const string row = nameof(CheckFixtureOnUnextendedFaceTakesItsVanillaPlace);
            AssertFixture(ShipLayoutType.Wider, WiderShipSide.Left, ShipLayoutType.Wider, ShipLayoutType.Vanilla, row);
            AssertFixture(ShipLayoutType.Wider, WiderShipSide.Right, ShipLayoutType.Vanilla, ShipLayoutType.Wider, row);
            AssertFixture(ShipLayoutType.Wider, WiderShipSide.Both, ShipLayoutType.Wider, ShipLayoutType.Wider, row);
            AssertFixture(ShipLayoutType.WiderAndTwoStory, WiderShipSide.Both,
                ShipLayoutType.WiderAndTwoStory, ShipLayoutType.WiderAndTwoStory, row);
            foreach (WiderShipSide side in Sides)
            {
                AssertFixture(ShipLayoutType.Vanilla, side, ShipLayoutType.Vanilla, ShipLayoutType.Vanilla, row);
                AssertFixture(ShipLayoutType.TwoStory, side, ShipLayoutType.TwoStory, ShipLayoutType.TwoStory, row);
            }
        }

        // Wider Ship's Walls.CreateWalls: wall_left for Left or Both; wall_right for Right or Both,
        // never under 2 Story Ship.
        private static void CheckInnerWallsFollowTheSide()
        {
            const string row = nameof(CheckInnerWallsFollowTheSide);
            foreach (bool twoStory in new[] { false, true })
            {
                Assert(WiderShipSideRules.BuildsLeftWall(WiderShipSide.Left, twoStory)
                       && !WiderShipSideRules.BuildsLeftWall(WiderShipSide.Right, twoStory)
                       && WiderShipSideRules.BuildsLeftWall(WiderShipSide.Both, twoStory),
                    row + ": the left wall must be built for Left and Both only (twoStory " + twoStory + ").");
            }

            Assert(!WiderShipSideRules.BuildsRightWall(WiderShipSide.Left, false)
                   && WiderShipSideRules.BuildsRightWall(WiderShipSide.Right, false)
                   && WiderShipSideRules.BuildsRightWall(WiderShipSide.Both, false),
                row + ": the right wall must be built for Right and Both only.");
            Assert(Sides.All(side => !WiderShipSideRules.BuildsRightWall(side, true)),
                row + ": the right wall must never be built under 2 Story Ship.");
        }

        private static void CheckHullAssetsAndCustomPostersNamesFollowTheSide()
        {
            const string row = nameof(CheckHullAssetsAndCustomPostersNamesFollowTheSide);
            AssertNames(WiderShipSide.Left, "ShipLeft_LGU", "ShipLeft.prefab", "Plane.001Left.fbx", "Left", row);
            AssertNames(WiderShipSide.Right, "ShipRight_LGU", "ShipRight.prefab", "Plane.001Right.fbx", "Right", row);
            AssertNames(WiderShipSide.Both, "ShipBoth_LGU", "ShipBoth.prefab", "Plane.001Both.fbx", "Both", row);
            Assert(Sides.Select(WiderShipSideRules.RootName).Distinct().Count() == Sides.Length,
                row + ": each side must name its own hull root.");
            foreach (string other in new[] { null, "", "ShipBoth", "ShipLeft", "ShipInsideBoth", "MelanieShip_LGU", "shipboth_lgu" })
            {
                Assert(!WiderShipSideRules.IsWiderRootName(other),
                    row + ": '" + (other ?? "null") + "' must not read as a hull root this mod builds.");
            }
        }

        // An older reader reads the length and the counted ints and stops; the side after them is
        // only read by a reader that finds the bytes for it.
        private static void CheckRefitStateCarriesTheHostSideAfterItsCountedInts()
        {
            const string row = nameof(CheckRefitStateCarriesTheHostSideAfterItsCountedInts);
            int[] wire = RefitStateMessage.FromHost(
                new RefitLedger(), Array.Empty<RefitOffer>(), ShipLayoutType.Wider, ShipLayoutType.Wider, false, false).ToWire();
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage expected),
                row + ": the host snapshot must decode.");

            foreach (WiderShipSide side in Sides)
            {
                int[] stream = RefitStateStream(wire, RefitSideWire.Encode(side));
                Assert(stream.Length * sizeof(int) == sizeof(int) * (wire.Length + 1) + RefitSideWire.Size,
                    row + ": the payload must be the length, the counted ints and one side int (" + side + ").");

                int[] counted = ReadCountedInts(stream, out int position);
                Assert(RefitStateMessage.TryFromWire(counted, out RefitStateMessage decoded),
                    row + ": the counted ints must still decode with the side after them (" + side + ").");
                Assert(decoded.Applied == expected.Applied && decoded.Target == expected.Target
                       && decoded.RefitActive == expected.RefitActive && decoded.RefitDue == expected.RefitDue
                       && decoded.Owned.Count == expected.Owned.Count && decoded.Offered.Count == expected.Offered.Count,
                    row + ": the side must not change what the counted ints decode to (" + side + ").");
                Assert(ReadTrailingSide(stream, position) == side,
                    row + ": a revision-14 reader must read the host side " + side + ".");
            }

            int[] unknown = RefitStateStream(wire, 9);
            ReadCountedInts(unknown, out int unknownPosition);
            Assert(ReadTrailingSide(unknown, unknownPosition) == WiderShipSide.Both,
                row + ": an unknown side value must read as Both.");
        }

        private static void CheckRefitStateWithoutASideReadsAsBoth()
        {
            const string row = nameof(CheckRefitStateWithoutASideReadsAsBoth);
            int[] wire = RefitStateMessage.FromHost(
                new RefitLedger(), Array.Empty<RefitOffer>(), ShipLayoutType.Wider, ShipLayoutType.Wider, false, false).ToWire();
            int[] revision13 = new int[wire.Length + 1];
            revision13[0] = wire.Length;
            Array.Copy(wire, 0, revision13, 1, wire.Length);

            int[] counted = ReadCountedInts(revision13, out int position);
            Assert(RefitStateMessage.TryFromWire(counted, out _),
                row + ": a payload without a side must still decode.");
            Assert(!RefitSideWire.IsPresent((revision13.Length - position) * sizeof(int)),
                row + ": a payload that ends after its counted ints must hold no side.");
            Assert(ReadTrailingSide(revision13, position) == WiderShipSide.Both,
                row + ": a payload without a side must read as Both.");
            Assert(!RefitSideWire.IsPresent(RefitSideWire.Size - 1) && RefitSideWire.IsPresent(RefitSideWire.Size),
                row + ": the side is read only when a whole int remains.");
            Assert(RefitSideWire.Decode(false, (int)WiderShipSide.Left) == WiderShipSide.Both,
                row + ": an absent side must read as Both whatever the raw value.");
        }

        private static void CheckRefitTransitionCarriesTheSideAfterItsLayout()
        {
            const string row = nameof(CheckRefitTransitionCarriesTheSideAfterItsLayout);
            foreach (WiderShipSide side in Sides)
            {
                int[] transition = { (int)ShipLayoutType.Wider, RefitSideWire.Encode(side) };
                Assert(transition[0] == (int)ShipLayoutType.Wider,
                    row + ": the layout must stay the first int (" + side + ").");
                Assert(ReadTrailingSide(transition, 1) == side,
                    row + ": the transition must carry the side " + side + ".");
            }

            int[] revision13 = { (int)ShipLayoutType.Wider };
            Assert(ReadTrailingSide(revision13, 1) == WiderShipSide.Both,
                row + ": a transition without a side must read as Both.");
        }

        // The side is not part of the refit-due rule: a host already standing on its target is
        // never due again because Wider Ship's config names another side.
        private static void CheckSideAloneNeverMakesARefitDue()
        {
            const string row = nameof(CheckSideAloneNeverMakesARefitDue);
            Assert(!RefitLayoutRules.IsRefitDue(ShipLayoutType.Wider, ShipLayoutType.Wider, ShipLayoutType.Vanilla),
                row + ": a Wider hull must not be due again for Wider, whatever side either names.");
            foreach (ShipLayoutType layout in Layouts)
            {
                Assert(!RefitLayoutRules.IsRefitDue(layout, layout, ShipLayoutType.Vanilla),
                    row + ": an applied " + layout + " must not be due again for " + layout + ".");
            }
        }

        private static int[] RefitStateStream(int[] wire, int rawSide)
        {
            int[] stream = new int[wire.Length + 2];
            stream[0] = wire.Length;
            Array.Copy(wire, 0, stream, 1, wire.Length);
            stream[stream.Length - 1] = rawSide;
            return stream;
        }

        // The controller's reader: the length, then that many ints.
        private static int[] ReadCountedInts(int[] stream, out int position)
        {
            int length = stream[0];
            int[] counted = new int[length];
            Array.Copy(stream, 1, counted, 0, length);
            position = 1 + length;
            return counted;
        }

        // The controller's side read: only when a whole int remains after position.
        private static WiderShipSide ReadTrailingSide(int[] stream, int position)
        {
            bool present = RefitSideWire.IsPresent((stream.Length - position) * sizeof(int));
            return RefitSideWire.Decode(present, present ? stream[position] : 0);
        }

        private static void AssertExtends(ShipLayoutType layout, WiderShipSide side, bool left, bool right, string row)
        {
            Assert(WiderShipSideRules.Extends(layout, side, HullFace.Left) == left
                   && WiderShipSideRules.Extends(layout, side, HullFace.Right) == right,
                row + ": " + layout + "/" + side + " must extend left=" + left + ", right=" + right + ".");
        }

        private static void AssertFixture(ShipLayoutType layout, WiderShipSide side, ShipLayoutType left, ShipLayoutType right, string row)
        {
            Assert(WiderShipSideRules.FixtureLayout(layout, side, HullFace.Left) == left
                   && WiderShipSideRules.FixtureLayout(layout, side, HullFace.Right) == right,
                row + ": " + layout + "/" + side + " fixtures must take left=" + left + ", right=" + right + ".");
        }

        private static void AssertNames(WiderShipSide side, string root, string prefab, string poster, string customPosters, string row)
        {
            Assert(WiderShipSideRules.RootName(side) == root, row + ": " + side + " must name the root " + root + ".");
            Assert(WiderShipSideRules.IsWiderRootName(root), row + ": " + root + " must read as a hull root this mod builds.");
            Assert(WiderShipSideRules.PrefabName(side) == prefab, row + ": " + side + " must load " + prefab + ".");
            Assert(WiderShipSideRules.PosterMeshName(side) == poster, row + ": " + side + " must load " + poster + ".");
            Assert(WiderShipSideRules.CustomPostersName(side) == customPosters,
                row + ": " + side + " must tell CustomPosters '" + customPosters + "'.");
        }
    }
}
