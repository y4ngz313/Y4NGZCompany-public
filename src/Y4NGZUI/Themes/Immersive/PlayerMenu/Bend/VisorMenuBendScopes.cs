namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's scopes where a restore must not run. Three are geometry scopes, when uGUI's shared <c>VertexHelper</c> or TMP's
    /// mesh arrays may be in use: <b>R</b> is uGUI's registry rebuild (<see cref="IVisorMenuBendHost.RegistryRebuilding"/>); <b>D</b>
    /// counts the bend's own direct re-mesh calls (every <c>Rebuild</c> and <c>UpdateVertexData</c> it makes, <see cref="EnterDirect"/>);
    /// <b>T</b> counts the body of its <c>OnPreRenderText</c> handler (<see cref="EnterText"/>). The fourth, <b>C</b>, counts the bend
    /// raycaster's <c>Raycast</c> (<see cref="EnterRaycast"/>): <c>EventSystem.RaycastAll</c> walks the raycaster list with the
    /// length it read first, so restore step 5 (raycasters back) there would skip the next raycaster and append the stock one to the
    /// same pass. Each enter is paired with its exit in a <c>finally</c>. A safe point is outside all four. Engine-free; allocates
    /// nothing.
    /// </summary>
    internal sealed class VisorMenuBendScopes
    {
        private readonly IVisorMenuBendHost _host;
        private int _direct;
        private int _text;
        private int _raycast;

        internal VisorMenuBendScopes(IVisorMenuBendHost host) => _host = host;

        /// <summary>Outside R, D, T and C: a restore may run here.</summary>
        internal bool AtSafePoint => _direct == 0 && _text == 0 && _raycast == 0 && !_host.RegistryRebuilding;

        /// <summary>Inside C: <c>RaycastAll</c> is walking the raycaster list.</summary>
        internal bool InRaycast => _raycast > 0;

        internal void EnterDirect() => _direct++;

        internal void ExitDirect() => _direct--;

        internal void EnterText() => _text++;

        internal void ExitText() => _text--;

        internal void EnterRaycast() => _raycast++;

        internal void ExitRaycast() => _raycast--;
    }
}
