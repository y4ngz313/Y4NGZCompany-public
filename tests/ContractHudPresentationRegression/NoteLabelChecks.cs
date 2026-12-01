using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;

// The Notes labels the performance report borrows: its restore hands each of eight labels (MoreCompany's on-screen
// slots) its own stock presentation back - font size and rich-text setting first among them - and forgets the record,
// so the next report captures the labels as they stand then. Every message starts with its row id.
internal static class NoteLabelChecks
{
    private const int Labels = 8;

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            RestoreHandsEveryLabelItsStockPresentationBack(check);
        }
        finally
        {
            ContractPerformanceReportUi.RestoreNoteLabelStates();
        }
    }

    private static void RestoreHandsEveryLabelItsStockPresentationBack(Action<bool, string> check)
    {
        var labels = new TextMeshProUGUI[Labels];
        for (int i = 0; i < Labels; i++)
        {
            labels[i] = new GameObject("Notes" + i).AddComponent<TextMeshProUGUI>();
            Stock(labels[i], i);
        }

        foreach (TextMeshProUGUI label in labels)
            ContractPerformanceReportUi.CaptureNoteLabelState(label);
        foreach (TextMeshProUGUI label in labels)
        {
            Borrow(label);
            // The apply retries: a second capture mid-report must not record the report's own presentation.
            ContractPerformanceReportUi.CaptureNoteLabelState(label);
        }
        ContractPerformanceReportUi.RestoreNoteLabelStates();

        check(AllStock(labels, 0, out string restored),
            "NL1: the restore must give each of eight labels its own stock font size, size range, auto-sizing, rich-text "
                + "setting, wrapping, overflow, alignment, line spacing, margin, colour and offsets; " + restored);

        Borrow(labels[0]);
        ContractPerformanceReportUi.RestoreNoteLabelStates();
        check(IsBorrowed(labels[0]),
            "NL2: the restore must forget its record: a second restore must leave a label it no longer holds untouched.");

        for (int i = 0; i < Labels; i++)
        {
            Stock(labels[i], Labels + i);
            ContractPerformanceReportUi.CaptureNoteLabelState(labels[i]);
            Borrow(labels[i]);
        }
        ContractPerformanceReportUi.RestoreNoteLabelStates();
        check(AllStock(labels, Labels, out string recaptured),
            "NL3: a capture after the restore must take the labels' new values, and the next restore give those back; " + recaptured);
    }

    // A stock presentation unique to its seed in every numeric field, and unlike the report's in every other one.
    private static void Stock(TextMeshProUGUI label, int seed)
    {
        label.fontSize = 20f + seed;
        label.fontSizeMin = 8f + seed;
        label.fontSizeMax = 40f + seed;
        label.enableAutoSizing = true;
        label.richText = true;
        label.enableWordWrapping = false;
        label.overflowMode = seed % 2 == 0 ? TextOverflowModes.Ellipsis : TextOverflowModes.Truncate;
        label.alignment = seed % 2 == 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
        label.lineSpacing = -1f - seed;
        label.margin = new Vector4(seed, seed + 1f, seed + 2f, seed + 3f);
        label.color = new Color(seed / 20f, 0.5f, 1f - seed / 20f, 1f);
        label.rectTransform.offsetMin = new Vector2(seed, -seed);
        label.rectTransform.offsetMax = new Vector2(100f + seed, 50f - seed);
    }

    // Every field the report's Notes write sets, at the report's values.
    private static void Borrow(TextMeshProUGUI label)
    {
        label.fontSize = 10f;
        label.fontSizeMin = 1f;
        label.fontSizeMax = 2f;
        label.enableAutoSizing = false;
        label.richText = false;
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.lineSpacing = -30f;
        label.margin = new Vector4(0f, 0f, 0f, 3f);
        label.color = new Color(0.2f, 1f, 0.2f, 1f);
        label.rectTransform.offsetMin = new Vector2(-4f, -4f);
        label.rectTransform.offsetMax = new Vector2(4f, 4f);
    }

    private static bool IsBorrowed(TextMeshProUGUI label) =>
        label.fontSize == 10f && !label.richText && label.lineSpacing == -30f
        && label.alignment == TextAlignmentOptions.TopLeft && label.rectTransform.offsetMax == new Vector2(4f, 4f);

    private static bool AllStock(TextMeshProUGUI[] labels, int firstSeed, out string detail)
    {
        detail = "every label matched.";
        for (int i = 0; i < labels.Length; i++)
        {
            var expected = new GameObject("Expected").AddComponent<TextMeshProUGUI>();
            Stock(expected, firstSeed + i);
            TextMeshProUGUI actual = labels[i];
            if (actual.fontSize != expected.fontSize || actual.fontSizeMin != expected.fontSizeMin
                || actual.fontSizeMax != expected.fontSizeMax || actual.enableAutoSizing != expected.enableAutoSizing
                || actual.richText != expected.richText || actual.enableWordWrapping != expected.enableWordWrapping
                || actual.overflowMode != expected.overflowMode || actual.alignment != expected.alignment
                || actual.lineSpacing != expected.lineSpacing || actual.margin != expected.margin
                || actual.color != expected.color
                || actual.rectTransform.offsetMin != expected.rectTransform.offsetMin
                || actual.rectTransform.offsetMax != expected.rectTransform.offsetMax)
            {
                detail = $"label {i} got fontSize={actual.fontSize}, richText={actual.richText}, lineSpacing={actual.lineSpacing}.";
                return false;
            }
        }
        return true;
    }
}
