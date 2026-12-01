// Standalone and C# 9 compatible (#1523): this file is copied into the Unity authoring project beside
// asset-pipeline/UiThemesBuild.cs together with HudPrefabContract.cs, so the builder and the runtime
// loader judge a prefab from the same snapshot. Reference nothing else from this repo.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Reads a HUD prefab (or an instance of one) into the engine-free snapshot the contract checks (#1523).</summary>
    internal static class UiThemePrefabCapture
    {
        /// <summary>
        /// Captures every node depth-first, root first, naming each component by its runtime type's full name
        /// (<c>Type.FullName</c>, e.g. <c>UnityEngine.UI.Image</c>). <paramref name="readParameters"/> supplies an
        /// Animator's parameters, given the Animator and its node's root-relative path ("" for the root):
        /// a prefab asset's Animator is not initialized and reports none, so the runtime passes a reader
        /// that rebinds a probe instance first and the builder one that resolves the source controller by
        /// path. It is called for the root and for every child carrying an Animator (the contract judges
        /// pooled roots' controllers), never for an Animator without a controller (nothing to read); that
        /// node's parameters then stay null.
        /// </summary>
        public static HudPrefabSnapshot Capture(GameObject root, Func<Animator, string, AnimatorControllerParameter[]> readParameters)
        {
            var snapshot = new HudPrefabSnapshot();
            Walk(root.transform, string.Empty, snapshot, readParameters);

            Animator animator = root.GetComponent<Animator>();
            snapshot.HasAnimator = animator != null;
            snapshot.HasController = animator != null && animator.runtimeAnimatorController != null;
            if (snapshot.HasController && readParameters != null)
                snapshot.Parameters = ToContractParameters(readParameters(animator, string.Empty));

            return snapshot;
        }

        private static List<HudPrefabParameter> ToContractParameters(AnimatorControllerParameter[] parameters)
        {
            if (parameters == null)
                return null;

            var converted = new List<HudPrefabParameter>(parameters.Length);
            for (int i = 0; i < parameters.Length; i++)
            {
                // HudPrefabParameterType carries Unity's own numbers, so the cast is the mapping.
                converted.Add(new HudPrefabParameter(parameters[i].name, (HudPrefabParameterType)(int)parameters[i].type));
            }
            return converted;
        }

        private static void Walk(Transform node, string path, HudPrefabSnapshot snapshot,
            Func<Animator, string, AnimatorControllerParameter[]> readParameters)
        {
            var captured = new HudPrefabNode(path);
            Animator animator = null;
            Component[] components = node.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                // Full names, so the contract judges a component by its namespace. A missing script comes
                // back as a null entry; the contract reports it by path.
                Component component = components[i];
                captured.Components.Add(component != null ? component.GetType().FullName : null);

                TextMeshProUGUI text = component as TextMeshProUGUI;
                if (text != null && text.font != null)
                    captured.FontName = text.font.name;

                Image image = component as Image;
                if (image != null && image.type == Image.Type.Filled)
                {
                    captured.FillMethod = image.fillMethod.ToString();
                    captured.FillOrigin = image.fillOrigin;
                }

                LayoutElement layout = component as LayoutElement;
                if (layout != null)
                    captured.IgnoreLayout = layout.ignoreLayout;

                CanvasGroup group = component as CanvasGroup;
                if (group != null)
                    captured.IgnoreParentGroups = group.ignoreParentGroups;

                // The first Animator is the one judged, as GetComponent returns for the root.
                if (animator == null)
                    animator = component as Animator;
            }

            // The root's Animator is captured on the snapshot itself.
            if (animator != null && path.Length != 0)
            {
                captured.HasController = animator.runtimeAnimatorController != null;
                if (captured.HasController && readParameters != null)
                    captured.Parameters = ToContractParameters(readParameters(animator, path));
            }

            snapshot.Nodes.Add(captured);
            for (int i = 0; i < node.childCount; i++)
            {
                Transform child = node.GetChild(i);
                Walk(child, path.Length == 0 ? child.name : path + "/" + child.name, snapshot, readParameters);
            }
        }
    }
}
