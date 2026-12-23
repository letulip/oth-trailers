using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N2 = System.Numerics.Vector2;
using UObject = UnityEngine.Object;

namespace TrailerLiveries;

internal sealed class PaintTarget : IDisposable
{
    private sealed class Slot
    {
        public Material Material;
        public string Name;
        public int Rgb;
        public int[] Faces;
        public (string key, Texture original)[] Maps;
        public (string key, Color original)[] Tints;

        public void Set(Texture texture)
        {
            if (Material == null) return;
            foreach (var (key, original) in Maps) Material.SetTexture(key, texture != null ? texture : original);
            foreach (var (key, original) in Tints) Material.SetColor(key, texture != null ? Color.white : original);
        }
    }

    private readonly List<Slot> slots = new();
    private readonly N2[] uvs;
    private readonly MeshRenderer body;
    private Dictionary<Slot, Texture2D> active = new();
    public string Size { get; }
    public bool Alive => body != null;

    public PaintTarget(string size, MeshRenderer body, List<(float r, float g, float b, float a, string name, int[] indices)> parts, N2[] uvs)
    {
        Size = size; this.body = body; this.uvs = uvs;
        var materials = body.sharedMaterials;
        if (materials.Length != parts.Count) throw new InvalidOperationException("Body material slots differ from TestTrailer's model");
        for (int i = 0; i < parts.Count; i++)
        {
            var p = parts[i]; var m = materials[i];
            // Lamp slots are replaced by the base mod. Material.013 is the window on M and L. The PLAIN_ parts (spec 53:
            // the awning's bag, reflectors, windows) lie on no atlas.
            if (m == null || p.name == "Material.013" || p.name.StartsWith("PLAIN_", StringComparison.Ordinal) || p.name.StartsWith("LAMP_", StringComparison.Ordinal)) continue;
            if (m.name != "TestTrailer " + p.name) continue;
            string[] keys = m.HasProperty("_Main_Texture") ? new[] { "_Main_Texture", "_Livery_Texture" } : new[] { "_BaseMap", "_MainTex" };
            var maps = keys.Where(k => m.HasProperty(k)).Select(k => (k, m.GetTexture(k))).ToArray();
            if (maps.Length == 0) continue;
            slots.Add(new Slot
            {
                Material = m,
                Name = p.name,
                Faces = p.indices,
                Rgb = ((int)MathF.Round(p.r * 255) << 16) | ((int)MathF.Round(p.g * 255) << 8) | (int)MathF.Round(p.b * 255),
                Maps = maps,
                Tints = new[] { "_BaseColor", "_Color" }.Where(k => m.HasProperty(k)).Select(k => (k, m.GetColor(k))).ToArray()
            });
        }
        if (!slots.Any(s => Design.MainPanel(Size, s.Name))) throw new InvalidOperationException("No matching trailer paint materials for " + Size);
    }

    public void Apply(Design design)
    {
        var next = new Dictionary<Slot, Texture2D>();
        var created = new List<Texture2D>();
        try
        {
            if (design.Rgb is int rgb)
            {
                var tex = NewTexture(1, false, created);
                tex.SetPixels32(new Color32[] { new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255) });
                tex.Apply(false, true);
                foreach (var s in slots.Where(s => Design.MainPanel(Size, s.Name))) next.Add(s, tex);
            }
            else if (design != Design.Sand)
                PrepareArt(design, next, created);

            // Every texture is ready before touching the rig. Restore the previous selection on failure.
            try
            {
                foreach (var slot in slots)
                    if (next.ContainsKey(slot) || active.ContainsKey(slot)) slot.Set(next.GetValueOrDefault(slot));
            }
            catch
            {
                foreach (var slot in slots)
                    if (next.ContainsKey(slot) || active.ContainsKey(slot)) slot.Set(active.GetValueOrDefault(slot));
                throw;
            }
            foreach (var old in active.Values.Distinct()) UObject.Destroy(old);
            active = next;
            created.Clear();
        }
        finally
        {
            foreach (var t in created) UObject.Destroy(t);
        }
    }

    private void PrepareArt(Design design, Dictionary<Slot, Texture2D> next, List<Texture2D> created)
    {
        var bytes = design.ReadPng(Size);
        var src = NewTexture(2, true, created);
        if (!ImageConversion.LoadImage(src, new Il2CppStructArray<byte>(bytes), false)) throw new InvalidDataException("Unity could not decode the PNG");
        var pixels = src.GetPixels32();
        var art = MemoryMarshal.AsBytes(pixels.AsSpan());
        int width = src.width;
        var tiles = Pixels.PaintedTiles(art, width, out bool opaque);
        if (opaque)
        {
            src.Apply(true, true);
            foreach (var slot in slots) next.Add(slot, src);
            return;
        }
        var byColor = new Dictionary<int, Texture2D>();
        Il2CppStructArray<Color32> buffer = null;
        foreach (var slot in slots)
        {
            // The supplied stripe artwork was drawn on one wall material per model.
            // Artist PNGs can cover any paintable material.
            if (design.Id == "stripes" && slot.Name != (Size == "S" ? "Dark_Green_Greyw/Wrap" : "Material.009")) continue;
            if (!Pixels.Touches(tiles, uvs, slot.Faces, width)) continue;
            if (!byColor.TryGetValue(slot.Rgb, out var tex))
            {
                buffer ??= new Il2CppStructArray<Color32>(pixels.Length);
                Pixels.Composite(art, MemoryMarshal.AsBytes(buffer.AsSpan()), slot.Rgb);
                tex = NewTexture(width, true, created);
                tex.SetPixels32(buffer);
                tex.Apply(true, true);
                byColor.Add(slot.Rgb, tex);
            }
            next.Add(slot, tex);
        }
        GC.KeepAlive(pixels);
        created.Remove(src);
        UObject.Destroy(src);
    }

    private static Texture2D NewTexture(int size, bool mip, List<Texture2D> owned)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, mip, false);
        owned.Add(tex);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = mip ? FilterMode.Trilinear : FilterMode.Bilinear;
        return tex;
    }

    public void Dispose()
    {
        if (Alive) foreach (var slot in active.Keys) slot.Set(null);
        foreach (var t in active.Values.Distinct()) UObject.Destroy(t);
        active.Clear();
    }
}
