using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (P4): the host layer vanilla's planet info card (<c>CinematicGraphics</c>) lives in while a HUD theme owns
    /// the player info, and the exact hand-back out of it. Capture snapshots where the card was (parent, sibling index,
    /// active state and the RectTransform pose) and moves it under the layer; <see cref="Restore"/> puts all of it
    /// back, on every path. #1523 G3d: <see cref="Park"/> moves the held card into a group of the layer drawn at
    /// alpha 0 while a theme prefab draws it. Engine-light on purpose: only Transform, RectTransform and that
    /// CanvasGroup, so a regression row runs the real code.
    /// </summary>
    internal sealed class PlanetCardMount
    {
        private readonly RectTransform _layer;
        private Transform _card;
        private Transform _parent;
        private int _sibling;
        private bool _active;
        // #1523 G3d: the alpha-0 group the card parks in, built on the first park; whether the held card is in it.
        private RectTransform _parking;
        private bool _parked;

        private RectTransform _rect;
        private Vector2 _anchorMin;
        private Vector2 _anchorMax;
        private Vector2 _pivot;
        private Vector2 _anchoredPosition;
        private Vector2 _sizeDelta;
        private float _localZ;
        private Vector3 _localPosition;
        private Quaternion _localRotation;
        private Vector3 _localScale;

        internal PlanetCardMount(RectTransform layer)
        {
            _layer = layer;
        }

        /// <summary>The card while it is captured and still alive; null otherwise.</summary>
        internal Transform Card => _card != null ? _card : null;

        /// <summary>
        /// Snapshots <paramref name="card"/> and reparents it under the layer keeping its world pose
        /// (<c>SetParent(layer, true)</c>). False when there is nothing to capture or a card is already held.
        /// </summary>
        internal bool Capture(Transform card)
        {
            if (card == null || card.parent == null || _layer == null || _card != null)
                return false;

            _card = card;
            _parent = card.parent;
            _sibling = card.GetSiblingIndex();
            _active = card.gameObject.activeSelf;
            _rect = card as RectTransform;
            _localRotation = card.localRotation;
            _localScale = card.localScale;
            if (_rect != null)
            {
                _anchorMin = _rect.anchorMin;
                _anchorMax = _rect.anchorMax;
                _pivot = _rect.pivot;
                _anchoredPosition = _rect.anchoredPosition;
                _sizeDelta = _rect.sizeDelta;
                _localZ = _rect.localPosition.z;
            }
            else
            {
                _localPosition = card.localPosition;
            }

            card.SetParent(_layer, true);
            return true;
        }

        /// <summary>
        /// Hands the card back: its parent, sibling index, RectTransform pose and active state exactly as captured,
        /// whatever happened to any of them while it was hosted. Idempotent; nothing when the card or its original
        /// parent is gone (the HUD is being torn down with its scene).
        /// </summary>
        internal void Restore()
        {
            Transform card = _card;
            if (card == null)
            {
                _card = null;
                _parked = false;
                return;
            }

            _card = null;
            _parked = false;
            if (_parent == null)
                return;

            card.SetParent(_parent, true);
            card.SetSiblingIndex(Mathf.Clamp(_sibling, 0, Mathf.Max(0, _parent.childCount - 1)));
            if (_rect != null)
            {
                _rect.anchorMin = _anchorMin;
                _rect.anchorMax = _anchorMax;
                _rect.pivot = _pivot;
                _rect.sizeDelta = _sizeDelta;
                _rect.anchoredPosition = _anchoredPosition;
                Vector3 local = _rect.localPosition;
                local.z = _localZ;
                _rect.localPosition = local;
            }
            else
            {
                card.localPosition = _localPosition;
            }

            card.localRotation = _localRotation;
            card.localScale = _localScale;
            if (card.gameObject.activeSelf != _active)
                card.gameObject.SetActive(_active);
        }

        /// <summary>
        /// #1523 G3d: moves the held card into (<paramref name="parked"/>) or out of a child group of the layer drawn
        /// at alpha 0, keeping its world pose, so a theme prefab can draw the card while vanilla's animator and text
        /// writes go on unseen. The card stays active. Nothing while no card is held; <see cref="Restore"/> takes the
        /// card home from either place.
        /// </summary>
        internal void Park(bool parked)
        {
            Transform card = Card;
            if (card == null || _parked == parked)
                return;

            Transform target = parked ? Parking() : _layer;
            if (target == null)
                return;

            card.SetParent(target, true);
            _parked = parked;
        }

        private Transform Parking()
        {
            if (_parking != null)
                return _parking;
            if (_layer == null)
                return null;

            var parking = new GameObject("Parked", typeof(RectTransform));
            _parking = (RectTransform)parking.transform;
            _parking.SetParent(_layer, false);
            _parking.anchorMin = Vector2.zero;
            _parking.anchorMax = Vector2.one;
            _parking.offsetMin = Vector2.zero;
            _parking.offsetMax = Vector2.zero;
            CanvasGroup group = parking.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            return _parking;
        }

        /// <summary>
        /// The host's teardown: the card goes back first, then the layer is destroyed, so vanilla's card is never
        /// destroyed with a layer of ours.
        /// </summary>
        internal void Dispose()
        {
            Restore();
            if (_layer != null)
                Object.Destroy(_layer.gameObject);
        }
    }
}
