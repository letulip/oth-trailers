using System;
using System.Collections.Generic;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // How fine the snow, dirt, sand and dust lie on the trailers (spec 50). The car shader lays them by noise read at the
    // mesh's UV0 x _Tiling_Offset.xy + zw, and the models' layout spreads a metre over half to a third of the texture a
    // car's does, so the patches came two to three times the car's. This is that vector per part of a model, found by
    // tools/snow_scale.py; nothing else in the shader reads it, so the liveries and the shadow map stay where they are.
    internal static class SnowScale
    {
        // The car material's own
        public static readonly (float x, float y, float z, float w) Game = (1f, 1.5f, 0f, 0f);

        // A part with triangles of two very different scales, and the uv a metre that tells them apart: those under it are
        // drawn as a part of their own, "~" in the table
        private static readonly Dictionary<(string model, string part), float> Apart = new()
        {
            [("S", "Dark_Green_Greyw/Wrap")] = 0.11f,
            [("L", "Material.004")] = 0.06f,
        };

        // The noise's run a metre along its fastest and its slowest way, at the game's vector -> at this; a car's 0.23 / 0.147
        private static readonly Dictionary<(string model, string part), (float x, float y, float z, float w)> Table = new()
        {
            [("S", "Alu")] = (1.29f, 2.61f, -0.29f, -1.93f),                      // 0.2 m2: 0.11 / 0.065 -> 0.26 / 0.124
            [("S", "BEIGE")] = (1.81f, 5.05f, -0.86f, -1.76f),                    // 6.7 m2: 0.08 / 0.027 -> 0.32 / 0.076
            [("S", "Charcoal")] = (0.80f, 1.06f, 0.11f, -2.39f),                  // 17.4 m2: 0.12 / 0.068 -> 0.33 / 0.122
            [("S", "Dark_Green_Grey")] = (1.69f, 2.26f, -0.54f, -0.25f),          // 0.2 m2: 0.13 / 0.076 -> 0.26 / 0.116
            [("S", "Dark_Green_Greyw/Wrap")] = (1.34f, 0.91f, -0.12f, -0.22f),    // 10.7 m2: 0.29 / 0.117 -> 0.21 / 0.122
            [("S", "Dark_Green_Greyw/Wrap~")] = (0.81f, 1.61f, 0.28f, -1.84f),    // 8.6 m2: 0.12 / 0.074 -> 0.25 / 0.144
            [("S", "Material.014")] = (1.90f, 2.63f, -0.21f, -0.79f),             // 0.7 m2: 0.15 / 0.077 -> 0.24 / 0.146
            [("S", "Material.015")] = (1.57f, 2.30f, -0.41f, -1.18f),             // 1.2 m2: 0.12 / 0.074 -> 0.24 / 0.113
            [("S", "Material.016")] = (1.71f, 2.29f, -0.56f, -1.45f),             // 0.7 m2: 0.14 / 0.071 -> 0.25 / 0.107
            [("S", "Rubber_Tyre")] = (1.64f, 2.21f, -0.66f, -1.15f),              // 0.2 m2: 0.14 / 0.075 -> 0.21 / 0.125
            [("M", "Alu")] = (1.35f, 2.45f, -0.35f, -1.77f),                      // 0.2 m2: 0.15 / 0.085 -> 0.21 / 0.104
            [("M", "Material.004")] = (1.48f, 3.03f, -0.20f, -1.39f),             // 85.6 m2: 0.12 / 0.076 -> 0.23 / 0.114
            [("M", "Material.006")] = (1.83f, 3.05f, -0.39f, -1.84f),             // 6.7 m2: 0.14 / 0.078 -> 0.23 / 0.141
            [("M", "Material.009")] = (2.13f, 2.70f, -0.86f, -0.85f),             // 17.5 m2: 0.10 / 0.078 -> 0.22 / 0.150
            [("M", "Material.013")] = (1.01f, 1.99f, -0.18f, -1.36f),             // 1.8 m2: 0.21 / 0.083 -> 0.24 / 0.114
            [("M", "Material.014")] = (1.72f, 2.04f, -0.70f, -0.98f),             // 1.1 m2: 0.12 / 0.073 -> 0.22 / 0.123
            [("M", "Material.015")] = (1.57f, 2.37f, -0.27f, -1.41f),             // 0.8 m2: 0.20 / 0.077 -> 0.26 / 0.106
            [("M", "Material.016")] = (1.65f, 2.70f, -0.32f, -2.11f),             // 0.8 m2: 0.14 / 0.075 -> 0.22 / 0.110
            [("M", "Material.020")] = (1.96f, 2.55f, -0.93f, -0.02f),             // 0.1 m2: 0.11 / 0.078 -> 0.23 / 0.147
            [("M", "PLAIN_CANVAS")] = (0.93f, 1.48f, 0.14f, -0.77f),              // 0.8 m2: 0.25 / 0.158 -> 0.23 / 0.148
            [("M", "PLAIN_DARK")] = (0.93f, 1.45f, 0.02f, -0.51f),                // 2.6 m2: 0.24 / 0.159 -> 0.23 / 0.148
            [("M", "PLAIN_FRAME")] = (0.99f, 1.50f, -0.30f, -0.87f),              // 0.3 m2: 0.27 / 0.160 -> 0.23 / 0.151
            [("M", "PLAIN_GLASS")] = (0.93f, 1.45f, 0.08f, -0.57f),               // 1.8 m2: 0.26 / 0.161 -> 0.23 / 0.148
            [("M", "PLAIN_GLASS_PANE")] = (0.93f, 1.55f, 0.20f, -0.92f),          // 0.7 m2: 0.23 / 0.158 -> 0.23 / 0.147
            [("L", "Alu")] = (1.01f, 1.65f, -0.16f, -1.29f),                      // 0.2 m2: 0.26 / 0.140 -> 0.23 / 0.126
            [("L", "MAT_POSTER_LEFT_BODY")] = (2.55f, 3.00f, -1.25f, -1.64f),     // 3.5 m2: 0.12 / 0.050 -> 0.23 / 0.149
            [("L", "Material.004")] = (1.05f, 2.57f, 0.11f, -1.04f),              // 24.8 m2: 0.17 / 0.112 -> 0.24 / 0.129
            [("L", "Material.004~")] = (1.61f, 4.25f, -0.22f, -0.99f),            // 27.6 m2: 0.08 / 0.029 -> 0.24 / 0.125
            [("L", "Material.009")] = (5.28f, 2.25f, -3.68f, -0.81f),             // 11.8 m2: 0.14 / 0.025 -> 0.23 / 0.134
            [("L", "Material.011")] = (1.19f, 1.76f, -0.38f, -1.32f),             // 0.1 m2: 0.22 / 0.090 -> 0.23 / 0.147
            [("L", "Material.013")] = (1.14f, 1.55f, -0.40f, -0.82f),             // 0.3 m2: 0.23 / 0.122 -> 0.23 / 0.141
            [("L", "Material.014")] = (1.18f, 1.86f, -0.56f, -0.43f),             // 1.1 m2: 0.19 / 0.113 -> 0.23 / 0.146
            [("L", "PLAIN_CANVAS")] = (0.93f, 1.45f, 0.06f, -0.64f),              // 2.7 m2: 0.27 / 0.162 -> 0.23 / 0.148
            [("L", "PLAIN_DARK")] = (0.93f, 1.45f, 0.01f, -0.57f),                // 0.9 m2: 0.24 / 0.160 -> 0.23 / 0.148
            [("L", "PLAIN_GLASS")] = (0.93f, 1.44f, 0.03f, -0.63f),               // 4.3 m2: 0.26 / 0.158 -> 0.23 / 0.148
            [("L", "PLAIN_GLASS_PANE")] = (0.93f, 1.48f, 0.00f, -0.73f),          // 1.7 m2: 0.23 / 0.158 -> 0.24 / 0.148
        };

        public static (float x, float y, float z, float w) For(string model, string part, bool apart) =>
            Table.TryGetValue((model, apart ? part + "~" : part), out var v) ? v : Game;

        public static IEnumerable<(string model, string part)> Parts => Table.Keys;

        // A part's triangles in two, or null where it stays whole: those left, in their numbers (what unfolds is cut out by
        // them), an empty triangle where one went; and those that went
        public static (int[] left, int[] apart)? Split(string model, string part, N3[] points, N2[] uvs, int[] indices)
        {
            if (!Apart.TryGetValue((model, part), out float limit))
                return null;
            var left = new int[indices.Length];
            var apart = new List<int>();
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                N2 u = uvs[b] - uvs[a], v = uvs[c] - uvs[a];
                float spread = N3.Cross(points[b] - points[a], points[c] - points[a]).Length();
                if (MathF.Sqrt(MathF.Abs(u.X * v.Y - u.Y * v.X) / MathF.Max(spread, 1e-9f)) < limit)
                {
                    apart.AddRange(new[] { a, b, c });
                    left[i] = left[i + 1] = left[i + 2] = a;
                }
                else
                    (left[i], left[i + 1], left[i + 2]) = (a, b, c);
            }
            return apart.Count == 0 ? null : (left, apart.ToArray());
        }
    }
}
