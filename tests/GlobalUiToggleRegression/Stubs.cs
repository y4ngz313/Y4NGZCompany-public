using System;

// The Transform the theme-package contract names (with Unity's destroyed-object null), the log sink, and the
// opaque HUDManager type used by presentation delegates. Value and math types come from tests/_Shared.
namespace UnityEngine
{
    public sealed class GameObject
    {
        public bool activeInHierarchy = true;
        // #1882: the linked HudRoundEndVanillaSource reads the all-dead overlay's own active flag.
        public bool activeSelf = true;
    }

    // Unity's fake null: a destroyed object keeps its reference but compares equal to null, with the
    // operator rules of UnityEngine.Object.CompareBaseObjects (HudSurfaceSlot's destroyed-root check).
    public class Object
    {
        private bool _destroyed;

        public static void DestroyImmediate(Object obj)
        {
            if ((object)obj != null)
                obj._destroyed = true;
        }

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
    }

    // #1523 H5: a parent and Unity's IsChildOf (the transform itself or any ancestor), for the linked
    // UpgradesThemeCoverage (row H5-HUD7). Like Unity's binding, a destroyed or null parent argument throws.
    public class Transform : Object
    {
        public Transform parent;
        public string name;

        public Transform()
        {
        }

        public Transform(Transform parent) => this.parent = parent;

        public bool IsChildOf(Transform ancestor)
        {
            if (ancestor == null)
                throw new ArgumentNullException(nameof(ancestor));
            for (Transform cursor = this; (object)cursor != null; cursor = cursor.parent)
            {
                if (ReferenceEquals(cursor, ancestor))
                    return true;
            }
            return false;
        }

        // #1882: the linked HudRoundEndVanillaSource's page lookups. These stubs keep no children, and the round-end rows
        // bind no named page, so nothing is found and every title it would read stays empty.
        public Transform Find(string path) => null;

        public T GetComponent<T>() => default;
    }

    // #1523 S10: the typed prefab views (HudPrefabViews.cs) and the contract card state name these; identity only.
    public class RectTransform : Transform
    {
        public RectTransform()
        {
        }

        public RectTransform(Transform parent)
            : base(parent)
        {
        }
    }

    // The group HairlineContractLook.ContractHudGroup looks up; identity only.
    public sealed class CanvasGroup : Object
    {
    }

    public sealed class Sprite : Object
    {
    }

    // #1882: the round-end pages' animators, whose transforms the linked HudRoundEndVanillaSource reads as page roots.
    public sealed class Animator : Object
    {
        public Transform transform;
    }

    // #1523 (W8-A): the recipe rows compare which material a text ends with and read its drop shadow and outline
    // (Unity's keyword and float members; an unset float reads 0).
    public sealed class Material : Object
    {
        private readonly System.Collections.Generic.HashSet<string> _keywords =
            new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        private readonly System.Collections.Generic.Dictionary<string, float> _floats =
            new System.Collections.Generic.Dictionary<string, float>(StringComparer.Ordinal);

        public void EnableKeyword(string keyword) => _keywords.Add(keyword);
        public bool IsKeywordEnabled(string keyword) => _keywords.Contains(keyword);
        public void SetFloat(string name, float value) => _floats[name] = value;
        public float GetFloat(string name) => _floats.TryGetValue(name, out float value) ? value : 0f;
    }

    public static class Debug
    {
        public static void LogWarning(object message) => Console.Error.WriteLine(message);
    }
}

public sealed class HUDManager
{
    public float holdFillAmount;
    public UnityEngine.UI.Image holdInteractionFillAmount;

    // #1882: the round-end fields the linked HudRoundEndVanillaSource reads (HUDManager.cs:154, 166, 412-426, 450-452).
    public static HUDManager Instance;
    public EndOfGameStatUIElements statsUIElements;
    public UnityEngine.Animator endgameStatsAnimator, playersFiredAnimator;
    public TMPro.TextMeshProUGUI playerLevelText, playerLevelXPCounter, EndOfRunStatsText;
    public UnityEngine.UI.Image playerLevelMeter;
}

// #1882: vanilla's report fields (EndOfGameStatUIElements.cs); MoreCompany grows the per-player arrays past four.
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

// #1882: the round flag the linked HudRoundEndVanillaSource reads beside the all-dead overlay (StartOfRound.cs:38).
public sealed class StartOfRound : UnityEngine.Object
{
    public static StartOfRound Instance { get; set; }

    public bool allPlayersDead;
}

// #1789 (S1): vanilla's enum, member names and order as in Assembly-CSharp, for the linked DamageSourceResolver and (W5-C) VisorCrackModel.
public enum CauseOfDeath
{
    Unknown,
    Bludgeoning,
    Gravity,
    Blast,
    Strangulation,
    Suffocation,
    Mauling,
    Gunshots,
    Crushing,
    Drowning,
    Abandoned,
    Electrocution,
    Kicking,
    Burning,
    Stabbing,
    Fan,
    Inertia,
    Snipping,
    Scratching,
}

namespace UnityEngine.UI
{
    public sealed class Image
    {
        public bool enabled = true;
        public float fillAmount;
        public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
        // #1882: a report row's state icon, which the linked HudRoundEndVanillaSource reads.
        public UnityEngine.Sprite sprite;
    }
}

namespace TMPro
{
    [Flags]
    public enum FontStyles
    {
        Normal = 0x0,
        Bold = 0x1,
        Italic = 0x2,
        UpperCase = 0x10,
    }

    // #1523 (W8-A): the text members the vanilla HUD text recipe writes. Like TMP, assigning a different font swaps in
    // that font's own material (TMP_Text.LoadFontAsset when the atlas differs), so a material written before the
    // font, or a font written after it, shows as the font's material in a row.
    public abstract class TMP_Text : UnityEngine.Object
    {
        private TMP_FontAsset _font;

        public string text;
        // #1882: the linked HudRoundEndVanillaSource walks up from the fines total's transform.
        public UnityEngine.Transform transform;
        public float fontSize = 19f;
        public FontStyles fontStyle;
        public UnityEngine.Color color;
        public UnityEngine.Material fontSharedMaterial;

        public TMP_FontAsset font
        {
            get => _font;
            set
            {
                if (ReferenceEquals(_font, value))
                    return;
                _font = value;
                fontSharedMaterial = (object)value != null ? value.material : null;
            }
        }
    }

    public sealed class TextMeshProUGUI : TMP_Text
    {
        // #1614 (S2): appearance sentinels detect stock-column writes beyond text.
        public bool enabled = true;
        public float rotationZ;
    }

    // #1523 G3i: the linked HairlineStyle's font lookup names it. #1523 (W8-A): its default material.
    public sealed class TMP_FontAsset : UnityEngine.Object
    {
        public UnityEngine.Material material;
    }
}

// The linked binding resolver needs only local actions, effective overrides and change events.
namespace UnityEngine.InputSystem
{
    public enum InputActionChange { BoundControlsChanged }
    public enum InputDeviceChange { Added, Removed }
    public sealed class InputDevice { }

    // #1882 (R2b): the [Hide HUD] Hotkey entry's type, with the Input System's own values for the keys the rows use.
    public enum Key
    {
        None = 0,
        K = 25,
        PageDown = 66,
        PageUp = 67,
        Home = 68,
        End = 69,
        Insert = 70,
        Delete = 71,
        ScrollLock = 75,
        Pause = 76,
        Numpad5 = 89,
        F1 = 94,
        F2 = 95,
        F3 = 96,
        F4 = 97,
        F5 = 98,
        F6 = 99,
        F7 = 100,
        F8 = 101,
        F9 = 102,
        F10 = 103,
        F11 = 104,
        F12 = 105,
    }

    public static class InputSystem
    {
        public static event Action<object, InputActionChange> onActionChange;
        public static event Action<InputDevice, InputDeviceChange> onDeviceChange;

        public static void NotifyBindingChanged(object source) =>
            onActionChange?.Invoke(source, InputActionChange.BoundControlsChanged);

        public static void NotifyDeviceChanged() =>
            onDeviceChange?.Invoke(new InputDevice(), InputDeviceChange.Added);
    }

    public struct InputBinding
    {
        public bool isComposite;
        public bool isPartOfComposite;
        public string effectivePath;
        public string display;

        public InputBinding(string path, string label, bool composite = false, bool part = false)
        {
            effectivePath = path;
            display = label;
            isComposite = composite;
            isPartOfComposite = part;
        }
    }

    public sealed class InputActionAsset
    {
        private readonly System.Collections.Generic.Dictionary<string, InputAction> _actions =
            new System.Collections.Generic.Dictionary<string, InputAction>();

        public InputAction FindAction(string name, bool throwIfNotFound) =>
            _actions.TryGetValue(name, out InputAction action) ? action : null;

        public InputAction AddAction(string name, params InputBinding[] bindings)
        {
            var action = new InputAction { actionMap = new InputActionMap { asset = this } };
            action.bindings.AddRange(bindings);
            _actions.Add(name, action);
            return action;
        }
    }

    public sealed class InputActionMap
    {
        public InputActionAsset asset;
    }

    public sealed class InputAction
    {
        public InputActionMap actionMap;
        public readonly System.Collections.Generic.List<InputBinding> bindings =
            new System.Collections.Generic.List<InputBinding>();

        public string GetBindingDisplayString(int index) => bindings[index].display;
    }
}

// #1523 (H3): HudSurfaceSlotMotion's warning sink. The production plugin owns the BepInEx log;
// off-engine there is none, so a failing cue is isolated without a log line.
namespace Y4NGZUI
{
    internal static class UiPlugin
    {
        internal static BepInEx.Logging.ManualLogSource Log => null;
    }

    // #1523 G3i: the linked HairlineStyle's bundle lookups; off-engine there is no theme bundle, so every lookup misses.
    internal static class UiThemeBundle
    {
        internal static bool TryGetFont(Y4NGZCompany.Experience.UITheme.HudTheme theme, out TMPro.TMP_FontAsset font)
        {
            font = null;
            return false;
        }

        internal static bool TryGetSprite(Y4NGZCompany.Experience.UITheme.HudTheme theme, string name, out UnityEngine.Sprite sprite)
        {
            sprite = null;
            return false;
        }
    }
}

// The linked UiTheme calls the Immersive frame's Sync when HUD Theme binds and on every change. Off-engine there is no
// canvas, so the stand-in only counts the calls.
namespace Y4NGZUI.Themes.Immersive
{
    internal static class ImmersiveFrame
    {
        internal static int Syncs { get; private set; }

        internal static void Sync() => Syncs++;
    }
}

// ChatMinimapLift.cs (linked for the frame chat's lift tween) tests a view against Core's chat prefab attachment, a class
// with the engine behind it; this suite never builds one.
namespace Y4NGZCompany.Experience.UITheme
{
    internal sealed class HudChatPrefabAttachment
    {
    }
}

namespace GameNetcodeStuff
{
    public sealed class PlayerControllerB
    {
        public bool isPlayerDead;
        public bool isInsideFactory;
        public PlayerControllerB spectatedPlayerScript;
        // #1882 C4: the linked InsanityMeterReader's value (PlayerControllerB.cs, both public floats).
        public float insanityLevel;
        public float maxInsanityLevel;
    }
}
