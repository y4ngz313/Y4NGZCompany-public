using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI
{
    internal sealed partial class GameplayHudHost
    {
        internal const string RootName = "Y4NGZ_GameplayHudHost";
        internal const string PlanetCardLayerName = "Y4NGZ_PlanetCardLayer";
        internal const string LoadingLayerName = "Y4NGZ_LoadingLayer";
        internal const string DeathLayerName = "Y4NGZ_DeathLayer";

        // #1523 (G2): authored host colors are final, independent of theme ownership or preset.
        // Keep a retiring host registered until OnDestroy, even after its replacement is created.
        private static readonly List<Transform> Roots = new List<Transform>(2);

        internal static void Register(Transform root)
        {
            if ((object)root != null)
                Roots.Add(root);
        }

        internal static void Unregister(Transform root)
        {
            for (int i = Roots.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(Roots[i], root))
                {
                    Roots.RemoveAt(i);
                    return;
                }
            }
        }

        // IsChildOf follows live reparenting without allocating ancestor names or a path.
        internal static bool OwnsTransform(Transform transform)
        {
            if (Roots.Count == 0 || transform == null)
                return false;

            for (int i = 0; i < Roots.Count; i++)
            {
                Transform root = Roots[i];
                if (root != null && transform.IsChildOf(root))
                    return true;
            }
            return false;
        }
    }
}
