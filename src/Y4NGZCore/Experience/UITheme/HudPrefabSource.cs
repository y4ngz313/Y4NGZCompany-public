using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Supplies a complete HUD prefab without depending on Y4NGZUI (#1523).</summary>
    public interface IHudPrefabSource
    {
        /// <summary>
        /// Rents the prefab for one instance; null when the theme cannot supply a complete prefab now (the surface stays vanilla).
        /// Dispose the lease exactly once, after the instance is destroyed; the bundle stays loaded until every lease is disposed.
        /// </summary>
        IHudPrefabLease Rent();
    }

    /// <summary>Keeps a prefab's bundle loaded for one instance's lifetime (#1523).</summary>
    public interface IHudPrefabLease : IDisposable
    {
        /// <summary>The complete prefab held by this lease.</summary>
        GameObject Prefab { get; }
    }
}
