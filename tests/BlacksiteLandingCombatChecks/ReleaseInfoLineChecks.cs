using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// #1305 J2 (R28): a Payload cart's release writes ONE Info line, `[MoonContracts.Blacksite] PAYLOAD_RELEASE cart=<id>
// holder=<member> cause=<cause> -> <phase> ...`, to the plugin's own log whatever the UAT diagnostics say - it is the
// line Lawson greps a playtest log for. Run first in the CartRecovery group, on the CartLift world.
//
// What is production: the monitor's stall answer for a carrier (AnswerStalledRecord), the release it makes and the line
// it writes. What the fixture owns: the CartLift world's boundaries (BuildCartLiftWorld), the Carried record (written,
// not hauled - the cart is not coupled, so the release lets nobody go), the UAT mute (BlacksiteDiagnostics.Enabled
// answered false and OutputMuted true) and the log sink (a fresh BepInEx ManualLogSource in ContractsBootstrap.Log,
// whose LogEvent the row reads level and text from; the old source is put back after). No Refresh runs, so the line
// can only be the release's own. Only members base 9e38df83 has with the same signature are used, so on base the row
// fails on its own assertion (base writes no such line), not on a missing member.
public static partial class BlacksiteApproachChecks
{
    private static readonly List<KeyValuePair<string, string>> releaseInfoLines = new List<KeyValuePair<string, string>>();
    // ManualLogSource.LogEvent's handler, bound by contravariance as CapturePayloadLog is: the line's level and its text.
    private static void CaptureReleaseInfo(object sender, EventArgs args)
    {
        object level = args == null ? null : AccessTools.Property(args.GetType(), "Level")?.GetValue(args, null);
        object data = args == null ? null : AccessTools.Property(args.GetType(), "Data")?.GetValue(args, null);
        releaseInfoLines.Add(new KeyValuePair<string, string>(level?.ToString() ?? "none", data?.ToString() ?? ""));
    }

    private static async System.Threading.Tasks.Task RunReleaseInfoLine(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "J2_RELEASE_INFO_LINE";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".releaseInfoLine");
        var w = new CartLiftWorld();
        var logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
        object savedLog = logField?.GetValue(null), logSource = null;
        EventInfo logEvent = null;
        Delegate logHandler = null;
        releaseInfoLines.Clear();
        try
        {
            Check(logField != null, label + ": a fixture boundary this row needs is gone: ContractsBootstrap.Log");
            BuildCartLiftWorld(w, assembly, harmony, prefab, "ReleaseInfo", label);
            CoupledPair pair = w.Pair;
            await SettleCart(pair);
            w.Carried(pair.CartRoot.position, true);
            ulong cartId = (ulong)Get(w.Record(), "ObjectId");

            // The UAT mute: diagnostics off and their output muted, so BlacksiteDiagnostics.Log writes nothing.
            var diagnostics = assembly.GetType(ns + "BlacksiteDiagnostics", true);
            var enabled = AccessTools.PropertyGetter(diagnostics, "Enabled");
            var muted = AccessTools.PropertyGetter(diagnostics, "OutputMuted");
            Check(enabled != null && muted != null, label + ": a fixture boundary this row needs is gone: BlacksiteDiagnostics.Enabled/OutputMuted");
            harmony.Patch(enabled, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(FalseResult)));
            harmony.Patch(muted, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(TrueResult)));
            Check(!(bool)enabled.Invoke(null, null) && (bool)muted.Invoke(null, null),
                label + ": the UAT mute must hold before the release (Enabled=false, OutputMuted=true)");
            logSource = Activator.CreateInstance(logField.FieldType, "J2ReleaseInfoLine");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            Check(logEvent != null, label + ": ContractsBootstrap.Log must expose ManualLogSource.LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType,
                AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(CaptureReleaseInfo)));
            logEvent.AddEventHandler(logSource, logHandler);

            // The monitor's stall answer for the soldier holding the cart, as the ledger hands it a Partial path.
            var answer = AccessTools.Method(w.ManifestType, "AnswerStalledRecord",
                new[] { assembly.GetType(ns + "BlacksiteSoldierAI", true), typeof(string), typeof(bool) });
            Check(answer != null, label + ": the monitor's stall answer (AnswerStalledRecord) must be reachable");
            answer.Invoke(w.Manifest, new object[] { pair.Soldier, "stalled path=Partial", false });

            string captured = releaseInfoLines.Count == 0 ? "none"
                : string.Join(" | ", releaseInfoLines.Select(line => line.Key + ": " + line.Value));
            var released = releaseInfoLines.Where(line => line.Value.Contains("PAYLOAD_RELEASE")).ToList();
            Check(released.Count == 1 && released[0].Key == "Info" && released[0].Value.Contains("PAYLOAD_RELEASE cart=" + cartId)
                    && released[0].Value.Contains("cause=NoProgress") && released[0].Value.Contains("-> Available"),
                "#1305 J2: a NoProgress release of a carried cart writes one PAYLOAD_RELEASE Info line with UAT muted; lines=" + captured);
            Debug.Log("PASS #1305 J2 release Info line: NoProgress carried cart, UAT muted - " + released[0].Value);
        }
        catch (Exception error) { verdicts.Add(label + ": " + Describe(error)); }
        finally
        {
            if (logEvent != null && logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
            logField?.SetValue(null, savedLog);
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            releaseInfoLines.Clear();
            CargoLines.Clear();
        }
    }
}
