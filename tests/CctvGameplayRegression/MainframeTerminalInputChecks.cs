using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Like PowerContractChecks, execute unchanged production members with explicit engine boundaries.
// Input hardware, TMP hit-testing, rendering and the network transport are fixture boundaries.
internal static class MainframeTerminalInputChecks
{
    internal static void Run(string root)
    {
        const string folder = "src/LethalCCTV/ShipSystems/Surveillance/";
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(Runtime),
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, folder + "MainframeTerminalInputState.cs"))),
            Members("MainframeTerminalPages.cs", "MainframeTerminalPages", "PollPointer", "PollIntercom", "SetSpeaking", "TryReleaseIntercomKey", "IsTalkKeyHeld"),
            Members("MonitorFocus.Input.cs", "MonitorFocus", "OnWalkiePushToTalkCanceled", "IsWalkiePushToTalkHeld", "IsWalkiePushToTalkKeyDown")
        };
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("MainframeInputFixture", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
            throw new InvalidOperationException("Input fixture compile failure (not behavioral red):\n" +
                string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        var context = new AssemblyLoadContext("Mainframe input", isCollectible: true);
        try
        {
            Assembly assembly = context.LoadFromStream(image);
            Type pages = assembly.GetType("Y4NGZCompany.ShipSystems.Surveillance.MainframeTerminalPages", true);
            pages.GetMethod("Run").Invoke(null, null);
            pages.GetMethod("IntercomTransmitIsLevelTriggered").Invoke(null, null);
            pages.GetMethod("IntercomTransmitFollowsReboundKey").Invoke(null, null);
            pages.GetMethod("IntercomTransmitIgnoresCompositeModifier").Invoke(null, null);
        }
        finally { context.Unload(); }
        Console.WriteLine("Mainframe production pointer and keyboard callback checks passed.");

        SyntaxTree Members(string file, string name, params string[] methods)
        {
            var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, folder + file))).GetCompilationUnitRoot();
            var type = unit.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name);
            var selected = type.Members.OfType<MethodDeclarationSyntax>()
                .Where(m => methods.Contains(m.Identifier.ValueText)).ToArray();
            if (selected.Length != methods.Length)
                throw new InvalidOperationException("Missing production input member in " + file);
            return CSharpSyntaxTree.ParseText("using System; namespace Y4NGZCompany.ShipSystems.Surveillance { " +
                (name == "MonitorFocus" ? "static " : "") + "partial class " + name + " {\n" +
                string.Join("\n", selected.Select(m => m.ToFullString())) + "\n} }");
        }
    }

    private const string Runtime = """
namespace Y4NGZCompany.ShipSystems.Surveillance
{
    internal enum MainframeTerminalPage { Menu, Intercom }
    internal sealed class MainframeTerminalFlow
    {
        internal const string TalkLinkId = "talk";
        internal MainframeTerminalPage Page = MainframeTerminalPage.Intercom;
        internal void ActivateLink(string link, float now) { }
        internal bool SelectLink(string link) => false;
    }
    internal struct Vector2
    {
        internal float x;
        internal float sqrMagnitude => x * x;
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2 { x = a.x - b.x };
    }
    internal sealed class Mouse
    {
        internal static Mouse current = new Mouse();
        internal Position position = new Position();
        internal Button leftButton = new Button();
        internal sealed class Position { internal Vector2 ReadValue() => default; }
        internal sealed class Button { internal bool wasPressedThisFrame; internal bool isPressed; }
    }
    internal static class Time { internal static float unscaledTime; }
    internal static class SurveillanceBootstrap { internal static Logger Log; }
    internal sealed class Logger { internal void LogInfo(string value) { } }
    internal enum CctvVoiceRoute : byte { Walkie = 0, PublicAddress = 1 }
    // Input System shapes: a disabled action reports not-pressed while its keys stay physically down.
    internal class InputControl { internal object device; }
    internal class ButtonControl : InputControl { internal bool isPressed; }
    // control stands in for the binding's resolved path; a composite's parts are their own bindings.
    internal struct InputBinding { internal bool isPartOfComposite; internal string name; internal InputControl control; }
    internal sealed class InputAction
    {
        internal struct CallbackContext { }
        internal bool Enabled = true;
        internal System.Collections.Generic.List<InputControl> controls = new System.Collections.Generic.List<InputControl>();
        internal System.Collections.Generic.List<InputBinding> bindings = new System.Collections.Generic.List<InputBinding>();
        internal int GetBindingIndexForControl(InputControl control) => bindings.FindIndex(b => b.control == control);
        internal bool IsPressed()
        {
            if (!Enabled) return false;
            foreach (InputControl control in controls)
                if (control is ButtonControl button && button.isPressed) return true;
            return false;
        }
    }
    internal sealed class Keyboard
    {
        internal static Keyboard current = new Keyboard();
        internal ButtonControl vKey, bKey, shiftKey;
        private Keyboard()
        {
            vKey = new ButtonControl { device = this };
            bKey = new ButtonControl { device = this };
            shiftKey = new ButtonControl { device = this };
        }
    }
    internal static class CCTVWalkieTalkieBridge
    {
        internal static bool Speaking;
        internal static int Releases;
        internal static int Starts;
        internal static CctvVoiceRoute LastRoute;
        internal static void ResetCounts() { Releases = 0; Starts = 0; Speaking = false; }
        internal static void SetLocalSpeaking(bool value, CctvVoiceRoute route = CctvVoiceRoute.Walkie)
        {
            Speaking = value;
            LastRoute = route;
            if (value) Starts++; else Releases++;
        }
    }
    internal static partial class MonitorFocus
    {
        // TalkAction is the rebindable push-to-talk action (null: no action, as before Initialize or after
        // Shutdown); Bound is its key.
        internal enum FocusAction { WalkiePushToTalk }
        internal static InputAction TalkAction;
        internal static ButtonControl Bound;
        static MonitorFocus() { Rebind(Keyboard.current.vKey); }
        internal static InputAction GetFocusAction(FocusAction action) => TalkAction;
        internal static void Rebind(ButtonControl key)
        {
            Bound = key;
            TalkAction = new InputAction();
            TalkAction.controls.Add(key);
            TalkAction.bindings.Add(new InputBinding { control = key });
        }
        // A ButtonWithOneModifier composite: the composite binding, then its modifier and button parts.
        internal static void RebindComposite(ButtonControl modifier, ButtonControl key)
        {
            Bound = key;
            TalkAction = new InputAction();
            TalkAction.controls.Add(modifier);
            TalkAction.controls.Add(key);
            TalkAction.bindings.Add(new InputBinding { name = "ButtonWithOneModifier" });
            TalkAction.bindings.Add(new InputBinding { isPartOfComposite = true, name = "modifier", control = modifier });
            TalkAction.bindings.Add(new InputBinding { isPartOfComposite = true, name = "button", control = key });
        }
        private static void TickBodycamAudioFeedLabel() { }
        internal static void PressKey() { TalkAction.Enabled = true; Bound.isPressed = true; }
        internal static void Cancel() { OnWalkiePushToTalkCanceled(default); }
        internal static void ReleaseKey() { Bound.isPressed = false; OnWalkiePushToTalkCanceled(default); }
    }
    internal partial class MainframeTerminalPages
    {
        private static MainframeTerminalPages _activeSession;
        private bool _session = true;
        private bool _speaking;
        private object _camera = new object(), _text = new object();
        private Vector2 _lastPointer;
        private MainframeTerminalInputState _input;
        private MainframeTerminalFlow _flow = new MainframeTerminalFlow();
        private System.Action<int, float> _keystroke;
        private string LinkUnderPointer(Vector2 pointer) => MainframeTerminalFlow.TalkLinkId;
        private void Render(bool force) { }
        private static void Check(bool condition, string reason)
        { if (!condition) throw new System.InvalidOperationException(reason); }
        public static void Run()
        {
            var pages = new MainframeTerminalPages();
            _activeSession = pages;
            var button = Mouse.current.leftButton;
            button.wasPressedThisFrame = button.isPressed = true;
            pages.PollPointer(); pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Speaking, "Pointer TALK must start transmission");
            button.wasPressedThisFrame = false;
            MonitorFocus.PressKey();
            pages.PollIntercom();
            MonitorFocus.ReleaseKey();
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Speaking && CCTVWalkieTalkieBridge.Releases == 0,
                "Real canceled callback must not send a release while pointer TALK remains held");
            button.isPressed = false;
            pages.PollPointer(); pages.PollIntercom();
            Check(!CCTVWalkieTalkieBridge.Speaking && !pages._speaking,
                "Stationary pointer release must stop the bridge and terminal display together");
            button.wasPressedThisFrame = button.isPressed = true;
            MonitorFocus.PressKey();
            pages.PollPointer(); pages.PollIntercom();
            button.wasPressedThisFrame = button.isPressed = false;
            pages.PollPointer(); pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Speaking, "Pointer release must preserve held keyboard transmission");
            MonitorFocus.ReleaseKey();
            Check(!CCTVWalkieTalkieBridge.Speaking && !pages._speaking, "Releasing final key must stop transmission");
            button.wasPressedThisFrame = button.isPressed = true;
            pages.PollPointer(); pages.PollIntercom();
            pages._flow.Page = MainframeTerminalPage.Menu;
            MonitorFocus.ReleaseKey();
            Check(!CCTVWalkieTalkieBridge.Speaking && !pages._input.PointerTalk,
                "Key release off INTERCOM must clear transmission and pointer hold");
            _activeSession = null;
            CCTVWalkieTalkieBridge.SetLocalSpeaking(true);
            MonitorFocus.ReleaseKey();
            Check(!CCTVWalkieTalkieBridge.Speaking, "Station-owned speech must retain unconditional key release");
        }

        // One held level per poll: canceled callbacks and disabled-action frames while V stays down
        // are not releases; the bridge sees exactly one start and, on the real release, one stop.
        public static void IntercomTransmitIsLevelTriggered()
        {
            var pages = new MainframeTerminalPages();
            _activeSession = pages;
            CCTVWalkieTalkieBridge.ResetCounts();
            Mouse.current.leftButton.wasPressedThisFrame = Mouse.current.leftButton.isPressed = false;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 0 && !CCTVWalkieTalkieBridge.Speaking, "Polling with no source held must not transmit");

            MonitorFocus.PressKey();
            for (int frame = 0; frame < 24; frame++)
            {
                MonitorFocus.TalkAction.Enabled = frame % 3 != 1;
                if (frame % 4 == 2)
                    MonitorFocus.Cancel();
                pages.PollIntercom();
            }
            Check(CCTVWalkieTalkieBridge.Starts == 1 && CCTVWalkieTalkieBridge.Releases == 0 && CCTVWalkieTalkieBridge.Speaking,
                "A held key must give one start and no stops across canceled callbacks and disabled-action frames");
            Check(CCTVWalkieTalkieBridge.LastRoute == CctvVoiceRoute.PublicAddress, "The intercom must transmit on the public-address route");

            MonitorFocus.ReleaseKey();
            pages.PollIntercom();
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 1 && CCTVWalkieTalkieBridge.Releases == 1 && !CCTVWalkieTalkieBridge.Speaking,
                "The real release must give exactly one stop");
            _activeSession = null;
        }

        // A rebound talk key replaces V and holds through disabled-action frames; with no
        // action nothing transmits and no physical key is read.
        public static void IntercomTransmitFollowsReboundKey()
        {
            var pages = new MainframeTerminalPages();
            _activeSession = pages;
            CCTVWalkieTalkieBridge.ResetCounts();
            Mouse.current.leftButton.wasPressedThisFrame = Mouse.current.leftButton.isPressed = false;
            Keyboard keyboard = Keyboard.current;
            MonitorFocus.Rebind(keyboard.bKey);

            keyboard.vKey.isPressed = true;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 0 && !CCTVWalkieTalkieBridge.Speaking,
                "V alone must not transmit once the talk key is rebound to B");
            keyboard.vKey.isPressed = false;

            MonitorFocus.PressKey();
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 1 && CCTVWalkieTalkieBridge.Speaking, "The rebound key B must transmit");
            MonitorFocus.TalkAction.Enabled = false;
            MonitorFocus.Cancel();
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Releases == 0 && CCTVWalkieTalkieBridge.Speaking,
                "B held through a disabled-action frame must not stop");
            MonitorFocus.ReleaseKey();
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Releases == 1 && !CCTVWalkieTalkieBridge.Speaking, "Releasing B must stop");

            MonitorFocus.TalkAction = null;
            keyboard.vKey.isPressed = keyboard.bKey.isPressed = true;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 1 && !CCTVWalkieTalkieBridge.Speaking,
                "Without an action no key may transmit, V included");
            keyboard.vKey.isPressed = keyboard.bKey.isPressed = false;

            MonitorFocus.Rebind(keyboard.vKey);
            _activeSession = null;
        }

        // #1741 X4: the modifier of a composite talk binding (Shift of Shift+B) is not the talk key
        // on its own. The action stays disabled, so only the hardware read answers.
        public static void IntercomTransmitIgnoresCompositeModifier()
        {
            var pages = new MainframeTerminalPages();
            _activeSession = pages;
            CCTVWalkieTalkieBridge.ResetCounts();
            Mouse.current.leftButton.wasPressedThisFrame = Mouse.current.leftButton.isPressed = false;
            Keyboard keyboard = Keyboard.current;
            MonitorFocus.RebindComposite(keyboard.shiftKey, keyboard.bKey);
            MonitorFocus.TalkAction.Enabled = false;

            keyboard.shiftKey.isPressed = true;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 0 && !CCTVWalkieTalkieBridge.Speaking,
                "Shift alone must not transmit on a Shift+B talk binding");
            keyboard.bKey.isPressed = true;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Starts == 1 && CCTVWalkieTalkieBridge.Speaking, "Shift+B must transmit");
            keyboard.bKey.isPressed = false;
            pages.PollIntercom();
            Check(CCTVWalkieTalkieBridge.Releases == 1 && !CCTVWalkieTalkieBridge.Speaking,
                "Releasing B with Shift still down must stop");

            keyboard.shiftKey.isPressed = false;
            MonitorFocus.Rebind(keyboard.vKey);
            _activeSession = null;
        }
    }
}
""";
}
