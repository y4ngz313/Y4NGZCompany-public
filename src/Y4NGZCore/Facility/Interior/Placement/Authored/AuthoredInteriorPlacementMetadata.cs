using System;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement.Authored
{
    [Serializable]
    public sealed class BlacksiteContainerPlacementMetadata
    {
        public string containerSize = "medium";
    }

    [Serializable]
    public sealed class CctvCameraPlacementMetadata
    {
        public string cameraLabel = "";
        public string source = "";
    }

    [Serializable]
    public sealed class VaultPlacementMetadata
    {
        public string assetName = "";
        public string displayName = "";
        public int displayIndex = -1;
    }

    public static class AuthoredInteriorPlacementMetadata
    {
        public static string Container(string containerSize)
        {
            return JsonUtility.ToJson(new BlacksiteContainerPlacementMetadata
            {
                containerSize = NormalizeContainerSize(containerSize),
            });
        }

        public static string CctvCamera(string cameraLabel, string source)
        {
            return JsonUtility.ToJson(new CctvCameraPlacementMetadata
            {
                cameraLabel = cameraLabel ?? string.Empty,
                source = source ?? string.Empty,
            });
        }

        public static string Vault(string assetName, string displayName, int displayIndex)
        {
            return JsonUtility.ToJson(new VaultPlacementMetadata
            {
                assetName = assetName ?? string.Empty,
                displayName = displayName ?? string.Empty,
                displayIndex = displayIndex,
            });
        }

        public static BlacksiteContainerPlacementMetadata ReadContainer(string json)
        {
            BlacksiteContainerPlacementMetadata metadata = Read(json, new BlacksiteContainerPlacementMetadata());
            metadata.containerSize = NormalizeContainerSize(metadata.containerSize);
            return metadata;
        }

        public static CctvCameraPlacementMetadata ReadCctvCamera(string json)
        {
            CctvCameraPlacementMetadata metadata = Read(json, new CctvCameraPlacementMetadata());
            metadata.cameraLabel = metadata.cameraLabel ?? string.Empty;
            metadata.source = metadata.source ?? string.Empty;
            return metadata;
        }

        public static VaultPlacementMetadata ReadVault(string json)
        {
            VaultPlacementMetadata metadata = Read(json, new VaultPlacementMetadata());
            metadata.assetName = metadata.assetName ?? string.Empty;
            metadata.displayName = metadata.displayName ?? string.Empty;
            return metadata;
        }

        public static string NormalizeContainerSize(string size)
        {
            if (string.IsNullOrWhiteSpace(size))
                return "medium";

            switch (size.Trim().ToLowerInvariant())
            {
                case "s":
                case "small":
                case "10":
                case "10ft":
                    return "small";
                case "l":
                case "large":
                case "40":
                case "40ft":
                    return "large";
                default:
                    return "medium";
            }
        }

        private static T Read<T>(string json, T fallback) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
                return fallback;

            try
            {
                T parsed = JsonUtility.FromJson<T>(json);
                return parsed ?? fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
