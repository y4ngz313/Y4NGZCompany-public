using System;
using System.Collections.Generic;

using UnityEngine;
using Y4NGZCompany.Core;
using Y4NGZCompany.Core.Pilot;
using static TestRun;

namespace PilotStateRegression
{
    /// <summary>
    /// Y4NGZPerformance#45. The Y4NGZDebugTools pilot bus parses PilotState.SnapshotJson() and
    /// embeds it in its status reply, so these rows pin what an agent reads there: the wire
    /// shape of each value kind, that one bad section never takes the others (or the reply)
    /// down, and the registration rules every consumer relies on. The registry is static, so
    /// each row unregisters the names it used and the next row starts from an empty one.
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            CheckSnapshotSerializesSections();
            CheckThrowingProviderIsIsolated();
            CheckRegisterReplaceAndUnregister();

            return Exit("PilotStateRegression");
        }

        private enum ProbeMode
        {
            Idle,
            Hunting,
        }

        private sealed class GoodProbe
        {
            public string Name { get; set; }
            public int Count;
        }

        private sealed class SelfReference
        {
            public SelfReference Self;
        }

        private static void CheckSnapshotSerializesSections()
        {
            try
            {
                Y4NGZJsonObject beta = new Y4NGZJsonObject();
                beta.SetString("phase", "orbit");
                beta.SetInt("day", 3);
                beta.SetBool("landed", false);
                beta.SetVector3("ship", new Vector3(0f, 1f, 2f));

                // Registered out of order: the snapshot sorts, the consumer does not have to.
                PilotState.Register("beta", () => beta);
                PilotState.Register("alpha", () => new
                {
                    text = "say \"hi\"\\\n",
                    count = 42,
                    ticks = 5000000000L,
                    ratio = 1.5f,
                    scale = 0.125d,
                    missing = float.NaN,
                    armed = true,
                    mode = ProbeMode.Hunting,
                    nothing = (object)null,
                    position = new Vector3(1f, -2.5f, 0.25f),
                    list = new List<object> { 1, "two", false, null },
                    map = new Dictionary<string, object> { { "k", 7 }, { "empty", new List<object>() } },
                });

                string snapshot = PilotState.SnapshotJson();

                // A Y4NGZJsonValue keeps its own shape (its Vector3 is an object), while a raw
                // Vector3 is an array: the beta section must not be re-interpreted.
                AssertEqual(
                    """{"alpha":{"text":"say \"hi\"\\\n","count":42,"ticks":5000000000,"ratio":1.5,"scale":0.125,"missing":null,"armed":true,"mode":"Hunting","nothing":null,"position":[1,-2.5,0.25],"list":[1,"two",false,null],"map":{"k":7,"empty":[]}},"beta":{"phase":"orbit","day":3,"landed":false,"ship":{"x":0,"y":1,"z":2}}}""",
                    snapshot);
                Assert(Y4NGZJson.TryParse(snapshot, out Y4NGZJsonObject parsed, out string error)
                        && parsed.Has("alpha") && parsed.Has("beta"),
                    $"The snapshot must parse as a JSON object holding both sections ({error}).");
            }
            finally
            {
                PilotState.Unregister("alpha");
                PilotState.Unregister("beta");
            }
        }

        private static void CheckThrowingProviderIsIsolated()
        {
            try
            {
                SelfReference loop = new SelfReference();
                loop.Self = loop;

                // "good" sorts between the two failures, so a failure that leaks half-written
                // output or breaks a separator on either side shows up next to it.
                PilotState.Register("fault", () => throw new InvalidOperationException("boom"));
                PilotState.Register("good", () => new GoodProbe { Name = "ok", Count = 3 });
                PilotState.Register("loop", () => loop);

                string snapshot;
                try
                {
                    snapshot = PilotState.SnapshotJson();
                }
                catch (Exception ex)
                {
                    Fail($"SnapshotJson must never throw; it threw {ex.GetType().Name}: {ex.Message}");
                    return;
                }

                const string expectedPrefix =
                    """{"fault":{"error":"InvalidOperationException: boom"},"good":{"Name":"ok","Count":3},"loop":{"error":"InvalidOperationException: """;
                Assert(snapshot.StartsWith(expectedPrefix, StringComparison.Ordinal)
                        && snapshot.EndsWith("\"}}", StringComparison.Ordinal),
                    $"Each failing section must become its own error object and leave the good one intact; got '{snapshot}'.");

                Assert(Y4NGZJson.TryParse(snapshot, out Y4NGZJsonObject parsed, out string error),
                    $"A snapshot with failing sections must still parse ({error}).");
                Y4NGZJsonObject loopSection = parsed?.GetObject("loop");
                Assert(loopSection != null && loopSection.Count == 1
                        && loopSection.GetString("error").StartsWith("InvalidOperationException: ", StringComparison.Ordinal),
                    "A self-referencing value must hit the depth cap and report only an error.");
            }
            finally
            {
                PilotState.Unregister("fault");
                PilotState.Unregister("good");
                PilotState.Unregister("loop");
            }
        }

        private static void CheckRegisterReplaceAndUnregister()
        {
            try
            {
                AssertEqual("{}", PilotState.SnapshotJson());

                PilotState.Register("gamma", () => 1);
                PilotState.Register("gamma", () => 2);
                AssertEqual("""{"gamma":2}""", PilotState.SnapshotJson());

                PilotState.Unregister("gamma");
                AssertEqual("{}", PilotState.SnapshotJson());

                // Absent and null are no-ops: a consumer tearing down twice must not throw.
                PilotState.Unregister("gamma");
                PilotState.Unregister(null);

                AssertThrows<ArgumentException>(() => PilotState.Register(null, () => 1),
                    "A null section name must be refused.");
                AssertThrows<ArgumentException>(() => PilotState.Register("   ", () => 1),
                    "A blank section name must be refused.");
                AssertThrows<ArgumentNullException>(() => PilotState.Register("gamma", null),
                    "A null provider must be refused.");
                AssertEqual("{}", PilotState.SnapshotJson());
            }
            finally
            {
                PilotState.Unregister("gamma");
            }
        }

        private static void AssertThrows<TException>(Action action, string message)
            where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception ex)
            {
                Fail($"{message} It threw {ex.GetType().Name} instead of {typeof(TException).Name}.");
                return;
            }

            Fail($"{message} Nothing was thrown.");
        }

        private static void AssertEqual(string expected, string actual)
        {
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"Expected '{expected}' but got '{actual}'.");
        }
    }
}
