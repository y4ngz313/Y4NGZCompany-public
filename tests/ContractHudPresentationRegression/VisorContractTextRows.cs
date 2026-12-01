using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

// The Immersive frame's tag strip (VisorContractText.StripTags) over a fault row Contracted's own composer builds.
// Every message starts with its row id (VC-n:).
internal static class VisorContractTextRows
{
    internal static void Run(Action<bool, string> check)
    {
        string fault = ContractHudCardRows.Fault("Ship power", new HudCheckRow("Reset the panel", HudCheckState.Open));
        check(ReferenceEquals(VisorContractText.StripTags(fault), fault)
            && VisorContractText.StripTags("<b>bold</b> and <color=#FF0000AA>red</color>") == "bold and red",
            $"VC-3: the fault row ('{fault}') passes through untouched, and any rich-text tag is dropped from a string.");
    }
}
