using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    // The plugin-only half of the package: copying a mesh part out of the shipped bundle needs the engine's Mesh, so the
    // regression suites, which compile the engine-free half, leave this file out.
    internal sealed partial class ImmersiveThemePackage
    {
        /// <summary>
        /// Immersive mesh part <paramref name="name"/>'s arrays, copied, since the bundle destroys its meshes when it
        /// unloads; null while the bundle lacks it. The vitals, the utility slot, the hotbar's bars, the chat, the
        /// notification line (its warning triangle), the moon card, the contract card and the scan's markers copy
        /// their parts here.
        /// </summary>
        internal static VisorMeshPart Part(string name) =>
            UiThemeBundle.TryGetMesh(HudTheme.Immersive, name, out Mesh mesh)
                ? new VisorMeshPart(name, mesh.vertices, mesh.colors32, mesh.uv2, mesh.triangles)
                : null;
    }
}
