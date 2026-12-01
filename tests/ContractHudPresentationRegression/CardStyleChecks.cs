using System;
using Y4NGZCompany.Contracts._Shared;

// #1684: the Contract card style's dropdown, its settings-page preview and what the live card resolves to
// (ContractCardStyleSettings). The preview is process-wide, so every block starts and ends cleared.
internal static class CardStyleChecks
{
    internal static void Run(Action<bool, string> check)
    {
        ContractCardStyleSettings.ClearPreview();

        // The dropdown index is the config value: each option names the style at its index.
        bool aligned = ContractCardStyleSettings.Options.Length == Enum.GetValues(typeof(ContractCardStyle)).Length;
        foreach (ContractCardStyle style in Enum.GetValues(typeof(ContractCardStyle)))
            aligned &= (int)style < ContractCardStyleSettings.Options.Length
                && ContractCardStyleSettings.Options[(int)style] == style.ToString();
        check(aligned && string.Join("/", ContractCardStyleSettings.Options) == "Framed/Minimal/Bracket",
            "#1684 the card style dropdown offers Framed, Minimal and Bracket, each at its config value's index");
        check(ContractCardStyleSettings.Default == ContractCardStyle.Minimal
                && ContractCardStyleSettings.Options[(int)ContractCardStyleSettings.Default] == "Minimal",
            "#1684 a fresh config and the dropdown's Reset both land on Minimal");
        check(ContractCardStyleSettings.Normalize(0) == ContractCardStyle.Framed
                && ContractCardStyleSettings.Normalize(2) == ContractCardStyle.Bracket
                && ContractCardStyleSettings.Normalize(-1) == ContractCardStyleSettings.Default
                && ContractCardStyleSettings.Normalize(3) == ContractCardStyleSettings.Default
                && ContractCardStyleSettings.Normalize(int.MaxValue) == ContractCardStyleSettings.Default,
            "#1684 an undefined style value (a hand-edited config, a stale index) falls back to the default");

        // Resolve: a themed slot always draws the theme's card; otherwise the preview wins over the config.
        bool themedIgnoresStyle = true;
        foreach (ContractCardStyle configured in Enum.GetValues(typeof(ContractCardStyle)))
        {
            themedIgnoresStyle &= ContractCardStyleSettings.Resolve(configured, null, slotThemed: true) == ContractCardPresentation.Themed
                && ContractCardStyleSettings.Resolve(configured, ContractCardStyle.Bracket, slotThemed: true) == ContractCardPresentation.Themed;
        }
        check(themedIgnoresStyle, "#1684 a theme package's card ignores the configured and previewed style");
        check(ContractCardStyleSettings.Resolve(ContractCardStyle.Framed, null, false) == ContractCardPresentation.Framed
                && ContractCardStyleSettings.Resolve(ContractCardStyle.Minimal, null, false) == ContractCardPresentation.Minimal
                && ContractCardStyleSettings.Resolve(ContractCardStyle.Bracket, null, false) == ContractCardPresentation.Bracket,
            "#1684 the Vanilla card draws the configured style when nothing is previewed");
        check(ContractCardStyleSettings.Resolve(ContractCardStyle.Framed, ContractCardStyle.Bracket, false) == ContractCardPresentation.Bracket
                && ContractCardStyleSettings.Resolve(ContractCardStyle.Bracket, ContractCardStyle.Framed, false) == ContractCardPresentation.Framed,
            "#1684 a settings-page preview overrides the configured style on the Vanilla card");
        check(ContractCardStyleSettings.Resolve((ContractCardStyle)7, null, false) == ContractCardPresentation.Minimal
                && ContractCardStyleSettings.Resolve(ContractCardStyle.Framed, (ContractCardStyle)(-2), false) == ContractCardPresentation.Minimal,
            "#1684 an undefined configured or previewed style draws the default look, never Themed or an undefined one");

        // The settings page: Preview(index) stages, Discard and close preview Read() (the committed index), Save
        // commits then clears.
        ContractCardStyleSettings.SetPreview(2, ContractCardStyle.Minimal);
        bool staged = ContractCardStyleSettings.Preview == ContractCardStyle.Bracket
            && ContractCardStyleSettings.Resolve(ContractCardStyle.Minimal, ContractCardStyleSettings.Preview, false) == ContractCardPresentation.Bracket;
        ContractCardStyleSettings.SetPreview(1, ContractCardStyle.Minimal);
        check(staged && ContractCardStyleSettings.Preview == null
                && ContractCardStyleSettings.Resolve(ContractCardStyle.Minimal, ContractCardStyleSettings.Preview, false) == ContractCardPresentation.Minimal,
            "#1684 previewing Bracket restyles the card, and Discard (previewing the committed index) hands it back to the config");
        ContractCardStyleSettings.SetPreview(0, ContractCardStyle.Minimal);
        ContractCardStyleSettings.ClearPreview();
        check(ContractCardStyleSettings.Preview == null, "#1684 a Save clears the preview, so the card follows the new config");
        ContractCardStyleSettings.SetPreview(9, ContractCardStyle.Framed);
        bool strayIndex = ContractCardStyleSettings.Preview == ContractCardStyleSettings.Default;
        ContractCardStyleSettings.SetPreview(9, ContractCardStyleSettings.Default);
        check(strayIndex && ContractCardStyleSettings.Preview == null,
            "#1684 an out-of-range preview index previews the default, and is no preview when the default is committed");

        ContractCardStyleSettings.ClearPreview();
    }
}
