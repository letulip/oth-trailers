using System.Numerics;

namespace TrailerLiveries;

internal static class Pixels
{
    // UV0 and Unity's pixel arrays both start at the bottom-left corner.
    private const int Grid = 64;
    private static readonly float[] Linear = Enumerable.Range(0, 256).Select(i =>
    {
        double c = i / 255d;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }).ToArray();
    private static readonly byte[] Srgb = Enumerable.Range(0, 65536).Select(i =>
    {
        double c = i / 65535d;
        return (byte)Math.Round(255 * (c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055));
    }).ToArray();

    public static void Composite(ReadOnlySpan<byte> art, Span<byte> result, int rgb)
    {
        byte r = (byte)(rgb >> 16), g = (byte)(rgb >> 8), b = (byte)rgb;
        for (int i = 0; i < art.Length; i += 4)
        {
            byte alpha = art[i + 3];
            result[i] = Blend(r, art[i], alpha);
            result[i + 1] = Blend(g, art[i + 1], alpha);
            result[i + 2] = Blend(b, art[i + 2], alpha);
            result[i + 3] = 255;
        }
    }

    private static byte Blend(byte background, byte foreground, byte alpha)
    {
        if (alpha == 0) return background;
        if (alpha == 255) return foreground;
        float value = Linear[background] + (Linear[foreground] - Linear[background]) * (alpha / 255f);
        return Srgb[(int)(Math.Clamp(value, 0, 1) * 65535 + 0.5f)];
    }

    public static bool[] PaintedTiles(ReadOnlySpan<byte> rgba, int width, out bool opaque)
    {
        var tiles = new bool[Grid * Grid];
        opaque = true;
        for (int y = 0, i = 3; y < width; y++)
        {
            int row = y * Grid / width * Grid;
            for (int x = 0; x < width; x++, i += 4)
            {
                byte a = rgba[i];
                if (a != 0) tiles[row + x * Grid / width] = true;
                if (a != 255) opaque = false;
            }
        }
        return tiles;
    }

    // Conservative triangle bounds include a filtering margin. False positives only cost a texture.
    public static bool Touches(bool[] tiles, Vector2[] uv, int[] faces, int width)
    {
        int Cell(float value) => Math.Clamp((int)MathF.Floor(value * Grid), 0, Grid - 1);
        float pad = 1f / width;
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = uv[faces[i]]; var b = uv[faces[i + 1]]; var c = uv[faces[i + 2]];
            var lo = Vector2.Min(a, Vector2.Min(b, c)); var hi = Vector2.Max(a, Vector2.Max(b, c));
            int right = Cell(hi.X + pad), top = Cell(hi.Y + pad), left = Cell(lo.X - pad);
            for (int y = Cell(lo.Y - pad); y <= top; y++)
                for (int x = left; x <= right; x++)
                    if (tiles[y * Grid + x]) return true;
        }
        return false;
    }
}
