using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    internal sealed partial class VisorPlayerMenuAttachment
    {
        private const string AnchoredPositionKey = "anchoredPosition";
        private const string NodePips = "Pips", NodePlate = "Plate", ColorsKey = "colors";
        private static readonly Vector3[] PartCorners = new Vector3[4];

        // A perk node's name lines (both, so their pitch stays) lifted so the lowest ink of line 2 clears the pip row. The lift
        // (VisorPlayerMenuLook.NameLift) is read once per node, from the rects and size of the first line styled, before any line is
        // lifted, and goes through each line's ledger as a fixed offset on the stock position: a refresh or a rewrite by the menu
        // derives the lifted position from the stock again, so the lift never stacks.
        private void LiftNameLine(Styled record)
        {
            Owner owner = record.Owner;
            if (owner == null || owner.Kind != OwnerKind.TreeNode || !VisorPlayerMenuLook.IsNodeNameLine(record.Name, record.Parent))
                return;

            if (!owner.NameLiftRead)
            {
                var node = owner.Root as RectTransform;
                var line2 = owner.Root.Find(VisorPlayerMenuLook.NodeNameLine2) as RectTransform;
                var pips = owner.Root.Find(NodePips) as RectTransform;
                if (node == null || line2 == null || pips == null)
                    return;

                owner.NameLift = VisorPlayerMenuLook.NameLift(TopBelow(node, line2), TopBelow(node, pips), record.Text.fontSize);
                owner.NameLiftRead = true;
            }

            float lift = owner.NameLift;
            if (!(lift > 0f))
                return;

            RectTransform line = record.Text.rectTransform;
            record.Ledger.Apply(line, AnchoredPositionKey,
                () => line.anchoredPosition,
                value => line.anchoredPosition = value,
                stock => stock + new Vector2(0f, lift),
                () => line != null);
        }

        // A perk node's two name lines share one fit (PlayerMenuFitRule.PairedFit): the second line styled links its guard and the
        // first's as partners, each applying the stronger of the two measured fits, so both lines draw at one size.
        private static void PairNameGuards(Styled record)
        {
            Owner owner = record.Owner;
            TextGuard guard = record.Guard;
            if (guard == null || owner == null || owner.Kind != OwnerKind.TreeNode || !VisorPlayerMenuLook.IsNodeNameLine(record.Name, record.Parent))
                return;

            if (owner.NameGuard == null)
            {
                owner.NameGuard = guard;
                return;
            }

            owner.NameGuard.Partner = guard;
            guard.Partner = owner.NameGuard;
        }

        // The node's Button tints its Plate through the renderer (ColorTint: the plate colour and the dim live in the state colours),
        // which would multiply the backing's ink. While the backing is themed every state colour is the neutral tint and the fade is
        // instant (a fade from the menu's rebound colours would dip the backing), written through the Plate's ledger (the multiplier
        // kept): the menu's rebind becomes the ledger's new stock, and the restore hands it back with the menu's own fade. Only a
        // Button whose target graphic is this Plate is touched.
        private static void NeutraliseNodeTint(Styled record)
        {
            Owner owner = record.Owner;
            if (record.TintNeutral || owner == null || owner.Kind != OwnerKind.TreeNode
                || record.Name != NodePlate || !VisorPlayerMenuLook.IsTreeNode(record.Parent))
                return;

            var button = owner.Root.GetComponent<Button>();
            if (button == null || button.targetGraphic != record.Graphic)
                return;

            record.TintNeutral = true;
            record.Ledger.Apply(button, ColorsKey,
                () => button.colors,
                value => button.colors = value,
                stock =>
                {
                    Color tint = VisorPlayerMenuLook.NeutralTint;
                    stock.normalColor = stock.highlightedColor = stock.pressedColor = stock.selectedColor = stock.disabledColor = tint;
                    stock.fadeDuration = 0f;
                    return stock;
                },
                () => button != null);
        }

        // The top edge of a part, menu units down from its node's top.
        private static float TopBelow(RectTransform node, RectTransform part)
        {
            part.GetWorldCorners(PartCorners);
            return node.rect.yMax - node.InverseTransformPoint(PartCorners[1]).y;
        }
    }
}
