using System;
using Y4NGZ.Compatibility;
using Current = Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal;

internal static class Program
{
    private static int checks;
    private static void Check(bool result, string name)
    {
        checks++;
        if (!result) throw new Exception(name);
    }

    private static void Main(string[] args)
    {
        int warnings = 0, events = 0;
        Action<bool> listener = visible => events++;
        var legacyType = args.Length == 0 ? typeof(LegacySignal)
            : System.Reflection.Assembly.LoadFrom(args[0]).GetType("Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal", true);
        Action<bool> legacySet = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), legacyType.GetMethod("Set"));
        var old = new OptionalUnderPauseMenuSignal(legacyType, _ => warnings++);
        Check(old.IsVisible, "old Core without UI publisher stays visible");
        old.Subscribe(listener);
        legacySet(false);
        Check(!old.IsVisible && events == 1, "legacy pause/terminal hide and notification");
        old.Publish(true);
        old.InstallLiveProbe(() => true);
        Check(!old.IsVisible && events == 1, "optional publisher cannot overwrite legacy hide");
        old.Unsubscribe(listener);
        old.Unsubscribe(listener);
        legacySet(true);
        Check(old.IsVisible && events == 1, "disconnect unsubscribe is safe and removes listener");
        for (int i = 0; i < 100; i++) { _ = old.IsVisible; old.Publish(false); }
        Check(warnings == 1, "one warning, no per-tick warning spam");

        Current.ResetForTests();
        warnings = events = 0;
        var modern = new OptionalUnderPauseMenuSignal(typeof(Current), _ => warnings++);
        Check(modern.IsVisible && warnings == 0, "current Core without UI publisher");
        modern.Subscribe(listener);
        Current.Set(false);
        Check(modern.IsVisible && events == 0, "pause changes overlay channel only");
        modern.Publish(false);
        Check(!modern.IsVisible && events == 1, "terminal/report hide publishes under-menu channel");
        modern.Publish(false);
        Check(events == 1, "unchanged state does not repeat event");
        modern.InstallLiveProbe(() => true);
        Check(modern.IsVisible, "live probe wins between publishes");
        modern.InstallLiveProbe(() => throw new Exception("probe unavailable"));
        Check(!modern.IsVisible, "failed live probe uses last published value");
        Current.Reset();
        Check(modern.IsVisible && events == 2, "publisher shutdown restores visibility");
        modern.Publish(false);
        Check(events == 3, "publisher reset preserves reader subscription");
        modern.Unsubscribe(listener);
        Current.Reset();
        Check(events == 3, "reader teardown removes modern subscription");
        Console.WriteLine($"HUD Core compatibility: {checks} checks passed.");
    }
}

// The API shape of the stale pre-#823 Core: new members genuinely do not exist.
public static class LegacySignal
{
    public static bool IsVisible { get; private set; } = true;
    public static event Action<bool> Changed;
    public static void Set(bool visible) { IsVisible = visible; Changed?.Invoke(visible); }
}

namespace Y4NGZCore.Modules
{
    internal static class ModuleDiagnostics
    {
        internal static void WarnOnce(string key, string message) { }
    }
}
