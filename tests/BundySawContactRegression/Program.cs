using System;
using System.Collections.Generic;
using Y4NGZCompany.Escalations.Bundy;
using static TestRun;

class Program
{
    static void Check(bool condition, string label) => Assert(condition, label);

    static BundySawContactMaterial Tag(string tag) => BundySawSurfaceClassifier.Classify(tag, null, null, null);

    static BundySawContactMaterial Names(string collider, string physic, string renderer) =>
        BundySawSurfaceClassifier.Classify("Untagged", collider, physic, renderer);

    static bool Has(BundySawContactFlags flags, BundySawContactFlags flag) => (flags & flag) == flag;

    static void StepFor(ref BundySawCutLoopEnvelope envelope, float dt, int steps)
    {
        for (int i = 0; i < steps; i++)
            envelope.Step(dt);
    }

    // A wall the marks are tried on along x: every try lands unless the wall is not solid or the try hits the hole.
    sealed class MarkSurface
    {
        public readonly List<float> Tried = new List<float>();
        public bool Solid = true;
        public float Hole = float.NaN;
    }

    struct Placer : IBundySawChopMarkPlacer
    {
        public MarkSurface Surface;

        public bool TryPlace(float x, float y, float z)
        {
            Surface.Tried.Add(x);
            return Surface.Solid && !(Math.Abs(x - Surface.Hole) < 0.0001f);
        }
    }

    // The x of every mark one contact message at x tries, in order.
    static float[] Tries(
        ref BundySawChopMarkSpacing spacing,
        MarkSurface surface,
        BundySawContactMaterial material,
        float x,
        BundySawContactFlags flags = BundySawContactFlags.None)
    {
        surface.Tried.Clear();
        var placer = new Placer { Surface = surface };
        spacing.Place(material, flags, x, 0f, 0f, ref placer);
        return surface.Tried.ToArray();
    }

    static bool Same(float[] tried, params float[] expected)
    {
        if (tried.Length != expected.Length)
            return false;

        for (int i = 0; i < tried.Length; i++)
        {
            if (Math.Abs(tried[i] - expected[i]) > 0.0001f)
                return false;
        }

        return true;
    }

    static int Main()
    {
        ClassifierRows();
        SenderRows();
        EnvelopeRows();
        ChopMarkRows();
        SpacingRows();

        return Exit("Bundy saw contact");
    }

    static void ClassifierRows()
    {
        string[] concreteTags = { "Concrete", "Gravel", "Grass", "Rock", "Puddle", "Tiles", "Snow", "Carpet", "Untagged", "Slime", "AnomalyObject" };
        foreach (string tag in concreteTags)
            Check(Tag(tag) == BundySawContactMaterial.Concrete, "vanilla tag " + tag + " -> Concrete");
        foreach (string tag in new[] { "Catwalk", "Aluminum", "Metal" })
            Check(Tag(tag) == BundySawContactMaterial.Metal, "vanilla tag " + tag + " -> Metal");
        foreach (string tag in new[] { "Wood", "Tree" })
            Check(Tag(tag) == BundySawContactMaterial.Wood, "vanilla tag " + tag + " -> Wood");
        foreach (string tag in new[] { "Player", "PlayerBody", "PlayerRagdoll", "Enemy" })
            Check(Tag(tag) == BundySawContactMaterial.Flesh, "vanilla tag " + tag + " -> Flesh");

        Check(Names("Railing_02", null, null) == BundySawContactMaterial.Metal, "collider name railing -> Metal");
        Check(Names("Cube", "PipePhysics", null) == BundySawContactMaterial.Metal, "physic material name pipe -> Metal");
        Check(Names("Cube", null, "VentCover") == BundySawContactMaterial.Metal, "renderer material name vent -> Metal");
        Check(Names("GirderBeam", null, null) == BundySawContactMaterial.Metal, "collider name girder -> Metal");
        Check(Names(null, null, "ShipInsideMat") == BundySawContactMaterial.Metal, "renderer material name shipinside -> Metal");
        Check(Names("ShipHullCollider", null, null) == BundySawContactMaterial.Metal, "collider name shiphull -> Metal");
        Check(Names("Cube", "SteelPanel", null) == BundySawContactMaterial.Metal, "physic material name steel -> Metal");
        Check(BundySawSurfaceClassifier.Classify("Concrete", "Pipe", null, null) == BundySawContactMaterial.Metal,
            "a Concrete-tagged Pipe -> Metal (the name wins over a non-metal tag)");
        Check(Names("WoodenCrate", null, null) == BundySawContactMaterial.Wood, "collider name wood -> Wood");
        Check(Names("Cube", "PlankFloor", null) == BundySawContactMaterial.Wood, "physic material name plank -> Wood");
        Check(Names("Cube", null, "TimberBeams") == BundySawContactMaterial.Wood, "renderer material name timber -> Wood");
        Check(Names("StreetLamp", null, null) == BundySawContactMaterial.Concrete, "collider name street -> Concrete (no tree on names)");
        Check(Names("Cube", null, "EnvironmentRock") == BundySawContactMaterial.Concrete, "renderer material name Environment -> Concrete (no iron on names)");

        BundySawContactMaterial[] unknown =
        {
            BundySawSurfaceClassifier.Classify(null, null, null, null),
            BundySawSurfaceClassifier.Classify(string.Empty, string.Empty, string.Empty, string.Empty),
            Tag("InteractTrigger"),
            Tag("Cube"),
            Tag("testTrigger"),
            Names("Cube", null, null),
        };
        bool allConcrete = true;
        foreach (BundySawContactMaterial material in unknown)
            allConcrete &= material == BundySawContactMaterial.Concrete && material != BundySawContactMaterial.None;
        Check(allConcrete, "R2 an unknown surface is Concrete, never silent");
    }

    static void SenderRows()
    {
        var sender = new BundySawContactSender();
        bool begun = sender.TryUpdate(BundySawContactMaterial.Concrete, 0f, 0f, 0f, 0f, out BundySawContactFlags beginFlags);
        Check(begun && Has(beginFlags, BundySawContactFlags.NewContact) && sender.Active,
            "a contact starts at once with NewContact");
        Check(!sender.TryUpdate(BundySawContactMaterial.Concrete, 0f, 0f, 0f, 0.5f, out _),
            "a second update at the same point sends nothing");
        Check(sender.TryUpdate(BundySawContactMaterial.Concrete, 1f, 0f, 0f, 0.6f, out BundySawContactFlags moveFlags) &&
                !Has(moveFlags, BundySawContactFlags.NewContact),
            "a later update carries no NewContact");

        sender = new BundySawContactSender();
        sender.TryUpdate(BundySawContactMaterial.Concrete, 0f, 0f, 0f, 0f, out _);
        Check(!sender.TryUpdate(BundySawContactMaterial.Concrete, 1f, 0f, 0f, 0.19f, out _),
            "an update inside 0.2 s of the last send is capped");
        Check(sender.TryUpdate(BundySawContactMaterial.Concrete, 1f, 0f, 0f, 0.21f, out _),
            "an update after 0.2 s sends");

        sender = new BundySawContactSender();
        sender.TryUpdate(BundySawContactMaterial.Concrete, 0f, 0f, 0f, 0f, out _);
        Check(!sender.TryUpdate(BundySawContactMaterial.Concrete, 0.05f, 0f, 0f, 0.5f, out _),
            "a same-material move under 0.1 m sends nothing");
        Check(!sender.TryUpdate(BundySawContactMaterial.Metal, 0f, 0f, 0f, 0.1f, out _),
            "a material change inside the cap waits");
        Check(sender.TryUpdate(BundySawContactMaterial.Metal, 0f, 0f, 0f, 0.3f, out _),
            "a material change sends after the cap without a move");
        Check(!sender.TryUpdate(BundySawContactMaterial.Metal, 0f, 0f, 0f, 0.6f, out _),
            "the sent material is kept: the same material at the same point sends nothing");

        // EndSawContact sends the end exactly when End() returns true.
        var endAfterBegin = new BundySawContactSender();
        endAfterBegin.TryUpdate(BundySawContactMaterial.Metal, 0f, 0f, 0f, 0f, out _);
        bool endInsideCap = endAfterBegin.End();
        var endAfterCapped = new BundySawContactSender();
        endAfterCapped.TryUpdate(BundySawContactMaterial.Metal, 0f, 0f, 0f, 0f, out _);
        endAfterCapped.TryUpdate(BundySawContactMaterial.Wood, 1f, 0f, 0f, 0.05f, out _);
        endAfterCapped.TryUpdate(BundySawContactMaterial.Metal, 2f, 0f, 0f, 0.3f, out _);
        endAfterCapped.TryUpdate(BundySawContactMaterial.Concrete, 3f, 0f, 0f, 0.35f, out _);
        bool endAfterCappedUpdates = endAfterCapped.End();
        var idle = new BundySawContactSender();
        Check(endInsideCap && !endAfterBegin.Active &&
                endAfterCappedUpdates && !endAfterCapped.Active &&
                !idle.End() && !endAfterBegin.End(),
            "R1 an end is never dropped");
    }

    static void EnvelopeRows()
    {
        var envelope = new BundySawCutLoopEnvelope();
        int started = envelope.Apply(BundySawContactMaterial.Metal);
        Check(started >= 0 && envelope.VoiceMaterial(started) == BundySawContactMaterial.Metal,
            "the cut loop starts once on a silent voice");
        Check(envelope.Apply(BundySawContactMaterial.Metal) == -1, "a same-material Apply does not restart");
        StepFor(ref envelope, BundySawCutLoopEnvelope.AttackSeconds / 2f, 2);
        Check(envelope.VoiceGain(started) == 1f, "the attack reaches full gain within 0.05 s");

        int swapped = envelope.Apply(BundySawContactMaterial.Concrete);
        Check(swapped == 1 - started && envelope.VoiceMaterial(swapped) == BundySawContactMaterial.Concrete,
            "a material change starts the other voice");
        StepFor(ref envelope, BundySawCutLoopEnvelope.CrossfadeSeconds / 2f, 2);
        Check(envelope.VoiceGain(swapped) == 1f && envelope.VoiceGain(started) == 0f &&
                envelope.VoiceMaterial(started) == BundySawContactMaterial.None,
            "both gains cross over within 0.12 s and the old voice falls silent");

        envelope = new BundySawCutLoopEnvelope();
        envelope.Apply(BundySawContactMaterial.Metal);
        StepFor(ref envelope, 0.025f, 2);
        envelope.Apply(BundySawContactMaterial.Wood);
        envelope.Step(0.06f);
        bool bothAudible = envelope.VoiceGain(0) > 0f && envelope.VoiceGain(1) > 0f;
        Check(envelope.Apply(BundySawContactMaterial.None) == -1, "an end starts no voice");
        StepFor(ref envelope, BundySawCutLoopEnvelope.ReleaseSeconds / 5f, 5);
        Check(bothAudible && envelope.VoiceGain(0) == 0f && envelope.VoiceGain(1) == 0f &&
                envelope.VoiceMaterial(0) == BundySawContactMaterial.None &&
                envelope.VoiceMaterial(1) == BundySawContactMaterial.None,
            "end always wins: an end during a cross-fade silences both voices within 0.25 s");

        envelope = new BundySawCutLoopEnvelope();
        int voice = envelope.Apply(BundySawContactMaterial.Concrete);
        StepFor(ref envelope, 0.025f, 2);
        envelope.Apply(BundySawContactMaterial.None);
        envelope.Step(0.05f);
        float fading = envelope.VoiceGain(voice);
        Check(envelope.Apply(BundySawContactMaterial.Concrete) == -1 && fading > 0f && fading < 1f,
            "the same material while its voice fades out resumes without a restart");
        envelope.Step(0.05f);
        Check(envelope.VoiceGain(voice) > fading, "the resumed voice ramps back up");
    }

    static void ChopMarkRows()
    {
        Check(BundySawChopMarkRules.Slot(0) == 0 && BundySawChopMarkRules.Slot(23) == 23 &&
                BundySawChopMarkRules.Slot(24) == 0 && BundySawChopMarkRules.Slot(25) == 1,
            "the 25th mark reuses the oldest slot");
        Check(BundySawChopMarkRules.Alpha(12.9f) == 1f, "a mark is opaque until its fade starts (12.9 s)");
        float fading = BundySawChopMarkRules.Alpha(14f);
        Check(fading > 0f && fading < 1f, "a mark is fading at 14 s");
        Check(BundySawChopMarkRules.Alpha(15f) == 0f && BundySawChopMarkRules.Alpha(20f) == 0f,
            "a mark is gone at 15 s");
    }

    static void SpacingRows()
    {
        const BundySawContactMaterial concrete = BundySawContactMaterial.Concrete;
        var surface = new MarkSurface();
        var spacing = new BundySawChopMarkSpacing();
        Check(Same(Tries(ref spacing, surface, concrete, 0f), 0f),
            "the first message of a contact tries a chop mark at its own point");
        Check(Same(Tries(ref spacing, surface, concrete, 0.4f)),
            "a point under 0.5 m from the last mark tries none");
        Check(Same(Tries(ref spacing, surface, concrete, 0.5f), 0.5f),
            "a point 0.5 m from the last mark tries one there");
        Check(Same(Tries(ref spacing, surface, concrete, 1.7f), 1f, 1.5f),
            "a point 1.2 m on tries every 0.5 m step short of it, and not itself within 0.5 m of the last step");
        Check(Same(Tries(ref spacing, surface, concrete, 5.5f), 2f, 2.5f, 3f, 3.5f, 5.5f),
            "a point 4 m on tries at most 4 steps of 0.5 m, then the point");

        spacing = new BundySawChopMarkSpacing();
        surface.Solid = false;
        Tries(ref spacing, surface, concrete, 0f);
        bool firstRetried = Same(Tries(ref spacing, surface, concrete, 0.1f), 0.1f);
        surface.Solid = true;
        Check(firstRetried && Same(Tries(ref spacing, surface, concrete, 0.2f), 0.2f),
            "a failed first try is not used up: each next message tries its own point until one lands");

        surface.Hole = 0.7f;
        Check(Same(Tries(ref spacing, surface, concrete, 1.2f), 0.7f, 1.2f),
            "a failed step leaves the last mark where it was, so the point itself is still tried");
        surface.Hole = float.NaN;
        surface.Solid = false;
        Tries(ref spacing, surface, concrete, 1.8f);
        surface.Solid = true;
        Check(Same(Tries(ref spacing, surface, concrete, 1.9f), 1.7f),
            "failed tries are not used up: the next message steps again from the last placed mark");

        spacing = new BundySawChopMarkSpacing();
        Tries(ref spacing, surface, concrete, 0f);
        spacing.Reset();
        Check(Same(Tries(ref spacing, surface, BundySawContactMaterial.Metal, 0.1f), 0.1f),
            "a new contact resets the spacing: its first message tries its own point");

        spacing = new BundySawChopMarkSpacing();
        bool fleshFresh = Same(Tries(ref spacing, surface, BundySawContactMaterial.Flesh, 0f));
        Tries(ref spacing, surface, concrete, 0f);
        Check(fleshFresh &&
                Same(Tries(ref spacing, surface, BundySawContactMaterial.Flesh, 2f)) &&
                Same(Tries(ref spacing, surface, BundySawContactMaterial.None, 2f)),
            "Flesh and None never try a chop mark");

        const BundySawContactFlags noMarkImpact =
            BundySawContactFlags.NewContact | BundySawContactFlags.Impact | BundySawContactFlags.NoMark;
        spacing = new BundySawChopMarkSpacing();
        bool freshUntried = Same(Tries(ref spacing, surface, concrete, 0f, noMarkImpact));
        bool freshStillTries = Same(Tries(ref spacing, surface, concrete, 0.1f), 0.1f);
        bool placedUntried = Same(Tries(ref spacing, surface, concrete, 2f, BundySawContactFlags.NoMark));
        Check(freshUntried && freshStillTries && placedUntried &&
                Same(Tries(ref spacing, surface, concrete, 0.5f)),
            "a contact message flagged NoMark tries no chop mark and leaves the spacing untouched");
    }
}
