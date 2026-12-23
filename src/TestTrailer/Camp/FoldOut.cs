using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Camping;

// A trailer's baked parts that move (spec 46): M's and L's roof with its canvas, the awning on its legs, and the
// kitchen's drawer every size has. The body's own lid and hatch are taken out of its mesh while these are drawn.
internal sealed class FoldOut : IDisposable
{
    private sealed class Moving
    {
        public FoldKind Kind;
        public bool Body;                // a cut of the body: its own material, always in place of what was cut
        public int Leg;
        public GameObject Go;
        public MeshRenderer Renderer;
        public List<(string name, bool worn)> Wears;
        public Il2CppReferenceArray<Material> Materials;
    }

    private const float LegMin = 0.6f, LegMax = 3.2f, LegReach = 4f;

    private readonly Rig rig;
    private readonly Fold fold;
    private readonly MeshRenderer body;
    private readonly Mesh bodyMesh;
    private readonly Transform space;
    private readonly List<Moving> moving = new();
    private readonly Dictionary<int, int[]> whole = new(), rest = new();
    private readonly MaterialPropertyBlock dirt = new();
    private readonly Room room;
    private readonly float[] legs;
    private float shown;
    private double nextDirt;

    // Null, with why, when this trailer has nothing that unfolds
    public static FoldOut Make(Rig rig, out string why)
    {
        var fold = Fold.Get(rig.Preset.Name, out why);
        return fold == null ? null : new FoldOut(rig, fold);
    }

    private FoldOut(Rig rig, Fold fold)
    {
        this.rig = rig;
        this.fold = fold;
        body = rig.ModelRenderer;
        bodyMesh = body.GetComponent<MeshFilter>().sharedMesh;
        space = body.transform.parent;
        room = new Room(rig);
        legs = fold.Legs.ConvertAll(l => l.Length).ToArray();
        var model = rig.Preset.Model;
        foreach (var (kind, part, triangles) in fold.Cuts)
        {
            int slot = Slot(part);
            var all = model.Parts[slot].indices;
            var cut = new HashSet<int>(triangles);
            var left = new List<int>();
            var mine = new List<int>();
            for (int i = 0; i < all.Length; i++)
                (cut.Contains(i / 3) ? mine : left).Add(all[i]);
            whole[slot] = all;
            rest[slot] = left.ToArray();
            Add(new Moving { Kind = kind, Body = true, Wears = new() { (part, true) } },
                model.Positions, model.Normals, model.Uvs, new() { mine.ToArray() }, null);
        }
        int leg = 0;
        foreach (var piece in fold.Pieces)
            Add(new Moving { Kind = piece.Kind, Leg = piece.Kind == FoldKind.Leg ? leg++ : 0, Wears = piece.Groups.ConvertAll(g => (g.Name, g.Worn)) },
                piece.Positions, piece.Normals, piece.Uvs, piece.Groups.ConvertAll(g => g.Indices), piece.Groups);
    }

    private int Slot(string part)
    {
        int slot = rig.Preset.Model.Parts.FindIndex(p => p.material == part);
        if (slot < 0)
            throw new InvalidDataException($"the body has no part '{part}'");
        return slot;
    }

    // One moving part: only the vertices its triangles use, a submesh per list
    private void Add(Moving part, N3[] points, N3[] normals, System.Numerics.Vector2[] uvs, List<int[]> lists,
        List<(string Name, bool Worn, float R, float G, float B, int[] Indices)> groups)
    {
        var index = new Dictionary<int, int>();
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var uv = new List<Vector2>();
        var mesh = new Mesh { name = "Trailer fold " + part.Kind };
        var own = lists.ConvertAll(list => Array.ConvertAll(list, i =>
        {
            if (!index.TryGetValue(i, out int at))
            {
                index[i] = at = v.Count;
                v.Add(Rig.U(points[i]));
                n.Add(Rig.U(normals[i]));
                uv.Add(new Vector2(uvs[i].X, uvs[i].Y));
            }
            return at;
        }));
        mesh.vertices = v.ToArray();
        mesh.normals = n.ToArray();
        mesh.uv = uv.ToArray();
        mesh.subMeshCount = own.Count;
        for (int i = 0; i < own.Count; i++)
            mesh.SetTriangles(own[i], i);
        mesh.RecalculateBounds();
        var materials = new Material[own.Count];
        var worn = body.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
            materials[i] = part.Wears[i].worn ? worn[Slot(part.Wears[i].name)] : Coloured(worn, groups[i].Name, groups[i].R, groups[i].G, groups[i].B);
        part.Materials = new Il2CppReferenceArray<Material>(materials);
        part.Go = rig.MovingPart("Trailer fold " + part.Kind, mesh, materials);
        part.Renderer = part.Go.GetComponent<MeshRenderer>();
        part.Renderer.sharedMaterials = part.Materials;
        part.Go.SetActive(false);
        moving.Add(part);
    }

    // The car's paint in a colour of the author's: the body's dirt, none of its shadow map (these parts' layout is their own)
    private Material Coloured(Il2CppReferenceArray<Material> worn, string name, float r, float g, float b)
    {
        int frame = rig.Preset.Model.Parts.FindIndex(p => p.material is "Material.004" or "Charcoal");
        var material = Look.Tinted(worn[Math.Max(0, frame)], r, g, b, "fold " + name);
        Look.SetMask(material, Look.MaskKind.Paint);
        Look.SetSnowScale(material, SnowScale.Game);
        if (material.HasProperty("_AO_Texture"))
            material.SetTexture("_AO_Texture", Texture2D.whiteTexture);
        rig.Own(material);
        return material;
    }

    private Vector3 At(float x, float y, float z) =>
        space.TransformPoint(new Vector3(x, rig.Layout.FloorY + y, rig.Layout.Front + z));

    public Vector3 Position => At(0f, 0f, -rig.Preset.Model.Length / 2f);
    public float Lean => Vector3.Angle(space.up, Vector3.up);

    private bool Blocked(float x0, float x1, float y0, float y1, float z0, float z1) =>
        room.Blocked(At((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f),
            new Vector3(Math.Abs(x1 - x0) / 2f, (y1 - y0) / 2f, Math.Abs(z1 - z0) / 2f), space.rotation);

    // Whether there is room for the drawer beside the wall
    public bool KitchenRoom() =>
        !Blocked(fold.RoomLow.X, fold.RoomHigh.X, fold.RoomLow.Y, fold.RoomHigh.Y, fold.RoomLow.Z, fold.RoomHigh.Z);

    // Whether the whole of it can open here: level enough, ground under the awning's legs, nothing in its way
    public bool CanOpen(out string reason)
    {
        reason = "The trailer leans too far";
        if (Lean > 30f)
            return false;
        reason = "No level ground under the awning";
        for (int i = 0; i < legs.Length; i++)
        {
            var leg = fold.Legs[i];
            int count = rig.Scene.Raycast(At(leg.X, leg.Top, leg.Z), -space.up, rig.Hits, LegReach, rig.GroundMask, QueryTriggerInteraction.Ignore);
            float ground = float.PositiveInfinity;
            for (int h = 0; h < count && h < rig.Hits.Length; h++)
                if (rig.IsGround(rig.Hits[h]))
                    ground = Math.Min(ground, rig.Hits[h].distance);
            if (ground < LegMin || ground > LegMax)
                return false;
            legs[i] = ground + 0.03f;
        }
        float half = rig.Preset.Model.Width / 2f, length = rig.Preset.Model.Length, top = rig.Preset.Model.Height;
        reason = "No room for the roof";
        if (Blocked(-half, half, top + 0.05f, top + fold.Rise, -length, 0f))
            return false;
        reason = "No room for the awning";
        if (Blocked(fold.OuterX, fold.WallX, fold.HangY - 0.55f, fold.HangY + 0.05f, fold.AwningZ0, fold.AwningZ1))
            return false;
        reason = "No room for the kitchen";
        if (!KitchenRoom())
            return false;
        reason = null;
        return true;
    }

    // Everything where it is at a time from 0 (folded) to 1 (open)
    public void Show(float t)
    {
        if (body == null || bodyMesh == null)
            return;
        if (t != shown)
        {
            bool opening = shown == 0f, closing = t == 0f;
            if (opening || closing)
            {
                foreach (var (slot, all) in whole)
                    bodyMesh.SetTriangles(closing ? all : rest[slot], slot, false);
                nextDirt = 0;
                MelonLogger.Msg($"Test Trailer: unfolding: {rig.Preset.Name} {(closing ? "folded" : "opening")}" +
                                (legs.Length > 0 && !closing ? $" (the awning's legs {string.Join(" and ", Array.ConvertAll(legs, l => l.ToString("0.00")))} m)" : ""));
            }
            var pose = FoldPose.At(t);
            foreach (var part in moving)
            {
                var (scale, pivot, shift, visible) = pose.Place(fold, part.Kind, part.Leg, part.Kind == FoldKind.Leg ? legs[part.Leg] : 1f, part.Body);
                visible &= !closing;
                if (part.Go.activeSelf != visible)
                    part.Go.SetActive(visible);
                if (visible)
                    rig.PlaceMoving(part.Go.transform, scale, pivot, shift);
            }
            shown = t;
        }
        if (shown > 0f && Time.unscaledTimeAsDouble >= nextDirt)
        {
            body.GetPropertyBlock(dirt);
            foreach (var part in moving)
                part.Renderer.SetPropertyBlock(dirt);
            nextDirt = Time.unscaledTimeAsDouble + 0.5;
        }
    }

    // Open as the one before it (the same trailer built anew at a hitching): its legs as they stood where they cannot be
    // measured now, its drawer out
    public void Resume(FoldOut was)
    {
        if (was != null && was.legs.Length == legs.Length)
            Array.Copy(was.legs, legs, legs.Length);
    }

    // The meshes, the materials and the objects go with the rig
    public void Dispose()
    {
        if (shown > 0f && body != null && bodyMesh != null)
            Show(0f);
    }
}

// M's and L's: the whole of it as one tent
internal sealed class PopTop : ITrailerTent
{
    private readonly FoldOut fold;
    private float progress;
    public Rig Rig { get; }

    public PopTop(Rig rig, FoldOut fold)
    {
        Rig = rig;
        this.fold = fold;
    }

    public Vector3 Position => fold.Position;
    public float Lean => fold.Lean;
    public bool CanOpen(out string reason) => fold.CanOpen(out reason);

    public void Resume(ITrailerTent was)
    {
        if (was is not PopTop before || before.progress <= 0f)
            return;
        fold.Resume(before.fold);
        fold.CanOpen(out _);        // its legs to the ground as it stands now
        progress = before.progress;
        fold.Show(progress);
    }

    public void Animate(bool up)
    {
        progress = Mathf.MoveTowards(progress, up ? 1f : 0f, Time.unscaledDeltaTime / 3f);
        fold.Show(progress);
    }

    public void Dispose() => fold.Dispose();
}

internal interface ITrailerTent : IDisposable
{
    Rig Rig { get; }
    Vector3 Position { get; }
    float Lean { get; }
    bool CanOpen(out string reason);
    void Animate(bool up);
    // Takes over how far the same trailer's earlier tent was open (spec 48), at once
    void Resume(ITrailerTent was);
}

// Whether something other than the trailer stands in a box
internal sealed class Room
{
    private readonly Rig rig;
    private readonly Il2CppReferenceArray<Collider> found = new(32);
    private readonly int mask = LayerMask.GetMask(new[] { "Default", "Car", "BrokenCar", "Tree", "Rock", "CampableRock", "Objects" });

    public Room(Rig rig) => this.rig = rig;

    public bool Blocked(Vector3 center, Vector3 half, Quaternion rotation)
    {
        int n = rig.Scene.OverlapBox(center, half, found, rotation, mask, QueryTriggerInteraction.Ignore);
        if (n == found.Length)
            return true;
        for (int i = 0; i < n; i++)
        {
            var hit = found[i];
            if (hit != null && !hit.transform.IsChildOf(rig.Root))
                return true;
        }
        return false;
    }
}
