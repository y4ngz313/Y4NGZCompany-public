using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

// The Unity / game / TextMeshPro boundary, and nothing else (value and math types come from tests/_Shared). The stubs keep exactly the semantics the
// linked production code depends on: destroyed-is-null equality after deferred destruction, Awake
// on first activation, a component list per GameObject, and hierarchy-ordered GetComponentsInChildren.
namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(object message) { }
    }

    /// <summary>UnityEngine.Object: a destroyed object compares equal to null.</summary>
    public class Object
    {
        internal bool Destroyed;
        private bool _destroyPending;
        private static readonly List<Object> PendingDestruction = new List<Object>();
        private static int _lastId;
        private readonly int _id = ++_lastId;

        /// <summary>Unique per object and never 0, as Unity's.</summary>
        public int GetInstanceID() => _id;

        public static bool operator ==(Object a, Object b)
        {
            bool aNull = ReferenceEquals(a, null) || a.Destroyed;
            bool bNull = ReferenceEquals(b, null) || b.Destroyed;
            if (aNull || bNull)
                return aNull && bNull;
            return ReferenceEquals(a, b);
        }

        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

        /// <summary>Queues destruction; the object remains live and discoverable until the frame ends.</summary>
        public static void Destroy(Object target)
        {
            if (ReferenceEquals(target, null) || target.Destroyed || target._destroyPending)
                return;

            target._destroyPending = true;
            PendingDestruction.Add(target);
        }

        internal static void FlushDestroyed()
        {
            for (int i = 0; i < PendingDestruction.Count; i++)
                DestroyImmediate(PendingDestruction[i]);
            PendingDestruction.Clear();
        }

        public static void DestroyImmediate(Object target)
        {
            if (ReferenceEquals(target, null) || target.Destroyed)
                return;

            target._destroyPending = false;
            target.Destroyed = true;
            if (target is Component component && !ReferenceEquals(component.gameObject, null))
                component.gameObject.Components.Remove(component);
        }

        // #1631: HudSuppressionFader's hidden host (linked with the registry; no row here starts a fade).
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

    public static class Time
    {
        public static float unscaledDeltaTime { get; set; }
    }

    public class GameObject : Object
    {
        internal readonly List<Component> Components = new List<Component>();

        internal GameObject(Transform transform)
        {
            this.transform = transform;
            Components.Add(transform);
        }

        // #1631: HudSuppressionFader's host object.
        public GameObject(string name)
        {
            transform = new Transform(this);
            Components.Add(transform);
        }

        public Transform transform { get; }
        public bool activeSelf { get; private set; } = true;

        public void SetActive(bool active)
        {
            activeSelf = active;
            if (!active)
                return;

            for (int i = 0; i < Components.Count; i++)
                Components[i].InvokeAwake();
        }

        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T();
            component.gameObject = this;
            Components.Add(component);
            if (activeSelf)
                component.InvokeAwake();
            return component;
        }

        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < Components.Count; i++)
            {
                if (Components[i] is T match)
                    return match;
            }

            return null;
        }
    }

    public class Component : Object
    {
        private bool _awakened;

        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;

        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();

        internal void InvokeAwake()
        {
            if (_awakened || Destroyed)
                return;

            _awakened = true;
            GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, System.Type.EmptyTypes, null)?.Invoke(this, null);
        }

        /// <summary>Self first, then each child depth-first in sibling order, like Unity.</summary>
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            var found = new List<T>();
            Collect(transform, includeInactive, found);
            return found.ToArray();
        }

        private static void Collect<T>(Transform node, bool includeInactive, List<T> found) where T : class
        {
            if (!includeInactive && !node.gameObject.activeSelf)
                return;

            foreach (Component component in node.gameObject.Components)
            {
                if (component is T match)
                    found.Add(match);
            }

            foreach (Transform child in node.Children)
                Collect(child, includeInactive, found);
        }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled && gameObject.activeSelf;
    }

    public class MonoBehaviour : Behaviour
    {
    }

    public sealed class Canvas : Behaviour
    {
    }

    public class Transform : Component
    {
        private Transform _parent;

        public Transform()
        {
            gameObject = new GameObject(this);
        }

        internal Transform(GameObject owner)
        {
            gameObject = owner;
        }

        internal List<Transform> Children { get; } = new List<Transform>();

        public Vector3 position { get; set; }

        public Transform parent
        {
            get => _parent;
            set
            {
                _parent?.Children.Remove(this);
                _parent = value;
                _parent?.Children.Add(this);
            }
        }
    }

    public class RectTransform : Transform
    {
    }

    public class CanvasGroup : Behaviour
    {
        public float alpha = 1f;
        public bool interactable = true;
        public bool blocksRaycasts = true;
    }

    public class Animator : Behaviour
    {
        private readonly Dictionary<int, bool> _bools = new Dictionary<int, bool>();

        public static int StringToHash(string name) => name.GetHashCode();
        public bool GetBool(int id) => _bools.TryGetValue(id, out bool value) && value;
        internal void SetBool(string name, bool value) => _bools[StringToHash(name)] = value;
    }

    // The icon type HudPrefabViews and the contract card state name; identity only.
    public sealed class Sprite : Object
    {
    }
}

// #1882 C4: the field type the linked OxygenMeterReader binds (HudKnownOwnerRegistration's Oxygen rule names it).
namespace UnityEngine.UI
{
    public sealed class Image : UnityEngine.Component
    {
    }
}

namespace TMPro
{
    public class TMP_Text : UnityEngine.Component
    {
        public string text;
    }

    public class TextMeshProUGUI : TMP_Text
    {
    }
}

namespace Y4NGZCore
{
    /// <summary>HudSuppressionRegistry.ForceRestoreAll logs through this seam.</summary>
    public static class CoreDiagnostics
    {
        public sealed class LogSink
        {
            public void LogWarning(string message) { }
        }

        public static readonly LogSink Log = new LogSink();
    }
}

public sealed class HUDElement
{
    public float targetAlpha = 1f;
    public UnityEngine.CanvasGroup canvasGroup;
}

public sealed class ScanNodeProperties : UnityEngine.MonoBehaviour
{
    public string headerText;
    public string subText;
    public int scrapValue;
    public int nodeType;
}

public sealed class HUDManager : UnityEngine.MonoBehaviour
{
    public UnityEngine.RectTransform[] scanElements;
    public Dictionary<UnityEngine.RectTransform, ScanNodeProperties> scanNodes =
        new Dictionary<UnityEngine.RectTransform, ScanNodeProperties>();
    public TMPro.TextMeshProUGUI totalValueText;
    public UnityEngine.Animator scanInfoAnimator;
}
