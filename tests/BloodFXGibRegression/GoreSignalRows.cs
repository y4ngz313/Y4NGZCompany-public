using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Y4NGZCompany.Experience.BloodFX;
using Y4NGZUI;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// #1789 W4-F: BloodFXGoreSignal, the public gore listener Y4NGZUI binds by reflection. These
    /// rows pin the exact signatures a reflection caller needs, what each listener kind receives
    /// (the gib flag, #1863; the tint, #1882), the per-listener fault isolation, and which pair the
    /// UI's VisorBloodSplashBinding takes. Which bursts raise it (PlayBurst and the chute finisher
    /// pulse in BloodFXDirector), the tint they pass and what the visor shows need an in-game check.
    /// </summary>
    internal static partial class Program
    {
        private const string GoreSignalTypeName = "Y4NGZCompany.Experience.BloodFX.BloodFXGoreSignal";

        // The six listener methods of the signal's public contract, with their exact listener types.
        private static readonly (string Name, Type Listener)[] GoreSignalListenerMethods =
        {
            ("Subscribe", typeof(Action<Vector3, Vector3, float>)),
            ("Unsubscribe", typeof(Action<Vector3, Vector3, float>)),
            ("SubscribeWithGibFlag", typeof(Action<Vector3, Vector3, float, bool>)),
            ("UnsubscribeWithGibFlag", typeof(Action<Vector3, Vector3, float, bool>)),
            ("SubscribeWithTint", typeof(Action<Vector3, Vector3, float, bool, Color>)),
            ("UnsubscribeWithTint", typeof(Action<Vector3, Vector3, float, bool, Color>)),
        };

        private static void RunGoreSignalRows()
        {
            Run("#1789 BloodFXGoreSignal binds by exact signature", GoreSignalBindsByExactSignature);
            Run("#1789 a throwing BloodFXGoreSignal listener does not stop the next one", GoreSignalIsolatesListenerFaults);
            Run("#1863 both gore listener kinds receive a raise; only the flagged one sees isGib", GoreSignalFlagReachesBothKinds);
            Run("#1882 the tinted gore listener gets the tint unchanged beside the other kinds", GoreSignalTintReachesTintedKind);
            Run("#1882 the visor splash binding takes the best complete gore listener pair", VisorSplashBindingTakesBestPair);
        }

        private static void GoreSignalBindsByExactSignature()
        {
            Type signal = typeof(BloodFXGibRules).Assembly.GetType(GoreSignalTypeName);
            Assert(signal != null && signal.IsPublic && signal.IsAbstract && signal.IsSealed,
                $"GS-SIGNATURES: {GoreSignalTypeName} is not a public static class.");

            MethodInfo subscribe = GoreSignalListenerMethod(signal, "Subscribe", typeof(Action<Vector3, Vector3, float>), "GS-SIGNATURES");
            MethodInfo unsubscribe = GoreSignalListenerMethod(signal, "Unsubscribe", typeof(Action<Vector3, Vector3, float>), "GS-SIGNATURES");
            MethodInfo subscribeFlag = GoreSignalListenerMethod(signal, "SubscribeWithGibFlag", typeof(Action<Vector3, Vector3, float, bool>), "GS-SIGNATURES");
            MethodInfo unsubscribeFlag = GoreSignalListenerMethod(signal, "UnsubscribeWithGibFlag", typeof(Action<Vector3, Vector3, float, bool>), "GS-SIGNATURES");
            MethodInfo subscribeTint = GoreSignalListenerMethod(signal, "SubscribeWithTint", typeof(Action<Vector3, Vector3, float, bool, Color>), "GS-SIGNATURES");
            MethodInfo unsubscribeTint = GoreSignalListenerMethod(signal, "UnsubscribeWithTint", typeof(Action<Vector3, Vector3, float, bool, Color>), "GS-SIGNATURES");
            MemberInfo[] publicMembers = signal.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            Assert(publicMembers.Length == GoreSignalListenerMethods.Length,
                $"GS-SIGNATURES: {GoreSignalTypeName} has {publicMembers.Length} public static members, not the six listener methods.");

            MethodInfo raise = signal.GetMethod(
                "Raise", BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(Vector3), typeof(Vector3), typeof(float), typeof(bool), typeof(Color) }, null);
            Assert(raise != null && raise.IsAssembly && raise.ReturnType == typeof(void),
                "GS-SIGNATURES: Raise(Vector3, Vector3, float, bool, Color) is not an internal static void method.");
            Assert(signal.GetMember("Raise", BindingFlags.Public | BindingFlags.Static).Length == 0,
                "GS-SIGNATURES: Raise is public; only BloodVFX may raise the signal.");

            var subscribeCall = (Action<Action<Vector3, Vector3, float>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float>>), subscribe, false);
            var unsubscribeCall = (Action<Action<Vector3, Vector3, float>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float>>), unsubscribe, false);
            Assert(subscribeCall != null && unsubscribeCall != null,
                "GS-SIGNATURES: Subscribe or Unsubscribe does not bind as Action<Action<Vector3, Vector3, float>>.");

            var subscribeFlagCall = (Action<Action<Vector3, Vector3, float, bool>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float, bool>>), subscribeFlag, false);
            var unsubscribeFlagCall = (Action<Action<Vector3, Vector3, float, bool>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float, bool>>), unsubscribeFlag, false);
            Assert(subscribeFlagCall != null && unsubscribeFlagCall != null,
                "GS-SIGNATURES: SubscribeWithGibFlag or UnsubscribeWithGibFlag does not bind as Action<Action<Vector3, Vector3, float, bool>>.");

            var subscribeTintCall = (Action<Action<Vector3, Vector3, float, bool, Color>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float, bool, Color>>), subscribeTint, false);
            var unsubscribeTintCall = (Action<Action<Vector3, Vector3, float, bool, Color>>)Delegate.CreateDelegate(
                typeof(Action<Action<Vector3, Vector3, float, bool, Color>>), unsubscribeTint, false);
            Assert(subscribeTintCall != null && unsubscribeTintCall != null,
                "GS-SIGNATURES: SubscribeWithTint or UnsubscribeWithTint does not bind as Action<Action<Vector3, Vector3, float, bool, Color>>.");

            int calls = 0;
            Vector3 origin = Vector3.zero;
            Vector3 direction = Vector3.zero;
            float weight = -1f;
            Action<Vector3, Vector3, float> listener = (o, d, w) =>
            {
                calls++;
                origin = o;
                direction = d;
                weight = w;
            };

            int flagCalls = 0;
            bool flagGib = false;
            Action<Vector3, Vector3, float, bool> flagListener = (o, d, w, g) =>
            {
                flagCalls++;
                flagGib = g;
            };

            int tintCalls = 0;
            Action<Vector3, Vector3, float, bool, Color> tintListener = (o, d, w, g, t) => tintCalls++;

            try
            {
                subscribeCall(listener);
                subscribeCall(listener);
                subscribeFlagCall(flagListener);
                subscribeFlagCall(flagListener);
                subscribeTintCall(tintListener);
                subscribeTintCall(tintListener);
                BloodFXGoreSignal.Raise(new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 4f), 1.7f, true, Color.clear);
                Assert(flagCalls == 1 && flagGib,
                    $"GS-SIGNATURES: the flagged listener heard one gib raise {flagCalls} times (subscribed twice through the bound SubscribeWithGibFlag), isGib {flagGib}.");
                Assert(tintCalls == 1,
                    $"GS-SIGNATURES: the tinted listener heard one raise {tintCalls} times (subscribed twice through the bound SubscribeWithTint).");
                Assert(calls == 1,
                    $"GS-SIGNATURES: a listener subscribed twice through the bound Subscribe heard one raise {calls} times.");
                Assert(origin.x == 1f && origin.y == 2f && origin.z == 3f,
                    $"GS-SIGNATURES: origin (1, 2, 3) reached the listener as ({origin.x}, {origin.y}, {origin.z}).");
                Assert(direction.x == 0f && direction.y == 0f && direction.z == 1f,
                    $"GS-SIGNATURES: direction (0, 0, 4) reached the listener as ({direction.x}, {direction.y}, {direction.z}), not (0, 0, 1).");
                Assert(weight == 1f, $"GS-SIGNATURES: weight 1.7 reached the listener as {weight}, not clamped to 1.");

                BloodFXGoreSignal.Raise(new Vector3(1f, 2f, 3f), new Vector3(0.005f, 0f, 0f), -0.5f, false, Color.clear);
                Assert(calls == 2 && direction.x == 0f && direction.y == 0f && direction.z == 0f,
                    $"GS-SIGNATURES: direction (0.005, 0, 0) reached the listener as ({direction.x}, {direction.y}, {direction.z}), not zero.");
                Assert(weight == 0f, $"GS-SIGNATURES: weight -0.5 reached the listener as {weight}, not clamped to 0.");

                unsubscribeCall(listener);
                BloodFXGoreSignal.Raise(new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 4f), 1f, false, Color.clear);
                Assert(calls == 2, "GS-SIGNATURES: the listener still heard a raise after the bound Unsubscribe.");
                Assert(flagCalls == 3 && !flagGib,
                    $"GS-SIGNATURES: the flagged listener heard {flagCalls} raises, not 3, or saw isGib true for a false raise.");

                unsubscribeFlagCall(flagListener);
                BloodFXGoreSignal.Raise(new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 4f), 1f, true, Color.clear);
                Assert(flagCalls == 3, "GS-SIGNATURES: the flagged listener still heard a raise after the bound UnsubscribeWithGibFlag.");
                Assert(tintCalls == 4, $"GS-SIGNATURES: the tinted listener heard {tintCalls} raises, not 4.");

                unsubscribeTintCall(tintListener);
                BloodFXGoreSignal.Raise(new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 4f), 1f, true, Color.clear);
                Assert(tintCalls == 4, "GS-SIGNATURES: the tinted listener still heard a raise after the bound UnsubscribeWithTint.");
            }
            finally
            {
                BloodFXGoreSignal.Unsubscribe(listener);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.UnsubscribeWithTint(tintListener);
            }
        }

        // One public static void member named name, taking exactly one parameter of exactly listenerType: the shape a
        // reflection caller binds. The binder alone would also accept a parameter of a base type such as Delegate.
        private static MethodInfo GoreSignalListenerMethod(Type signal, string name, Type listenerType, string row)
        {
            Assert(signal.GetMember(name, BindingFlags.Public | BindingFlags.Static).Length == 1,
                $"{row}: {signal.Name}.{name} is missing or has overloads; a caller binding it by name alone would be ambiguous.");
            MethodInfo method = signal.GetMethod(
                name, BindingFlags.Public | BindingFlags.Static, null, new[] { listenerType }, null);
            ParameterInfo[] parameters = method?.GetParameters();
            Assert(method != null && method.ReturnType == typeof(void)
                   && parameters.Length == 1 && parameters[0].ParameterType == listenerType,
                $"{row}: {signal.Name}.{name}({listenerType.Name}) is not a public static void method taking exactly that listener type.");
            return method;
        }

        private static void GoreSignalIsolatesListenerFaults()
        {
            Action<string> savedSink = BloodFXGoreSignal.WarningSink;
            var warnings = new List<string>();
            int thrown = 0;
            int counted = 0;
            Action<Vector3, Vector3, float> throwing = (o, d, w) =>
            {
                thrown++;
                throw new InvalidOperationException("gore listener fault");
            };
            Action<Vector3, Vector3, float> counting = (o, d, w) => counted++;
            int flagThrown = 0;
            int flagCounted = 0;
            Action<Vector3, Vector3, float, bool> flagThrowing = (o, d, w, g) =>
            {
                flagThrown++;
                throw new InvalidOperationException("flagged gore listener fault");
            };
            Action<Vector3, Vector3, float, bool> flagCounting = (o, d, w, g) => flagCounted++;

            try
            {
                BloodFXGoreSignal.WarningSink = warnings.Add;
                BloodFXGoreSignal.Subscribe(throwing);
                BloodFXGoreSignal.Subscribe(counting);
                for (int i = 0; i < 2; i++)
                {
                    try
                    {
                        BloodFXGoreSignal.Raise(new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), 0.6f, false, Color.clear);
                    }
                    catch (Exception)
                    {
                        // A fault that escapes Raise shows up as the assertions below, not as a crash.
                    }
                }

                Assert(counted == 2, "GS-ISOLATION: a throwing listener stopped the next listener.");
                Assert(thrown == 2,
                    $"GS-ISOLATION: the throwing listener ran {thrown} times in two raises; a fault must not unsubscribe it.");
                Assert(warnings.Count == 1,
                    $"GS-ISOLATION: two faults of one listener logged {warnings.Count} warnings, not one.");

                string assembly = typeof(Program).Assembly.GetName().Name;
                Assert(warnings[0].StartsWith("[Y4NGZCompany.BloodFX] ", StringComparison.Ordinal)
                       && warnings[0].Contains(assembly)
                       && warnings[0].Contains(nameof(InvalidOperationException)),
                    $"GS-ISOLATION: the warning does not name the listener's assembly '{assembly}' and its fault: '{warnings[0]}'.");

                // The flagged kind shares the isolation and the one-warning rule (#1863).
                warnings.Clear();
                BloodFXGoreSignal.Unsubscribe(throwing);
                BloodFXGoreSignal.Subscribe(counting);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagThrowing);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagCounting);
                int countedBefore = counted;
                for (int i = 0; i < 2; i++)
                {
                    try
                    {
                        BloodFXGoreSignal.Raise(new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), 0.6f, true, Color.clear);
                    }
                    catch (Exception)
                    {
                        // A fault that escapes Raise shows up as the assertions below, not as a crash.
                    }
                }

                Assert(flagThrown == 2 && flagCounted == 2,
                    $"GS-ISOLATION: a throwing flagged listener ran {flagThrown} times and the next flagged one {flagCounted} times in two raises, not twice each.");
                Assert(counted == countedBefore + 2,
                    "GS-ISOLATION: a throwing flagged listener stopped the old listener.");
                Assert(warnings.Count == 1 && warnings[0].Contains(nameof(InvalidOperationException)),
                    $"GS-ISOLATION: two faults of one flagged listener logged {warnings.Count} warnings, not one.");
            }
            finally
            {
                BloodFXGoreSignal.Unsubscribe(throwing);
                BloodFXGoreSignal.Unsubscribe(counting);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagThrowing);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagCounting);
                BloodFXGoreSignal.WarningSink = savedSink;
            }
        }

        private static void GoreSignalFlagReachesBothKinds()
        {
            var oldCalls = new List<(Vector3 Origin, Vector3 Direction, float Weight)>();
            var flagCalls = new List<(Vector3 Origin, Vector3 Direction, float Weight, bool IsGib)>();
            Action<Vector3, Vector3, float> oldListener = (o, d, w) => oldCalls.Add((o, d, w));
            Action<Vector3, Vector3, float, bool> flagListener = (o, d, w, g) => flagCalls.Add((o, d, w, g));
            var origin = new Vector3(1f, 2f, 3f);

            try
            {
                BloodFXGoreSignal.Subscribe(oldListener);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagListener);

                BloodFXGoreSignal.Raise(origin, new Vector3(0f, 0f, 4f), 1.7f, true, Color.clear);
                Assert(oldCalls.Count == 1 && flagCalls.Count == 1,
                    $"GS-GIBFLAG: one raise reached the old listener {oldCalls.Count} times and the flagged one {flagCalls.Count} times, not once each.");
                Assert(SameVector(oldCalls[0].Origin, origin) && SameVector(oldCalls[0].Direction, new Vector3(0f, 0f, 1f)) && oldCalls[0].Weight == 1f,
                    "GS-GIBFLAG: the old listener did not get the origin, the normalized direction and the clamped weight.");
                Assert(SameVector(flagCalls[0].Origin, oldCalls[0].Origin) && SameVector(flagCalls[0].Direction, oldCalls[0].Direction)
                       && flagCalls[0].Weight == oldCalls[0].Weight && flagCalls[0].IsGib,
                    "GS-GIBFLAG: the flagged listener did not get the same values as the old one plus isGib true.");

                BloodFXGoreSignal.Raise(origin, new Vector3(0f, 0f, 4f), 0.6f, false, Color.clear);
                Assert(oldCalls.Count == 2 && flagCalls.Count == 2 && !flagCalls[1].IsGib,
                    "GS-GIBFLAG: a raise with isGib false did not reach the flagged listener as false.");

                BloodFXGoreSignal.Unsubscribe(oldListener);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.35f, true, Color.clear);
                Assert(oldCalls.Count == 2 && flagCalls.Count == 3 && flagCalls[2].IsGib,
                    "GS-GIBFLAG: with only the flagged listener subscribed it did not hear the raise (early return must need both kinds empty).");

                BloodFXGoreSignal.Subscribe(oldListener);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.35f, true, Color.clear);
                Assert(oldCalls.Count == 3 && flagCalls.Count == 3,
                    "GS-GIBFLAG: after UnsubscribeWithGibFlag the old listener stopped hearing, or the flagged one still did.");

                BloodFXGoreSignal.Unsubscribe(oldListener);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.35f, true, Color.clear);
                Assert(oldCalls.Count == 3 && flagCalls.Count == 3,
                    "GS-GIBFLAG: a listener was still called after both kinds unsubscribed.");
            }
            finally
            {
                BloodFXGoreSignal.Unsubscribe(oldListener);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagListener);
            }
        }

        private static void GoreSignalTintReachesTintedKind()
        {
            Action<string> savedSink = BloodFXGoreSignal.WarningSink;
            var warnings = new List<string>();
            var plainCalls = new List<(Vector3 Origin, Vector3 Direction, float Weight)>();
            var flagCalls = new List<(Vector3 Origin, Vector3 Direction, float Weight, bool IsGib)>();
            var tintCalls = new List<(Vector3 Origin, Vector3 Direction, float Weight, bool IsGib, Color Tint)>();
            Action<Vector3, Vector3, float> plainListener = (o, d, w) => plainCalls.Add((o, d, w));
            Action<Vector3, Vector3, float, bool> flagListener = (o, d, w, g) => flagCalls.Add((o, d, w, g));
            Action<Vector3, Vector3, float, bool, Color> tintListener = (o, d, w, g, t) => tintCalls.Add((o, d, w, g, t));
            int tintThrown = 0;
            Action<Vector3, Vector3, float, bool, Color> tintThrowing = (o, d, w, g, t) =>
            {
                tintThrown++;
                throw new InvalidOperationException("tinted gore listener fault");
            };
            var origin = new Vector3(1f, 2f, 3f);
            var tint = new Color(0.32f, 0.44f, 0.06f, 0.5f);

            try
            {
                BloodFXGoreSignal.WarningSink = warnings.Add;
                BloodFXGoreSignal.Subscribe(plainListener);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.SubscribeWithTint(tintListener);
                BloodFXGoreSignal.SubscribeWithTint(tintListener);

                BloodFXGoreSignal.Raise(origin, new Vector3(0f, 0f, 4f), 1.7f, true, tint);
                Assert(plainCalls.Count == 1 && flagCalls.Count == 1 && tintCalls.Count == 1,
                    $"GS-TINT: one raise reached the plain listener {plainCalls.Count} times, the flagged one {flagCalls.Count} and the tinted one {tintCalls.Count}, not once each.");
                Color heard = tintCalls[0].Tint;
                Assert(SameColor(heard, tint),
                    $"GS-TINT: the tint (0.32, 0.44, 0.06, 0.5) reached the tinted listener as ({heard.r}, {heard.g}, {heard.b}, {heard.a}), not unchanged.");
                Assert(SameVector(tintCalls[0].Origin, flagCalls[0].Origin) && SameVector(tintCalls[0].Direction, flagCalls[0].Direction)
                       && tintCalls[0].Weight == flagCalls[0].Weight && tintCalls[0].IsGib,
                    "GS-TINT: the tinted listener did not get the flagged listener's origin, direction and weight plus isGib true.");

                // Unchanged out of range too: sanitising a tint is the listener's rule, not the signal's.
                var outOfRange = new Color(1.5f, -0.25f, 0.5f, 2f);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.6f, false, outOfRange);
                heard = tintCalls[tintCalls.Count - 1].Tint;
                Assert(tintCalls.Count == 2 && SameColor(heard, outOfRange) && !tintCalls[1].IsGib,
                    $"GS-TINT: the tint (1.5, -0.25, 0.5, 2) reached the tinted listener as ({heard.r}, {heard.g}, {heard.b}, {heard.a}), or isGib false did not.");

                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.6f, false, Color.clear);
                heard = tintCalls[tintCalls.Count - 1].Tint;
                Assert(tintCalls.Count == 3 && SameColor(heard, Color.clear),
                    $"GS-TINT: a raise with Color.clear reached the tinted listener as ({heard.r}, {heard.g}, {heard.b}, {heard.a}), not alpha 0 (the authored red).");

                BloodFXGoreSignal.Unsubscribe(plainListener);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.35f, true, tint);
                Assert(tintCalls.Count == 4 && plainCalls.Count == 3 && flagCalls.Count == 3,
                    "GS-TINT: with only the tinted listener subscribed it did not hear the raise (the early return must need all three kinds empty).");

                BloodFXGoreSignal.UnsubscribeWithTint(tintListener);
                BloodFXGoreSignal.Raise(origin, Vector3.zero, 0.35f, true, tint);
                Assert(tintCalls.Count == 4, "GS-TINT: the tinted listener still heard a raise after UnsubscribeWithTint.");

                // The tinted kind shares the isolation and the one-warning rule (GS-ISOLATION).
                BloodFXGoreSignal.Subscribe(plainListener);
                BloodFXGoreSignal.SubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.SubscribeWithTint(tintThrowing);
                BloodFXGoreSignal.SubscribeWithTint(tintListener);
                int plainBefore = plainCalls.Count;
                int flagBefore = flagCalls.Count;
                int tintBefore = tintCalls.Count;
                for (int i = 0; i < 2; i++)
                {
                    try
                    {
                        BloodFXGoreSignal.Raise(origin, new Vector3(1f, 0f, 0f), 0.6f, true, tint);
                    }
                    catch (Exception)
                    {
                        // A fault that escapes Raise shows up as the assertions below, not as a crash.
                    }
                }

                Assert(tintThrown == 2 && tintCalls.Count == tintBefore + 2,
                    $"GS-TINT: a throwing tinted listener ran {tintThrown} times and the next tinted one {tintCalls.Count - tintBefore} times in two raises, not twice each.");
                Assert(plainCalls.Count == plainBefore + 2 && flagCalls.Count == flagBefore + 2,
                    "GS-TINT: a throwing tinted listener stopped the plain or the flagged listener.");
                Assert(warnings.Count == 1 && warnings[0].Contains(nameof(InvalidOperationException)),
                    $"GS-TINT: two faults of one tinted listener logged {warnings.Count} warnings, not one.");
            }
            finally
            {
                BloodFXGoreSignal.Unsubscribe(plainListener);
                BloodFXGoreSignal.UnsubscribeWithGibFlag(flagListener);
                BloodFXGoreSignal.UnsubscribeWithTint(tintListener);
                BloodFXGoreSignal.UnsubscribeWithTint(tintThrowing);
                BloodFXGoreSignal.WarningSink = savedSink;
            }
        }

        private static void VisorSplashBindingTakesBestPair()
        {
            var heard = new List<(Vector3 Origin, Vector3 Direction, float Weight, bool IsGib, Color Tint)>();
            Action<Vector3, Vector3, float, bool, Color> handler = (o, d, w, g, t) => heard.Add((o, d, w, g, t));
            var origin = new Vector3(1f, 2f, 3f);
            var direction = new Vector3(0f, 0f, 1f);
            var tint = new Color(0.32f, 0.44f, 0.06f, 0.5f);

            // The real signal offers all three pairs: the tinted pair binds, and only it.
            var real = new VisorBloodSplashBinding(typeof(BloodFXGoreSignal), handler);
            try
            {
                Assert(real.Kind == VisorBloodSplashBindingKind.Tint,
                    $"GS-BIND: against the real BloodFXGoreSignal the binding took the {real.Kind} pair, not the tinted pair.");
                Assert(real.Subscribe(), "GS-BIND: the real signal's tinted binding reported nothing to subscribe.");
                BloodFXGoreSignal.Raise(origin, new Vector3(0f, 0f, 4f), 0.6f, true, tint);
                Assert(heard.Count == 1,
                    $"GS-BIND: one raise of the real signal reached the bound handler {heard.Count} times, not once through one pair.");
                Assert(heard[0].IsGib && SameColor(heard[0].Tint, tint) && SameVector(heard[0].Origin, origin)
                       && SameVector(heard[0].Direction, direction) && heard[0].Weight == 0.6f,
                    "GS-BIND: the real signal's raise did not reach the handler with its gib flag, tint, origin, direction and weight intact.");

                Assert(real.Unsubscribe(), "GS-BIND: the real signal's tinted binding reported nothing to unsubscribe.");
                BloodFXGoreSignal.Raise(origin, direction, 0.6f, true, tint);
                Assert(heard.Count == 1, "GS-BIND: the handler still heard the real signal after the binding unsubscribed.");
            }
            finally
            {
                real.Unsubscribe();
            }

            // The gib-flag and plain pairs: the gib-flag pair binds, and the handler reads authored red.
            AssertStandInSignatures(typeof(GoreStandInGibFlagAndPlain), "SubscribeWithGibFlag", "UnsubscribeWithGibFlag", "Subscribe", "Unsubscribe");
            heard.Clear();
            var gibFlag = new VisorBloodSplashBinding(typeof(GoreStandInGibFlagAndPlain), handler);
            try
            {
                Assert(gibFlag.Kind == VisorBloodSplashBindingKind.GibFlag,
                    $"GS-BIND: against the gib-flag and plain pairs the binding took the {gibFlag.Kind} pair, not the gib-flag pair.");
                Assert(gibFlag.Subscribe() && GoreStandInGibFlagAndPlain.FlagListenerCount == 1 && GoreStandInGibFlagAndPlain.ListenerCount == 0,
                    "GS-BIND: the gib-flag binding did not subscribe one listener through SubscribeWithGibFlag alone.");
                GoreStandInGibFlagAndPlain.Raise(origin, direction, 0.6f, true);
                Assert(heard.Count == 1 && heard[0].IsGib && !(heard[0].Tint.a > 0f) && SameVector(heard[0].Origin, origin)
                       && SameVector(heard[0].Direction, direction) && heard[0].Weight == 0.6f,
                    "GS-BIND: a gib-flag raise did not reach the handler once with its values, isGib true and a tint of alpha 0.");

                Assert(gibFlag.Unsubscribe() && GoreStandInGibFlagAndPlain.FlagListenerCount == 0,
                    "GS-BIND: unsubscribing the gib-flag binding left its listener on the signal.");
                GoreStandInGibFlagAndPlain.Raise(origin, direction, 0.6f, true);
                Assert(heard.Count == 1, "GS-BIND: the handler still heard the gib-flag pair after the binding unsubscribed.");
            }
            finally
            {
                gibFlag.Unsubscribe();
            }

            // The plain pair alone: it binds, every burst is not a gib and reads authored red.
            AssertStandInSignatures(typeof(GoreStandInPlain), "Subscribe", "Unsubscribe");
            heard.Clear();
            var plain = new VisorBloodSplashBinding(typeof(GoreStandInPlain), handler);
            try
            {
                Assert(plain.Kind == VisorBloodSplashBindingKind.Plain,
                    $"GS-BIND: against the plain pair alone the binding took the {plain.Kind} pair, not the plain pair.");
                Assert(plain.Subscribe() && GoreStandInPlain.ListenerCount == 1,
                    "GS-BIND: the plain binding did not subscribe one listener through Subscribe.");
                GoreStandInPlain.Raise(origin, direction, 0.6f);
                Assert(heard.Count == 1 && !heard[0].IsGib && !(heard[0].Tint.a > 0f) && SameVector(heard[0].Origin, origin)
                       && SameVector(heard[0].Direction, direction) && heard[0].Weight == 0.6f,
                    "GS-BIND: a plain raise did not reach the handler once with its values, isGib false and a tint of alpha 0.");

                Assert(plain.Unsubscribe() && GoreStandInPlain.ListenerCount == 0,
                    "GS-BIND: unsubscribing the plain binding left its listener on the signal.");
                GoreStandInPlain.Raise(origin, direction, 0.6f);
                Assert(heard.Count == 1, "GS-BIND: the handler still heard the plain pair after the binding unsubscribed.");
            }
            finally
            {
                plain.Unsubscribe();
            }

            // Half a tinted pair counts for nothing: the next complete pair, the gib-flag one, binds.
            AssertStandInSignatures(typeof(GoreStandInHalfTint), "SubscribeWithTint", "SubscribeWithGibFlag", "UnsubscribeWithGibFlag", "Subscribe", "Unsubscribe");
            var halfTint = new VisorBloodSplashBinding(typeof(GoreStandInHalfTint), handler);
            try
            {
                Assert(halfTint.Kind == VisorBloodSplashBindingKind.GibFlag,
                    $"GS-BIND: against a tinted pair without UnsubscribeWithTint the binding took the {halfTint.Kind} pair, not the gib-flag pair.");
                Assert(halfTint.Subscribe() && GoreStandInHalfTint.TintListenerCount == 0
                       && GoreStandInHalfTint.FlagListenerCount == 1 && GoreStandInHalfTint.ListenerCount == 0,
                    "GS-BIND: the binding past a half tinted pair did not subscribe through SubscribeWithGibFlag alone.");
                Assert(halfTint.Unsubscribe() && GoreStandInHalfTint.FlagListenerCount == 0,
                    "GS-BIND: unsubscribing the binding past a half tinted pair left its listener on the signal.");
            }
            finally
            {
                halfTint.Unsubscribe();
            }

            // No pair, or no type: nothing binds and nothing subscribes.
            AssertStandInSignatures(typeof(GoreStandInNone));
            var none = new VisorBloodSplashBinding(typeof(GoreStandInNone), handler);
            Assert(none.Kind == VisorBloodSplashBindingKind.None && !none.Subscribe() && !none.Unsubscribe(),
                $"GS-BIND: against a type with no listener pair the binding took the {none.Kind} pair or reported a subscribe.");
            var noType = new VisorBloodSplashBinding(null, handler);
            Assert(noType.Kind == VisorBloodSplashBindingKind.None && !noType.Subscribe() && !noType.Unsubscribe(),
                $"GS-BIND: with no signal type the binding took the {noType.Kind} pair or reported a subscribe.");
        }

        // A GS-BIND stand-in carries exactly the named listener methods, each with the signature GS-SIGNATURES pins on
        // the real type, and none of the other four.
        private static void AssertStandInSignatures(Type standIn, params string[] names)
        {
            foreach ((string name, Type listener) in GoreSignalListenerMethods)
            {
                if (Array.IndexOf(names, name) >= 0)
                    GoreSignalListenerMethod(standIn, name, listener, "GS-BIND");
                else
                    Assert(standIn.GetMember(name, BindingFlags.Public | BindingFlags.Static).Length == 0,
                        $"GS-BIND: the stand-in {standIn.Name} has {name}, which its case leaves out.");
            }
        }

        private static T[] StandInAdd<T>(T[] current, T listener) where T : Delegate
        {
            if (listener == null || Array.IndexOf(current, listener) >= 0)
                return current;

            var next = new T[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[current.Length] = listener;
            return next;
        }

        private static T[] StandInRemove<T>(T[] current, T listener) where T : Delegate
        {
            int index = Array.IndexOf(current, listener);
            if (index < 0)
                return current;

            var next = new T[current.Length - 1];
            Array.Copy(current, 0, next, 0, index);
            Array.Copy(current, index + 1, next, index, current.Length - index - 1);
            return next;
        }

        // A BloodVFX without the tinted pair.
        private static class GoreStandInGibFlagAndPlain
        {
            private static Action<Vector3, Vector3, float>[] _listeners = Array.Empty<Action<Vector3, Vector3, float>>();
            private static Action<Vector3, Vector3, float, bool>[] _flagListeners = Array.Empty<Action<Vector3, Vector3, float, bool>>();

            public static void Subscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInAdd(_listeners, listener);

            public static void Unsubscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInRemove(_listeners, listener);

            public static void SubscribeWithGibFlag(Action<Vector3, Vector3, float, bool> listener) =>
                _flagListeners = StandInAdd(_flagListeners, listener);

            public static void UnsubscribeWithGibFlag(Action<Vector3, Vector3, float, bool> listener) =>
                _flagListeners = StandInRemove(_flagListeners, listener);

            internal static int ListenerCount => _listeners.Length;

            internal static int FlagListenerCount => _flagListeners.Length;

            internal static void Raise(Vector3 origin, Vector3 direction, float weight, bool isGib)
            {
                foreach (Action<Vector3, Vector3, float> listener in _listeners)
                    listener(origin, direction, weight);
                foreach (Action<Vector3, Vector3, float, bool> listener in _flagListeners)
                    listener(origin, direction, weight, isGib);
            }
        }

        // A BloodVFX from before the gib flag.
        private static class GoreStandInPlain
        {
            private static Action<Vector3, Vector3, float>[] _listeners = Array.Empty<Action<Vector3, Vector3, float>>();

            public static void Subscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInAdd(_listeners, listener);

            public static void Unsubscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInRemove(_listeners, listener);

            internal static int ListenerCount => _listeners.Length;

            internal static void Raise(Vector3 origin, Vector3 direction, float weight)
            {
                foreach (Action<Vector3, Vector3, float> listener in _listeners)
                    listener(origin, direction, weight);
            }
        }

        // The tinted pair's subscribe half only, beside complete gib-flag and plain pairs.
        private static class GoreStandInHalfTint
        {
            private static Action<Vector3, Vector3, float>[] _listeners = Array.Empty<Action<Vector3, Vector3, float>>();
            private static Action<Vector3, Vector3, float, bool>[] _flagListeners = Array.Empty<Action<Vector3, Vector3, float, bool>>();
            private static Action<Vector3, Vector3, float, bool, Color>[] _tintListeners = Array.Empty<Action<Vector3, Vector3, float, bool, Color>>();

            public static void Subscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInAdd(_listeners, listener);

            public static void Unsubscribe(Action<Vector3, Vector3, float> listener) => _listeners = StandInRemove(_listeners, listener);

            public static void SubscribeWithGibFlag(Action<Vector3, Vector3, float, bool> listener) =>
                _flagListeners = StandInAdd(_flagListeners, listener);

            public static void UnsubscribeWithGibFlag(Action<Vector3, Vector3, float, bool> listener) =>
                _flagListeners = StandInRemove(_flagListeners, listener);

            public static void SubscribeWithTint(Action<Vector3, Vector3, float, bool, Color> listener) =>
                _tintListeners = StandInAdd(_tintListeners, listener);

            internal static int ListenerCount => _listeners.Length;

            internal static int FlagListenerCount => _flagListeners.Length;

            internal static int TintListenerCount => _tintListeners.Length;
        }

        // A type with none of the six listener methods.
        private static class GoreStandInNone
        {
        }

        private static bool SameVector(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;

        private static bool SameColor(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }
}
