using System;
using Y4NGZCompany.Escalations.Bundy;
using static Checks;

// #1746 SP7: human-scale pair offsets follow the attacker rig, and a blocked preferred
// finisher must never hide a shorter fitting variant or turn an empty fit set into a kill.
static class FinisherPlacementRows
{
    static void Near(float value, float expected, string label)
    {
        if (float.IsNaN(value) || Math.Abs(value - expected) > 0.00001f)
            throw new Exception("FAIL " + label);
        Passed++;
    }

    static void Same(int value, int expected, string label)
    {
        if (value != expected) throw new Exception("FAIL " + label);
        Passed++;
    }

    internal static void Run()
    {
        ScaledRigOffset();
        UnitRigOffset();
        InvalidRigScalesUseHumanFrame();
        InclusiveRigScaleBounds();
        HeightStaysWorldSpace();
        PreferredFitWins();
        BlockedPreferredUsesShortestTravel();
        OnlyStabFits();
        NoVariantFits();
        BeginVariantWithoutMaskKeepsPreferred();
        BeginVariantNeverRefuses();
        BeginVariantSubstitutesFittingIndex();
    }

    static (float X, float Y, float Z) Offset(float rigScale)
    {
        return BundyFinisherPairFrame.ScalePlanar(
            0.4f, 0.6f, 1.15f, BundyFinisherPairFrame.ResolveRigScale(rigScale));
    }

    static void ScaledRigOffset()
    {
        var offset = Offset(1.75f);
        Near(offset.Z, 2.0125f, "ScaledRigOffset");
        Near(offset.X, 0.7f, "ScaledRigOffset.X");
    }

    static void UnitRigOffset()
    {
        var offset = Offset(1f);
        Near(offset.Z, 1.15f, "UnitRigOffset");
        Near(offset.X, 0.4f, "UnitRigOffset.X");
    }

    static void InvalidRigScalesUseHumanFrame()
    {
        foreach (float scale in new[] { float.NaN, 0f, -1f, 5f, float.PositiveInfinity, float.NegativeInfinity })
        {
            var offset = Offset(scale);
            Near(offset.Z, 1.15f, "InvalidRigScalesUseHumanFrame");
            Near(offset.X, 0.4f, "InvalidRigScalesUseHumanFrame.X");
        }
    }

    static void InclusiveRigScaleBounds()
    {
        Near(Offset(0.25f).Z, 0.2875f, "InclusiveRigScaleBounds.minimum");
        Near(Offset(4f).Z, 4.6f, "InclusiveRigScaleBounds.maximum");
        Near(Offset(0.249f).Z, 1.15f, "InclusiveRigScaleBounds.below");
        Near(Offset(4.001f).Z, 1.15f, "InclusiveRigScaleBounds.above");
    }

    static void HeightStaysWorldSpace()
    {
        Near(Offset(1.75f).Y, 0.6f, "HeightStaysWorldSpace");
        Near(BundyFinisherPairFrame.ScalePlanar(0f, -0.25f, 1.15f, 4f).Y,
            -0.25f, "HeightStaysWorldSpace.negative");
    }

    static void PreferredFitWins()
    {
        bool[] fits = { true, true, true };
        Same(BundyFinisherClearancePolicy.SelectVariant(1, fits), 1, "PreferredFitWins");
        Same(BundyFinisherClearancePolicy.SelectVariant(2, fits), 2, "PreferredFitWins.stab");
    }

    static void BlockedPreferredUsesShortestTravel()
    {
        Same(BundyFinisherClearancePolicy.SelectVariant(2, new[] { true, true, false }),
            0, "BlockedPreferredUsesShortestTravel");
        Same(BundyFinisherClearancePolicy.SelectVariant(0, new[] { false, true, true }),
            1, "BlockedPreferredUsesShortestTravel.saw");
    }

    static void OnlyStabFits()
    {
        Same(BundyFinisherClearancePolicy.SelectVariant(0, new[] { false, false, true }),
            2, "OnlyStabFits");
    }

    static void NoVariantFits()
    {
        Same(BundyFinisherClearancePolicy.SelectVariant(1, new[] { false, false, false }),
            -1, "NoVariantFits");
    }

    static void BeginVariantWithoutMaskKeepsPreferred()
    {
        Same(BundyFinisherClearancePolicy.ResolveBeginVariant(1, new[] { false, false, false }, false),
            1, "BeginVariantWithoutMaskKeepsPreferred");
    }

    static void BeginVariantNeverRefuses()
    {
        Same(BundyFinisherClearancePolicy.ResolveBeginVariant(2, new[] { false, false, false }, true),
            2, "BeginVariantNeverRefuses");
    }

    static void BeginVariantSubstitutesFittingIndex()
    {
        Same(BundyFinisherClearancePolicy.ResolveBeginVariant(0, new[] { false, true, false }, true),
            1, "BeginVariantSubstitutesFittingIndex");
    }
}
