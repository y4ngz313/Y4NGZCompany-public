namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// How far a label's text mesh vertex is moved for the line it leans with. Engine-free, so the label's vertex pass and
    /// the rows share one formula.
    /// </summary>
    internal static class VisorLabelLean
    {
        /// <summary>
        /// The mesh y (up) added to a vertex <paramref name="dx"/> px right of the pivot column: <paramref name="shear"/>
        /// per px, plus <paramref name="bend"/> per px squared. A zero bend leaves exactly <c>shear * dx</c>.
        /// </summary>
        internal static float Offset(float dx, float shear, float bend) => shear * dx + bend * dx * dx;
    }
}
