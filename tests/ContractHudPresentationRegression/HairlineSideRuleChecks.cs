using System;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;

// Hairline's divider above the OPTIONAL objective (HairlineContractSideRule), drawn into a ContractCard
// instance shaped as the bundle's: Rows (the CanvasGroup the Intro fades) > Side (inactive until the card has a side
// row) > Label at the authored text column (48, -28 card units), with BeltDock beside Rows, whose parent the
// renderer passes in. Core shows and hides Side with GameObject.SetActive (WriteActive), which the rows call directly.
internal static class HairlineSideRuleChecks
{
    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .0001f;

    private static GameObject Node(Transform parent, string name)
    {
        var node = new GameObject(name);
        node.transform.SetParent(parent, false);
        return node;
    }

    // The prefab instance; withSide false leaves Rows without its Side row, withLabel false leaves Side without its Label.
    private static GameObject Instance(bool withSide = true, bool withLabel = true)
    {
        var instance = new GameObject("ContractCard");
        GameObject rows = Node(instance.transform, ContractCardPath.Rows);
        rows.AddComponent<CanvasGroup>();
        Node(instance.transform, ContractCardPath.BeltDock);
        if (!withSide)
            return instance;

        GameObject side = Node(rows.transform, "Side");
        side.SetActive(false);
        Node(side.transform, ContractCardPath.Box);
        Node(side.transform, ContractCardPath.Text);
        if (withLabel)
        {
            var label = (RectTransform)Node(side.transform, ContractCardPath.Label).transform;
            label.anchorMin = new Vector2(0f, 1f);
            label.anchorMax = new Vector2(0f, 1f);
            label.pivot = new Vector2(0f, 1f);
            label.anchoredPosition = new Vector2(48f, -28f);
        }
        return instance;
    }

    // What the renderer passes: BeltDock's parent, the instance root.
    private static Transform DockParent(GameObject instance) => instance.transform.Find(ContractCardPath.BeltDock).parent;

    private static int Count(Transform node, string name)
    {
        int count = node.gameObject.name == name ? 1 : 0;
        for (int i = 0; i < node.childCount; i++)
            count += Count(node.GetChild(i), name);
        return count;
    }

    internal static void Run(Action<bool, string> check)
    {
        GameObject instance = Instance();
        Transform rows = instance.transform.Find(ContractCardPath.Rows);
        GameObject side = instance.transform.Find(ContractCardPath.Side).gameObject;
        Image rule = HairlineContractSideRule.Attach(DockParent(instance));

        RectTransform rect = rule != null ? rule.rectTransform : null;
        check(rect != null && Count(instance.transform, HairlineContractSideRule.Name) == 1
            && rect.anchorMin == new Vector2(0f, 1f) && rect.anchorMax == new Vector2(0f, 1f)
            // From the label's left edge (the text column), 60 docked px long.
            && Near(rect.anchoredPosition.x - rect.sizeDelta.x * rect.pivot.x, 48f)
            && Near(rect.sizeDelta.x * .75f, 60f)
            // Centre 3.75 docked px under the row's top edge; one Hairline stroke thick on the docked card.
            && Near((rect.anchoredPosition.y + rect.sizeDelta.y * (.5f - rect.pivot.y)) * .75f, -3.75f)
            && Near(rect.sizeDelta.y * .75f, HairlineStyle.StrokePx),
            "SR1: one HairlineSideRule starts at the label's left edge (the text column, 48), is 60 px long on the docked card "
            + "and one Hairline stroke thick, its centre 3.75 px under the side row's top");
        Color ink = HairlineStyle.Ink;
        check(rule != null && Near(rule.color.r, ink.r) && Near(rule.color.g, ink.g) && Near(rule.color.b, ink.b)
            && Near(rule.color.a, .55f),
            "SR1: the divider draws in Hairline's Ink at alpha 0.55");
        Shadow shadow = rule != null ? rule.GetComponent<Shadow>() : null;
        check(shadow != null && Near(shadow.effectColor.r, 0f) && Near(shadow.effectColor.g, 0f) && Near(shadow.effectColor.b, 0f)
            && Near(shadow.effectColor.a, .8f)
            && Near(shadow.effectDistance.x * .75f, 1f) && Near(shadow.effectDistance.y * .75f, -1f),
            "SR1: the divider carries the card strokes' UI Shadow: black at alpha 0.8, one docked px down-right");

        bool hiddenWithoutSide = rule != null && !rule.gameObject.activeInHierarchy;
        side.SetActive(true);
        bool shownWithSide = rule != null && rule.gameObject.activeInHierarchy;
        side.SetActive(false);
        bool hiddenAgain = rule != null && !rule.gameObject.activeInHierarchy;
        check(hiddenWithoutSide && shownWithSide && hiddenAgain && rule.transform.IsChildOf(rows),
            "SR2: the divider is hidden while the card has no side row (Rows/Side inactive), shows when Core activates "
            + "Rows/Side, hides again with it, and fades with Rows");

        Image again = HairlineContractSideRule.Attach(DockParent(instance));
        check(rule != null && ReferenceEquals(again, rule) && Count(instance.transform, HairlineContractSideRule.Name) == 1,
            "SR3: a second Attach on the same instance returns the drawn divider and draws no second one");

        GameObject noSide = Instance(withSide: false);
        GameObject noLabel = Instance(withLabel: false);
        Image missingSide = null, missingLabel = null, noRoot = null;
        bool threw = false;
        try
        {
            missingSide = HairlineContractSideRule.Attach(DockParent(noSide));
            missingLabel = HairlineContractSideRule.Attach(DockParent(noLabel));
            noRoot = HairlineContractSideRule.Attach(null);
        }
        catch (Exception)
        {
            threw = true;
        }
        check(!threw && missingSide == null && missingLabel == null && noRoot == null
            && Count(noSide.transform, HairlineContractSideRule.Name) == 0
            && Count(noLabel.transform, HairlineContractSideRule.Name) == 0,
            "SR4: an instance without Rows/Side or its Label, or no instance, draws nothing and returns null without throwing");
    }
}
