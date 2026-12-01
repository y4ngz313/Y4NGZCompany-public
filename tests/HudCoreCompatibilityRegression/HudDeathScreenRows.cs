using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Hud;
using Y4NGZUI;
using DeathPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.DeathScreenPath;

// The Hairline death screen: the log's text (DS1 to DS3), the timeline's every element on a recording sink (DS4) and its cost
// (DS5); the presenter over the real prefab renderer and stub canvases (DS5e, DS6 to DS15, DS17), the item capture (DS16), the
// death layer's sibling rule (DS18) and vanilla's clock text (DS19). The times are the mock's (motion_death.py); the text rules
// are the design note's section 7. Every message starts with its row id (DS1a:).
internal static class HudDeathScreenRows
{
    private const float Dim = 0.55f;
    private const float ItemAlpha = 0.85f;
    private const int Seed = 1234;
    private const string Dot = "\u00B7";
    private const string Ellipsis = "\u2026";
    private const string Closing = "  THE COMPANY THANKS YOU FOR YOUR SERVICE.";

    internal static void Run(Action<bool, string> check)
    {
        FullFeed(check);
        UndefinedCauses(check);
        EdgeText(check);
        Timeline(check);
        NoAllocation(check);
        PresenterNoAllocation(check);
        PresenterClaim(check);
        PresenterRevive(check);
        PresenterTheme(check);
        PresenterReset(check);
        PresenterOwnership(check);
        PresenterSecondDeath(check);
        PresenterTrigger(check);
        PresenterRefused(check);
        PresenterAbandoned(check);
        PresenterHostAndLayer(check);
        CaptureStaging(check);
        PresenterOwnClaim(check);
        LayerSiblingOrder(check);
        ClockText(check);
    }

    private static HudDeathItem Axle() => HudDeathItem.From("Large axle", true, 48, false, null);

    private static HudDeathItem Flashlight() => HudDeathItem.From("Flashlight", false, 15, false, null);

    private static HudDeathItem Scrap(string name, int value) => HudDeathItem.From(name, true, value, false, null);

    private static HudDeathItem[] Many(int count)
    {
        var items = new HudDeathItem[count];
        for (int i = 0; i < count; i++)
            items[i] = Scrap("Item " + (i + 1), 10 * (i + 1));
        return items;
    }

    private static HudDeathLog Settled(params HudDeathItem[] lost)
    {
        var log = new HudDeathLog();
        log.Begin("Lawson", 7, "41 Experimentation", "2:01 PM", 6, "Mauling");
        log.SettleItems(lost, lost.Length);
        return log;
    }

    private static string KeyOf(string key) => "  " + key + " " + new string('.', 17 - key.Length);

    private static int AlphaByte(float alpha)
    {
        int value = (int)(alpha * 255f + 0.5f);
        return value < 0 ? 0 : value > 255 ? 255 : value;
    }

    private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

    private static string Lines(HudDeathLog log)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < log.LineCount; i++)
            sb.Append(i).Append(':').Append(log.Key(i)).Append('|').Append(log.Value(i)).Append('\n');
        return sb.ToString();
    }

    // DS1: the full feed, line by line, then the same text through the sequence.
    private static void FullFeed(Action<bool, string> check)
    {
        var log = new HudDeathLog();
        log.Begin("Lawson", 7, "41 Experimentation", "2:01 PM", 6, "Mauling");
        check(log.LineCount == 8 && !log.Settled && log.Value(7) == string.Empty, "DS1a: Begin makes lines 0 to 7 and leaves ITEMS LOST empty until the settlement");

        log.SettleItems(new[] { Axle(), Flashlight() }, 2);
        check(log.LineCount == 14 && log.Settled, "DS1b: two lost items make 14 lines");

        HudDeathLineKind[] kinds =
        {
            HudDeathLineKind.Header, HudDeathLineKind.Rule, HudDeathLineKind.Field, HudDeathLineKind.Field, HudDeathLineKind.Field,
            HudDeathLineKind.Field, HudDeathLineKind.Field, HudDeathLineKind.Field, HudDeathLineKind.Item, HudDeathLineKind.Item,
            HudDeathLineKind.Field, HudDeathLineKind.Field, HudDeathLineKind.Rule, HudDeathLineKind.Closing
        };
        string[] keys =
        {
            "> SUIT LOG", string.Empty, KeyOf("EMPLOYEE"), KeyOf("DAYS ON THE JOB"), KeyOf("MOON"), KeyOf("TIME OF DAY"), KeyOf("CAUSE OF DEATH"),
            KeyOf("ITEMS LOST"), string.Empty, string.Empty, KeyOf("VITALS"), KeyOf("SUIT TELEMETRY"), string.Empty, string.Empty
        };
        string[] values =
        {
            string.Empty, string.Empty, "LAWSON", "7", "41-EXPERIMENTATION", "2:01 PM", "[MAULING]", "2 " + Dot + " $48", "[LARGE AXLE]  #0048",
            "[FLASHLIGHT]  #----", "0 HP " + Dot + " NO PULSE", "LOST", string.Empty, Closing
        };
        bool kindsOk = true, keysOk = true, valuesOk = true, alphaOk = true, dangerOk = true, columnOk = true;
        for (int i = 0; i < 14; i++)
        {
            kindsOk &= log.Kind(i) == kinds[i];
            keysOk &= log.Key(i) == keys[i];
            valuesOk &= log.Value(i) == values[i];
            alphaOk &= log.ValueAlpha(i) == (kinds[i] == HudDeathLineKind.Item ? ItemAlpha : 1f);
            dangerOk &= log.IsDanger(i) == (i == 6);
            columnOk &= log.ValueAtKeyColumn(i) == (i == 13);
        }

        check(kindsOk, "DS1c: the lines run header, rule, six fields, the item rows, vitals, telemetry, rule, closing");
        check(keysOk, "DS1d: every key is 'two spaces, the key, a space and dots up to 17 glyphs'; items and the closing have none");
        check(valuesOk, "DS1e: every value is the mock's text, 2 " + Dot + " $48 and both item rows included");
        check(alphaOk && dangerOk && columnOk, "DS1f: item values are at 0.85, only the cause is Danger and only the closing sits at the key column");
        check(log.CauseWord == "[MAULING]" && log.Where == "41-EXPERIMENTATION " + Dot + " 2:01 PM" && log.TagName == "[LAWSON]", "DS1g: the cause block and the tag read the same values");
        check(log.BarcodeIndex == HudBarcode.IndexFor("Lawson"), "DS1h: the barcode follows the name");

        // The flashlight's own 15 is not scrap, so the total is the axle's 48 alone (DS1e); the same text arrives on the sink.
        var rig = new Rig(Axle(), Flashlight());
        rig.At(2.0f);
        bool sinkOk = true;
        for (int i = 2; i < 14; i++)
            sinkOk &= rig.Sink.Plain(i) == values[i];
        check(sinkOk, "DS1i: at 2.0 s every decoded value on the sink is the log's text");
        check(rig.Sink.AllAlpha(rig.Sink.Line(9), AlphaByte(ItemAlpha)) && rig.Sink.AllAlpha(rig.Sink.Line(2), 255) && rig.Sink.AllAlpha(rig.Sink.Line(13), 255),
            "DS1j: a locked value is drawn at its own alpha: items 0.85, fields and the closing 1");
        check(rig.Sink.PlainText(HudDeathText.CauseWord) == "[MAULING]" && rig.Sink.PlainText(HudDeathText.Where) == "41-EXPERIMENTATION " + Dot + " 2:01 PM"
            && rig.Sink.PlainText(HudDeathText.TagName) == "[LAWSON]" && rig.Sink.PlainText(HudDeathText.Headline) == HudDeathSequence.Headline
            && rig.Sink.PlainText(HudDeathText.Sub) == HudDeathSequence.Sub, "DS1k: the five texts are written whole at 2.0 s");
        check(rig.Sink.AllAlpha(rig.Sink.Text(HudDeathText.Where), AlphaByte(Dim)) && rig.Sink.AllAlpha(rig.Sink.Text(HudDeathText.TagName), AlphaByte(ItemAlpha))
            && rig.Sink.AllAlpha(rig.Sink.Text(HudDeathText.CauseWord), 255), "DS1l: the moon and time are dim, the tag name 0.85, the cause word full");
    }

    // DS2: the cause word of an undefined, modded or defined cause.
    private static void UndefinedCauses(Action<bool, string> check)
    {
        string Word(int cause, string causeName)
        {
            var log = new HudDeathLog();
            log.Begin(null, 3, "Vow", "9:00 AM", cause, causeName);
            return log.CauseWord;
        }

        check(Word(42, null) == "[CAUSE 42]", "DS2a: cause 42 reads [CAUSE 42]");
        check(Word(-1, null) == "[CAUSE -1]", "DS2b: cause -1 reads [CAUSE -1]");
        check(Word(int.MaxValue, null) == "[CAUSE 2147483647]", "DS2c: int.MaxValue reads whole");
        check(Word(int.MinValue, null) == "[CAUSE -2147483648]", "DS2d: int.MinValue reads whole");
        check(Word(0, "Unknown") == "[UNKNOWN]", "DS2e: cause 0 reads [UNKNOWN]");
        check(Word(18, "Scratching") == "[SCRATCHING]", "DS2f: cause 18 reads [SCRATCHING]");

        var log = new HudDeathLog();
        log.Begin(null, 3, "Vow", "9:00 AM", int.MinValue, null);
        check(log.Value(6) == log.CauseWord && log.IsDanger(6) && log.Value(2) == "UNKNOWN" && log.TagName == "[UNKNOWN]", "DS2g: line 6 is the cause word in Danger and a missing name reads UNKNOWN");
    }

    // DS3: missing values, cuts, number rules, the item rows and the closing line.
    private static void EdgeText(Action<bool, string> check)
    {
        var missing = new HudDeathLog();
        missing.Begin(null, -4, null, null, 1, "Mauling");
        check(missing.Value(2) == "UNKNOWN" && missing.Value(4) == "UNKNOWN" && missing.Value(5) == "--:--" && missing.Value(3) == "0", "DS3a: a missing name and moon read UNKNOWN, a missing clock --:--, negative days 0");
        check(missing.Where == "UNKNOWN " + Dot + " --:--", "DS3b: the cause block reads the same fallbacks");
        var blank = new HudDeathLog();
        blank.Begin("", 0, " ", "", 1, "Mauling");
        check(blank.Value(2) == "UNKNOWN" && blank.Value(4) == "UNKNOWN" && blank.Value(5) == "--:--", "DS3c: an empty name, a blank moon and an empty clock read as missing");

        // The value column holds 32 glyphs.
        string Name(int length)
        {
            var log = new HudDeathLog();
            log.Begin(new string('a', length), 1, "Vow", "1:00 PM", 1, "Mauling");
            return log.Value(2);
        }

        check(Name(32) == new string('A', 32), "DS3d: a 32-glyph value fits whole");
        check(Name(33) == new string('A', 31) + Ellipsis, "DS3e: a 33-glyph value is cut to 31 and an ellipsis");
        check(Name(40) == new string('A', 31) + Ellipsis, "DS3f: a 40-character name is cut to 31 and an ellipsis");

        // The tag holds 24 glyphs with its brackets, the cause word 22, the moon 28.
        string Tag(int length)
        {
            var log = new HudDeathLog();
            log.Begin(new string('a', length), 1, "Vow", "1:00 PM", 1, "Mauling");
            return log.TagName;
        }

        check(Tag(22) == "[" + new string('A', 22) + "]", "DS3g: a 22-glyph name fits the tag whole");
        check(Tag(23) == "[" + new string('A', 21) + Ellipsis + "]" && Tag(23).Length == 24, "DS3h: a longer name is cut inside the brackets to 21 and an ellipsis");
        string Cause(string causeName)
        {
            var log = new HudDeathLog();
            log.Begin("x", 1, "Vow", "1:00 PM", 1, causeName);
            return log.CauseWord;
        }

        check(Cause(new string('c', 20)) == "[" + new string('C', 20) + "]", "DS3i: a 20-glyph cause name fits whole");
        check(Cause(new string('c', 30)) == "[" + new string('C', 19) + Ellipsis + "]" && Cause(new string('c', 30)).Length == 22, "DS3j: a long cause name is cut inside the brackets to 22 glyphs");
        var longMoon = new HudDeathLog();
        longMoon.Begin("x", 1, new string('m', 40), "2:01 PM", 1, "Mauling");
        check(longMoon.Where == new string('M', 27) + Ellipsis + " " + Dot + " 2:01 PM" && longMoon.Value(4) == new string('M', 31) + Ellipsis, "DS3k: the moon in the cause block is cut to 28 glyphs, in its log line to 31 and an ellipsis");
        var spaced = new HudDeathLog();
        spaced.Begin("x", 1, "Dine Reggio", "2:01 PM", 1, "Mauling");
        check(spaced.Value(4) == "DINE-REGGIO", "DS3l: every space of the moon becomes a dash");

        // Number rules.
        string Row(HudDeathItem item) => Settled(item).Value(8);

        check(Row(Scrap("Gold bar", -5)) == "[GOLD BAR]  #0000", "DS3m: a value of -5 reads #0000");
        check(Row(Scrap("Gold bar", 12345)) == "[GOLD BAR]  #9999", "DS3n: a value of 12345 reads #9999");
        check(Row(Scrap("Gold bar", 7)) == "[GOLD BAR]  #0007", "DS3o: leading zeros are kept");
        check(Row(Flashlight()) == "[FLASHLIGHT]  #----", "DS3p: a tool reads #----");
        check(Row(Scrap(null, 5)) == "[ITEM]  #0005" && Row(Scrap("  ", 5)) == "[ITEM]  #0005", "DS3q: a null or blank name reads [ITEM]");
        check(Settled(Scrap("a", -5), Scrap("b", 12345)).Value(7) == "2 " + Dot + " $9999", "DS3r: the total adds the same clamped numbers the rows show");
        check(Settled(Axle(), Flashlight(), HudDeathItem.From("Body", true, 300, true, "Lawson")).Value(7) == "3 " + Dot + " $48", "DS3s: the total counts every item but sums scrap that is not a tool or a body");

        // An item name keeps the row at 32 glyphs: 23 inside the brackets, else 22 and an ellipsis.
        check(Row(Scrap(new string('n', 23), 48)) == "[" + new string('N', 23) + "]  #0048", "DS3t: a 23-glyph name fits whole");
        string longRow = Row(Scrap(new string('n', 24), 48));
        check(longRow == "[" + new string('N', 22) + Ellipsis + "]  #0048" && longRow.Length == 32, "DS3u: a longer name is cut inside its brackets so the row keeps #0048");

        // Bodies.
        check(Row(HudDeathItem.From("Body", true, 300, true, "Lawson")) == "[BODY: LAWSON]  #----", "DS3v: a body reads [BODY: NAME] and #----");
        check(Row(HudDeathItem.From("Body", true, 300, true, " ")) == "[BODY]  #----", "DS3w: a body without a player reads [BODY]");
        string longBody = Row(HudDeathItem.From("Body", true, 300, true, new string('p', 30)));
        check(longBody == "[BODY: " + new string('P', 16) + Ellipsis + "]  #----" && longBody.Length == 32, "DS3x: a long body name is cut inside its brackets");

        // Row counts.
        HudDeathLog Of(int count) => Settled(Many(count));

        HudDeathLog four = Of(4);
        check(four.LineCount == 16 && four.Value(8) == "[ITEM 1]  #0010" && four.Value(11) == "[ITEM 4]  #0040" && four.Value(7) == "4 " + Dot + " $100", "DS3y: four lost items make four rows and no [+N MORE]");
        HudDeathLog five = Of(5);
        check(five.LineCount == 16 && five.Value(10) == "[ITEM 3]  #0030" && five.Value(11) == "[+2 MORE]" && five.Value(7) == "5 " + Dot + " $150", "DS3z: five lost items make three rows and [+2 MORE], the total counting all five");
        HudDeathLog six = Of(6);
        check(six.LineCount == 16 && six.Value(8) == "[ITEM 1]  #0010" && six.Value(10) == "[ITEM 3]  #0030" && six.Value(11) == "[+3 MORE]" && six.Value(7) == "6 " + Dot + " $210"
            && six.Value(12) == "0 HP " + Dot + " NO PULSE" && six.Kind(11) == HudDeathLineKind.Item && six.ValueAlpha(11) == ItemAlpha, "DS3A: six lost items make three rows and [+3 MORE] with the full count and total");
        HudDeathLog none = Settled();
        check(none.LineCount == 12 && none.Value(7) == "NONE" && none.Value(8) == "0 HP " + Dot + " NO PULSE" && none.Kind(8) == HudDeathLineKind.Field, "DS3B: no lost item reads NONE and makes 12 lines");
        var nullList = new HudDeathLog();
        nullList.Begin("x", 1, "Vow", "1:00 PM", 1, "Mauling");
        nullList.SettleItems(null, 3);
        check(nullList.LineCount == 12 && nullList.Value(7) == "NONE", "DS3C: a null list counts as no item");
        var overCount = new HudDeathLog();
        overCount.Begin("x", 1, "Vow", "1:00 PM", 1, "Mauling");
        overCount.SettleItems(new[] { Axle() }, 5);
        check(overCount.LineCount == 13 && overCount.Value(7) == "1 " + Dot + " $48", "DS3D: a count past the array reads the array");
        string before = Lines(six);
        six.SettleItems(Many(1), 1);
        check(Lines(six) == before, "DS3E: a second settlement of the same death changes nothing");
        HudDeathLog again = Settled(Axle());
        again.Begin("Lawson", 7, "41 Experimentation", "2:01 PM", 6, "Mauling");
        check(again.LineCount == 8 && !again.Settled && again.Value(7) == string.Empty, "DS3F: Begin starts a new death on the same log");

        // A name with a tag in it stays text.
        var tagged = new HudDeathLog();
        tagged.Begin("<b>X", 1, "Vow", "1:00 PM", 1, "Mauling");
        tagged.SettleItems(null, 0);
        var rig = new Rig(tagged);
        rig.At(2.0f);
        string chars = rig.Sink.Raw(rig.Sink.Line(2));
        check(rig.Sink.Plain(2) == "<B>X" && chars.Contains("<noparse><</noparse>") && !chars.Contains("<B>") && !chars.Contains("<b>"), "DS3G: a < in a name comes out escaped, never as a raw tag");

        // The closing line.
        HudDeathLog closing = Settled(Many(2));
        int last = closing.LineCount - 1;
        check(closing.Kind(last) == HudDeathLineKind.Closing && closing.Value(last) == Closing && Closing.Length > HudDeathLog.ValueCap && closing.Key(last) == string.Empty
            && closing.ValueAtKeyColumn(last) && closing.ValueAlpha(last) == 1f, "DS3H: the closing line is whole, longer than the value column, at the key column and at alpha 1");
        bool columnOnly = true;
        for (int i = 0; i < last; i++)
            columnOnly &= !closing.ValueAtKeyColumn(i);
        check(columnOnly, "DS3I: no other line starts at the key column");
        var wide = new Rig(Many(1));
        wide.At(2.0f);
        check(wide.Sink.Plain(wide.Log.LineCount - 1) == Closing, "DS3J: the closing line decodes whole");
    }

    // DS4: the timeline at step edges.
    private static void Timeline(Action<bool, string> check)
    {
        // Lines and their own steps.
        var lines = new Rig(Axle(), Flashlight());
        check(lines.Sink.Root == 0f && lines.Sink.CursorLine == 0 && lines.Sink.CursorVisible && lines.Sink.BegunCount == 0 && lines.Sink.Pattern == -1, "DS4a: Play resets the sink to the first frame");
        lines.At(0f);
        check(lines.Sink.Root == 0f && lines.Sink.BegunCount == 0, "DS4b: root alpha is 0 at 0 and nothing has begun");
        lines.At(0.05f);
        check(Near(lines.Sink.Root, 0.5f, 0.001f), "DS4c: root alpha is 0.5 at 0.05");
        lines.At(0.099f);
        check(lines.Sink.BegunCount == 0 && lines.Sink.Root < 1f, "DS4d: line 0 has not begun before 0.1");
        lines.At(0.1f);
        check(lines.Sink.Root == 1f && lines.Sink.BegunCount == 1 && lines.Sink.Begun[0] == 0 && lines.Sink.CursorLine == 1, "DS4e: at 0.1 the root is 1, line 0 begins and the cursor sits under it");
        lines.At(0.21f);
        check(lines.Sink.BegunCount == 2, "DS4f: EMPLOYEE has not begun at 0.21");
        lines.At(0.22f);
        check(lines.Sink.BegunCount == 3 && lines.Sink.Begun[2] == 2 && lines.Sink.CursorLine == 3, "DS4g: EMPLOYEE (line 2) begins at 0.22");
        check(lines.Sink.AllAlpha(lines.Sink.Line(2), AlphaByte(Dim)), "DS4h: its glyphs are unlocked at their own step 0");
        lines.At(0.26f);
        check(lines.Sink.Plain(2).Length == 6 && lines.Sink.AllAlpha(lines.Sink.Line(2), AlphaByte(Dim)), "DS4i: line 2 is still unlocked at 0.26, counting from its own start");
        lines.At(0.27f);
        List<(char Glyph, int Alpha)> step1 = lines.Sink.Glyphs(lines.Sink.Line(2));
        check(step1.Count == 6 && step1[0].Alpha == 255 && step1[1].Alpha == 255 && step1[2].Alpha == 255 && step1[3].Alpha == AlphaByte(Dim) && step1[5].Alpha == AlphaByte(Dim)
            && step1[0].Glyph == 'L' && step1[2].Glyph == 'W', "DS4j: at step 1 the first three glyphs of LAWSON have locked");
        lines.At(0.32f);
        check(lines.Sink.Plain(2) == "LAWSON" && lines.Sink.AllAlpha(lines.Sink.Line(2), 255), "DS4k: line 2 is locked at 0.32");

        // The cause block and the settlement.
        var cause = new Rig(Axle(), Flashlight());
        cause.At(0.45f);
        check(cause.Sink.TextLength(HudDeathText.CauseWord) == 0 && cause.Sink.BegunCount == 6 && !cause.Log.Settled && cause.Log.LineCount == 8, "DS4l: the cause word has not begun at 0.45");
        cause.At(0.46f);
        check(cause.Sink.TextLength(HudDeathText.CauseWord) > 0 && cause.Sink.BegunCount == 7 && cause.Sink.Begun[6] == 6, "DS4m: the cause word and the log's cause line begin together at 0.46");
        cause.At(0.5f);
        check(cause.Sink.TextLength(HudDeathText.Where) == 0, "DS4n: the moon and time have not begun at 0.5");
        cause.At(0.51f);
        check(cause.Sink.TextLength(HudDeathText.Where) > 0 && !cause.Log.Settled && cause.Sink.BegunCount == 7, "DS4o: the moon and time begin at 0.51, before the settlement");
        cause.At(0.52f);
        check(cause.Log.Settled && cause.Log.LineCount == 14 && cause.Sink.BegunCount == 8 && cause.Sink.Begun[7] == 7, "DS4p: the items settle at 0.52, before ITEMS LOST begins");
        cause.At(0.55f);
        check(cause.Sink.Plain(7).Length > 0, "DS4q: ITEMS LOST arrives with its value");
        check(!new Rig(Axle()).Seq.SettlementDue(0.519f) && new Rig(Axle()).Seq.SettlementDue(0.52f) && !cause.Seq.SettlementDue(1f), "DS4r: the settlement is due from 0.52 and only while the log is unsettled");

        // The figure, the barcode, the band, the headline and the sub.
        var band = new Rig(Axle(), Flashlight());
        int ownBarcode = HudBarcode.IndexFor("LAWSON");
        band.At(0.29f);
        check(band.Sink.Figure == 0, "DS4s: no figure row before 0.3");
        band.At(0.3f);
        check(band.Sink.Figure == 1, "DS4t: one figure row at 0.3");
        band.At(0.66f);
        check(band.Sink.Figure == 27, "DS4u: 27 figure rows at 0.66 (min(52, floor(52 * ramp) + 1))");
        band.At(0.99f);
        check(band.Sink.Pattern == -1 && band.Sink.Band == 0f && band.Sink.Figure == 52, "DS4v: at 0.99 the barcode and the band are hidden and the figure is complete");
        band.At(1.0f);
        check(band.Sink.Band == 0f && band.Sink.Pattern >= 0 && band.Sink.Pattern != ownBarcode && band.Sink.BarcodeAlpha == Dim, "DS4w: band open 0 at 1.0 and the barcode swaps at the dim alpha");
        band.At(1.05f);
        check(Near(band.Sink.Band, 0.875f, 0.001f) && band.Sink.Pattern >= 0 && band.Sink.Pattern != ownBarcode && band.Sink.BarcodeAlpha == Dim, "DS4x: at 1.05 the band is out-cubic half open and the barcode swaps at dim");
        check(band.Sink.TextLength(HudDeathText.TagName) > 0 && band.Sink.TextLength(HudDeathText.Headline) == 0, "DS4y: the tag name has begun at 1.05, the headline not");
        band.At(1.1f);
        check(band.Sink.Band == 1f, "DS4z: band open 1 at 1.1");
        band.At(1.19f);
        check(band.Sink.Pattern != ownBarcode && band.Sink.BarcodeAlpha == Dim, "DS4A: the barcode still swaps at 1.19");
        band.At(1.2f);
        check(band.Sink.Pattern == ownBarcode && band.Sink.BarcodeAlpha == 1f, "DS4B: the barcode rests on its own pattern at alpha 1 from 1.2");
        band.At(1.55f);
        List<(char Glyph, int Alpha)> head = band.Sink.Glyphs(band.Sink.Text(HudDeathText.Headline));
        int lastLetter = HudDeathSequence.Headline.Length - 2;
        check(head.Count == HudDeathSequence.Headline.Length && head[1].Alpha == 255 && head[lastLetter].Alpha == AlphaByte(Dim), "DS4C: at 1.55 the headline is not fully locked: the first letter is, the last is not");
        band.At(1.6f);
        check(band.Sink.PlainText(HudDeathText.Headline) == HudDeathSequence.Headline && band.Sink.AllAlpha(band.Sink.Text(HudDeathText.Headline), 255), "DS4D: the headline is locked at 1.6");
        check(band.Sink.TextLength(HudDeathText.Sub) > 0 && band.Sink.Glyphs(band.Sink.Text(HudDeathText.Sub))[0].Alpha == AlphaByte(Dim), "DS4E: the sub begins at 1.6, unlocked");
        band.At(1.75f);
        List<(char Glyph, int Alpha)> sub = band.Sink.Glyphs(band.Sink.Text(HudDeathText.Sub));
        check(sub[sub.Count - 1].Alpha == AlphaByte(Dim) && sub[0].Alpha == 255, "DS4F: the sub is not fully locked at 1.75");
        band.At(1.8f);
        check(band.Sink.PlainText(HudDeathText.Sub) == HudDeathSequence.Sub && band.Sink.AllAlpha(band.Sink.Text(HudDeathText.Sub), 255), "DS4G: the sub is locked at 1.8");

        // The cursor blinks once the log is done, which depends on the real line count.
        float[] done = { 0.86f, 0.98f, 1.10f };
        int[] rows = { 0, 2, 4 };
        bool cursorOk = true;
        for (int k = 0; k < rows.Length; k++)
        {
            var rig = new Rig(Many(rows[k]));
            float d = done[k];
            rig.At(d - 0.02f);
            cursorOk &= rig.Sink.CursorVisible && rig.Sink.CursorLine == rig.Log.LineCount;
            rig.At(d);
            cursorOk &= rig.Sink.CursorVisible && rig.Sink.CursorLine == rig.Log.LineCount && rig.Log.LineCount == 12 + rows[k];
            rig.At(d + 0.24f);
            cursorOk &= rig.Sink.CursorVisible;
            rig.At(d + 0.26f);
            cursorOk &= !rig.Sink.CursorVisible;
            rig.At(d + 0.49f);
            cursorOk &= !rig.Sink.CursorVisible;
            rig.At(d + 0.51f);
            cursorOk &= rig.Sink.CursorVisible;
            rig.At(d + 0.76f);
            cursorOk &= !rig.Sink.CursorVisible;
        }

        check(cursorOk, "DS4H: the cursor blinks from 0.86, 0.98 and 1.10 for 0, 2 and 4 item rows, 0.25 s on and off, under the last line");

        // The fade and the end.
        var fade = new Rig(Axle(), Flashlight());
        bool live = fade.At(2.0f);
        check(live && fade.Sink.Root == 1f, "DS4I: the screen is at full alpha at 2.0");
        fade.At(2.567f);
        check(fade.Sink.Root == 1f, "DS4J: root alpha is still 1 at 2.567");
        fade.At(2.692f);
        check(Near(fade.Sink.Root, 0.5f, 0.001f), "DS4K: root alpha is 0.5 halfway through the fade");
        check(fade.At(2.816f), "DS4L: Advance is true at 2.816");
        bool atEnd = fade.At(2.817f);
        check(!atEnd && fade.Sink.Root == 0f, "DS4M: Advance is false from 2.817 with root alpha 0");
        check(!fade.At(3.5f) && fade.Sink.Root == 0f, "DS4N: it stays false and at 0 after");
        check(!new HudDeathSequence(new RecordingSink(), Dim).Advance(0.1f), "DS4O: Advance before any Play is false");

        // One long frame lands on the state sixty frames a second reach.
        var steady = new Rig(Axle(), Flashlight());
        for (int i = 0; i <= 174; i++)
            steady.At(i / 60f);
        var jump = new Rig(Axle(), Flashlight());
        jump.At(0.2f);
        jump.At(2.9f);
        check(steady.Sink.SameAs(jump.Sink), "DS4P: Advance(0.2) then Advance(2.9) ends on the same sink state as a 60 fps run");
        bool once = true;
        for (int i = 0; i < jump.Log.LineCount; i++)
            once &= jump.Sink.LineWrites[i] <= 1 && (i == 0 || i == 1 || i == 12 || jump.Sink.LineWrites[i] == 1);
        bool textsOnce = true;
        for (int i = 0; i < 5; i++)
            textsOnce &= jump.Sink.TextWrites[i] == 2;
        check(once && textsOnce && jump.Sink.BeginCalls == 14 && jump.Sink.BarcodeCalls == 2 && jump.Sink.BandCalls == 2, "DS4Q: the long frame begins each line once and writes each value, text, the barcode and the band once, replaying no step");
        check(jump.Sink.Root == 0f && jump.Sink.Band == 1f && jump.Sink.Figure == 52, "DS4R: the long frame ends faded out with the band and figure complete");

        // A second Play restarts, also while one plays.
        var restart = new Rig(Axle(), Flashlight());
        for (int i = 0; i <= 90; i++)
            restart.At(i / 60f);
        int beginsBefore = restart.Sink.BeginCalls;
        check(restart.Sink.Root == 1f && restart.Sink.BegunCount == 14 && restart.Sink.Band == 1f, "DS4S: at 1.5 the first death has begun every line and opened the band");
        restart.Restart("Lawson", "41 Experimentation", "2:01 PM", Axle(), Flashlight());
        check(restart.Sink.Root == 0f && restart.Sink.Figure == 0 && restart.Sink.Band == 0f && restart.Sink.Pattern == -1 && restart.Sink.BegunCount == 0 && restart.Sink.HideCalls == 2
            && restart.Sink.CursorLine == 0 && restart.Sink.CursorVisible && restart.Sink.TextLength(HudDeathText.Headline) == 0 && restart.Sink.TextLength(HudDeathText.CauseWord) == 0,
            "DS4T: a second Play resets root alpha, figure, band, barcode, lines, texts and cursor");
        restart.At(0f);
        check(restart.Sink.Root == 0f && restart.Sink.BegunCount == 0, "DS4U: the second death has root alpha 0 at its t = 0");
        restart.At(0.1f);
        check(restart.Sink.Root == 1f && restart.Sink.BegunCount == 1 && restart.Sink.BeginCalls == beginsBefore + 1, "DS4V: it begins line 0 again at its own 0.1");
        restart.At(0.52f);
        check(restart.Log.Settled && restart.Sink.BegunCount == 8, "DS4W: its items settle at its own 0.52");
        restart.Restart("Lawson", "41 Experimentation", "2:01 PM", Axle(), Flashlight());
        for (int i = 0; i <= 174; i++)
            restart.At(i / 60f);
        check(steady.Sink.SameAs(restart.Sink), "DS4X: the second death ends where an undisturbed one does");
    }

    // DS5: after a warm death, a second death of the longest texts allocates nothing in Advance and, between 1.8 and the fade, writes only the cursor.
    private static void NoAllocation(Action<bool, string> check)
    {
        var rig = new Rig(Axle());
        for (int i = 0; i <= 175; i++)
            rig.At(i / 60f);

        string name = new string('w', 40);
        string moon = new string('m', 40);
        string clock = new string('9', 40);
        HudDeathItem[] lost =
        {
            Scrap(new string('a', 30), 9999), Scrap(new string('b', 30), 9999), Scrap(new string('c', 30), 9999), Scrap(new string('d', 30), 9999),
            Scrap(new string('e', 30), 9999), Scrap(new string('f', 30), 9999)
        };
        rig.Restart(name, moon, clock, lost);

        long allocated = 0;
        int quietFrom = -1, quietTo = -1;
        int cursorBefore = 0, cursorAfter = 0;
        for (int i = 0; i <= 175; i++)
        {
            float t = i / 60f;
            if (rig.Seq.SettlementDue(t))
                rig.Log.SettleItems(rig.Items, rig.Items.Length);

            long before = GC.GetAllocatedBytesForCurrentThread();
            rig.Seq.Advance(t);
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;

            if (i == 108)
            {
                quietFrom = rig.Sink.NonCursorCalls;
                cursorBefore = rig.Sink.CursorCalls;
            }
            else if (i == 154)
            {
                quietTo = rig.Sink.NonCursorCalls;
                cursorAfter = rig.Sink.CursorCalls;
            }
        }

        check(allocated == 0, $"DS5a: the 176 Advance calls of a second death of the longest texts allocate 0 bytes (allocated {allocated})");
        check(rig.Log.LineCount == 16 && rig.Sink.Plain(rig.Log.LineCount - 1) == Closing && rig.Sink.PlainText(HudDeathText.Where) == new string('M', 27) + Ellipsis + " " + Dot + " " + new string('9', 31) + Ellipsis,
            "DS5b: that death reached its final text, so the run measured the whole sequence");
        check(quietFrom >= 0 && quietFrom == quietTo, "DS5c: after 1.8 and until the fade the sink gets no write but the cursor's");
        check(cursorAfter > cursorBefore, "DS5d: the cursor blinks in that span");
    }

    // The output as (glyph, alpha byte) pairs; null when a < starts neither an alpha tag nor an escaped <.
    private static List<(char Glyph, int Alpha)> Parse(char[] chars, int length)
    {
        var glyphs = new List<(char, int)>();
        string text = new string(chars, 0, length);
        int alpha = -1;
        for (int i = 0; i < text.Length;)
        {
            if (string.CompareOrdinal(text, i, "<alpha=#", 0, 8) == 0 && i + 11 <= text.Length && text[i + 10] == '>')
            {
                alpha = Convert.ToInt32(text.Substring(i + 8, 2), 16);
                i += 11;
            }
            else if (string.CompareOrdinal(text, i, "<noparse><</noparse>", 0, 20) == 0)
            {
                glyphs.Add(('<', alpha));
                i += 20;
            }
            else if (text[i] == '<' || alpha < 0)
            {
                return null;
            }
            else
            {
                glyphs.Add((text[i], alpha));
                i++;
            }
        }

        return glyphs;
    }

    // A log, a sequence over it and the sink it writes to, on a settable clock: the settlement runs before each Advance as the presenter does.
    private sealed class Rig
    {
        internal readonly RecordingSink Sink = new RecordingSink();
        internal readonly HudDeathSequence Seq;
        internal readonly HudDeathLog Log = new HudDeathLog();
        internal HudDeathItem[] Items;

        internal Rig(params HudDeathItem[] lost)
        {
            Seq = new HudDeathSequence(Sink, Dim);
            Restart("Lawson", "41 Experimentation", "2:01 PM", lost);
        }

        internal Rig(HudDeathLog custom)
        {
            Log = custom;
            Items = Array.Empty<HudDeathItem>();
            Seq = new HudDeathSequence(Sink, Dim);
            Seq.Play(Log, Seed);
        }

        internal void Restart(string name, string moon, string clock, params HudDeathItem[] lost)
        {
            Items = lost;
            Log.Begin(name, 7, moon, clock, 6, "Mauling");
            Seq.Play(Log, Seed);
        }

        internal bool At(float seconds)
        {
            if (Seq.SettlementDue(seconds))
                Log.SettleItems(Items, Items.Length);
            return Seq.Advance(seconds);
        }
    }

    // Keeps the last value per element and counts every call, without allocating while it records.
    private sealed class RecordingSink : IHudDeathSink
    {
        private const int Capacity = 4096;
        private readonly char[][] _line = new char[HudDeathLog.MaxLines][];
        private readonly int[] _lineLength = new int[HudDeathLog.MaxLines];
        private readonly char[][] _text = new char[5][];
        private readonly int[] _textLength = new int[5];

        internal float Root = -1f, Band = -1f, BarcodeAlpha = -1f;
        internal int Figure = -1, Pattern = -99, CursorLine = -1;
        internal bool CursorVisible;
        internal int RootCalls, FigureCalls, BandCalls, BeginCalls, HideCalls, LineCalls, TextCalls, BarcodeCalls, CursorCalls;
        internal int BegunCount;
        internal readonly int[] Begun = new int[HudDeathLog.MaxLines * 4];
        internal readonly int[] LineWrites = new int[HudDeathLog.MaxLines];
        internal readonly int[] TextWrites = new int[5];

        internal RecordingSink()
        {
            for (int i = 0; i < _line.Length; i++)
                _line[i] = new char[Capacity];
            for (int i = 0; i < _text.Length; i++)
                _text[i] = new char[Capacity];
        }

        internal int NonCursorCalls => RootCalls + FigureCalls + BandCalls + BeginCalls + HideCalls + LineCalls + TextCalls + BarcodeCalls;

        internal (char[] Chars, int Length) Line(int line) => (_line[line], _lineLength[line]);

        internal (char[] Chars, int Length) Text(HudDeathText slot) => (_text[(int)slot], _textLength[(int)slot]);

        internal int TextLength(HudDeathText slot) => _textLength[(int)slot];

        internal string Raw((char[] Chars, int Length) text) => new string(text.Chars, 0, text.Length);

        internal List<(char Glyph, int Alpha)> Glyphs((char[] Chars, int Length) text) => Parse(text.Chars, text.Length);

        internal string Plain((char[] Chars, int Length) text)
        {
            List<(char Glyph, int Alpha)> glyphs = Glyphs(text);
            var sb = new StringBuilder(glyphs.Count);
            foreach ((char glyph, int _) in glyphs)
                sb.Append(glyph);
            return sb.ToString();
        }

        internal string Plain(int line) => Plain(Line(line));

        internal string PlainText(HudDeathText slot) => Plain(Text(slot));

        internal bool AllAlpha((char[] Chars, int Length) text, int alpha)
        {
            List<(char Glyph, int Alpha)> glyphs = Glyphs(text);
            if (glyphs.Count == 0)
                return false;
            foreach ((char _, int a) in glyphs)
            {
                if (a != alpha)
                    return false;
            }

            return true;
        }

        internal bool SameAs(RecordingSink other)
        {
            if (Root != other.Root || Figure != other.Figure || Band != other.Band || BegunCount != other.BegunCount || Pattern != other.Pattern
                || BarcodeAlpha != other.BarcodeAlpha || CursorLine != other.CursorLine || CursorVisible != other.CursorVisible)
                return false;
            for (int i = 0; i < _line.Length; i++)
            {
                if (Raw(Line(i)) != other.Raw(other.Line(i)))
                    return false;
            }

            for (int i = 0; i < _text.Length; i++)
            {
                if (Raw(Text((HudDeathText)i)) != other.Raw(other.Text((HudDeathText)i)))
                    return false;
            }

            return true;
        }

        public void SetRootAlpha(float alpha)
        {
            RootCalls++;
            Root = alpha;
        }

        public void SetFigureRows(int rows)
        {
            FigureCalls++;
            Figure = rows;
        }

        public void SetBandOpen(float open)
        {
            BandCalls++;
            Band = open;
        }

        public void BeginLine(int line)
        {
            BeginCalls++;
            Begun[BegunCount++] = line;
        }

        public void HideLines()
        {
            HideCalls++;
            BegunCount = 0;
            Array.Clear(_lineLength, 0, _lineLength.Length);
            Array.Clear(LineWrites, 0, LineWrites.Length);
        }

        public void WriteLine(int line, HudDecodeLine value)
        {
            LineCalls++;
            LineWrites[line]++;
            Array.Copy(value.Chars, _line[line], value.Length);
            _lineLength[line] = value.Length;
        }

        public void WriteText(HudDeathText slot, HudDecodeLine text)
        {
            TextCalls++;
            TextWrites[(int)slot]++;
            Array.Copy(text.Chars, _text[(int)slot], text.Length);
            _textLength[(int)slot] = text.Length;
        }

        public void SetBarcode(int pattern, float alpha)
        {
            BarcodeCalls++;
            Pattern = pattern;
            BarcodeAlpha = alpha;
        }

        public void SetCursor(int line, bool visible)
        {
            CursorCalls++;
            CursorLine = line;
            CursorVisible = visible;
        }
    }

    // ---------------------------------------------------------------- The Unity-bound half

    private const float StockAlpha = 0.4f;
    private const float Pitch = 24f;
    private const float RuleOffset = -12f;
    private const float CursorX = 40f;
    private const float PromptX = 10f;
    private const float ValueX = 300f;
    private const float FigureHeight = 624f;
    private const float ScanY = -627f;
    private const float LayerWidth = 2560f;
    private const string Placeholder = "PLACEHOLDER";
    // Vanilla's CauseOfDeath.Abandoned: left behind when the ship takes off.
    private const int Abandoned = 10;
    private static readonly Color Danger = new Color(1f, 0.25f, 0.2f, 1f);
    private static readonly Func<object, bool> NeverHeld = _ => false;

    private static void PresenterNoAllocation(Action<bool, string> check)
    {
        var renderer = new StubDeathRenderer();
        using (var rig = new DeathRig(renderer))
        {
            rig.Die(0f);
            rig.Presenter.Tick(0.01f, true, rig.Host, NeverHeld);
            long allocated = 0;
            for (int i = 1; i <= 160; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                rig.Presenter.Tick(i / 60f, true, rig.Host, NeverHeld);
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            StubDeathView view = renderer.Last;
            check(allocated == 0 && rig.Presenter.Playing && view != null && view.Advances == 161,
                $"DS5e: 160 presenter ticks over a playing stub view allocate 0 bytes and each advances it (allocated {allocated}, advances {view?.Advances})");
        }
    }

    private static void PresenterClaim(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(10f);
            GameObject instance = rig.Instance;
            check(rig.Presenter.Playing && instance != null && rig.Claimed && rig.Source.Rents == 1
                && ReferenceEquals(rig.Presenter.BoundRoot, rig.StockRoot),
                "DS6a: Died binds the slot on vanilla's death screen node, instances the prefab and claims GameOverText (alpha 0, held)");

            bool cleared = true;
            for (int i = 0; i < DeathPath.LineCount; i++)
                cleared &= !Node(instance, DeathPath.Line(i)).activeSelf && ValueText(instance, i) == string.Empty;
            check(cleared && Root(instance).alpha == 0f && Get<TextMeshProUGUI>(instance, DeathPath.Prompt).enabled
                && Get<TextMeshProUGUI>(instance, DeathPath.Cursor).enabled && Position(instance, DeathPath.Cursor) == (CursorX, 0f)
                && Size(instance, DeathPath.Band).x == 0f && Size(instance, DeathPath.Figure).y == 0f
                && !Get<Image>(instance, DeathPath.ScanLine).enabled && !Get<Image>(instance, DeathPath.TagBarcode).enabled,
                "DS6b: at t = 0 every line is hidden with its authored placeholder cleared, the root is at alpha 0, the prompt and cursor show, and band, figure, scan line and barcode are off");

            rig.Run(10f, 10.65f);
            float figure = Size(instance, DeathPath.Figure).y;
            int rows = (int)(figure / 12f);
            check(rows > 0 && rows < HudDeathSequence.FigureRows && rows * 12f == figure && Get<Image>(instance, DeathPath.ScanLine).enabled
                && Position(instance, DeathPath.ScanLine).Y == ScanY + FigureHeight - figure
                && !Get<TextMeshProUGUI>(instance, DeathPath.Prompt).enabled && Node(instance, DeathPath.Line(0)).activeSelf
                && Node(instance, DeathPath.Rule(0)).activeSelf && Position(instance, DeathPath.Rule(0)).Y == -Pitch + RuleOffset,
                $"DS6c: at 0.65 s the figure shows whole 12-unit rows ({figure}) with the scan line on its edge; the prompt is gone, line 0 shows and rule 0 sits on line 1");

            rig.Run(10.65f, 11.2f);
            Image barcode = Get<Image>(instance, DeathPath.TagBarcode);
            bool libraryPattern = false;
            for (int i = 0; i < DeathPath.BarcodeCount; i++)
                libraryPattern |= ReferenceEquals(barcode.sprite, Get<Image>(instance, DeathPath.BarcodeSprite(i)).sprite);
            check(Root(instance).alpha == 1f && Size(instance, DeathPath.Band).x == LayerWidth && Size(instance, DeathPath.Figure).y == FigureHeight
                && !Get<Image>(instance, DeathPath.ScanLine).enabled && barcode.enabled && barcode.sprite != null && libraryPattern && barcode.color.a == 1f,
                "DS6d: at 1.2 s the root is at 1, the band spans the death layer's width, the figure is whole with the scan line off, and the barcode shows a library pattern at full alpha");

            rig.Run(11.2f, 12f);
            bool colours = true, columns = true, named = false, closing = false;
            int dangers = 0;
            for (int i = 0; i < rig.Log.LineCount; i++)
            {
                TextMeshProUGUI value = Get<TextMeshProUGUI>(instance, DeathPath.Line(i) + "/" + DeathPath.Value);
                colours &= Same(value.color, rig.Log.IsDanger(i) ? Danger : Color.white);
                columns &= value.rectTransform.anchoredPosition.x == (rig.Log.ValueAtKeyColumn(i) ? 0f : ValueX);
                string plain = PlainOf(value.text);
                named |= plain.IndexOf("Lawson", StringComparison.OrdinalIgnoreCase) >= 0;
                closing |= plain == Closing;
                if (rig.Log.IsDanger(i))
                    dangers++;
            }
            check(colours && columns && dangers == 1,
                "DS6e: at 2.0 s the cause line's value alone wears the cause word's authored Danger, and only the closing line's value starts at the key column");
            check(named && closing && rig.Asked.Count == 1,
                "DS6f: the name and the closing line printed whole; the settlement asked about the captured item once");
            (float X, float Y) cursor = Position(instance, DeathPath.Cursor);
            int row = (int)Math.Round(-cursor.Y / Pitch);
            check(cursor.X == PromptX && row >= 1 && row <= rig.Log.LineCount && cursor.Y == -row * Pitch,
                $"DS6g: the cursor sits at the prompt's column on a whole row after the printed lines, got ({cursor.X}, {cursor.Y})");

            rig.Run(12f, 12.9f);
            check(rig.Presenter.Playing && rig.Claimed && rig.Instance == instance && Root(instance).alpha == 0f,
                "DS6h: past the fade (2.817 s) with vanilla's text still enabled, the screen keeps its claim at alpha 0");
            rig.StockText.enabled = false;
            rig.Tick(12.95f);
            check(!rig.Presenter.Playing && rig.Restored && instance == null && rig.Prefabs.childCount == 0
                && rig.Source.Leases[0].Disposals == 1 && rig.Presenter.BoundRoot == null && rig.Capture.HeldReferences == 0,
                "DS6i: with vanilla's text off it releases in that tick: alpha back to 0.4, instance destroyed, lease returned, slot unbound, items dropped");
        }

        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            rig.Run(0f, 4.2f);
            bool held = rig.Presenter.Playing && rig.Claimed;
            rig.Tick(4.25f);
            bool released = !rig.Presenter.Playing && rig.Restored;
            rig.Run(4.25f, 5f);
            check(held && released && rig.Source.Rents == 1 && rig.Prefabs.childCount == 0,
                "DS6j: with vanilla's text enabled throughout (all dead, no spectate view) it holds until 4.25 s and releases there; later dead ticks rebind nothing");
        }

        using (var rig = new DeathRig())
        {
            HudSuppressionRegistry.Suppress(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            rig.Die(0f);
            bool playing = rig.Presenter.Playing && HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.PrefabTheme);
            rig.Tick(4.25f);
            bool stillHidden = !rig.Presenter.Playing && rig.StockGroup.alpha == 0f
                && HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.MonitorTakeover)
                && !HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.PrefabTheme);
            HudSuppressionRegistry.Release(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            check(playing && stillHidden && rig.Restored,
                "DS6k: a second claimant on the same group keeps it hidden after our release; its own release restores 0.4");
        }
    }

    private static void PresenterRevive(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            GameObject instance = rig.Instance;
            rig.Run(0f, 0.3f);
            rig.Tick(0.35f, false);
            bool stopped = !rig.Presenter.Playing && rig.Restored && instance == null && rig.Presenter.BoundRoot == null;
            rig.Run(0.35f, 1f);
            check(stopped && rig.Asked.Count == 0 && rig.Capture.ActiveCount == 0 && rig.Capture.HeldReferences == 0 && rig.Source.Rents == 1,
                "DS7: a tick with the player alive again stops in that call with GameOverText restored; the pending settlement never runs and nothing rebinds");
        }
    }

    private static void PresenterTheme(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            GameObject instance = rig.Instance;
            rig.Run(0f, 0.3f);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            bool stopped = !rig.Presenter.Playing && rig.Restored && instance == null;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            rig.Run(0.3f, 1f);
            check(stopped && !rig.Presenter.Playing && rig.Source.Rents == 1 && rig.Prefabs.childCount == 0 && rig.Restored,
                "DS8: a switch to Vanilla mid-play stops in its own call with GameOverText restored; back on Hairline while still dead, nothing replays");
        }
    }

    private static void PresenterReset(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            GameObject instance = rig.Instance;
            rig.Run(0f, 0.3f);
            int generation = rig.Capture.Generation;
            rig.Presenter.Stop();
            check(!rig.Presenter.Playing && rig.Restored && instance == null && rig.Capture.ActiveCount == 0 && rig.Capture.StagedCount == 0
                && rig.Capture.HeldReferences == 0 && rig.Capture.Generation != generation,
                "DS9: the session reset (the driver's Reset is the presenter's Stop) mid-play stops, restores GameOverText and clears the capture");
        }
    }

    private static void PresenterOwnership(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            GameObject instance = rig.Instance;
            rig.Run(0f, 0.3f);
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.DeathScreen ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            bool lost = !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeathScreen);
            rig.Tick(0.35f);
            check(lost && !rig.Presenter.Playing && rig.Restored && instance == null,
                "DS10: ownership lost mid-play: the next tick stops and restores GameOverText");
        }
    }

    private static void PresenterSecondDeath(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f, "First", items: 2);
            GameObject firstInstance = rig.Instance;
            rig.Run(0f, 0.3f);
            object[] second = rig.Die(0.4f, "Second");
            GameObject secondInstance = rig.Instance;
            rig.Tick(0.45f);
            float early = Root(secondInstance).alpha;
            rig.Run(0.45f, 2.4f);
            check(firstInstance == null && secondInstance != null && rig.Prefabs.childCount == 1 && rig.Source.Rents == 2 && rig.Claimed
                && rig.Presenter.Playing, "DS11a: a second Died while playing leaves one instance, claimed");
            check(early < 1f, $"DS11b: the second death's clock restarts at 0 (root alpha {early} at 0.05 s, not the first death's 1)");
            check(rig.Asked.Count == 1 && ReferenceEquals(rig.Asked[0], second[0]),
                "DS11c: only the second death's item is settled; the first death's settlement never runs");
            check(AnyValue(secondInstance, "Second") && !AnyValue(secondInstance, "First"), "DS11d: the second death's log shows");
        }
    }

    private static void PresenterTrigger(Action<bool, string> check)
    {
        check(!DeathScreenTrigger.Arms(false, true, false) && !DeathScreenTrigger.Arms(true, false, false)
            && !DeathScreenTrigger.Arms(true, true, true) && DeathScreenTrigger.Arms(true, true, false),
            "DS12a: KillPlayer arms only for the local player, on its owner, while it is alive");
        check(!DeathScreenTrigger.Plays(true, false) && !DeathScreenTrigger.Plays(false, true) && DeathScreenTrigger.Plays(true, true),
            "DS12b: only an armed call whose player is dead after it plays");

        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            GameObject instance = rig.Instance;
            rig.Run(0f, 1f);
            int generation = rig.Capture.Generation;
            string tag = rig.Log.TagName;
            Kill(rig, false, false, false, true, 1f);
            Kill(rig, true, true, false, false, 1f);
            rig.Tick(1.2f);
            check(rig.Instance == instance && rig.Source.Rents == 1 && rig.Capture.Generation == generation && rig.Capture.StagedCount == 0
                && rig.Log.TagName == tag && Size(instance, DeathPath.Band).x == LayerWidth,
                "DS12c: while a local screen plays, a non-local kill and a refused local kill change nothing: same instance, same clock (band open at 1.2 s), same log, staging empty");
        }

        using (var rig = new DeathRig())
        {
            rig.Run(0f, 1f);
            check(!rig.Presenter.Playing && rig.Source.Rents == 0 && rig.Presenter.BoundRoot == null && rig.Instance == null,
                "DS12d: dead ticks with no Died of this peer (a late joiner, a spectated death) bind nothing");
        }
    }

    private static void PresenterRefused(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            rig.Die(0f);
            rig.Run(0f, 0.5f);
            check(Untouched(rig) && rig.Warnings.Count == 0, "DS13a: under Vanilla, Died binds nothing and GameOverText keeps its alpha");
        }

        using (var rig = new DeathRig())
        {
            HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive));
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            rig.Die(0f);
            rig.Run(0f, 0.5f);
            check(Untouched(rig) && rig.Warnings.Count == 0, "DS13b: under Immersive, which draws no death screen, Died binds nothing");
        }

        using (var rig = new DeathRig(available: false))
        {
            rig.Die(0f);
            rig.Run(0f, 0.5f);
            check(Untouched(rig), "DS13c: under an unavailable Hairline (the LCVR rule), Died binds nothing");
        }

        using (var rig = new DeathRig(stockText: false))
        {
            rig.Die(0f);
            bool refused = !rig.Presenter.Playing && rig.Presenter.BoundRoot == null && rig.Source.Rents == 1
                && rig.Source.Leases[0].Disposals == 1 && rig.Prefabs.childCount == 0 && rig.Warnings.Count == 1;
            rig.Run(0f, 0.5f);
            check(refused && rig.Source.Rents == 1 && rig.Prefabs.childCount == 0,
                "DS13d: a bind with no claim (GameOverText missing) does not start: unbound at once with one warning, nothing drawn");
        }
    }

    private static void PresenterAbandoned(Action<bool, string> check)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f, cause: Abandoned, causeName: "Abandoned", items: 0);
            GameObject instance = rig.Instance;
            rig.Run(0f, 1.2f);
            bool shows = rig.Presenter.Playing && Root(instance).alpha == 1f && Size(instance, DeathPath.Band).x == LayerWidth;
            rig.Run(1.2f, 2.9f);
            bool faded = rig.Presenter.Playing && rig.Claimed && Root(instance).alpha == 0f;
            rig.StockText.enabled = false;
            rig.Tick(2.95f);
            check(shows && faded && !rig.Presenter.Playing && rig.Restored && rig.Asked.Count == 0,
                "DS14a: an Abandoned death with nothing held plays to the normal end, then releases as any other");
        }

        using (var rig = new DeathRig())
        {
            rig.Tick(5f, false);
            rig.Tick(5.1f);
            check(Untouched(rig) && rig.Warnings.Count == 0, "DS14b: a round-end revive on an idle presenter does nothing");
        }
    }

    private static void PresenterHostAndLayer(Action<bool, string> check)
    {
        check(StopsOn(rig => UnityEngine.Object.DestroyImmediate(rig.Layer.gameObject), null),
            "DS15a: the death layer destroyed mid-play: the next tick stops and releases the claim");
        check(StopsOn(rig => UnityEngine.Object.DestroyImmediate(rig.Instance), null),
            "DS15b: the instance root destroyed mid-play: the next tick stops and releases the claim");
        check(StopsOn(rig => UnityEngine.Object.DestroyImmediate(rig.Host), null),
            "DS15c: the HUD host destroyed mid-play: the next tick stops and releases the claim");
        check(StopsOn(null, rig => rig.Presenter.Tick(0.35f, true, new GameObject("Y4NGZ_GameplayHudHost"), rig.StillHeld)),
            "DS15d: a replaced HUD host mid-play: the next tick stops and releases the claim");
    }

    // Plays to 0.3 s, breaks something, then ticks once: true when the claim held until that tick and the tick released it.
    private static bool StopsOn(Action<DeathRig> breakIt, Action<DeathRig> tick)
    {
        using (var rig = new DeathRig())
        {
            rig.Die(0f);
            rig.Run(0f, 0.3f);
            bool playing = rig.Presenter.Playing;
            breakIt?.Invoke(rig);
            bool held = rig.Claimed;
            if (tick != null)
                tick(rig);
            else
                rig.Tick(0.35f);
            return playing && held && !rig.Presenter.Playing && rig.Restored && rig.Presenter.BoundRoot == null
                && rig.Capture.HeldReferences == 0;
        }
    }

    private static void CaptureStaging(Action<bool, string> check)
    {
        var capture = new DeathScreenCapture();
        capture.BeginStage(6, 5);
        capture.Stage(new object(), Axle());
        capture.Stage(new object(), Flashlight());
        capture.Confirm();
        int generation = capture.Generation;

        capture.BeginStage(7, 5);
        for (int i = 0; i < 3; i++)
            capture.Stage(new object(), Axle());
        bool staged = capture.StagedCount == 3 && capture.HeldReferences == 5;
        capture.Unconfirmed();
        check(staged && capture.StagedCount == 0 && capture.HeldReferences == 2 && capture.ActiveCount == 2 && capture.ActiveCause == 6
            && capture.Generation == generation,
            "DS16a: an armed but refused death drops its staging at once (references nulled, count 0) and leaves the confirmed death as it was");

        capture.BeginStage(8, 5);
        for (int i = 0; i < 5; i++)
            capture.Stage(new object(), Axle());
        capture.BeginStage(8, 5);
        capture.Stage(new object(), Axle());
        bool restaged = capture.StagedCount == 1 && capture.HeldReferences == 3;
        capture.Confirm();
        check(restaged && capture.ActiveCount == 1 && capture.ActiveCause == 8 && capture.HeldReferences == 1 && capture.Generation == generation + 1,
            "DS16b: a shorter inventory over a longer one leaves no stale tail, staged or after the swap (the older death's references go with it)");

        capture.BeginStage(9, 7);
        for (int i = 0; i < 7; i++)
            capture.Stage(new object(), Axle());
        capture.Confirm();
        check(capture.ActiveCount == 7 && capture.HeldReferences == 7, "DS16c: a mod's extra slots grow the arrays and every item is kept");

        var log = new HudDeathLog();
        log.Begin("Lawson", 7, "41 Experimentation", "2:01 PM", 6, "Mauling");
        object kept = new object();
        capture.BeginStage(6, 5);
        capture.Stage(new object(), Axle());
        capture.Stage(kept, Flashlight());
        capture.Confirm();
        capture.Settle(reference => ReferenceEquals(reference, kept), log);
        bool counted = false;
        for (int i = 0; i < log.LineCount; i++)
            counted |= log.Value(i) == "1 " + Dot + " $48";
        check(log.Settled && counted && capture.ActiveCount == 0 && capture.HeldReferences == 0,
            "DS16d: the settlement hands the log only the items the player no longer holds (1 · $48) and drops every reference");

        int before = capture.Generation;
        capture.BeginStage(6, 5);
        capture.Stage(new object(), Axle());
        capture.Clear();
        check(capture.HeldReferences == 0 && capture.StagedCount == 0 && capture.Generation != before,
            "DS16e: a stop clears the staging and the active death and moves the generation");
    }

    private static void PresenterOwnClaim(Action<bool, string> check)
    {
        var renderer = new StubDeathRenderer { Claimed = false };
        using (var rig = new DeathRig(renderer))
        {
            HudSuppressionRegistry.Suppress(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            rig.Die(0f);
            StubDeathView view = renderer.Last;
            bool refused = view != null && view.Plays == 0 && view.Disposals == 1 && !rig.Presenter.Playing && rig.Presenter.BoundRoot == null
                && rig.Warnings.Count == 1 && HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            HudSuppressionRegistry.Release(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            check(refused, "DS17a: a view without its own claim does not start while another holder hides GameOverText: unbound at once, one warning");
        }

        using (var rig = new DeathRig())
        {
            HudSuppressionRegistry.Suppress(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            GameObject decoy = Child(rig.Canvas, "DeathScreen");
            rig.Capture.BeginStage(6, 5);
            rig.Capture.Confirm();
            rig.Log.Begin("Lawson", 7, "41 Experimentation", "2:01 PM", 6, "Mauling");
            rig.Presenter.Died(rig.Log, 0f, decoy.transform, rig.Layer, rig.Host);
            rig.Run(0f, 0.5f);
            bool refused = !rig.Presenter.Playing && rig.Presenter.BoundRoot == null && rig.Source.Rents == 1
                && rig.Source.Leases[0].Disposals == 1 && rig.Prefabs.childCount == 0 && rig.StockGroup.alpha == 0f
                && HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.MonitorTakeover)
                && !HudSuppressionRegistry.IsHeldBy(rig.StockGroup, HudSuppressionHolders.PrefabTheme);
            HudSuppressionRegistry.Release(rig.StockGroup, HudSuppressionHolders.MonitorTakeover);
            check(refused,
                "DS17b: the real renderer bound on a node without GameOverText while another holder hides vanilla's: no claim of its own, so it does not start, unbinds at once and leaves the other hide alone");
        }
    }

    private static void LayerSiblingOrder(Action<bool, string> check)
    {
        Transform canvas = new GameObject("Canvas").transform;
        Transform root = Child(canvas, "Root").transform;
        Child(canvas, "Card");
        Transform loading = Child(canvas, "Loading").transform;
        Child(canvas, "Glass");
        Transform death = Child(canvas, "Death").transform;
        Transform menu = Child(canvas, "QuickMenu").transform;

        CanvasSiblingOrder.PlaceBelow(death, loading);
        check(Order(canvas) == "Root|Card|Death|Loading|Glass|QuickMenu",
            $"DS18a: from above the Loading layer, the death layer goes immediately below it, got {Order(canvas)}");
        int writes = death.SiblingIndexWrites;
        CanvasSiblingOrder.PlaceBelow(death, loading);
        check(death.SiblingIndexWrites == writes && Order(canvas) == "Root|Card|Death|Loading|Glass|QuickMenu",
            "DS18b: already immediately below Loading, it is not moved");

        loading.SetAsLastSibling();
        CanvasSiblingOrder.PlaceBelow(death, loading);
        check(Order(canvas) == "Root|Card|Glass|QuickMenu|Death|Loading",
            $"DS18c: from below a raised Loading layer, it goes immediately below it, got {Order(canvas)}");

        CanvasSiblingOrder.PlaceBelow(death, menu);
        writes = death.SiblingIndexWrites;
        CanvasSiblingOrder.PlaceBelow(death, menu);
        check(Order(canvas) == "Root|Card|Glass|Death|QuickMenu|Loading" && death.SiblingIndexWrites == writes,
            $"DS18d: while paused it goes immediately below the pause menu, from above, and then stays, got {Order(canvas)}");

        death.SetAsFirstSibling();
        CanvasSiblingOrder.PlaceAbove(death, root);
        string fromBelow = Order(canvas);
        CanvasSiblingOrder.PlaceAbove(death, menu);
        CanvasSiblingOrder.PlaceAbove(death, root);
        writes = death.SiblingIndexWrites;
        CanvasSiblingOrder.PlaceAbove(death, root);
        check(fromBelow == "Root|Death|Card|Glass|QuickMenu|Loading" && Order(canvas) == fromBelow && death.SiblingIndexWrites == writes,
            $"DS18e: paused before the menu's node resolves, it goes immediately above the HUD container's node from below and from above, and then stays, got {fromBelow}");

        death.SetAsFirstSibling();
        CanvasSiblingOrder.PlaceLast(death);
        writes = death.SiblingIndexWrites;
        CanvasSiblingOrder.PlaceLast(death);
        check(Order(canvas) == "Root|Card|Glass|QuickMenu|Loading|Death" && death.SiblingIndexWrites == writes,
            $"DS18f: after a pause, from below the root, it goes last and then stays, got {Order(canvas)}");
    }

    private static void ClockText(Action<bool, string> check)
    {
        const float Hours = 18f;
        string start = HudDeathLog.FormatClock(0f, Hours);
        string afternoon = HudDeathLog.FormatClock(Minutes(8 * 60 + 1, Hours), Hours);
        string morning = HudDeathLog.FormatClock(Minutes(3 * 60 + 5, Hours), Hours);
        string ten = HudDeathLog.FormatClock(Minutes(4 * 60, Hours), Hours);
        string noon = HudDeathLog.FormatClock(Minutes(6 * 60 + 30, Hours), Hours);
        string midnight = HudDeathLog.FormatClock(1f, Hours);
        string past = HudDeathLog.FormatClock(1.25f, Hours);
        check(start == "6:00 AM", $"DS19a: the day's start reads 6:00 AM, got '{start}'");
        check(afternoon == "2:01 PM" && morning == "9:05 AM" && ten == "10:00 AM",
            $"DS19b: 14:01 reads 2:01 PM, 9:05 reads 9:05 AM and 10:00 keeps its 1, got '{afternoon}', '{morning}', '{ten}'");
        check(noon == "12:30 PM", $"DS19c: 12:30 reads 12:30 PM, got '{noon}'");
        check(midnight == "12:00   AM" && past == "12:00   AM",
            $"DS19d: from 24 h on it reads vanilla's own '12:00   AM' (three spaces), got '{midnight}', '{past}'");
    }

    // The normalized time of a minute past 6 AM, half a minute in so float rounding keeps the minute.
    private static float Minutes(int sinceSix, float hours) => (sinceSix + 0.5f) / (60f * hours);

    // The patch's flow over the real gate, capture and presenter, as DeathScreenHud runs it.
    private static void Kill(DeathRig rig, bool isLocal, bool isOwner, bool deadBefore, bool deadAfter, float now)
    {
        bool armed = DeathScreenTrigger.Arms(isLocal, isOwner, deadBefore);
        if (armed)
        {
            rig.Capture.BeginStage(1, 5);
            rig.Capture.Stage(new object(), Axle());
        }
        if (DeathScreenTrigger.Plays(armed, deadAfter))
            rig.Confirmed(now, "Other");
        else if (armed)
            rig.Capture.Unconfirmed();
    }

    // Nothing bound or rented, GameOverText as authored and held by no one.
    private static bool Untouched(DeathRig rig) =>
        !rig.Presenter.Playing && rig.Source.Rents == 0 && rig.Presenter.BoundRoot == null && rig.StockGroup.alpha == StockAlpha
        && !HudSuppressionRegistry.IsSuppressed(rig.StockGroup);

    // The contract prefab with a log of 24-unit lines (values at x 300), the rule 12 under its line, the cursor beside the
    // prompt, a 52-row figure of 12-unit rows with its scan line just under it, a Danger cause word, a barcode library and a
    // placeholder in every value.
    private static GameObject AuthoredPrefab()
    {
        GameObject prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.DeathScreen);
        Transform root = prefab.transform;
        for (int i = 0; i < DeathPath.LineCount; i++)
        {
            RectAt(root, DeathPath.Line(i)).anchoredPosition = new Vector2(0f, -Pitch * i);
            RectTransform value = RectAt(root, DeathPath.Line(i) + "/" + DeathPath.Value);
            value.anchoredPosition = new Vector2(ValueX, 0f);
            value.GetComponent<TextMeshProUGUI>().text = Placeholder;
        }
        RectAt(root, DeathPath.Rule(0)).anchoredPosition = new Vector2(0f, -Pitch + RuleOffset);
        RectAt(root, DeathPath.Rule(1)).anchoredPosition = new Vector2(0f, RuleOffset);
        RectAt(root, DeathPath.Cursor).anchoredPosition = new Vector2(CursorX, 0f);
        RectAt(root, DeathPath.Prompt).anchoredPosition = new Vector2(PromptX, 0f);
        RectAt(root, DeathPath.Figure).sizeDelta = new Vector2(300f, FigureHeight);
        RectAt(root, DeathPath.Art).sizeDelta = new Vector2(300f, FigureHeight);
        RectAt(root, DeathPath.ScanLine).anchoredPosition = new Vector2(0f, ScanY);
        RectAt(root, DeathPath.Band).sizeDelta = new Vector2(100f, 2f);
        root.Find(DeathPath.CauseWord).GetComponent<TextMeshProUGUI>().color = Danger;
        for (int i = 0; i < DeathPath.BarcodeCount; i++)
            root.Find(DeathPath.BarcodeSprite(i)).GetComponent<Image>().sprite = new Sprite();
        return prefab;
    }

    private static RectTransform RectAt(Transform root, string path) => (RectTransform)root.Find(path);

    private static GameObject Child(Transform parent, string name)
    {
        var node = new GameObject(name);
        node.transform.SetParent(parent, false);
        return node;
    }

    private static T Get<T>(GameObject root, string path) => root.transform.Find(path).GetComponent<T>();

    private static GameObject Node(GameObject root, string path) => root.transform.Find(path).gameObject;

    private static CanvasGroup Root(GameObject instance) => instance.GetComponent<CanvasGroup>();

    private static (float X, float Y) Position(GameObject root, string path)
    {
        Vector2 position = RectAt(root.transform, path).anchoredPosition;
        return (position.x, position.y);
    }

    private static Vector2 Size(GameObject root, string path) => RectAt(root.transform, path).sizeDelta;

    private static string ValueText(GameObject root, int line) =>
        Get<TextMeshProUGUI>(root, DeathPath.Line(line) + "/" + DeathPath.Value).text;

    private static bool AnyValue(GameObject root, string word)
    {
        for (int i = 0; i < DeathPath.LineCount; i++)
        {
            if (PlainOf(ValueText(root, i)).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    // A written TMP text without its alpha tags.
    private static string PlainOf(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        List<(char Glyph, int Alpha)> glyphs = Parse(text.ToCharArray(), text.Length);
        if (glyphs == null)
            return text;
        var plain = new StringBuilder(glyphs.Count);
        foreach ((char glyph, int _) in glyphs)
            plain.Append(glyph);
        return plain.ToString();
    }

    private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    private static string Order(Transform parent)
    {
        var names = new string[parent.childCount];
        for (int i = 0; i < names.Length; i++)
            names[i] = parent.GetChild(i).gameObject.name;
        return string.Join("|", names);
    }

    // Vanilla's death screen node with GameOverText (its group at 0.4), the death layer with its inner box, a HUD host, and
    // the presenter over a Hairline package that draws the DeathScreen surface (the real prefab renderer unless one is given).
    private sealed class DeathRig : IDisposable
    {
        internal readonly HUDManager Hud = new HUDManager();
        internal readonly Transform Canvas;
        internal readonly Transform StockRoot;
        internal readonly TextMeshProUGUI StockText;
        internal readonly CanvasGroup StockGroup;
        internal readonly RectTransform Layer;
        internal readonly Transform Prefabs;
        internal readonly GameObject Host = new GameObject("Y4NGZ_GameplayHudHost");
        internal readonly StubPrefabSource Source = new StubPrefabSource(AuthoredPrefab());
        internal readonly DeathScreenCapture Capture = new DeathScreenCapture();
        internal readonly DeathScreenPresenter Presenter;
        internal readonly HudDeathLog Log = new HudDeathLog();
        internal readonly List<string> Warnings = new List<string>();
        // Every reference the settlement asked about.
        internal readonly List<object> Asked = new List<object>();
        internal readonly Func<object, bool> StillHeld;
        private readonly HUDManager _previous = HUDManager.Instance;

        internal DeathRig(HudSurfaceRenderer renderer = null, bool stockText = true, bool available = true)
        {
            HudThemeContractRows.Reset();
            HUDManager.Instance = Hud;
            Canvas = new GameObject("Canvas").transform;
            GameObject screen = Child(Canvas, "DeathScreen");
            Hud.gameOverAnimator = screen.AddComponent<Animator>();
            StockRoot = screen.transform;
            if (stockText)
            {
                GameObject text = Child(StockRoot, "GameOverText");
                StockText = text.AddComponent<TextMeshProUGUI>();
                StockGroup = text.AddComponent<CanvasGroup>();
                StockGroup.alpha = StockAlpha;
            }

            GameObject layer = Child(Canvas, "Y4NGZ_DeathLayer");
            layer.AddComponent<CanvasGroup>();
            Layer = (RectTransform)layer.transform;
            Layer.sizeDelta = new Vector2(LayerWidth, 1080f);
            GameObject prefabs = Child(Layer, "Prefabs");
            prefabs.AddComponent<CanvasGroup>();
            Prefabs = prefabs.transform;

            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline, available: available).WithRenderer(HudSurface.DeathScreen,
                renderer ?? new HudDeathScreenPrefabRenderer(Source, () => Prefabs, Dim)));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Presenter = new DeathScreenPresenter(Capture, Warnings.Add);
            Presenter.Install();
            StillHeld = reference =>
            {
                Asked.Add(reference);
                return false;
            };
        }

        // The newest instance under the death layer's box, or null.
        internal GameObject Instance => Prefabs.childCount > 0 ? Prefabs.GetChild(Prefabs.childCount - 1).gameObject : null;

        internal bool Claimed => StockGroup.alpha == 0f && HudSuppressionRegistry.IsHeldBy(StockGroup, HudSuppressionHolders.PrefabTheme);

        internal bool Restored => StockGroup.alpha == StockAlpha && !HudSuppressionRegistry.IsSuppressed(StockGroup);

        // An armed death holding items each worth 48, confirmed at now: the driver's prefix and postfix.
        internal object[] Die(float now, string name = "Lawson", int cause = 6, string causeName = "Mauling", int items = 1)
        {
            var references = new object[items];
            Capture.BeginStage(cause, 5);
            for (int i = 0; i < items; i++)
            {
                references[i] = new object();
                Capture.Stage(references[i], Axle());
            }
            Confirmed(now, name, causeName);
            return references;
        }

        // The postfix's half: the staging confirmed, the log written and the presenter started.
        internal void Confirmed(float now, string name, string causeName = "Mauling")
        {
            Capture.Confirm();
            Log.Begin(name, 7, "41 Experimentation", "2:01 PM", Capture.ActiveCause, causeName);
            Presenter.Died(Log, now, StockRoot, Layer, Host);
        }

        internal void Tick(float now, bool dead = true) => Presenter.Tick(now, dead, Host, StillHeld);

        // Dead ticks at 60 fps after from, through to.
        internal void Run(float from, float to)
        {
            for (float t = from + 1f / 60f; t < to; t += 1f / 60f)
                Tick(t);
            Tick(to);
        }

        public void Dispose()
        {
            Presenter.Stop();
            Presenter.Uninstall();
            HUDManager.Instance = _previous;
            HudThemeContractRows.Reset();
        }
    }

    private sealed class StubDeathRenderer : HudSurfaceRenderer
    {
        internal bool Claimed = true;
        internal StubDeathView Last;

        public override HudSurfaceAttachment Attach(Transform root) => Last = new StubDeathView(Claimed);
    }

    // A view that holds no prefab: its claim is what it is told, vanilla's text always shows, and it never settles.
    private sealed class StubDeathView : HudSurfaceAttachment, IHudDeathScreenView
    {
        internal int Plays, Advances, Disposals;

        internal StubDeathView(bool claimed)
        {
            StockClaimed = claimed;
        }

        public bool StockTextShowing => true;

        public bool StockClaimed { get; }

        public bool InstanceAlive => Disposals == 0;

        public void Play(HudDeathLog log, int seed) => Plays++;

        public bool Advance(float t)
        {
            Advances++;
            return t < HudDeathSequence.FadeEnd;
        }

        public bool SettlementDue(float t) => false;

        public override void Dispose() => Disposals++;
    }
}
