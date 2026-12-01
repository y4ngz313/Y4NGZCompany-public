using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    // #1882: keep both prefab layers on the stock box, including changes made after the host was built.
    internal sealed class VanillaHudBox
    {
        internal const float VanillaAspect = 1.77f;

        private readonly AspectRatioFitter _stock;
        private readonly List<AspectRatioFitter> _followers = new List<AspectRatioFitter>(2);
        private AspectRatioFitter.AspectMode _lastMode;
        private float _lastRatio;
        private VanillaHudBoxWatcher _watcher;

        internal VanillaHudBox(AspectRatioFitter stock)
        {
            _stock = stock;
            _lastMode = stock != null ? stock.aspectMode : AspectRatioFitter.AspectMode.FitInParent;
            _lastRatio = stock != null ? stock.aspectRatio : VanillaAspect;
        }

        internal void Follow(AspectRatioFitter follower)
        {
            _followers.Add(follower);
            follower.aspectMode = _lastMode;
            follower.aspectRatio = _lastRatio;
        }

        internal bool Sync()
        {
            if (_stock == null)
                return false;

            AspectRatioFitter.AspectMode mode = _stock.aspectMode;
            float ratio = _stock.aspectRatio;
            if (_lastMode == mode && _lastRatio == ratio)
                return false;

            _lastMode = mode;
            _lastRatio = ratio;
            for (int i = 0; i < _followers.Count; i++)
            {
                AspectRatioFitter follower = _followers[i];
                if (follower == null)
                    continue;
                follower.aspectMode = mode;
                follower.aspectRatio = ratio;
            }
            return true;
        }

        // Starts following: our watcher goes on the stock container. One watcher per box; watching again replaces it.
        internal void Watch(System.Action changed)
        {
            Release();
            if (_stock == null)
                return;
            _watcher = VanillaHudBoxWatcher.Attach(_stock.gameObject, this, changed);
        }

        // The host is retired: its watcher stops at once (Destroy only lands at the end of the frame) and leaves the stock container.
        internal void Release()
        {
            if (_watcher == null)
                return;
            _watcher.Unbind();
            Object.Destroy(_watcher);
            _watcher = null;
        }
    }

    // #1882: LCUltrawide_Community, and LCUltrawide at its default Width of 0, write after
    // HUDManager.Start, from Update. LCUltrawide with a Width above 0 writes during Start instead.
    // The fitter write changes the stock rect at once; its dimension message avoids polling the mods.
    internal sealed class VanillaHudBoxWatcher : MonoBehaviour
    {
        // Private, nonserialized fields stay null on an Instantiate copy, which must remain inert.
        private VanillaHudBox _box;
        private System.Action _changed;

        internal static VanillaHudBoxWatcher Attach(GameObject stockBox, VanillaHudBox box, System.Action changed)
        {
            VanillaHudBoxWatcher watcher = stockBox.AddComponent<VanillaHudBoxWatcher>();
            watcher._box = box;
            watcher._changed = changed;
            return watcher;
        }

        // A retired host's watcher stops at once; Destroy only lands at the end of the frame.
        internal void Unbind()
        {
            _box = null;
            _changed = null;
        }

        // AddComponent's OnEnable runs before Attach binds the fields; that first Check does nothing.
        private void OnEnable() => Check();
        private void OnRectTransformDimensionsChange() => Check();

        internal void Check()
        {
            if (_box != null && _box.Sync())
                _changed?.Invoke();
        }
    }
}
