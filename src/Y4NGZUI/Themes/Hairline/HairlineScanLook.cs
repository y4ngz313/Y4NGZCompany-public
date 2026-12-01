using UnityEngine;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (W1b): Hairline's color for each Scan node class, indexed by the contract's class: 0 scrap,
    /// 1 utility and anything else, 2 enemy (<see cref="ScanLabelClasses.ToPrefabClass"/>).
    /// </summary>
    internal static class HairlineScanLook
    {
        // Vanilla's brightest scan node color per class, sampled by W1a (#1523 Wave 1).
        internal static readonly Color[] ClassColors =
        {
            new Color32(88, 255, 0, 255),
            new Color32(0, 178, 255, 255),
            new Color32(255, 10, 0, 255),
        };
    }
}
