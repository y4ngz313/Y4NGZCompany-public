using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B): the six visor blood maps in the order the paint shader indexes them (the order of
    /// <see cref="VisorAssetAddresses.BloodMaps"/>), and each map's run start points: where on the map a heavy part
    /// lets go and runs, as <c>author-visor.py</c> prints them (<c>runtime-assets/source/ui-visor/preview-visor.py</c>
    /// <c>BLOOD_RUN_STARTS</c>, :1029-1038). A start point is (u, v, weight) in map UV, v up. Engine-free so the
    /// regression rows and the bundle builder's GPU checks run it.
    /// </summary>
    internal static class VisorBloodMaps
    {
        internal const int Count = 6; // maps, shader indices 0..5
        internal const int Impact1 = 0; // light hit, first shape
        internal const int Impact2 = 1; // light hit, second shape
        internal const int ImpactHeavy = 2; // heavy hit: a large body with heavy lower lobes where runs start
        internal const int SprayFine = 3; // fine specks and small drops travelling +X
        internal const int SprayMixed = 4; // drops, strings and one small mass travelling +X
        internal const int SprayHeavy = 5; // three masses with streaks, drops and strings travelling +X

        // (u, v, weight) triples per map, in the order the author script prints them.
        private static readonly float[][] Starts =
        {
            new[] { 0.445f, 0.391f, 0.84f, 0.579f, 0.403f, 0.66f },
            new[] { 0.528f, 0.414f, 0.76f, 0.429f, 0.425f, 0.83f },
            new[]
            {
                0.384f, 0.290f, 0.83f, 0.431f, 0.267f, 0.95f, 0.491f, 0.294f, 0.92f, 0.573f, 0.258f, 0.98f,
                0.645f, 0.305f, 0.57f, 0.573f, 0.262f, 0.49f, 0.431f, 0.271f, 0.48f,
            },
            Array.Empty<float>(),
            new[] { 0.419f, 0.223f, 1.00f },
            new[]
            {
                0.192f, 0.477f, 1.00f, 0.571f, 0.370f, 1.00f, 0.551f, 0.426f, 1.00f, 0.316f, 0.668f, 0.88f,
                0.708f, 0.276f, 0.90f, 0.429f, 0.592f, 0.64f, 0.845f, 0.270f, 0.88f, 0.358f, 0.731f, 0.69f,
            },
        };

        // Per map, the start indices heaviest first; equal weights keep the printed order (a stable sort, as pv's sorted()).
        private static readonly int[][] ByWeight = BuildByWeight();

        /// <summary>The asset address of map <paramref name="map"/> (0..<see cref="Count"/> - 1).</summary>
        internal static string Address(int map) => VisorAssetAddresses.BloodMaps[map];

        /// <summary>How many run start points map <paramref name="map"/> has; 0 for an index outside 0..5.</summary>
        internal static int StartCount(int map) => map >= 0 && map < Count ? Starts[map].Length / 3 : 0;

        /// <summary>Start point <paramref name="index"/> of map <paramref name="map"/> in the printed order: map UV (v up) and weight.</summary>
        internal static void Start(int map, int index, out float u, out float v, out float weight)
        {
            float[] starts = Starts[map];
            u = starts[index * 3];
            v = starts[index * 3 + 1];
            weight = starts[index * 3 + 2];
        }

        /// <summary>The printed index of the <paramref name="rank"/>-th heaviest start point of map <paramref name="map"/> (rank 0 is the heaviest).</summary>
        internal static int StartByWeight(int map, int rank) => ByWeight[map][rank];

        /// <summary>
        /// Start point <paramref name="index"/> of map <paramref name="map"/> placed as a stamp at (<paramref name="x"/>,
        /// <paramref name="y"/>) in helmet space, <paramref name="scale"/> frame heights across and turned
        /// <paramref name="rotation"/> radians counter-clockwise: the map's centre at the stamp's place, its +u along the
        /// turn (<c>preview-visor.py</c> <c>MapStamp.start</c>, :1306-1310). Out: helmet-space x and y, frame heights,
        /// and the start's weight.
        /// </summary>
        internal static void StartPosition(
            int map,
            int index,
            float x,
            float y,
            float scale,
            float rotation,
            out float startX,
            out float startY,
            out float weight)
        {
            Start(map, index, out float u, out float v, out weight);
            float ax = u - 0.5f;
            float ay = v - 0.5f;
            float c = (float)Math.Cos(rotation);
            float s = (float)Math.Sin(rotation);
            startX = x + (c * ax - s * ay) * scale;
            startY = y + (s * ax + c * ay) * scale;
        }

        private static int[][] BuildByWeight()
        {
            var order = new int[Count][];
            for (int map = 0; map < Count; map++)
            {
                float[] starts = Starts[map];
                int count = starts.Length / 3;
                int[] indices = new int[count];
                for (int i = 0; i < count; i++)
                {
                    // Insertion sort, heaviest first; a start moves ahead only of strictly lighter ones, so ties keep their order.
                    int at = i;
                    while (at > 0 && starts[indices[at - 1] * 3 + 2] < starts[i * 3 + 2])
                    {
                        indices[at] = indices[at - 1];
                        at--;
                    }

                    indices[at] = i;
                }

                order[map] = indices;
            }

            return order;
        }
    }
}
