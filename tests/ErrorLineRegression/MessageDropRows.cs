using System;
using BepInEx.Logging;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Diagnostics;
using static TestRun;

namespace ErrorLineRegression
{
    // Contracted's named-message channels: a schema this build does not read, and a value it cannot use.
    internal static class MessageDropRows
    {
        private const string Channel = "Payload";
        private const int Received = 7719;
        private const int Expected = 5123;

        internal static void Run()
        {
            SchemaMismatchWarnsOncePerChannelNamingBothSchemas();
            SchemaMatchIsSilent();
            UndefinedValueIsDroppedOnceNamingTheValue();
        }

        private static void SchemaMismatchWarnsOncePerChannelNamingBothSchemas()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();

            bool accepted = ContractMessageDrops.SchemaMatches(recorder.Log, Channel, Received, Expected, 3);
            Assert(!accepted, "schema drop: a mismatched schema is refused");
            string line = recorder.Lines.Count == 1 && recorder.Lines[0].Level == LogLevel.Warning ? recorder.Lines[0].Text : null;
            Assert(line != null, "schema drop: the first mismatch writes exactly one Warning; was " + Describe(recorder));
            Assert(line != null && line.Contains(Channel) && line.Contains(Received.ToString()) && line.Contains(Expected.ToString()),
                "schema drop: the line names the channel and both schema numbers; was " + line);

            ContractMessageDrops.SchemaMatches(recorder.Log, Channel, Received, Expected, 4);
            ContractMessageDrops.SchemaMatches(recorder.Log, Channel, 9001, Expected, 5);
            Assert(recorder.Lines.Count == 1, "schema drop: the same channel writes nothing again, whoever sent it; was " + Describe(recorder));

            LogGate.ClearRound();
            ContractMessageDrops.SchemaMatches(recorder.Log, Channel, Received, Expected, 3);
            Assert(recorder.Lines.Count == 1, "schema drop: a new round does not re-arm it (once per session)");

            ContractMessageDrops.SchemaMatches(recorder.Log, "Escalation", Received, Expected, 3);
            Assert(recorder.Count(LogLevel.Warning) == 2 && recorder.Lines[1].Text.Contains("Escalation"),
                "schema drop: another channel gets its own Warning; was " + Describe(recorder));

            LogGate.ResetForTests();
            ContractMessageDrops.SchemaMatches(recorder.Log, Channel, Received, Expected, 3);
            Assert(recorder.Count(LogLevel.Warning) == 3, "schema drop: a new session writes it again");

            LogGate.ResetForTests();
        }

        private static void SchemaMatchIsSilent()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();

            bool accepted = ContractMessageDrops.SchemaMatches(recorder.Log, Channel, Expected, Expected, 3);
            Assert(accepted && recorder.Lines.Count == 0, "schema match: the message is read and nothing is logged; was " + Describe(recorder));

            bool noLogger = ContractMessageDrops.SchemaMatches(null, Channel, Received, Expected, 3);
            Assert(!noLogger, "schema drop: a missing logger still refuses the mismatched schema");

            LogGate.ResetForTests();
        }

        private static void UndefinedValueIsDroppedOnceNamingTheValue()
        {
            LogGate.ResetForTests();
            var recorder = new LogRecorder();
            const string reason = "undefined contract";

            ContractMessageDrops.Dropped(recorder.Log, Channel, reason, "client 3 sent contract value 9917");
            string line = recorder.Lines.Count == 1 && recorder.Lines[0].Level == LogLevel.Warning ? recorder.Lines[0].Text : null;
            Assert(line != null, "undefined value: one Warning; was " + Describe(recorder));
            Assert(line != null && line.Contains(Channel) && line.Contains("9917"),
                "undefined value: the line names the channel and the value; was " + line);

            ContractMessageDrops.Dropped(recorder.Log, Channel, reason, "client 4 sent contract value 9918");
            Assert(recorder.Lines.Count == 1, "undefined value: the same channel and reason writes nothing again; was " + Describe(recorder));

            ContractMessageDrops.Dropped(recorder.Log, Channel, "undefined state", "client 3 sent state value 12");
            Assert(recorder.Count(LogLevel.Warning) == 2, "undefined value: another reason gets its own Warning");

            LogGate.ResetForTests();
            ContractMessageDrops.Dropped(recorder.Log, Channel, reason, "client 3 sent contract value 9917");
            Assert(recorder.Count(LogLevel.Warning) == 3, "undefined value: a new session writes it again");

            LogGate.ResetForTests();
        }

        private static string Describe(LogRecorder recorder)
            => recorder.Lines.Count + " line(s): " + string.Join(" | ", recorder.Lines.ConvertAll(l => l.Level + " " + l.Text));
    }
}
