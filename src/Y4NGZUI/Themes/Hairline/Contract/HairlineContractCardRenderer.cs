using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 S10: Hairline's presentation of Contracted's contract card (<see cref="HudSurface.ContractCard"/>):
    /// the bundle's ContractCard prefab, drawn by Core's <see cref="HudContractCardPrefabRenderer"/> under the card
    /// root over the stock children in <see cref="HairlineContractLook.StockVisualPaths"/>, read and docked by
    /// <see cref="HairlineContractCardReader"/>. <see cref="HairlineContractSideRule"/> draws the optional row's
    /// divider into the instance and <see cref="HairlineContractCardNodes"/> is the reader's paint (the tag, title and
    /// row colours, the completion beat). An incomplete prefab or nothing to rent keeps Contracted's own card.
    /// </summary>
    internal sealed class HairlineContractCardRenderer : HudSurfaceRenderer
    {
        private readonly HudContractCardPrefabRenderer _prefab;

        internal HairlineContractCardRenderer(IHudPrefabSource source)
        {
            _prefab = new HudContractCardPrefabRenderer(source, HairlineContractLook.StockVisualPaths);
        }

        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform card))
                throw new ArgumentException("The contract card root must be a RectTransform.", nameof(root));

            HudSurfaceAttachment inner = _prefab.Attach(card);
            if (inner == null)
                return null;

            HairlineContractCardLift lift = null;
            IHairlineCardPaint paint = null;
            try
            {
                RectTransform beltDock = ((IHudContractCardView)inner).BeltDock;
                Transform instance = beltDock != null ? beltDock.parent : null;
                HairlineContractSideRule.Attach(instance);
                paint = HairlineContractCardNodes.Attach(instance);
                lift = HairlineContractCardLift.Attach(card, beltDock);
                return new HairlineContractCardReader(inner, card, HairlineBeltDocks.Shared, lift,
                    HairlineContractChrome.ThemeSprite, paint);
            }
            catch
            {
                HairlineBeltDocks.Shared.Withdraw(card);
                if (lift != null)
                    lift.Release();
                paint?.Dispose();
                inner.Dispose();
                throw;
            }
        }
    }
}
