using System;
using System.Collections.Generic;

// Only the Unity value/math/log/hierarchy/UI boundary needed by the linked Core theme contracts.
namespace UnityEngine
{
    // #1523 B1: a sprite's 9-slice border, which the linked HairlineChrome reads.
    public struct Vector4 : IEquatable<Vector4>
    {
        public float x, y, z, w;

        public Vector4(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Vector4 zero => new Vector4(0f, 0f, 0f, 0f);

        public static bool operator ==(Vector4 a, Vector4 b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
        public static bool operator !=(Vector4 a, Vector4 b) => !(a == b);
        public bool Equals(Vector4 other) => this == other;
        public override bool Equals(object other) => other is Vector4 value && this == value;
        public override int GetHashCode() => HashCode.Combine(x, y, z, w);
    }

    // Unity's fake null: a destroyed object keeps its reference but compares equal to null,
    // with the same operator rules as UnityEngine.Object.CompareBaseObjects.
    public class Object
    {
        private bool _destroyed;

        // Every Instantiate clone, so a row can prove its instance was destroyed.
        public static readonly List<GameObject> Instantiated = new List<GameObject>();

        private static readonly List<Object> PendingDestroy = new List<Object>();

        public static void DestroyImmediate(Object obj)
        {
            if ((object)obj != null && !obj._destroyed)
                obj.OnDestroyed();
        }

        // As in Unity, the object stays alive until the frame ends (EndFrame here).
        public static void Destroy(Object obj)
        {
            if ((object)obj != null && !PendingDestroy.Contains(obj))
                PendingDestroy.Add(obj);
        }

        // The harness's end of frame: every deferred Destroy lands.
        public static void EndFrame()
        {
            Object[] pending = PendingDestroy.ToArray();
            PendingDestroy.Clear();
            foreach (Object obj in pending)
                DestroyImmediate(obj);
        }

        public static T Instantiate<T>(T original, Transform parent, bool worldPositionStays) where T : Object
        {
            GameObject clone = ((GameObject)(object)original).CloneUnder(parent);
            Instantiated.Add(clone);
            return (T)(object)clone;
        }

        internal virtual void OnDestroyed() => _destroyed = true;

        public static bool operator ==(Object x, Object y)
        {
            if ((object)y == null)
                return (object)x == null || x._destroyed;
            if ((object)x == null)
                return y._destroyed;
            return ReferenceEquals(x, y);
        }

        public static bool operator !=(Object x, Object y) => !(x == y);

        public override bool Equals(object other) => (other == null || other is Object) && this == (Object)other;

        public override int GetHashCode() => base.GetHashCode();

        // #1631: HudSuppressionFader's hidden host. The harness has no scene to survive, and rows step
        // the fades through HudSuppressionFader.Advance, never through the host's Update.
        public HideFlags hideFlags { get; set; }

        public static void DontDestroyOnLoad(Object target)
        {
        }
    }

    public enum HideFlags
    {
        None = 0,
        HideAndDontSave = 61
    }

    // Every stub node is a UI node, so it carries a RectTransform; a bare Transform makes its own.
    public class GameObject : Object
    {
        private readonly List<Component> _components = new List<Component>();

        public GameObject(string name)
        {
            this.name = name;
            transform = new RectTransform(this);
            _components.Add(transform);
        }

        // #1523 G3b: the round-end card's probe and relay objects ask for their RectTransform, which every stub node has.
        public GameObject(string name, params Type[] components)
            : this(name)
        {
        }

        internal GameObject(Transform transform)
        {
            name = "Root";
            this.transform = transform;
            _components.Add(transform);
        }

        public string name { get; set; }

        public Transform transform { get; }

        public bool activeSelf { get; private set; } = true;

        public int layer { get; set; }

        // As in Unity: this object and every ancestor is active.
        public bool activeInHierarchy
        {
            get
            {
                for (Transform node = transform; (object)node != null; node = node.parent)
                {
                    if (!node.gameObject.activeSelf)
                        return false;
                }
                return true;
            }
        }

        // #1882 (C4): every SetActive call, so a row can prove a meter bar's activity is written only when it flips.
        internal int SetActiveCalls;

        public void SetActive(bool value)
        {
            SetActiveCalls++;
            activeSelf = value;
        }

        public T GetComponent<T>()
        {
            foreach (Component component in _components)
            {
                if (component is T match)
                    return match;
            }
            return default;
        }

        // #1523 P1 / #1560: every AddComponent call, so a row can prove a claim never retries an add.
        internal int AddComponentAttempts;

        // #1523 P1 / #1560: a GameObject Unity refuses every add on (returns null without adding).
        internal bool RefuseAddComponent;

        // #1523 P1 / #1560: as Unity's, CanvasGroup is DisallowMultipleComponent: a second one on the same object (one
        // only queued for Destroy included) is refused with Unity's error through Debug.LogError, and AddComponent returns null.
        public T AddComponent<T>() where T : Component, new()
        {
            AddComponentAttempts++;
            if (RefuseAddComponent)
                return default;
            if (typeof(T) == typeof(CanvasGroup) && (object)GetComponent<CanvasGroup>() != null)
            {
                Debug.LogError($"Can't add component 'CanvasGroup' to {name} because such a component is already added to the game object!");
                return default;
            }
            var component = new T { Owner = this };
            _components.Add(component);
            return component;
        }

        // #1523 P1 / #1560: Unity's GetComponents(List): clears the list, then adds every component of the type, in order.
        public void GetComponents<T>(List<T> results)
        {
            results.Clear();
            foreach (Component component in _components)
            {
                if (component is T match)
                    results.Add(match);
            }
        }

        internal void Remove(Component component) => _components.Remove(component);

        internal GameObject CloneUnder(Transform parent)
        {
            var copy = new GameObject(name) { activeSelf = activeSelf };
            foreach (Component component in _components)
            {
                if (!(component is Transform))
                    copy._components.Add(component.CloneFor(copy));
            }
            for (int i = 0; i < transform.childCount; i++)
                transform.GetChild(i).gameObject.CloneUnder(copy.transform);
            // Instantiate copies the authored rect values.
            if (transform is RectTransform authored && copy.transform is RectTransform cloned)
            {
                cloned.anchoredPosition = authored.anchoredPosition;
                cloned.sizeDelta = authored.sizeDelta;
                cloned.anchorMin = authored.anchorMin;
                cloned.anchorMax = authored.anchorMax;
                cloned.offsetMin = authored.offsetMin;
                cloned.offsetMax = authored.offsetMax;
                cloned.pivot = authored.pivot;
                cloned.localPosition = authored.localPosition;
            }
            copy.transform.SetParent(parent, false);
            return copy;
        }

        // Destroying a GameObject takes its children and components with it and detaches it.
        internal override void OnDestroyed()
        {
            base.OnDestroyed();
            transform.SetParent(null, false);
            for (int i = transform.childCount - 1; i >= 0; i--)
                DestroyImmediate(transform.GetChild(i).gameObject);
            foreach (Component component in _components.ToArray())
                DestroyImmediate(component);
        }
    }

    public class Component : Object
    {
        internal GameObject Owner;

        public string name
        {
            get => Owner.name;
            set => Owner.name = value;
        }

        public GameObject gameObject => Owner;

        public Transform transform => Owner.transform;

        public T GetComponent<T>() => Owner.GetComponent<T>();

        // #1523 P1 / #1560: the hold fill's ancestor walk reads each node's groups without allocating.
        public void GetComponents<T>(List<T> results) => Owner.GetComponents(results);

        // #1523 B1: as Unity's, this node first, then each parent; inactive ones only when asked.
        public T GetComponentInParent<T>(bool includeInactive)
        {
            for (Transform node = transform; (object)node != null; node = node.parent)
            {
                if (!includeInactive && !node.gameObject.activeInHierarchy)
                    continue;
                T found = node.GetComponent<T>();
                if ((object)found != null)
                    return found;
            }
            return default;
        }

        // As Unity's: this node's components of the type, then each descendant's in order (inactive ones only when
        // asked), into a cleared list.
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results)
        {
            results.Clear();
            CollectInChildren(transform, includeInactive, results, new List<T>());
        }

        private static void CollectInChildren<T>(Transform node, bool includeInactive, List<T> results, List<T> scratch)
        {
            if (!includeInactive && !node.gameObject.activeInHierarchy)
                return;
            node.gameObject.GetComponents(scratch);
            results.AddRange(scratch);
            for (int i = 0; i < node.childCount; i++)
                CollectInChildren(node.GetChild(i), includeInactive, results, scratch);
        }

        internal virtual Component CloneFor(GameObject owner)
        {
            var copy = (Component)MemberwiseClone();
            copy.Owner = owner;
            return copy;
        }

        internal override void OnDestroyed()
        {
            base.OnDestroyed();
            Owner?.Remove(this);
        }
    }

    // Older rows bind a bare Transform as a view root and only ever destroy it.
    public class Transform : Component
    {
        private readonly List<Transform> _children = new List<Transform>();

        public Transform()
        {
            Owner = new GameObject(this);
        }

        internal Transform(GameObject owner)
        {
            Owner = owner;
        }

        public Transform parent { get; private set; }

        public int childCount => _children.Count;

        public Transform GetChild(int index) => _children[index];

        public void SetParent(Transform value, bool worldPositionStays)
        {
            parent?._children.Remove(this);
            parent = value;
            value?._children.Add(this);
        }

        // #1523 G3b: the round-end card mounts immediately before its card root among its siblings.
        public int GetSiblingIndex() => (object)parent == null ? 0 : parent._children.IndexOf(this);

        // Every sibling index write, so a row can prove a node already in place is not moved.
        internal int SiblingIndexWrites;

        public void SetSiblingIndex(int index)
        {
            if ((object)parent == null)
                return;
            SiblingIndexWrites++;
            List<Transform> siblings = parent._children;
            siblings.Remove(this);
            siblings.Insert(Math.Clamp(index, 0, siblings.Count), this);
        }

        // #1523 K1: the scan's sweep ring draws under every node and the total.
        public void SetAsFirstSibling() => SetSiblingIndex(0);

        // #2066 (S2): the death layer draws over its canvas siblings (CanvasSiblingOrder).
        public void SetAsLastSibling() => SetSiblingIndex(int.MaxValue);

        // #1523 (P4): the planet card's pose is handed back exactly, rotation included.
        public Quaternion localRotation { get; set; } = Quaternion.identity;
        public Vector3 localEulerAngles { get; set; }

        // #1523 wave 1: the card reads its direct children's edges from these; the harness never lays out.
        public Vector3 localPosition { get; set; }
        public Vector3 localScale { get; set; } = new Vector3(1f, 1f, 1f);

        // #1523 B1: as Unity's for an unrotated chain: every local scale from here to the root, multiplied.
        public Vector3 lossyScale
        {
            get
            {
                var scale = new Vector3(1f, 1f, 1f);
                for (Transform node = this; (object)node != null; node = node.parent)
                    scale = new Vector3(scale.x * node.localScale.x, scale.y * node.localScale.y, scale.z * node.localScale.z);
                return scale;
            }
        }

        // As Unity's for an unrotated chain: a world point in this node's local space.
        public Vector3 InverseTransformPoint(Vector3 position)
        {
            WorldPlacement(out Vector2 origin, out Vector2 scale);
            return new Vector3((position.x - origin.x) / scale.x, (position.y - origin.y) / scale.y, position.z);
        }

        // This node's local origin in world space and its x and y lossy scale, for an unrotated chain.
        internal void WorldPlacement(out Vector2 origin, out Vector2 scale)
        {
            Vector2 local = OriginInParent();
            if ((object)parent == null)
            {
                origin = local;
                scale = new Vector2(localScale.x, localScale.y);
                return;
            }

            parent.WorldPlacement(out Vector2 up, out Vector2 upScale);
            origin = new Vector2(up.x + upScale.x * local.x, up.y + upScale.y * local.y);
            scale = new Vector2(upScale.x * localScale.x, upScale.y * localScale.y);
        }

        // Where this node's local origin sits in its parent's local space: a bare Transform's is its localPosition.
        internal virtual Vector2 OriginInParent() => new Vector2(localPosition.x, localPosition.y);

        public bool IsChildOf(Transform other)
        {
            for (Transform node = this; (object)node != null; node = node.parent)
            {
                if (ReferenceEquals(node, other))
                    return true;
            }
            return false;
        }

        public Transform Find(string path)
        {
            Transform node = this;
            foreach (string name in path.Split('/'))
            {
                Transform next = null;
                foreach (Transform child in node._children)
                {
                    if (child.Owner.name == name)
                    {
                        next = child;
                        break;
                    }
                }
                if ((object)next == null)
                    return null;
                node = next;
            }
            return node;
        }
    }

    public class RectTransform : Transform
    {
        internal RectTransform(GameObject owner)
            : base(owner)
        {
        }

        private Vector2 _anchoredPosition;

        // #1882 (C4): every anchoredPosition assignment, so a row can prove a meter bar moves only when its slot changes.
        internal int AnchoredPositionWrites;

        public Vector2 anchoredPosition
        {
            get => _anchoredPosition;
            set
            {
                _anchoredPosition = value;
                AnchoredPositionWrites++;
            }
        }

        public Vector2 sizeDelta { get; set; }
        public Vector2 anchorMin { get; set; }
        public Vector2 anchorMax { get; set; }
        public Vector2 offsetMin { get; set; }
        public Vector2 offsetMax { get; set; }
        public Vector2 pivot { get; set; } = new Vector2(0.5f, 0.5f);

        // As Unity's local rect, from the size and pivot alone (no anchor stretch here).
        public Rect rect => new Rect(-pivot.x * sizeDelta.x, -pivot.y * sizeDelta.y, sizeDelta.x, sizeDelta.y);

        // As Unity's under this stub's rect: the pivot sits at the anchors' point in the parent's rect (the anchor box at
        // the pivot's fraction) plus anchoredPosition; a root, or a child of a bare Transform, at its anchoredPosition.
        internal override Vector2 OriginInParent()
        {
            if (!(parent is RectTransform up))
                return anchoredPosition;
            Rect area = up.rect;
            float x = anchorMin.x + (anchorMax.x - anchorMin.x) * pivot.x;
            float y = anchorMin.y + (anchorMax.y - anchorMin.y) * pivot.y;
            return new Vector2(area.xMin + area.width * x + anchoredPosition.x, area.yMin + area.height * y + anchoredPosition.y);
        }

        // As Unity's: bottom-left, top-left, top-right and bottom-right, in world space.
        public void GetWorldCorners(Vector3[] fourCornersArray)
        {
            WorldPlacement(out Vector2 origin, out Vector2 scale);
            Rect local = rect;
            float left = origin.x + scale.x * local.xMin, right = origin.x + scale.x * local.xMax;
            float bottom = origin.y + scale.y * local.yMin, top = origin.y + scale.y * local.yMax;
            fourCornersArray[0] = new Vector3(left, bottom, 0f);
            fourCornersArray[1] = new Vector3(left, top, 0f);
            fourCornersArray[2] = new Vector3(right, top, 0f);
            fourCornersArray[3] = new Vector3(right, bottom, 0f);
        }
    }

    // #1523 S10: the ContractCard's row layout padding, as Unity's (ints, left/right/top/bottom).
    public class RectOffset
    {
        public int left { get; set; }
        public int right { get; set; }
        public int top { get; set; }
        public int bottom { get; set; }

        public int horizontal => left + right;
    }

    public class Behaviour : Component
    {
        public bool enabled { get; set; } = true;

        public bool isActiveAndEnabled => enabled && Owner != null && Owner.activeInHierarchy;
    }

    public sealed class CanvasGroup : Behaviour
    {
        private float _alpha = 1f;

        // #1523 amendment 28: every alpha assignment, so a row can prove a group was not written (P20).
        internal int AlphaWrites;

        public float alpha
        {
            get => _alpha;
            set
            {
                _alpha = value;
                AlphaWrites++;
            }
        }

        public bool interactable { get; set; } = true;
        public bool blocksRaycasts { get; set; } = true;
        public bool ignoreParentGroups { get; set; }
    }

    public sealed class Canvas : Behaviour
    {
        public delegate void WillRenderCanvases();

        public static event WillRenderCanvases willRenderCanvases;

        internal static int RenderSubscriberCount => willRenderCanvases?.GetInvocationList().Length ?? 0;

        internal static void Render() => willRenderCanvases?.Invoke();

        // #1523 B1: as Unity's, the outermost Canvas from here up (this one when no parent has one).
        public Canvas rootCanvas
        {
            get
            {
                Canvas root = this;
                for (Transform node = transform.parent; (object)node != null; node = node.parent)
                {
                    Canvas canvas = node.GetComponent<Canvas>();
                    if ((object)canvas != null)
                        root = canvas;
                }
                return root;
            }
        }
    }

    public class MonoBehaviour : Behaviour
    {
    }

    // The stock scrap display's item hologram is a renderer the Hairline drop-off forces off.
    public class Renderer : Component
    {
        public bool forceRenderingOff { get; set; }
    }

    public static class Time
    {
        public static float unscaledDeltaTime { get; set; }
        public static float unscaledTime { get; set; }
        public static float time { get; set; }
    }

    public class Sprite : Object
    {
        // #1523 B1: the 9-slice border the linked HairlineChrome reads; none by default.
        public Vector4 border { get; set; }
    }

    // #1523 B1: a TMP font's material, which the linked Hairline chrome swaps in with the font.
    public class Material : Object
    {
    }

    public enum AnimatorControllerParameterType
    {
        Float = 1,
        Int = 3,
        Bool = 4,
        Trigger = 9
    }

    public sealed class AnimatorControllerParameter
    {
        public string name { get; set; }
        public AnimatorControllerParameterType type { get; set; }
    }

    public sealed class AnimationClip : Object
    {
        public string name { get; set; }
        public float length { get; set; }
    }

    public class RuntimeAnimatorController : Object
    {
        public AnimationClip[] animationClips { get; set; } = Array.Empty<AnimationClip>();
    }

    // Records every parameter write in order, as "Name" for a trigger and "name=true" for a bool.
    public sealed class Animator : Behaviour
    {
        public AnimatorControllerParameter[] parameters { get; set; } = Array.Empty<AnimatorControllerParameter>();

        public RuntimeAnimatorController runtimeAnimatorController { get; set; }

        public float speed { get; set; } = 1f;

        public List<string> Calls { get; private set; } = new List<string>();

        public void SetTrigger(string name)
        {
            Calls.Add(name);
            _setTriggers.Add(name);
        }

        // #1523 G3h: drops a trigger no evaluation took yet.
        public void ResetTrigger(string name) => _setTriggers.RemoveAll(set => set == name);

        public void SetBool(string name, bool value)
        {
            _bools[StringToHash(name)] = value;
            _trueBools.Remove(name);
            if (value)
                _trueBools.Add(name);
            Calls.Add(name + (value ? "=true" : "=false"));
        }

        // #1523 G3h: one line per Update, "<Calls.Count>:<bools reading true, then the triggers still set>", and the
        // update takes every set trigger, as the controller's transitions would.
        public List<string> Evaluations { get; private set; } = new List<string>();
        private List<string> _setTriggers = new List<string>();
        private List<string> _trueBools = new List<string>();

        // #1523 G3d: the bools SetBool wrote, read back by hash (the stock LoadingScreen's IsLoading); false when unwritten.
        private Dictionary<int, bool> _bools = new Dictionary<int, bool>();

        public bool GetBool(int id) => _bools.TryGetValue(id, out bool value) && value;

        public bool keepAnimatorStateOnDisable { get; set; }

        // #1523 G3b: the controller's state names; Play records "Play:<name>" for the state it was given.
        public List<string> States { get; set; } = new List<string>();

        public static int StringToHash(string name) => name == null ? 0 : StringComparer.Ordinal.GetHashCode(name);

        public bool HasState(int layerIndex, int stateID) => layerIndex == 0 && StateName(stateID) != null;

        public void Play(int stateNameHash, int layer, float normalizedTime) =>
            Calls.Add("Play:" + (StateName(stateNameHash) ?? "?"));

        public void Update(float deltaTime)
        {
            var seen = new List<string>(_trueBools);
            seen.AddRange(_setTriggers);
            Evaluations.Add(Calls.Count + ":" + string.Join(",", seen));
            _setTriggers.Clear();
        }

        // #1523 G3d: layer 0's current state and its normalized time, as a row sets them (the stock planet card's).
        // A null state reads as hash 0, which names no state.
        public string CurrentState { get; set; }
        public float CurrentNormalizedTime { get; set; }

        // #1523 G3l: whether layer 0 is mid-transition, as a row sets it; false reads as settled in CurrentState.
        public bool InTransition { get; set; }

        public AnimatorStateInfo GetCurrentAnimatorStateInfo(int layerIndex) =>
            new AnimatorStateInfo(StringToHash(CurrentState), CurrentNormalizedTime);

        public bool IsInTransition(int layerIndex) => layerIndex == 0 && InTransition;

        private string StateName(int hash)
        {
            foreach (string state in States)
            {
                if (StringToHash(state) == hash)
                    return state;
            }
            return null;
        }

        internal override Component CloneFor(GameObject owner)
        {
            var copy = (Animator)base.CloneFor(owner);
            copy.Calls = new List<string>();
            copy._bools = new Dictionary<int, bool>();
            copy.Evaluations = new List<string>();
            copy._setTriggers = new List<string>();
            copy._trueBools = new List<string>();
            return copy;
        }
    }

    // #1523 G3d: the two fields the planet card presenter reads.
    public readonly struct AnimatorStateInfo
    {
        internal AnimatorStateInfo(int shortNameHash, float normalizedTime)
        {
            this.shortNameHash = shortNameHash;
            this.normalizedTime = normalizedTime;
        }

        public int shortNameHash { get; }
        public float normalizedTime { get; }
    }

    public static class Debug
    {
        public static int Warnings { get; private set; }

        public static readonly List<string> Messages = new List<string>();

        /// <summary>Every Debug.Log line, in order; rows count new lines by the delta, as they do for <see cref="Messages"/>.</summary>
        public static readonly List<string> Logs = new List<string>();

        public static void Log(object message)
        {
            Logs.Add(message?.ToString());
        }

        public static void LogWarning(object message)
        {
            Warnings++;
            Messages.Add(message?.ToString());
            Console.Error.WriteLine(message);
        }

        /// <summary>#1523 P1 / #1560: every Debug.LogError line, in order; rows count new lines by the delta, as for <see cref="Logs"/>.</summary>
        public static readonly List<string> Errors = new List<string>();

        public static void LogError(object message)
        {
            Errors.Add(message?.ToString());
            Console.Error.WriteLine(message);
        }
    }
}

namespace UnityEngine.UI
{
    public class Graphic : Behaviour
    {
        private Color _color = Color.white;

        // #1882 (C4): every color assignment, so a row can prove a meter bar recolours only on its Danger crossing.
        internal int ColorWrites;

        public Color color
        {
            get => _color;
            set
            {
                _color = value;
                ColorWrites++;
            }
        }

        public bool raycastTarget { get; set; } = true;

        // #1614 D6: as Unity's, the Graphic's own RectTransform (every stub node has one).
        public RectTransform rectTransform => transform as RectTransform;

        // #1523 K1: every mark, so a row can prove a code-drawn graphic rebuilt its mesh only on a change.
        internal int VerticesDirtied;

        public virtual void SetVerticesDirty() => VerticesDirtied++;

        // As the publicized UnityEngine.UI's (protected in Unity), so a code-drawn graphic's override compiles here.
        public virtual void OnPopulateMesh(VertexHelper vh)
        {
        }
    }

    // #1523 K1: the base of Core's code-drawn sweep ring.
    public class MaskableGraphic : Graphic
    {
    }

    // #1523 K1: the mesh a code-drawn graphic fills, recorded so a row can read it back.
    public class VertexHelper
    {
        public readonly List<Vector3> Positions = new List<Vector3>();
        public readonly List<Color32> Colors = new List<Color32>();
        public readonly List<int> Indices = new List<int>();

        public int currentVertCount => Positions.Count;

        public void Clear()
        {
            Positions.Clear();
            Colors.Clear();
            Indices.Clear();
        }

        public void AddVert(Vector3 position, Color32 color, Vector4 uv0)
        {
            Positions.Add(position);
            Colors.Add(color);
        }

        public void AddTriangle(int idx0, int idx1, int idx2)
        {
            Indices.Add(idx0);
            Indices.Add(idx1);
            Indices.Add(idx2);
        }
    }

    public class Image : Graphic
    {
        public Sprite sprite { get; set; }

        private float _fillAmount = 1f;

        // #1882 (C4): every fillAmount assignment, so a row can prove a meter bar's fill is written only on a change.
        internal int FillWrites;

        public float fillAmount
        {
            get => _fillAmount;
            set
            {
                _fillAmount = value;
                FillWrites++;
            }
        }

        // #1523 B1: the 9-slice settings the linked HairlineChrome writes.
        public enum Type
        {
            Simple,
            Sliced,
            Tiled,
            Filled
        }

        public Type type { get; set; }
        public bool fillCenter { get; set; } = true;
        public float pixelsPerUnitMultiplier { get; set; } = 1f;

        // The fill settings vanilla's all-dead picture is cut through, with Unity's defaults.
        public enum FillMethod
        {
            Horizontal,
            Vertical,
            Radial90,
            Radial180,
            Radial360
        }

        public enum OriginVertical
        {
            Bottom,
            Top
        }

        private FillMethod _fillMethod = FillMethod.Radial360;

        // As Unity's: a changed method puts fillOrigin back to 0.
        public FillMethod fillMethod
        {
            get => _fillMethod;
            set
            {
                if (_fillMethod == value)
                    return;
                _fillMethod = value;
                fillOrigin = 0;
            }
        }

        public int fillOrigin { get; set; }
        public bool preserveAspect { get; set; }
    }

    // The UI Shadow the Hairline card strokes carry (UiThemesGroup2Author.Shadowed's recipe).
    public class Shadow : Behaviour
    {
        public Color effectColor { get; set; } = new Color(0f, 0f, 0f, 0.5f);
        public Vector2 effectDistance { get; set; } = new Vector2(1f, -1f);
    }

    public class RawImage : Graphic
    {
        public Rect uvRect { get; set; } = new Rect(0f, 0f, 1f, 1f);
    }

    public class RectMask2D : Behaviour
    {
    }

    // The drop-off rows' Reveal node masks the row while it reveals or leaves.
    public class Mask : Behaviour
    {
        public bool showMaskGraphic { get; set; } = true;
    }

    public class LayoutElement : Behaviour
    {
        public bool ignoreLayout { get; set; }
        public float preferredWidth { get; set; } = -1f;
    }

    public class VerticalLayoutGroup : Behaviour
    {
        public float spacing { get; set; }
        public RectOffset padding { get; set; } = new RectOffset();
    }

    // #1523 wave 1: the ContractCard header's layout group; P3 measures its padding and spacing.
    public class HorizontalLayoutGroup : Behaviour
    {
        public float spacing { get; set; }
        public RectOffset padding { get; set; } = new RectOffset();
    }

    public class ContentSizeFitter : Behaviour
    {
    }

    // #1523 wave 1: the harness cannot lay out, so a rebuild does nothing.
    public static class LayoutRebuilder
    {
        public static void ForceRebuildLayoutImmediate(RectTransform layoutRoot)
        {
        }
    }

    // As Unity's Selectable: not interactable while it or any CanvasGroup on it or a parent (up to one that
    // ignores its parents) says so.
    public class Selectable : Behaviour
    {
        public bool interactable { get; set; } = true;

        public bool IsInteractable()
        {
            if (!interactable)
                return false;
            for (Transform node = transform; (object)node != null; node = node.parent)
            {
                CanvasGroup group = node.GetComponent<CanvasGroup>();
                if ((object)group == null || !group.enabled)
                    continue;
                if (!group.interactable)
                    return false;
                if (group.ignoreParentGroups)
                    break;
            }
            return true;
        }
    }
}

namespace TMPro
{
    public class TMP_Text : UnityEngine.UI.Graphic
    {
        private string _text;
        // SetCharArray's characters, turned into the text only when it is read, so writing them allocates nothing.
        private char[] _chars = Array.Empty<char>();
        private int _charCount;
        private bool _charsPending;

        // #1882 (C4): every text assignment, so a row can prove a meter bar's label is written once per build.
        internal int TextWrites;

        // Every SetCharArray, so a row can prove a decode writes a label only on a step.
        internal int CharArrayWrites;

        // Every UpdateMeshPadding, as a material swap calls it.
        internal int MeshPaddingUpdates;

        public string text
        {
            get
            {
                if (_charsPending)
                {
                    _charsPending = false;
                    _text = new string(_chars, 0, _charCount);
                }

                return _text;
            }
            set
            {
                _charsPending = false;
                _text = value;
                TextWrites++;
            }
        }

        // As TMP's: the text becomes those characters. The copy here takes the source buffer's size once, as the decode
        // lines keep theirs, so later writes of any length allocate nothing.
        public void SetCharArray(char[] sourceText, int start, int length)
        {
            if (_chars.Length < sourceText.Length)
                _chars = new char[sourceText.Length];
            Array.Copy(sourceText, start, _chars, 0, length);
            _charCount = length;
            _charsPending = true;
            CharArrayWrites++;
        }

        public void UpdateMeshPadding() => MeshPaddingUpdates++;

        public bool richText { get; set; }

        // #1523 G3j: a row proves the rank tint beats colour tags in the copied text.
        public bool overrideColorTags { get; set; }
        // #1614 D6: a row proves the control-tip offset leaves the stock size alone.
        public float fontSize { get; set; } = 36f;

        // #1523 B1: the font, its material and the layout the linked Hairline chrome writes.
        public TMP_FontAsset font { get; set; }
        public UnityEngine.Material fontSharedMaterial { get; set; }
        public TextAlignmentOptions alignment { get; set; } = TextAlignmentOptions.Center;
        public bool enableWordWrapping { get; set; } = true;
        public TextOverflowModes overflowMode { get; set; }
        // The vanilla HUD face resets the style (VanillaHudFace, linked by ContractHudPresentationRegression).
        public FontStyles fontStyle { get; set; }
        // #1523 W7-2: the typewriter's visible count, authored at TMP's own default (99999); the text setter keeps it.
        public int maxVisibleCharacters { get; set; } = 99999;

        // #1614 D6: as TMP's, the text's alpha is the alpha of its colour; a row proves the offset leaves it alone.
        public float alpha
        {
            get => color.a;
            set
            {
                UnityEngine.Color tinted = color;
                tinted.a = value;
                color = tinted;
            }
        }

        // Filled by ForceMeshUpdate, as TMP's mesh pass fills it: one row per line break, none for no text.
        public TMP_TextInfo textInfo { get; private set; } = new TMP_TextInfo();

        public void ForceMeshUpdate(bool ignoreActiveState = false, bool forceTextReparsing = false) =>
            textInfo = new TMP_TextInfo { lineCount = string.IsNullOrEmpty(text) ? 0 : text.Split('\n').Length };

        // #1523 wave 1: an unwrapped measure, as for a monospace font: ten units a glyph of the widest line (G3e: as
        // TMP's, a line break starts a new line), twenty tall.
        public UnityEngine.Vector2 GetPreferredValues(string value)
        {
            int widest = 0;
            foreach (string line in (value ?? string.Empty).Split('\n'))
                widest = Math.Max(widest, line.Length);
            return new UnityEngine.Vector2(widest * 10f, 20f);
        }

        // #1523 P3: TMP's preferred width is the unwrapped line's, measured as above.
        public float preferredWidth => GetPreferredValues(text).x;

        // The rest of a Notes label's presentation, which the performance report captures and restores.
        public bool enableAutoSizing { get; set; }
        public float fontSizeMin { get; set; }
        public float fontSizeMax { get; set; }
        public float lineSpacing { get; set; }
        public UnityEngine.Vector4 margin { get; set; }
    }

    public class TextMeshProUGUI : TMP_Text
    {
    }

    public class TMP_TextInfo
    {
        public int lineCount;
    }

    // #1523 B1: a theme font and its own material.
    public class TMP_FontAsset : UnityEngine.Object
    {
        public UnityEngine.Material material { get; set; }
    }

    // As TMP's: the horizontal part in the low byte, the vertical part above it.
    public enum TextAlignmentOptions
    {
        TopLeft = 257,
        Top = 258,
        TopRight = 260,
        Left = 513,
        Center = 514,
        Right = 516,
        BottomLeft = 1025,
        Bottom = 1026,
        BottomRight = 1028
    }

    public enum TextOverflowModes
    {
        Overflow = 0,
        Ellipsis = 1,
        Masking = 2,
        Truncate = 3,
        ScrollRect = 4,
        Page = 5,
        Linked = 6
    }

    // As TMP's style flags.
    [Flags]
    public enum FontStyles
    {
        Normal = 0,
        Bold = 1,
        Italic = 2,
        Underline = 4,
        LowerCase = 8,
        UpperCase = 16,
        SmallCaps = 32
    }

    // #1523 wave 1: vanilla's chat input field; Submits counts what Enter would submit.
    public class TMP_InputField : UnityEngine.UI.Selectable
    {
        public UnityEngine.RectTransform textViewport { get; set; }
        public TMP_Text textComponent { get; set; }
        public UnityEngine.UI.Graphic placeholder { get; set; }
        // #1523 C2: vanilla's TMP_InputField.text, what Enter submits; a row proves the compose line never writes it.
        public string text { get; set; } = string.Empty;
        public int Submits { get; private set; }

        // As vanilla's Enter: onSubmit fires only while the field is live and interactable.
        public void SendSubmit()
        {
            if (isActiveAndEnabled && IsInteractable())
                Submits++;
        }
    }
}

namespace Y4NGZCore
{
    // HudSuppressionRegistry.ForceRestoreAll's log seam.
    internal static class CoreDiagnostics
    {
        internal static readonly CoreLog Log = new CoreLog();
    }

    internal sealed class CoreLog
    {
        internal void LogWarning(object message) => UnityEngine.Debug.LogWarning(message);
    }

    // #1523 G3l: Core's plugin log seam the round-end card writes its diagnostics through. Null, as before the plugin's
    // Awake, unless a row sets a recorder; a row that sets one puts null back in its finally.
    internal static class CorePlugin
    {
        internal static CoreLogRecorder Log { get; set; }
    }

    // #1523 G3l: every Info and Debug line written to CorePlugin.Log, in order, with its level.
    internal sealed class CoreLogRecorder
    {
        internal readonly List<CoreLogLine> Lines = new List<CoreLogLine>();

        internal void LogInfo(object message) => Lines.Add(new CoreLogLine("Info", message?.ToString()));

        internal void LogDebug(object message) => Lines.Add(new CoreLogLine("Debug", message?.ToString()));
    }

    internal readonly struct CoreLogLine
    {
        internal CoreLogLine(string level, string text)
        {
            Level = level;
            Text = text;
        }

        internal string Level { get; }
        internal string Text { get; }

        public override string ToString() => Level + ": " + Text;
    }
}

// #1523 B1: the linked HairlineStyle's bundle lookups; off-engine there is no theme bundle, so every lookup misses.
namespace Y4NGZUI
{
    // #1523 P1 / #1560: the plugin's log seam the control-tips claim writes its one Info line through; null until a row sets one.
    internal static class UiPlugin
    {
        internal static BepInEx.Logging.ManualLogSource Log { get; set; }
    }

    // #1523 P1 / #1560: the stock-colour capture and restore the control-tips claim calls (the real one reads the recolour's snapshots).
    internal static class VanillaUiThemePolish
    {
        internal static UnityEngine.Color StockColorOf(UnityEngine.UI.Graphic graphic) =>
            graphic == null ? UnityEngine.Color.white : graphic.color;

        internal static void RestoreStockColor(UnityEngine.UI.Graphic graphic, UnityEngine.Color stock)
        {
            if (graphic != null)
                graphic.color = stock;
        }
    }

    internal static class UiThemeBundle
    {
        // The bundle's Hairline font a row publishes; none by default, so the bundle has no font.
        internal static TMPro.TMP_FontAsset Font { get; set; }

        internal static bool TryGetFont(Y4NGZCompany.Experience.UITheme.HudTheme theme, out TMPro.TMP_FontAsset font)
        {
            font = Font;
            return font != null;
        }

        internal static bool TryGetSprite(Y4NGZCompany.Experience.UITheme.HudTheme theme, string name, out UnityEngine.Sprite sprite)
        {
            sprite = null;
            return false;
        }
    }

    // The drop-off rows' presenter: the Hairline drop-off attachment posts each row here, recorded in order.
    internal static class PickupRowsHud
    {
        internal static readonly List<Y4NGZCompany.Experience.UITheme.HudPickupRowItem> Posted =
            new List<Y4NGZCompany.Experience.UITheme.HudPickupRowItem>();

        internal static void Post(in Y4NGZCompany.Experience.UITheme.HudPickupRowItem item) => Posted.Add(item);
    }
}

// The Immersive player menu's attachment walks and restyles the live menu in game only; the linked renderer hands its root here.
namespace Y4NGZUI.Themes.Immersive
{
    internal static class VisorPlayerMenuAttachment
    {
        internal static Y4NGZCompany.Experience.UITheme.HudSurfaceAttachment Attach(UnityEngine.RectTransform root) =>
            throw new System.NotSupportedException("The Immersive player menu attaches in game only.");
    }
}

namespace Y4NGZCompany.Experience.Fonts
{
    // Core's shared underlay cache, counted, so a row can prove the Scan tags take one copy at bind and give it back
    // on Dispose. As Core's: a null look hands the source back, counted for nobody.
    internal static class VanillaFonts
    {
        internal static int Acquired;
        internal static int Released;

        // The vanilla clock's material, which carries the underlay (Core's VanillaFonts.HudClockMaterial).
        internal static UnityEngine.Material HudClockMaterial()
        {
            TMPro.TextMeshProUGUI clock = HUDManager.Instance != null ? HUDManager.Instance.clockNumber : null;
            return clock != null ? clock.fontSharedMaterial : null;
        }

        internal static UnityEngine.Material AcquireUnderlaid(UnityEngine.Material source, UnityEngine.Material look)
        {
            if (source == null)
                return null;
            if (look == null)
                return source;
            Acquired++;
            return new UnityEngine.Material();
        }

        internal static void ReleaseUnderlaid(UnityEngine.Material copy) => Released++;
    }
}

// The vanilla HUD fields the prefab attachments match a stock CanvasGroup against.
public sealed class HUDElement
{
    public UnityEngine.CanvasGroup canvasGroup;
    public float targetAlpha = 1f;
}

public sealed class HUDManager : UnityEngine.Object
{
    public static HUDManager Instance;

    // #1523 P1 / #1560: the control-tip lines and the hold meter's fill the prompt claim hides (HUDManager.cs).
    public TMPro.TextMeshProUGUI[] controlTipLines;
    public UnityEngine.UI.Image holdInteractionFillAmount;
    public float holdFillAmount;

    public HUDElement Inventory, Chat, PlayerInfo, Tooltips, InstabilityCounter, Clock, Compass;

    // #1882 (R2b): the stock HUD box (IngamePlayerHUD) the Hide HUD key's hold remembers at turn-on (HUDManager.cs:39).
    public UnityEngine.GameObject HUDContainer;

    // #1614: the hold-interaction meter the mainframe session hides beside the seven elements (HUDManager.cs).
    public UnityEngine.CanvasGroup holdInteractionCanvasGroup;

    // #1523 wave 1: vanilla's push-to-talk icon (BottomMiddle/PTTIcon) and the chat's log, typing indicator and input field.
    public UnityEngine.UI.Image PTTIcon;
    public TMPro.TextMeshProUGUI chatText;
    public TMPro.TextMeshProUGUI typingIndicator;
    public TMPro.TMP_InputField chatTextField;

    // #1631 (SB1): the moon's info card the landing hold must leave showing (HUDManager.cs:164, 174-178).
    public UnityEngine.Animator planetIntroAnimator;
    public TMPro.TextMeshProUGUI planetInfoHeaderText, planetInfoSummaryText, planetRiskLevelText;

    // The fields the frame vitals' stock claim finds the corner's other owners' children and the weight by
    // (HUDManager.cs:49, 58, 60, 108, 112, 128, 248, 370); the clock's material also carries the underlay the Scan
    // tags copy.
    public TMPro.TextMeshProUGUI weightCounter, statusEffectText, clockNumber;
    public UnityEngine.UI.Image itemOnlySlotIcon, itemOnlySlotIconFrame, batteryIcon, batteryMeter;
    public UnityEngine.UI.RawImage compassImage;

    // #1523 G3d: vanilla's moon-loading text and its screen's animator (HUDManager.cs:170-172).
    public TMPro.TextMeshProUGUI loadingText;
    public UnityEngine.Animator LoadingScreen;

    // Vanilla's death screen node (Canvas/DeathScreen), whose GameOverText the death screen claims (HUDManager.cs).
    public UnityEngine.Animator gameOverAnimator;

    // #1523 G3b: the round-end pages HudRoundEndVanillaSource reads (HUDManager.cs:154, 166, 412-426, 450-452).
    public EndOfGameStatUIElements statsUIElements;
    public UnityEngine.Animator endgameStatsAnimator, playersFiredAnimator;
    public TMPro.TextMeshProUGUI playerLevelText, playerLevelXPCounter, EndOfRunStatsText;
    public UnityEngine.UI.Image playerLevelMeter;

    // #1523 G3i: the levelling fields HudRoundEndVanillaRankCapture reads (HUDManager.cs:406-410).
    public PlayerLevel[] playerLevels;
    public int localPlayerLevel;
    public int localPlayerXP;
}

// #1523 G3i: one vanilla rank (PlayerLevel.cs; its badgeMesh is not read).
public class PlayerLevel
{
    public string levelName;
    public int XPMin;
    public int XPMax;
}

// #1523 G3b: vanilla's report fields (EndOfGameStatUIElements.cs).
public class EndOfGameStatUIElements
{
    public TMPro.TextMeshProUGUI quotaNumerator, quotaDenominator;
    public TMPro.TextMeshProUGUI[] playerNamesText;
    public UnityEngine.UI.Image[] playerStates;
    public UnityEngine.Sprite aliveIcon, deceasedIcon, missingIcon;
    public TMPro.TextMeshProUGUI[] playerNotesText;
    public TMPro.TextMeshProUGUI gradeLetter;
    public UnityEngine.UI.Image allPlayersDeadOverlay;
    public TMPro.TextMeshProUGUI penaltyAddition, penaltyTotal;
}

// #1523 G3b: the round flag FillEndGameStats fills the all-dead overlay from (StartOfRound.cs:38). #1523 G3g: the level
// the Loading cover names (StartOfRound.currentLevel).
public sealed class StartOfRound : UnityEngine.Object
{
    public static StartOfRound Instance { get; set; }

    public bool allPlayersDead;
    public SelectableLevel currentLevel;
}

// #1523 G3g: vanilla's weather enum (None is -1: TimeOfDay.effects is indexed by the rest) and the level fields the
// Loading cover reads; #1523: levelID, the key its contract name is looked up by.
public enum LevelWeatherType { None = -1, DustClouds, Rainy, Stormy, Foggy, Flooded, Eclipsed }

public sealed class SelectableLevel : UnityEngine.Object
{
    public string PlanetName;
    public LevelWeatherType currentWeather = LevelWeatherType.None;
    public int levelID;
}

// #1882 (R2b): the Hide HUD key's type, with the Input System's own values for the keys the rows use.
namespace UnityEngine.InputSystem
{
    public enum Key
    {
        None = 0,
        F10 = 103,
    }
}
