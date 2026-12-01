using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI;

// #1882: drive the real box and watcher with the property writes made by ultrawide mods.
internal static class VanillaHudBoxRows
{
    internal static void Run(Action<bool, string> check)
    {
        VanillaBoxIsUnchanged(check);
        LaterRatioAndModeChangesAreFollowed(check);
        UnchangedChecksDoNoWork(check);
        RoundReuseAndRejoinStayIndependent(check);
        ThemeAndResolutionChangesKeepTheStockBox(check);
        StockAndFollowerScalesStayIndependent(check);
        RebuiltHostsReleaseAndReplaceTheirWatchers(check);
    }

    private static void VanillaBoxIsUnchanged(Action<bool, string> check)
    {
        var fixture = new Fixture();
        check(fixture.Gameplay.aspectMode == AspectRatioFitter.AspectMode.FitInParent
                && fixture.PlanetCard.aspectMode == AspectRatioFitter.AspectMode.FitInParent
                && fixture.Gameplay.aspectRatio == 1.77f && fixture.PlanetCard.aspectRatio == 1.77f,
            "UB1a: both prefab layers start with the stock FitInParent 1.77 box.");
        var expected = new Vector2(1911.6f, 1080f);
        var standard = new Vector2(1920f, 1080f);
        var wide = new Vector2(2560f, 1080f);
        check(BothBoxesAre(fixture, standard, expected, 0.01f) && BoxesMatchStock(fixture, standard, 0.01f),
            "UB1b: without a mod, both boxes are 1911.6 by 1080 and match stock at 1920 by 1080.");
        check(BothBoxesAre(fixture, wide, expected, 0.01f) && BoxesMatchStock(fixture, wide, 0.01f),
            "UB1c: without a mod, both boxes remain 1911.6 by 1080 and match stock at 2560 by 1080.");
        check(!fixture.Box.Sync(), "UB1d: syncing immediately after construction reports no change.");

        var fallback = new VanillaHudBox(null);
        var follower = new GameObject("FallbackPrefabs").AddComponent<AspectRatioFitter>();
        fallback.Follow(follower);
        check(follower.aspectMode == AspectRatioFitter.AspectMode.FitInParent && follower.aspectRatio == 1.77f,
            "UB1e: a stock container without a fitter keeps the previous FitInParent 1.77 fallback.");
        int writes = follower.Writes;
        check(!fallback.Sync() && !fallback.Sync() && follower.Writes == writes,
            "UB1f: a missing stock fitter never reports a change or rewrites its follower.");
    }

    private static void LaterRatioAndModeChangesAreFollowed(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var wide = new Vector2(2560f, 1080f);
        var standard = new Vector2(1920f, 1080f);
        fixture.Stock.aspectRatio = 64f / 27f;
        check(fixture.Box.Sync() && fixture.Gameplay.aspectRatio == 64f / 27f
                && fixture.PlanetCard.aspectRatio == 64f / 27f,
            "UB2a: the mod's later 64:27 write is copied to both existing followers.");
        check(BothBoxesAre(fixture, wide, wide, 1f) && BoxesMatchStock(fixture, wide, 1f),
            "UB2b: both followers fill 2560 by 1080 and match the widened stock box within one pixel.");

        fixture.Stock.aspectRatio = 1.6f;
        check(fixture.Box.Sync() && fixture.Gameplay.aspectRatio == 1.6f && fixture.PlanetCard.aspectRatio == 1.6f,
            "UB2c: a second mid-game aspect configuration change reaches both followers.");
        check(BoxesMatchStock(fixture, wide, 1f) && BoxesMatchStock(fixture, standard, 1f)
                && BothBoxesAre(fixture, wide, new Vector2(1728f, 1080f), 1f)
                && BothBoxesAre(fixture, standard, new Vector2(1728f, 1080f), 1f),
            "UB2d: the second ratio gives both followers the stock box at either display size.");

        fixture.Stock.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        check(fixture.Box.Sync() && fixture.Gameplay.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && fixture.PlanetCard.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && fixture.Gameplay.aspectRatio == 1.6f && fixture.PlanetCard.aspectRatio == 1.6f,
            "UB2e: changing only the stock mode is followed without losing the current ratio.");
        check(BoxesMatchStock(fixture, wide, 1f) && BoxesMatchStock(fixture, standard, 1f)
                && BothBoxesAre(fixture, wide, new Vector2(2560f, 1600f), 1f)
                && BothBoxesAre(fixture, standard, new Vector2(1920f, 1200f), 1f),
            "UB2f: both followers use the stock EnvelopeParent dimensions at either display size.");
    }

    private static void UnchangedChecksDoNoWork(Action<bool, string> check)
    {
        var fixture = new Fixture();
        fixture.Stock.aspectRatio = 64f / 27f;
        check(fixture.Box.Sync(), "UB3a: the initial mod change is followed before checking idle work.");
        int gameplayWrites = fixture.Gameplay.Writes;
        int planetWrites = fixture.PlanetCard.Writes;
        bool unchanged = true;
        for (int i = 0; i < 3; i++)
            unchanged &= !fixture.Box.Sync();
        check(unchanged && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB3b: three unchanged Sync calls return false and do not write either follower.");

        fixture.Watcher.Check();
        check(fixture.Publications == 0 && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB3c: an unchanged watcher check neither publishes nor writes.");
        fixture.Stock.aspectRatio = 1.6f;
        fixture.Watcher.Check();
        check(fixture.Publications == 1 && fixture.Gameplay.aspectRatio == 1.6f && fixture.PlanetCard.aspectRatio == 1.6f,
            "UB3d: the watcher follows a real ratio change and publishes exactly once.");
        gameplayWrites = fixture.Gameplay.Writes;
        planetWrites = fixture.PlanetCard.Writes;
        fixture.Watcher.Check();
        fixture.Watcher.Check();
        check(fixture.Publications == 1 && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB3e: subsequent unchanged watcher checks do not publish or rewrite followers.");
        fixture.Stock.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fixture.Watcher.Check();
        check(fixture.Publications == 2 && fixture.Gameplay.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && fixture.PlanetCard.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent,
            "UB3f: a mode-only change produces exactly one more watcher publication.");

        gameplayWrites = fixture.Gameplay.Writes;
        planetWrites = fixture.PlanetCard.Writes;
        var unbound = new VanillaHudBoxWatcher();
        unbound.Check();
        check(fixture.Publications == 2 && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB3g: a watcher whose fields were never bound does nothing and does not throw.");

        UnityEngine.Object.DestroyImmediate(fixture.PlanetCard);
        fixture.Stock.aspectRatio = 2f;
        fixture.Watcher.Check();
        check(fixture.Publications == 3 && fixture.Gameplay.aspectRatio == 2f && fixture.PlanetCard.Writes == planetWrites,
            "UB3h: a destroyed follower is skipped while the live follower and publication still update.");
    }

    private static void RoundReuseAndRejoinStayIndependent(Action<bool, string> check)
    {
        var fixture = new Fixture(64f / 27f);
        int gameplayWrites = fixture.Gameplay.Writes;
        int planetWrites = fixture.PlanetCard.Writes;
        for (int i = 0; i < 240; i++)
            fixture.Watcher.Check();
        check(fixture.Publications == 0 && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB4a: many unchanged checks do not write or publish.");

        fixture.Stock.aspectRatio = 1.6f;
        fixture.Watcher.Check();
        check(fixture.Publications == 1 && fixture.Gameplay.aspectRatio == 1.6f && fixture.PlanetCard.aspectRatio == 1.6f
                && BoxesMatchStock(fixture, new Vector2(2560f, 1080f), 1f),
            "UB4b: a change after a long idle stretch is still followed.");

        var rejoined = new Fixture(43f / 18f, AspectRatioFitter.AspectMode.EnvelopeParent);
        check(rejoined.Gameplay.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && rejoined.PlanetCard.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && rejoined.Gameplay.aspectRatio == 43f / 18f && rejoined.PlanetCard.aspectRatio == 43f / 18f
                && BoxesMatchStock(rejoined, new Vector2(3440f, 1440f), 1f) && !rejoined.Box.Sync(),
            "UB4c: a fresh box after rejoin begins with the new stock fitter's current mode and ratio.");
        int rejoinedGameplayWrites = rejoined.Gameplay.Writes;
        int rejoinedPlanetWrites = rejoined.PlanetCard.Writes;
        fixture.Stock.aspectRatio = 16f / 9f;
        fixture.Watcher.Check();
        check(fixture.Publications == 2 && fixture.Gameplay.aspectRatio == 16f / 9f && fixture.PlanetCard.aspectRatio == 16f / 9f
                && rejoined.Gameplay.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && rejoined.PlanetCard.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && rejoined.Gameplay.aspectRatio == 43f / 18f && rejoined.PlanetCard.aspectRatio == 43f / 18f
                && rejoined.Gameplay.Writes == rejoinedGameplayWrites && rejoined.PlanetCard.Writes == rejoinedPlanetWrites
                && rejoined.Publications == 0,
            "UB4d: a later change of the old stock does not write the followers of a box built for a new stock.");

        gameplayWrites = fixture.Gameplay.Writes;
        planetWrites = fixture.PlanetCard.Writes;
        int publications = fixture.Publications;
        fixture.Watcher.Unbind();
        fixture.Stock.aspectRatio = 1.6f;
        fixture.Watcher.Check();
        check(fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites
                && fixture.Publications == publications,
            "UB4e: an unbound watcher of a retired host ignores a later stock change.");
    }

    private static void ThemeAndResolutionChangesKeepTheStockBox(Action<bool, string> check)
    {
        var fixture = new Fixture();
        fixture.Stock.aspectRatio = 64f / 27f;
        fixture.Watcher.Check();
        int gameplayWrites = fixture.Gameplay.Writes;
        int planetWrites = fixture.PlanetCard.Writes;
        fixture.Watcher.Check();
        check(fixture.Gameplay.aspectRatio == 64f / 27f && fixture.PlanetCard.aspectRatio == 64f / 27f
                && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites
                && fixture.Publications == 1,
            "UB5a: a further check with an unchanged stock keeps the mod ratio; the box never falls back to 1.77.");
        var wide = new Vector2(2560f, 1080f);
        check(BoxesMatchStock(fixture, wide, 1f) && BothBoxesAre(fixture, wide, wide, 1f),
            "UB5b: the widened followers match stock at 2560 by 1080.");

        var standard = new Vector2(1920f, 1080f);
        fixture.Watcher.Check();
        check(fixture.Gameplay.aspectRatio == 64f / 27f && fixture.PlanetCard.aspectRatio == 64f / 27f
                && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites
                && fixture.Publications == 1 && BoxesMatchStock(fixture, standard, 1f)
                && BothBoxesAre(fixture, standard, new Vector2(1920f, 810f), 1f),
            "UB5c: during the mod's reapply delay, both boxes match the still-64:27 stock inside 1920 by 1080.");
        fixture.Stock.aspectRatio = 16f / 9f;
        fixture.Watcher.Check();
        check(fixture.Publications == 2 && fixture.Gameplay.aspectRatio == 16f / 9f && fixture.PlanetCard.aspectRatio == 16f / 9f
                && BoxesMatchStock(fixture, standard, 1f) && BothBoxesAre(fixture, standard, standard, 1f),
            "UB5d: the mod's 16:9 reapply restores full-size matching boxes at 1920 by 1080.");

        var wider = new Vector2(3440f, 1440f);
        fixture.Stock.aspectRatio = 43f / 18f;
        fixture.Watcher.Check();
        check(fixture.Publications == 3 && fixture.Gameplay.aspectRatio == 43f / 18f && fixture.PlanetCard.aspectRatio == 43f / 18f
                && BoxesMatchStock(fixture, wider, 1f) && BothBoxesAre(fixture, wider, wider, 1f),
            "UB5e: the next resolution and 43:18 ratio keep both followers matched to stock at 3440 by 1440.");
    }

    private static void StockAndFollowerScalesStayIndependent(Action<bool, string> check)
    {
        var fixture = new Fixture(64f / 27f);
        var scaled = new Fixture(64f / 27f, stockScale: 0.7f);
        var wide = new Vector2(2560f, 1080f);
        var standard = new Vector2(1920f, 1080f);
        check(scaled.Gameplay.aspectMode == fixture.Gameplay.aspectMode
                && scaled.PlanetCard.aspectMode == fixture.PlanetCard.aspectMode
                && scaled.Gameplay.aspectRatio == fixture.Gameplay.aspectRatio
                && scaled.PlanetCard.aspectRatio == fixture.PlanetCard.aspectRatio
                && Near(BoxSize(scaled.Gameplay, wide), BoxSize(fixture.Gameplay, wide), 0.01f)
                && Near(BoxSize(scaled.PlanetCard, wide), BoxSize(fixture.PlanetCard, wide), 0.01f)
                && Near(BoxSize(scaled.Gameplay, standard), BoxSize(fixture.Gameplay, standard), 0.01f)
                && Near(BoxSize(scaled.PlanetCard, standard), BoxSize(fixture.PlanetCard, standard), 0.01f),
            "UB6a: a box built while the stock container is scaled to 0.7 equals the box built at scale 1.");

        int gameplayWrites = fixture.Gameplay.Writes;
        int planetWrites = fixture.PlanetCard.Writes;
        fixture.Stock.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
        fixture.Watcher.Check();
        bool changed = fixture.Box.Sync();
        check(!changed && fixture.Publications == 0
                && fixture.Gameplay.Writes == gameplayWrites && fixture.PlanetCard.Writes == planetWrites,
            "UB6b: scaling the stock container to 0.7 after the build writes nothing and publishes nothing.");

        fixture.Stock.aspectRatio = 43f / 18f;
        fixture.Watcher.Check();
        var wider = new Vector2(3440f, 1440f);
        check(fixture.Publications == 1 && fixture.Gameplay.aspectRatio == 43f / 18f
                && fixture.PlanetCard.aspectRatio == 43f / 18f && BothBoxesAre(fixture, wider, wider, 1f),
            "UB6c: a later mod ratio reaches both followers unscaled at stock scale 0.7, as at scale 1.");

        fixture.Gameplay.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
        fixture.Stock.aspectRatio = 16f / 9f;
        fixture.Watcher.Check();
        Vector3 gameplayScale = fixture.Gameplay.transform.localScale;
        Vector3 planetScale = fixture.PlanetCard.transform.localScale;
        check(fixture.Gameplay.aspectRatio == 16f / 9f && fixture.PlanetCard.aspectRatio == 16f / 9f
                && gameplayScale.x == 0.7f && gameplayScale.y == 0.7f && gameplayScale.z == 1f
                && planetScale.x == 1f && planetScale.y == 1f && planetScale.z == 1f,
            "UB6d: a Sync leaves a follower's own localScale alone.");
    }

    private static void RebuiltHostsReleaseAndReplaceTheirWatchers(Action<bool, string> check)
    {
        var stockObject = new GameObject("HUDContainer");
        var stock = stockObject.AddComponent<AspectRatioFitter>();
        stock.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        stock.aspectRatio = 1.77f;
        var oldRoot = new GameObject("OldGameplayHudHost");
        var oldGameplay = new GameObject("OldGameplayPrefabs").AddComponent<AspectRatioFitter>();
        oldGameplay.transform.SetParent(oldRoot.transform, false);
        // As in the real host, the planet-card layer is a canvas sibling: it outlives the host root.
        var oldPlanetCard = new GameObject("OldPlanetCardPrefabs").AddComponent<AspectRatioFitter>();
        var oldBox = new VanillaHudBox(stock);
        oldBox.Follow(oldGameplay);
        oldBox.Follow(oldPlanetCard);
        int oldPublications = 0;
        oldBox.Watch(() => oldPublications++);
        VanillaHudBoxWatcher oldWatcher = stockObject.GetComponent<VanillaHudBoxWatcher>();
        int oldGameplayWrites = oldGameplay.Writes;
        int oldPlanetWrites = oldPlanetCard.Writes;

        oldBox.Release();
        UnityEngine.Object.Destroy(oldRoot);
        var newRoot = new GameObject("NewGameplayHudHost");
        var newGameplay = new GameObject("NewGameplayPrefabs").AddComponent<AspectRatioFitter>();
        newGameplay.transform.SetParent(newRoot.transform, false);
        var newPlanetCard = new GameObject("NewPlanetCardPrefabs").AddComponent<AspectRatioFitter>();
        var newBox = new VanillaHudBox(stock);
        newBox.Follow(newGameplay);
        newBox.Follow(newPlanetCard);
        int newPublications = 0;
        newBox.Watch(() => newPublications++);

        stock.aspectRatio = 64f / 27f;
        oldWatcher.Check();
        check(oldWatcher != null && oldRoot != null && oldGameplay.Writes == oldGameplayWrites
                && oldPlanetCard.Writes == oldPlanetWrites && oldPublications == 0,
            "UB7a: a retired host's watcher is inert before its destruction lands.");

        UnityEngine.Object.EndFrame();
        var watchers = new List<VanillaHudBoxWatcher>();
        stockObject.GetComponents(watchers);
        check(watchers.Count == 1 && oldWatcher == null && oldRoot == null,
            "UB7b: after the end of the frame a rebuilt host leaves exactly one watcher on the stock container.");

        VanillaHudBoxWatcher newWatcher = stockObject.GetComponent<VanillaHudBoxWatcher>();
        int publicationsBeforeChange = newPublications;
        stock.aspectRatio = 43f / 18f;
        newWatcher.Check();
        check(newGameplay.aspectRatio == 43f / 18f && newPlanetCard.aspectRatio == 43f / 18f
                && newPublications == publicationsBeforeChange + 1 && oldPublications == 0
                && oldGameplay == null && oldPlanetCard != null
                && oldGameplay.Writes == oldGameplayWrites && oldPlanetCard.Writes == oldPlanetWrites,
            "UB7c: the follow still works after the rebuild, through the one remaining watcher.");

        int secondPublications = 0;
        int originalPublications = newPublications;
        newBox.Watch(() => secondPublications++);
        UnityEngine.Object.EndFrame();
        stockObject.GetComponents(watchers);
        VanillaHudBoxWatcher replacementWatcher = stockObject.GetComponent<VanillaHudBoxWatcher>();
        stock.aspectRatio = 16f / 9f;
        replacementWatcher.Check();
        check(watchers.Count == 1 && newWatcher == null && secondPublications == 1
                && newPublications == originalPublications && oldPublications == 0
                && newGameplay.aspectRatio == 16f / 9f && newPlanetCard.aspectRatio == 16f / 9f,
            "UB7d: watching again on the same box leaves exactly one watcher after the end of the frame.");
    }

    // Unity's FitInParent / EnvelopeParent rect maths, without simulating Unity messages.
    private static Vector2 BoxSize(AspectRatioFitter fitter, Vector2 parent)
    {
        float ratio = fitter.aspectRatio;
        if ((parent.y * ratio < parent.x) ^ (fitter.aspectMode == AspectRatioFitter.AspectMode.FitInParent))
            return new Vector2(parent.x, parent.x / ratio);
        return new Vector2(parent.y * ratio, parent.y);
    }

    private static bool Near(Vector2 actual, Vector2 expected, float tolerance)
    {
        return Math.Abs(actual.x - expected.x) <= tolerance && Math.Abs(actual.y - expected.y) <= tolerance;
    }

    private static bool BothBoxesAre(Fixture fixture, Vector2 parent, Vector2 expected, float tolerance)
    {
        return Near(BoxSize(fixture.Gameplay, parent), expected, tolerance)
            && Near(BoxSize(fixture.PlanetCard, parent), expected, tolerance);
    }

    private static bool BoxesMatchStock(Fixture fixture, Vector2 parent, float tolerance)
    {
        Vector2 stock = BoxSize(fixture.Stock, parent);
        return BothBoxesAre(fixture, parent, stock, tolerance);
    }

    private sealed class Fixture
    {
        internal readonly AspectRatioFitter Stock;
        internal readonly AspectRatioFitter Gameplay;
        internal readonly AspectRatioFitter PlanetCard;
        internal readonly VanillaHudBox Box;
        internal readonly VanillaHudBoxWatcher Watcher;
        internal int Publications;

        internal Fixture(float ratio = 1.77f, AspectRatioFitter.AspectMode mode = AspectRatioFitter.AspectMode.FitInParent, float stockScale = 1f)
        {
            Stock = new GameObject("HUDContainer").AddComponent<AspectRatioFitter>();
            Stock.aspectMode = mode;
            Stock.aspectRatio = ratio;
            Stock.transform.localScale = new Vector3(stockScale, stockScale, 1f);
            Gameplay = new GameObject("GameplayPrefabs").AddComponent<AspectRatioFitter>();
            PlanetCard = new GameObject("PlanetCardPrefabs").AddComponent<AspectRatioFitter>();
            Box = new VanillaHudBox(Stock);
            Box.Follow(Gameplay);
            Box.Follow(PlanetCard);
            Watcher = VanillaHudBoxWatcher.Attach(Stock.gameObject, Box, () => Publications++);
        }
    }
}

namespace UnityEngine.UI
{
    public sealed class AspectRatioFitter : MonoBehaviour
    {
        public enum AspectMode
        {
            None,
            WidthControlsHeight,
            HeightControlsWidth,
            FitInParent,
            EnvelopeParent
        }

        private AspectMode _mode;
        private float _ratio = 1f;
        public int Writes { get; private set; }

        public AspectMode aspectMode
        {
            get => _mode;
            set
            {
                _mode = value;
                Writes++;
            }
        }

        public float aspectRatio
        {
            get => _ratio;
            set
            {
                _ratio = value;
                Writes++;
            }
        }
    }
}
