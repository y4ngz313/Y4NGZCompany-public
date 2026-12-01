using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (H1): the restore bookkeeping every theme attachment shares. At attach, register each
    /// change to the consumer's view with <see cref="OnRestore"/> (snapshots from
    /// <c>HudStyleSnapshots</c>) and each object the theme creates with <see cref="Own{T}"/>;
    /// <see cref="Dispose"/> then puts the consumer's view back exactly, also after its root was
    /// destroyed.
    /// </summary>
    internal abstract class HudAttachmentBase : HudSurfaceAttachment
    {
        private readonly List<Action> _restores = new List<Action>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        // The transforms of the owned GameObjects and Transforms: the theme's own chrome.
        private readonly List<Transform> _chrome = new List<Transform>();
        // The package drawing when the renderer attached; another one at Dispose means a theme switch.
        private readonly HudThemePackage _package = HudThemePackages.Active;

        /// <summary>True once <see cref="Dispose"/> has started; motion and refresh do nothing after it.</summary>
        protected bool IsDisposed { get; private set; }

        /// <summary>
        /// Registers one undo step, run on <see cref="Dispose"/> in reverse registration order (the
        /// last change is undone first). Register the snapshot before making the change.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="restore"/> is null.</exception>
        /// <exception cref="ObjectDisposedException">The attachment is disposed.</exception>
        protected void OnRestore(Action restore)
        {
            if (restore == null)
                throw new ArgumentNullException(nameof(restore));
            if (IsDisposed)
                throw new ObjectDisposedException(GetType().Name);
            _restores.Add(restore);
        }

        /// <summary>
        /// Marks <paramref name="obj"/> for destruction on <see cref="Dispose"/> and returns it. A
        /// <see cref="GameObject"/> or <see cref="Transform"/> is destroyed with its whole object; any
        /// other component alone (one the theme added to an object it does not own). A null object is
        /// returned unrecorded.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The attachment is disposed.</exception>
        protected T Own<T>(T obj) where T : UnityEngine.Object
        {
            if (IsDisposed)
                throw new ObjectDisposedException(GetType().Name);
            if (obj == null)
                return obj;
            _owned.Add(obj);
            if (obj is Transform transform)
                _chrome.Add(transform);
            else if (obj is GameObject gameObject)
                _chrome.Add(gameObject.transform);
            return obj;
        }

        /// <summary>
        /// Idempotent. Disables every owned behaviour (so an owned <see cref="HudTweenDriver"/> stops
        /// at once), runs the restores in reverse order with each failure isolated and logged, destroys
        /// the owned objects, then calls <see cref="OnDisposed"/>. Owned chrome and the components on it
        /// go with Unity's deferred Destroy. A component the theme added to a consumer object goes at
        /// once, so the next theme can add its own in the same frame; it waits too while that object is
        /// inactive in its hierarchy and the theme is unchanged, as in a teardown or deactivation, where
        /// Unity refuses DestroyImmediate (<see cref="HudOwnedRelease"/>).
        /// </summary>
        public sealed override void Dispose()
        {
            if (IsDisposed)
                return;
            IsDisposed = true;

            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i] is Behaviour behaviour && behaviour != null)
                    behaviour.enabled = false;
            }

            for (int i = _restores.Count - 1; i >= 0; i--)
            {
                try
                {
                    _restores[i]();
                }
                catch (Exception ex)
                {
                    UiPlugin.Log?.LogWarning(
                        $"[Y4NGZUI] {GetType().Name} could not restore one change to the consumer's view: {ex.Message}");
                }
            }
            _restores.Clear();

            bool themeChanged = !ReferenceEquals(HudThemePackages.Active, _package);
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _owned[i];
                if (obj == null)
                    continue;
                if (obj is Transform transform)
                    UnityEngine.Object.Destroy(transform.gameObject);
                else if (obj is Component component && HudOwnedRelease.DestroysAtOnce(
                    component.transform, _chrome, component.gameObject.activeInHierarchy, themeChanged))
                    UnityEngine.Object.DestroyImmediate(component);
                else
                    UnityEngine.Object.Destroy(obj);
            }
            _owned.Clear();
            _chrome.Clear();

            OnDisposed();
        }

        /// <summary>Called once at the end of <see cref="Dispose"/>, after the view is restored and owned objects are destroyed.</summary>
        protected virtual void OnDisposed()
        {
        }
    }
}
