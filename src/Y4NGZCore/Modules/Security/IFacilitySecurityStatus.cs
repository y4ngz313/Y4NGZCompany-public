using System;

namespace Y4NGZCore.Modules.Security
{
    /// <summary>Read-only replicated facility security. Absent or unknown means no status line.</summary>
    public interface IFacilitySecurityStatus
    {
        /// <summary>False when unavailable. Unknown is not the same as known inactive.</summary>
        bool TryGetStatus(out bool known, out bool active);

        /// <summary>Raised when known or active changes, including round reset.</summary>
        event Action Changed;
    }
}
