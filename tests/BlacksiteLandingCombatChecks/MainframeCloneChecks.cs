using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// MainframeClone check (-Check MainframeClone, needs -cctvAssembly): the facility mainframe screen LethalCCTV clones from the
// ship terminal's canvas. Each row builds a fake ship terminal shaped like vanilla (a Terminal component, its inactive
// terminalUIScreen canvas with MainContainer/Scroll View/Viewport/InputField (TMP)/Text Area/Text, the scrollbar and the
// CurrentCreditsNum branch) and constructs the real MainframeTerminalPages on a canvas of its own, by reflection only, so the file
// compiles against any LethalCCTV build. Every object a row creates is destroyed in the same frame, so the Terminal's Start
// never runs. The CanvasGroups another terminal mod can leave on the ship terminal's text are set directly on the source.
public static class MainframeCloneChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string PagesTypeName = "Y4NGZCompany.ShipSystems.Surveillance.MainframeTerminalPages";
    private const string FieldPath = "MainContainer/Scroll View/Viewport/InputField (TMP)";
    private const string ViewportPath = "MainContainer/Scroll View/Viewport";
    private const string ScrollbarPath = "MainContainer/Scroll View/Scrollbar Vertical";
    private static readonly List<GameObject> Created = new List<GameObject>();
    private static ConstructorInfo _constructor;
    private static FieldInfo _playerActions;
    private static FieldInfo _rootField, _screenField, _fieldField, _textField;
    private static PropertyInfo _isClone;

    private sealed class Ship
    {
        public GameObject TerminalObject;
        public Transform Source;
        public Transform Field, Viewport, Text, Scrollbar;
        public TextMeshProUGUI TextUi;
    }

    private sealed class Pages
    {
        public object Instance;
        public RectTransform Root, Screen;
        public TMP_InputField Field;
        public TMP_Text Text;
        public bool IsClone;
    }

    public static int Run(Assembly cctv)
    {
        if (cctv == null)
            throw new ArgumentException("-Check MainframeClone needs -cctvAssembly with the candidate LethalCCTV.dll (RunNative.ps1 -CctvAssembly); it never loads a deployed profile copy.");
        string cctvCopy = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../fixture/LethalCCTV.dll"));
        if (!string.Equals(System.IO.Path.GetFullPath(cctv.Location), cctvCopy, StringComparison.OrdinalIgnoreCase))
            throw new Exception("MainframeClone: LethalCCTV loaded from " + cctv.Location + ", not the candidate's fixture copy " + cctvCopy);
        Debug.Log("MainframeClone inputs: cctv=" + cctv.Location + " <= " + BlacksiteHandoffChecks.CctvCandidate);

        Type pages = cctv.GetType(PagesTypeName, true);
        _constructor = pages.GetConstructors(Members).Single(c => c.GetParameters().Length == 5);
        _rootField = pages.GetField("_root", Members);
        _screenField = pages.GetField("_screen", Members);
        _fieldField = pages.GetField("_field", Members);
        _textField = pages.GetField("_text", Members);
        _isClone = pages.GetProperty("IsClone", Members);
        if (_rootField == null || _screenField == null || _fieldField == null || _textField == null || _isClone == null)
            throw new Exception("MainframeClone: MainframeTerminalPages lost one of _root, _screen, _field, _text or IsClone.");

        _playerActions = typeof(Terminal).GetField("playerActions", Members);
        if (_playerActions == null)
            throw new Exception("MainframeClone: Terminal lost its playerActions field.");

        // The project has no TMP Settings asset, so TextMeshProUGUI.Awake would throw; a settings instance with no default font
        // stands in for the group and the previous one is put back after it.
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo settingsInstance = typeof(TMP_Settings).GetField("s_Instance", Statics);
        object savedSettings = settingsInstance.GetValue(null);
        var settings = ScriptableObject.CreateInstance<TMP_Settings>();
        settingsInstance.SetValue(null, settings);
        var failures = new List<string>();
        int rows = 0;
        try
        {
            Row(ref rows, failures, "TransparentTextGroupShows", TransparentTextGroupShows);
            Row(ref rows, failures, "TwoLandingsBothShow", TwoLandingsBothShow);
            Row(ref rows, failures, "ShipSessionMarginCleared", ShipSessionMarginCleared);
            Row(ref rows, failures, "UnusableCloneFallsBackToStandIn", UnusableCloneFallsBackToStandIn);
            Row(ref rows, failures, "NoForeignGroupLeavesCloneWithoutGroups", NoForeignGroupLeavesCloneWithoutGroups);
        }
        finally
        {
            settingsInstance.SetValue(null, savedSettings);
            UnityEngine.Object.DestroyImmediate(settings);
        }
        if (failures.Count > 0)
            throw new Exception("MainframeClone: " + failures.Count + " of " + rows + " rows failed: " + string.Join(" | ", failures));
        Debug.Log("PASS MainframeClone: " + rows + " rows");
        return rows;
    }

    // A row fails on any exception Unity logged while it ran (a component Awake that throws is logged, not thrown to the caller).
    private static void Row(ref int rows, List<string> failures, string name, Action body)
    {
        rows++;
        var logged = new List<string>();
        Application.LogCallback capture = (condition, stack, type) =>
        {
            if (type == LogType.Exception)
                logged.Add(condition);
        };
        Application.logMessageReceived += capture;
        string failure = null;
        try
        {
            body();
        }
        catch (Exception e)
        {
            failure = e.Message;
        }
        finally
        {
            DestroyCreated();
            Application.logMessageReceived -= capture;
        }
        if (logged.Count > 0)
            failure = (failure != null ? failure + " | " : "") + logged.Count + " exception(s) logged while the row ran, first: " + logged[0];
        if (failure != null)
        {
            failures.Add(name + ": " + failure);
            Debug.Log("FAIL " + name + ": " + failure);
        }
        else
        {
            Debug.Log("PASS " + name);
        }
    }

    // The fake ship terminal's Terminal.Awake allocated and enabled its PlayerActions; they are released before the object goes.
    private static void DestroyCreated()
    {
        foreach (GameObject created in Created)
        {
            if (created == null)
                continue;
            foreach (Terminal terminal in created.GetComponentsInChildren<Terminal>(true))
            {
                terminal.enabled = false;
                object actions = _playerActions.GetValue(terminal);
                if (actions == null)
                    continue;
                actions.GetType().GetMethod("Disable", Members, null, Type.EmptyTypes, null)?.Invoke(actions, null);
                (actions as IDisposable)?.Dispose();
            }
            UnityEngine.Object.DestroyImmediate(created);
        }
        Created.Clear();
    }

    // Three CanvasGroups on the ship terminal's way to the text, as another terminal mod leaves them after a ship session
    // (the Viewport's locked as well).
    private static void TransparentTextGroupShows()
    {
        Ship ship = BuildShip(withTextViewport: true);
        CanvasGroup onField = AddGroup(ship.Field, 0f, true);
        CanvasGroup onViewport = AddGroup(ship.Viewport, 0f, false);
        CanvasGroup onText = AddGroup(ship.Text, 0f, true);
        Pages built = BuildPages(NewMainframeCanvas());
        if (!built.IsClone)
            throw new Exception("TransparentTextGroupShows: the ship terminal screen was not cloned (stand-in built)");
        float alpha = EffectiveAlpha(built.Text.transform, built.Screen);
        if (!Mathf.Approximately(alpha, 1f))
            throw new Exception("TransparentTextGroupShows: the mainframe text's effective CanvasGroup alpha is " + alpha + ", not 1 (the copy kept a transparent group)");
        for (Transform node = built.Text.transform; node != null; node = node.parent)
        {
            foreach (CanvasGroup group in node.GetComponents<CanvasGroup>())
                if (!group.interactable)
                    throw new Exception("TransparentTextGroupShows: the copy's CanvasGroup on '" + node.name + "' is not interactable");
            if (node == built.Screen)
                break;
        }
        if (!built.Field.IsInteractable())
            throw new Exception("TransparentTextGroupShows: the copied input field is not interactable (a locked group on its way)");
        if (onField.alpha != 0f || onText.alpha != 0f || onViewport.alpha != 0f || onViewport.interactable)
            throw new Exception("TransparentTextGroupShows: the ship terminal's own CanvasGroups were changed (field " + onField.alpha
                + ", viewport " + onViewport.alpha + "/" + onViewport.interactable + ", text " + onText.alpha + ")");
    }

    private static void TwoLandingsBothShow()
    {
        Ship ship = BuildShip(withTextViewport: true);
        CanvasGroup onField = AddGroup(ship.Field, 1f, true);
        Pages first = BuildPages(NewMainframeCanvas());
        float firstAlpha = EffectiveAlpha(first.Text.transform, first.Screen);
        UnityEngine.Object.DestroyImmediate(first.Root.gameObject);
        onField.alpha = 0f;
        Pages second = BuildPages(NewMainframeCanvas());
        float secondAlpha = EffectiveAlpha(second.Text.transform, second.Screen);
        if (!first.IsClone || !second.IsClone)
            throw new Exception("TwoLandingsBothShow: a landing did not clone the ship terminal screen (first " + first.IsClone + ", second " + second.IsClone + ")");
        if (!Mathf.Approximately(firstAlpha, 1f) || !Mathf.Approximately(secondAlpha, 1f))
            throw new Exception("TwoLandingsBothShow: effective text alpha first=" + firstAlpha + " second=" + secondAlpha + ", both must be 1");
    }

    private static void ShipSessionMarginCleared()
    {
        Ship ship = BuildShip(withTextViewport: true);
        ship.TextUi.margin = new Vector4(0f, 40f, 0f, 0f);
        Pages built = BuildPages(NewMainframeCanvas());
        if (!built.IsClone)
            throw new Exception("ShipSessionMarginCleared: the ship terminal screen was not cloned (stand-in built)");
        if (built.Text.margin != Vector4.zero)
            throw new Exception("ShipSessionMarginCleared: the clone's text margin is " + built.Text.margin + ", not zero");
    }

    private static void UnusableCloneFallsBackToStandIn()
    {
        Ship ship = BuildShip(withTextViewport: false);
        AddGroup(ship.Field, 0f, true);
        Pages built = BuildPages(NewMainframeCanvas());
        if (built.IsClone)
            throw new Exception("UnusableCloneFallsBackToStandIn: a source field without a text viewport was cloned instead of falling back");
        if (built.Screen == null)
            throw new Exception("UnusableCloneFallsBackToStandIn: no screen was built for the stand-in");
        if (built.Text == null)
            throw new Exception("UnusableCloneFallsBackToStandIn: the stand-in has no text");
        float alpha = EffectiveAlpha(built.Text.transform, built.Screen);
        if (!Mathf.Approximately(alpha, 1f))
            throw new Exception("UnusableCloneFallsBackToStandIn: the stand-in text's effective alpha is " + alpha + ", not 1");
    }

    private static void NoForeignGroupLeavesCloneWithoutGroups()
    {
        BuildShip(withTextViewport: true);
        Pages plain = BuildPages(NewMainframeCanvas());
        if (!plain.IsClone)
            throw new Exception("NoForeignGroupLeavesCloneWithoutGroups: the ship terminal screen was not cloned (stand-in built)");
        int groups = plain.Screen.GetComponentsInChildren<CanvasGroup>(true).Length;
        if (groups != 0)
            throw new Exception("NoForeignGroupLeavesCloneWithoutGroups: a source without CanvasGroups produced a clone with " + groups + " CanvasGroups");

        DestroyCreated();

        Ship ship = BuildShip(withTextViewport: true);
        AddGroup(ship.Scrollbar, 0.25f, true);
        Pages scrolled = BuildPages(NewMainframeCanvas());
        Transform bar = scrolled.Screen.Find(ScrollbarPath);
        CanvasGroup barGroup = bar != null ? bar.GetComponent<CanvasGroup>() : null;
        if (barGroup == null)
            throw new Exception("NoForeignGroupLeavesCloneWithoutGroups: the clone lost the scrollbar's own CanvasGroup");
        if (!Mathf.Approximately(barGroup.alpha, 0.25f))
            throw new Exception("NoForeignGroupLeavesCloneWithoutGroups: the clone's scrollbar CanvasGroup alpha is " + barGroup.alpha + ", not the source's 0.25");
        int total = scrolled.Screen.GetComponentsInChildren<CanvasGroup>(true).Length;
        if (total != 1)
            throw new Exception("NoForeignGroupLeavesCloneWithoutGroups: the clone has " + total + " CanvasGroups, expected only the scrollbar's");
    }

    // The product of the enabled CanvasGroups from the text up to the copy's root, stopping after a group that ignores its parents.
    private static float EffectiveAlpha(Transform text, Transform root)
    {
        float alpha = 1f;
        for (Transform node = text; node != null; node = node.parent)
        {
            bool stop = false;
            foreach (CanvasGroup group in node.GetComponents<CanvasGroup>())
            {
                if (!group.enabled)
                    continue;
                alpha *= group.alpha;
                stop |= group.ignoreParentGroups;
            }
            if (stop || node == root)
                break;
        }
        return alpha;
    }

    private static CanvasGroup AddGroup(Transform node, float alpha, bool interactable)
    {
        CanvasGroup group = node.gameObject.AddComponent<CanvasGroup>();
        group.alpha = alpha;
        group.interactable = interactable;
        return group;
    }

    private static RectTransform NewMainframeCanvas()
    {
        var canvas = new GameObject("MainframeCloneCanvas", typeof(RectTransform), typeof(Canvas));
        Created.Add(canvas);
        return canvas.GetComponent<RectTransform>();
    }

    private static Pages BuildPages(RectTransform canvas)
    {
        object instance;
        try
        {
            instance = _constructor.Invoke(new object[] { canvas, null, null, null, null });
        }
        catch (TargetInvocationException e)
        {
            throw new Exception("MainframeTerminalPages constructor threw " + e.InnerException, e.InnerException);
        }
        return new Pages
        {
            Instance = instance,
            Root = (RectTransform)_rootField.GetValue(instance),
            Screen = (RectTransform)_screenField.GetValue(instance),
            Field = (TMP_InputField)_fieldField.GetValue(instance),
            Text = (TMP_Text)_textField.GetValue(instance),
            IsClone = (bool)_isClone.GetValue(instance),
        };
    }

    private static RectTransform Node(string name, Transform parent, params Type[] components)
    {
        var node = new GameObject(name, typeof(RectTransform));
        node.transform.SetParent(parent, false);
        foreach (Type component in components)
            node.AddComponent(component);
        return node.GetComponent<RectTransform>();
    }

    // A ship terminal shaped like vanilla: the Terminal on an active object, its canvas off as in orbit, the text field under
    // MainContainer/Scroll View/Viewport and the credits readout beside MainContainer. The canvas is built while inactive, so no
    // cloned or source component wakes.
    private static Ship BuildShip(bool withTextViewport)
    {
        var ship = new Ship { TerminalObject = new GameObject("MainframeCloneShipTerminal") };
        Created.Add(ship.TerminalObject);
        var terminal = ship.TerminalObject.AddComponent<FixtureTerminal>();

        var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.SetActive(false);
        canvasObject.transform.SetParent(ship.TerminalObject.transform, false);
        ship.Source = canvasObject.transform;

        RectTransform main = Node("MainContainer", ship.Source);
        RectTransform scroll = Node("Scroll View", main);
        ship.Viewport = Node("Viewport", scroll);
        RectTransform fieldRect = Node("InputField (TMP)", ship.Viewport);
        ship.Field = fieldRect;
        RectTransform area = Node("Text Area", fieldRect, typeof(RectMask2D));
        RectTransform textRect = Node("Text", area, typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        ship.Text = textRect;
        ship.TextUi = textRect.GetComponent<TextMeshProUGUI>();
        ship.Scrollbar = Node("Scrollbar Vertical", scroll, typeof(Scrollbar));
        Node("CurrentCreditsNum", ship.Source, typeof(CanvasRenderer), typeof(TextMeshProUGUI));

        var field = fieldRect.gameObject.AddComponent<TMP_InputField>();
        field.textComponent = ship.TextUi;
        if (withTextViewport)
            field.textViewport = area;

        terminal.terminalUIScreen = canvasObject.GetComponent<Canvas>();
        terminal.screenText = field;
        terminal.scrollBarVertical = ship.Scrollbar.GetComponent<Scrollbar>();

        if (ship.Source.Find(FieldPath) != fieldRect || ship.Source.Find(ViewportPath) != ship.Viewport || ship.Source.Find(ScrollbarPath) != ship.Scrollbar)
            throw new Exception("MainframeClone fixture: the ship terminal paths do not resolve");
        return ship;
    }
}
