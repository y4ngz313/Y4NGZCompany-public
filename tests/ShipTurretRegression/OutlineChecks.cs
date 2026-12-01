using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Rendering.Outlines;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // #1560 U3 / #1760 S5: enemy eligibility, feed-visible layers and the outline target registry.
    internal static class OutlineChecks
    {
        // The turret's ViewDistanceMetres: the camera far clip and the outline reach.
        private const float Reach = 260f;
        private const float InReachSq = 100f;

        internal static void HostileTargetsAreLiveEnemiesInReach()
        {
            Check.That(ShipTurretOutlineRules.IsHostileTarget(false, true, InReachSq, Reach),
                "An alive, active enemy within reach must be outlined.");
            Check.That(ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, Reach),
                "An enemy at the camera must be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(true, true, InReachSq, Reach),
                "A dead enemy must not be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, false, InReachSq, Reach),
                "An inactive enemy must not be outlined.");

            Check.That(ShipTurretOutlineRules.IsHostileTarget(false, true, Reach * Reach, Reach),
                "An enemy exactly at the reach must be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 261f * 261f, Reach),
                "An enemy beyond the reach must not be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, float.NaN, Reach),
                "A NaN distance must not be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, float.PositiveInfinity, Reach),
                "A positive infinite distance must not be outlined.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, float.NegativeInfinity, Reach),
                "A negative infinite distance must not be outlined.");

            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, 0f),
                "A zero reach outlines nothing, not even an enemy at the camera.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, -Reach),
                "A negative reach outlines nothing, although its square is positive.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, float.NaN),
                "A NaN reach outlines nothing.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, float.PositiveInfinity),
                "A positive infinite reach outlines nothing.");
            Check.That(!ShipTurretOutlineRules.IsHostileTarget(false, true, 0f, float.NegativeInfinity),
                "A negative infinite reach outlines nothing.");
        }

        internal static void FeedVisibleLayersFollowTheTurretCameraMask()
        {
            var layers = new Dictionary<string, int>
            {
                ["Enemies"] = 19,
                ["Enemy"] = -1,
                ["PhysicsProp"] = 6,
                ["Props"] = -1,
                ["MapHazards"] = 21
            };
            int mask = TurretCameraRecipe.CullingMask(name => layers.TryGetValue(name, out int layer) ? layer : -1);

            Check.That(ShipTurretOutlineRules.IsFeedVisibleLayer(19, mask),
                "An enemy renderer on layer 19 must be visible to the turret feed.");
            Check.That(ShipTurretOutlineRules.IsFeedVisibleLayer(0, mask),
                "A renderer on the feed's default layer must be visible.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(5, mask),
                "A UI renderer must not be outlined on a feed that excludes UI.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(7, mask),
                "A helmet-visor renderer must not be outlined on a feed that excludes the visor.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(22, mask),
                "A scan-node renderer must not be outlined on a feed that excludes scan nodes.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(31, mask),
                "A renderer outside the turret camera mask must not be outlined.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(-1, -1),
                "A negative layer must not match even when every mask bit is set.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(32, -1),
                "A layer above 31 must not wrap around to a visible mask bit.");
            Check.That(!ShipTurretOutlineRules.IsFeedVisibleLayer(19, 0),
                "An empty feed mask must not outline an enemy renderer.");
            Check.That(ShipTurretOutlineRules.IsFeedVisibleLayer(31, int.MinValue),
                "Layer 31 must remain visible when its signed mask bit is set.");
        }

        internal static void OutlineTargetSetSetsOncePerTarget()
        {
            var set = new OutlineTargetSet<FakeRenderer>();
            var a = new FakeRenderer("a");
            var b = new FakeRenderer("b");
            var c = new FakeRenderer("c");

            set.Set(a, 0);
            set.Set(a, 2);
            Check.Equal(1, set.Count, "Setting the same renderer twice must keep one entry");
            Check.That(ReferenceEquals(a, set[0].Target), "The entry must hold the renderer that was set.");
            Check.Equal(2, set[0].Channel, "A second Set must update the channel");

            set.Set(b, 1);
            set.Set(c, 0);
            set.Set(b, 0);
            Check.Equal(3, set.Count, "Distinct renderers must each get one entry");
            ExpectOrder(set, "updating an existing entry must not move it", a, b, c);
            Check.Equal(0, set[1].Channel, "Updating b must change its channel in place");

            set.Set(null, 0);
            Check.Equal(3, set.Count, "A null target must be ignored");
            ExpectOrder(set, "a null target must not disturb the order", a, b, c);

            var twin = new FakeRenderer("a");
            set.Set(twin, 1);
            Check.Equal(4, set.Count, "Targets compare by reference, not by value");

            var fading = new FakeRenderer("fading");
            set.Set(fading, 1);
            Check.Equal(1f, set[4].Opacity, "The two-argument Set must draw at opacity 1");
            set.Set(fading, 2, 0.25f);
            Check.Equal(5, set.Count, "Updating an existing target's opacity must keep the count");
            Check.That(ReferenceEquals(fading, set[4].Target), "Updating an existing target's opacity must keep its position");
            Check.Equal(2, set[4].Channel, "The three-argument Set must update the channel in place");
            Check.Equal(0.25f, set[4].Opacity, "The three-argument Set must update the opacity in place");
            set.Set(fading, 1, 0f);
            Check.Equal(5, set.Count, "A zero opacity must keep the entry");
            Check.Equal(0f, set[4].Opacity, "A zero opacity must be stored as zero");
        }

        internal static void OutlineTargetSetRemovesAndClears()
        {
            var set = new OutlineTargetSet<FakeRenderer>();
            var a = new FakeRenderer("a");
            var b = new FakeRenderer("b");
            var c = new FakeRenderer("c");
            var d = new FakeRenderer("d");
            var e = new FakeRenderer("e");
            set.Set(a, 0);
            set.Set(b, 1);
            set.Set(c, 2);

            set.Set(c, 2, 0.5f);
            Check.That(set.Remove(b), "Removing a present target must report true.");
            Check.That(!set.Remove(b), "Removing it again must report false.");
            Check.That(!set.Remove(null), "Removing null must report false.");
            ExpectOrder(set, "Remove must keep the rest in order", a, c);
            Check.Equal(2, set.Count, "Remove must lower Count by one");
            Check.Equal(1f, set[0].Opacity, "Remove must keep the others' opacity");
            Check.Equal(0.5f, set[1].Opacity, "Remove must keep a lowered opacity on the others");

            set.Clear();
            Check.Equal(0, set.Count, "Clear must empty the set");
            set.Set(b, 1);
            Check.Equal(1, set.Count, "The set must accept targets after Clear");
            Check.Equal(1, set[0].Channel, "A target set after Clear keeps its channel");

            // Destroyed renderers stand in for Unity's dead objects, pruned before each draw.
            set.Clear();
            set.Set(a, 0);
            set.Set(b, 1);
            set.Set(c, 2);
            set.Set(d, 0);
            set.Set(e, 1);
            b.Destroyed = true;
            d.Destroyed = true;
            Check.Equal(2, set.RemoveAll(renderer => renderer.Destroyed), "RemoveAll must report every pruned target");
            ExpectOrder(set, "RemoveAll must keep the survivors in order", a, c, e);
            Check.Equal(2, set[1].Channel, "A survivor must keep its channel");
            Check.Equal(1f, set[2].Opacity, "A survivor must keep its opacity");
            Check.Equal(0, set.RemoveAll(renderer => renderer.Destroyed), "A second prune must find nothing");
            Check.Equal(0, set.RemoveAll(null), "A null predicate must prune nothing");
            Check.Equal(3, set.Count, "A null predicate must leave the set untouched");
        }

        private static void ExpectOrder(OutlineTargetSet<FakeRenderer> set, string message, params FakeRenderer[] expected)
        {
            Check.Equal(expected.Length, set.Count, message + ": count");
            for (int i = 0; i < expected.Length; i++)
                Check.That(ReferenceEquals(expected[i], set[i].Target),
                    message + ": entry " + i + " is " + set[i].Target + ", expected " + expected[i]);
        }

        private sealed class FakeRenderer
        {
            private readonly string _name;

            internal FakeRenderer(string name)
            {
                _name = name;
            }

            internal bool Destroyed { get; set; }

            public override string ToString() => _name;
        }
    }
}
