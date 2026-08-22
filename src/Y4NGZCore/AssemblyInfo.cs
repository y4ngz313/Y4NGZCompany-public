using System.Runtime.CompilerServices;

// The shared facility/placement layer moved out of Y4NGZCompany with its
// original namespaces and accessibility intact, so the plugins that already
// consumed it keep compiling unchanged. Y4NGZ plugins are one family shipped
// together; internals stay visible to them rather than being widened to a
// public API that nothing outside the family consumes.
[assembly: InternalsVisibleTo("Y4NGZCompany")]
[assembly: InternalsVisibleTo("LethalCCTV")]
[assembly: InternalsVisibleTo("Y4NGZBloodFX")]
[assembly: InternalsVisibleTo("Y4NGZAtmosphere")]
