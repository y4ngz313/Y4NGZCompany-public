using System;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu canvas's raycaster while the bend is attached, in place of the stock <c>GraphicRaycaster</c> and with its settings
    /// (<see cref="VisorMenuBend"/> swaps the two). Bent, it hit-tests the drawn menu through the bend's point rule
    /// (<see cref="VisorMenuBend.Raycast"/>); otherwise it is the stock raycast, after the bend put the menu's masks back while a
    /// restore is queued. The drag patches know a press it made by its <c>pointerPressRaycast.module</c>.
    /// <see cref="IVisorMenuChrome.Remove"/> destroys it, disabled at once except inside its own raycast (scope C), where
    /// <c>RaycastAll</c> is still walking the raycaster list and it leaves the list with the deferred Destroy.
    /// </summary>
    internal sealed class VisorMenuBendRaycaster : GraphicRaycaster, IVisorMenuChrome
    {
        [NonSerialized] internal VisorMenuBend Bend;

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
            VisorMenuBend bend = Bend;
            if (bend == null || !bend.Bent)
            {
                bend?.BeforeStockAnswer();
                base.Raycast(eventData, resultAppendList);
                return;
            }

            bend.Raycast(this, eventData, resultAppendList);
        }

        /// <summary>The stock raycast at the event's current position.</summary>
        internal void StockRaycast(PointerEventData eventData, List<RaycastResult> resultAppendList) =>
            base.Raycast(eventData, resultAppendList);

        void IVisorMenuChrome.Remove()
        {
            VisorMenuBend bend = Bend;
            Bend = null;
            if (bend == null || !bend.Scopes.InRaycast)
                enabled = false;
            Destroy(this);
        }
    }
}
