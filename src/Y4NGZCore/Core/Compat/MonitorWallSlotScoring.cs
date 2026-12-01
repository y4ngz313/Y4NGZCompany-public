using System;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// The material slots of one monitor-wall renderer, read one fact at a time.
    /// <see cref="MonitorWallSlotScoring.PickSecondaryScreenSlot{TSlots}"/> reads a slot's
    /// shader, property and main texture only after the slot passed the exclusions and the
    /// name test, so a skipped slot is never read past its name.
    /// </summary>
    internal interface IMonitorWallSlots
    {
        int Count { get; }

        /// <summary>False for an empty slot.</summary>
        bool HasMaterial(int slot);

        /// <summary>The slot material's name; empty when it has none, never null.</summary>
        string MaterialName(int slot);

        /// <summary>The slot material's shader name; empty when it has no shader.</summary>
        string ShaderName(int slot);

        bool HasUnlitColorMap(int slot);

        bool MainTextureIsRenderTexture(int slot);
    }

    /// <summary>
    /// Which material slot of the lower monitor mesh is the map screen and which is the
    /// secondary screen. No scene access: the caller reads the renderer and supplies the
    /// slots it must not take and the material names it must leave alone.
    /// </summary>
    internal static class MonitorWallSlotScoring
    {
        /// <summary>Cube.001's map-screen slot when the map screen draws on another renderer.</summary>
        internal const int VanillaMapScreenSlot = 1;

        /// <summary>A renderer with fewer slots has no secondary screen beside the map screen and the bezel.</summary>
        internal const int SecondaryScreenMinimumSlots = 3;

        /// <summary>A secondary screen scores above this; the floor keeps the HDRP/Lit bezel slot out.</summary>
        internal const int SecondaryScreenScoreFloor = 199;

        /// <summary>
        /// The map-screen slot: <paramref name="mapScreenSlot"/> when it is a slot of this
        /// renderer, else <see cref="VanillaMapScreenSlot"/> when the renderer has more than
        /// one slot, else -1.
        /// </summary>
        /// <param name="mapScreenSlot">
        /// The map screen's material index when the map screen draws on this renderer, else -1.
        /// </param>
        internal static int MapScreenSlot(int mapScreenSlot, int slotCount)
        {
            if (mapScreenSlot >= 0 && mapScreenSlot < slotCount) return mapScreenSlot;
            return slotCount > 1 ? VanillaMapScreenSlot : -1;
        }

        /// <summary>
        /// How much a slot looks like a live screen: an Unlit shader, a ShipScreen name, an
        /// <c>_UnlitColorMap</c> property and a render-texture main texture count for it; a
        /// Map name and an HDRP/Lit shader count against it.
        /// </summary>
        internal static int Score(
            string materialName,
            string shaderName,
            bool hasUnlitColorMap,
            bool mainTextureIsRenderTexture)
        {
            int score = 0;
            if (shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) score += 250;
            if (materialName.IndexOf("ShipScreen", StringComparison.OrdinalIgnoreCase) >= 0) score += 180;
            if (materialName.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0) score -= 120;
            if (hasUnlitColorMap) score += 120;
            if (mainTextureIsRenderTexture) score += 70;
            if (shaderName.IndexOf("HDRP/Lit", StringComparison.OrdinalIgnoreCase) >= 0) score -= 180;
            return score;
        }

        /// <summary>
        /// The highest-scoring slot whose score is above <paramref name="scoreFloor"/>, the
        /// lowest slot on a tie; -1 when the renderer has fewer than
        /// <see cref="SecondaryScreenMinimumSlots"/> slots or no slot clears the floor. Empty
        /// slots, <paramref name="excludedSlots"/> and slots whose material name
        /// <paramref name="skipMaterialName"/> accepts are never picked.
        /// </summary>
        internal static int PickSecondaryScreenSlot<TSlots>(
            TSlots slots,
            ReadOnlySpan<int> excludedSlots,
            Func<string, bool> skipMaterialName,
            int scoreFloor)
            where TSlots : IMonitorWallSlots
        {
            if (slots.Count < SecondaryScreenMinimumSlots) return -1;

            int bestSlot = -1;
            int bestScore = scoreFloor;
            for (int slot = 0; slot < slots.Count; slot++)
            {
                if (excludedSlots.IndexOf(slot) >= 0 || !slots.HasMaterial(slot)) continue;

                string name = slots.MaterialName(slot);
                if (skipMaterialName != null && skipMaterialName(name)) continue;

                int score = Score(
                    name,
                    slots.ShaderName(slot),
                    slots.HasUnlitColorMap(slot),
                    slots.MainTextureIsRenderTexture(slot));
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSlot = slot;
                }
            }
            return bestSlot;
        }
    }
}
