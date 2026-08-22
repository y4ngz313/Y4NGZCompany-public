using System;

namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    public static class AuthoredInteriorPlacementKinds
    {
        public const string Mainframe = "mainframe";
        public const string CctvCamera = "cctv-camera";
        public const string CameraDeleted = "camera-deleted";
        public const string CameraDisabled = "camera-disabled";
        public const string BlacksiteContainer = "blacksite-container";
        public const string DeadDropBomb = "dead-drop-bomb";
        public const string Vault = "vault";
        public const string PestTrap = "pest-trap";
        public const string WasteIncinerator = "waste-incinerator";
        // #582 — ship-scoped: authored against the CCTV station's note anchor,
        // not a dungeon tile. Never stored in the tile-local interior store; the
        // debug API routes it through ShipScopedPlacementHooks instead.
        public const string CctvNote = "cctv-note";

        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "unknown";

            string normalized = value.Trim().ToLowerInvariant()
                .Replace("_", "-")
                .Replace(" ", "-");

            switch (normalized)
            {
                case "camera":
                case "cctv":
                case "cctvcamera":
                case "cctv-camera":
                    return CctvCamera;
                case "camera-deleted":
                    return CameraDeleted;
                case "camera-disabled":
                    return CameraDisabled;
                case "container":
                case "blacksite":
                case "blacksitecontainer":
                case "blacksite-container":
                case "shipping-container":
                    return BlacksiteContainer;
                case "dead-drop":
                case "deaddrop":
                case "dead-dropbomb":
                case "deaddrop-bomb":
                case "deaddropbomb":
                case "defuse":
                case "defusal":
                case "bomb":
                case "dead-drop-bomb":
                    return DeadDropBomb;
                case "mainframe":
                    return Mainframe;
                case "vault":
                case "mini-vault":
                case "minivault":
                    return Vault;
                case "pest":
                case "pest-control":
                case "pestcontrol":
                case "pestcontroltrap":
                    return PestTrap;
                case "incinerator":
                case "wasteincinerator":
                case "waste-disposal":
                case "wastedisposal":
                case "waste-incinerator":
                    return WasteIncinerator;
                case "note":
                case "sticky-note":
                case "stickynote":
                case "cctvnote":
                case "cctv-sticky-note":
                case "cctv-note":
                    return CctvNote;
                default:
                    return normalized;
            }
        }

        public static bool CanForceTile(string objectKind)
        {
            string kind = Normalize(objectKind);
            return string.Equals(kind, BlacksiteContainer, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(kind, DeadDropBomb, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Kinds whose pose lives on the ship rather than in a dungeon tile. The
        /// tile-local record schema (flow/fingerprint/tile keys) cannot express
        /// them; the debug API must route them through ShipScopedPlacementHooks.
        /// </summary>
        public static bool IsShipScoped(string objectKind)
        {
            return string.Equals(Normalize(objectKind), CctvNote, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsCctvCamera(string objectKind)
        {
            return string.Equals(Normalize(objectKind), CctvCamera, StringComparison.OrdinalIgnoreCase);
        }

        public static string DisplayLabel(string objectKind)
        {
            switch (Normalize(objectKind))
            {
                case Mainframe: return "Mainframe";
                case CctvCamera: return "CCTV Camera";
                case BlacksiteContainer: return "Blacksite Container";
                case DeadDropBomb: return "Dead Drop Bomb";
                case Vault: return "Company Stash";
                case PestTrap: return "Pest Control Trap";
                case WasteIncinerator: return "Waste Incinerator";
                case CctvNote: return "CCTV Sticky Note";
                default: return string.IsNullOrWhiteSpace(objectKind) ? "Unknown" : objectKind.Trim();
            }
        }
    }
}
