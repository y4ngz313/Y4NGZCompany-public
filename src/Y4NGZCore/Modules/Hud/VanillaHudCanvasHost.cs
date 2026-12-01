using GameNetcodeStuff;
using UnityEngine;

#if Y4NGZ_LOCAL_HUD_HOST
namespace Y4NGZ.Compatibility
#else
namespace Y4NGZCore.Modules.Hud
#endif
{
    /// <summary>
    /// Hosts a Y4NGZ HUD surface INSIDE Lethal Company's own HUD canvas, ordered beneath the
    /// pause (quick) menu, so the menu paints over it exactly as it paints over every vanilla
    /// HUD element.
    ///
    /// <para><b>Why (#822, Upgrades #403).</b> The prompt overlay, the Contracted control-tip
    /// mirror and Better Armory's ammo counter each owned a <c>ScreenSpaceOverlay</c> canvas
    /// (sorting orders 99-104). An overlay canvas draws over the vanilla camera-space canvas that
    /// hosts <c>QuickMenu</c> no matter how it sorts, so with the game paused all three sat on
    /// top of the menu wherever nothing hid them - and only Y4NGZUI's visibility gate hides them,
    /// which a Contracted-only or Armory-only profile does not have. Hierarchy is the one thing
    /// an overlay canvas cannot express: inside one canvas, sibling order IS draw order.</para>
    ///
    /// <para><b>Units.</b> Every surface is authored in 1920x1080 units scaled by screen HEIGHT
    /// (their old scalers ran <c>ScaleWithScreenSize</c>, match 1). The vanilla canvas applies its
    /// own scale factor under it, so a caller scales its authored root by
    /// <see cref="ReferenceScaleRatio"/> and multiplies the root's anchored offset by the same
    /// ratio. On a canvas that already scales by height to 1080 the ratio is exactly 1.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class VanillaHudCanvasHost
    {
        public const float ReferenceHeight = 1080f;

        /// <summary>
        /// The canvas every vanilla-hosted Y4NGZ surface attaches to: the one behind
        /// <c>HUDManager.playerScreenTexture</c>, with <c>HUDContainer</c>'s canvas as the
        /// fallback for a HUDManager whose screen texture is not wired yet. Null before the HUD
        /// exists.
        /// </summary>
        public static Canvas ResolveCanvas()
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return null;
            if (hud.playerScreenTexture != null && hud.playerScreenTexture.canvas != null)
                return hud.playerScreenTexture.canvas;
            if (hud.HUDContainer != null)
                return hud.HUDContainer.GetComponentInParent<Canvas>();
            return null;
        }

        /// <summary>
        /// A stretched, unscaled host rect under <paramref name="canvas"/> on the canvas's own
        /// layer - no Canvas component, no scaler, no sorting order. Placed beneath the pause
        /// menu before it is returned.
        /// </summary>
        public static RectTransform CreateHost(string name, Canvas canvas, ref Transform pauseMenuAnchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            RectTransform host = go.GetComponent<RectTransform>();
            AttachHost(host, canvas, ref pauseMenuAnchor);
            return host;
        }

        /// <summary>
        /// <see cref="CreateHost"/> for a rect the caller already created - for a surface whose
        /// GameObject NAME other plugins look up (LethalCCTV's monitor-focus dimmer binds to the
        /// prompt overlay by name), so the literal has to stay in the owning file.
        /// </summary>
        public static void AttachHost(RectTransform host, Canvas canvas, ref Transform pauseMenuAnchor)
        {
            host.gameObject.layer = canvas.gameObject.layer;
            host.SetParent(canvas.transform, false);
            Stretch(host);
            pauseMenuAnchor = null;
            KeepBeneathPauseMenu(host, canvas, ref pauseMenuAnchor);
        }

        /// <summary>
        /// Keeps <paramref name="host"/> immediately before the pause menu's top-level node under
        /// the canvas, so the menu covers it and whatever vanilla draws after the menu still does.
        /// The anchor (<c>QuickMenuManager.menuContainer</c> walked up to the canvas's direct
        /// child) is null until the local player and its quick menu exist, so callers re-check on
        /// their own tick rather than deciding once; until then the host sits just after the
        /// in-game HUD container, which precedes the pause menu in vanilla's own hierarchy.
        /// </summary>
        public static void KeepBeneathPauseMenu(RectTransform host, Canvas canvas, ref Transform pauseMenuAnchor)
        {
            if (host == null || canvas == null)
                return;

            if (pauseMenuAnchor == null)
                pauseMenuAnchor = ResolvePauseMenuAnchor(canvas);

            if (pauseMenuAnchor != null)
            {
                int anchorIndex = pauseMenuAnchor.GetSiblingIndex();
                if (host.GetSiblingIndex() > anchorIndex)
                    host.SetSiblingIndex(anchorIndex);
                return;
            }

            GameObject hudContainer = HUDManager.Instance != null ? HUDManager.Instance.HUDContainer : null;
            Transform hudAnchor = hudContainer != null
                ? CanvasLevelAncestor(hudContainer.transform, canvas.transform)
                : null;
            if (hudAnchor != null && host.GetSiblingIndex() > hudAnchor.GetSiblingIndex() + 1)
                host.SetSiblingIndex(hudAnchor.GetSiblingIndex() + 1);
        }

        /// <summary>
        /// Sets <paramref name="node"/> immediately below the pause menu's top-level node under the canvas, outright: raised
        /// or lowered from wherever it is, and not moved when it already sits there. The anchor resolves as for
        /// <see cref="KeepBeneathPauseMenu"/>; until it does, the node goes immediately after the in-game HUD container's
        /// node under the canvas, which precedes the pause menu in vanilla's own hierarchy.
        /// </summary>
        public static void PlaceBeneathPauseMenu(RectTransform node, Canvas canvas, ref Transform anchor)
        {
            if (node == null || canvas == null)
                return;

            if (anchor == null)
                anchor = ResolvePauseMenuAnchor(canvas);

            if (anchor != null)
            {
                CanvasSiblingOrder.PlaceBelow(node, anchor);
                return;
            }

            GameObject hudContainer = HUDManager.Instance != null ? HUDManager.Instance.HUDContainer : null;
            Transform hudAnchor = hudContainer != null
                ? CanvasLevelAncestor(hudContainer.transform, canvas.transform)
                : null;
            if (hudAnchor != null)
                CanvasSiblingOrder.PlaceAbove(node, hudAnchor);
        }

        /// <summary>
        /// (screen height / 1080) divided by the canvas's scale factor: the local scale that makes
        /// a 1080-referenced, height-scaled layout render at the size it was authored at under
        /// this canvas.
        /// </summary>
        public static float ReferenceScaleRatio(Canvas canvas)
        {
            float reference = Mathf.Max(0.001f, Screen.height / ReferenceHeight);
            float canvasScale = canvas != null ? Mathf.Max(0.001f, canvas.scaleFactor) : 1f;
            return reference / canvasScale;
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        public static void SetLayerRecursively(GameObject go, int layer)
        {
            if (go == null)
                return;
            foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
        }

        private static Transform ResolvePauseMenuAnchor(Canvas canvas)
        {
            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            if (player == null && StartOfRound.Instance != null)
                player = StartOfRound.Instance.localPlayerController;
            QuickMenuManager menu = player != null ? player.quickMenuManager : null;
            GameObject container = menu != null ? menu.menuContainer : null;
            return container != null ? CanvasLevelAncestor(container.transform, canvas.transform) : null;
        }

        private static Transform CanvasLevelAncestor(Transform node, Transform canvasRoot)
        {
            while (node != null && node.parent != canvasRoot)
                node = node.parent;
            return node;
        }
    }
}
