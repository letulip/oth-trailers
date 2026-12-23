using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace TestTrailer.Camping;

internal sealed class RoofTent : ITrailerTent
{
    public Rig Rig { get; }
    // The kitchen's drawer (spec 46): out with the tent where there is room for it, null when it could not be made
    private readonly FoldOut kitchen;
    private bool kitchenOut;
    private readonly MeshRenderer body;
    private readonly Mesh bodyMesh;
    private readonly int slot;
    private readonly int[] original;
    private readonly Transform frame;
    private readonly GameObject open;
    private readonly MeshRenderer renderer;
    private readonly Mesh mesh;
    private readonly Material fabric;
    private readonly MaterialPropertyBlock dirt = new();
    private readonly Room room;
    private static Texture2D atlas;
    private Spec spec;
    private Unfold animation;
    private Il2CppStructArray<Vector3> points;
    private Bounds bounds;
    private float progress;
    private double nextDirt;
    internal bool Raised => progress > 0;
    public Vector3 Position => frame.position;

    public RoofTent(Rig rig, FoldOut kitchen)
    {
        Rig = rig;
        this.kitchen = kitchen;
        room = new Room(rig);
        body = rig.ModelRenderer;
        bodyMesh = body.GetComponent<MeshFilter>().sharedMesh;
        var model = rig.Preset.Model;
        slot = model.Parts.FindIndex(p => p.material == "BEIGE");
        if (slot < 0) throw new InvalidDataException("The S tent cover is missing");
        original = model.Parts[slot].indices;
        var min = new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
        var max = -min;
        foreach (int i in original)
        {
            var p = Rig.U(model.Positions[i]);
            min = Vector3.Min(min,p);
            max = Vector3.Max(max,p);
        }
        if (min.y <= model.Height || max.x-min.x < 1 || max.z-min.z < 1)
            throw new InvalidDataException("Unexpected S tent cover bounds");

        spec = new Spec { A=max.x-min.x, H=max.z-min.z, Closed=max.y-min.y, Awning=true, CabEnd=0 };
        // The body renderer is scaled x100. Its parent uses the original trailer space in metres.
        EnsureAtlas();
        open = new GameObject("Trailer roof tent");
        open.SetActive(false);
        open.layer = body.gameObject.layer;
        frame = open.transform;
        frame.SetParent(body.transform.parent,false);
        frame.localRotation = Quaternion.Euler(0,180,0);
        frame.localPosition = new Vector3(max.x,rig.Layout.FloorY+min.y,rig.Layout.Front+(min.z+max.z)*0.5f);
        var cover = body.sharedMaterials[slot];
        fabric = new Material(cover) { name="Trailer tent fabric" };
        foreach (var key in new[]{"_Main_Texture","_Livery_Texture","_MainTex","_BaseMap"})
            if (fabric.HasProperty(key)) fabric.SetTexture(key,atlas);
        if (fabric.HasProperty("_AO_Texture")) fabric.SetTexture("_AO_Texture",Texture2D.whiteTexture);
        Look.SetColour(fabric, Color.white);
        Look.SetSnowScale(fabric, SnowScale.Game);
        mesh = new Mesh { name="Trailer tent" };
        mesh.MarkDynamic();
        open.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = open.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new Il2CppReferenceArray<Material>(new[]{fabric,cover});
    }

    private static void EnsureAtlas()
    {
        if (atlas != null) return;
        using var s=typeof(RoofTent).Assembly.GetManifestResourceStream("OverlandTrailers.Tent.png");
        using var bytes=new MemoryStream();
        s.CopyTo(bytes);
        var image=new Texture2D(2,2,TextureFormat.RGBA32,true,false);
        if (!ImageConversion.LoadImage(image,bytes.ToArray(),true))
        {
            UObject.Destroy(image);
            throw new InvalidDataException("Cannot decode the tent fabric");
        }
        image.wrapMode=TextureWrapMode.Clamp;
        image.filterMode=FilterMode.Trilinear;
        image.hideFlags=HideFlags.DontUnloadUnusedAsset;
        atlas=image;
    }

    internal static void ReleaseAtlas() { if(atlas!=null) UObject.Destroy(atlas); atlas=null; }

    public float Lean => Vector3.Angle(frame.up,Vector3.up);

    public bool CanOpen(out string reason)
    {
        reason = "The trailer leans too far";
        if (Lean > 30) return false;
        float a=spec.A;
        // Cast along the slanted ladder, so its foot meets the actual hillside.
        var top=frame.TransformPoint(new Vector3(1.62f*a,0,0));
        var down=frame.TransformDirection(new Vector3(0.24f,-1,0)).normalized;
        int count=Rig.Scene.Raycast(top,down,Rig.Hits,4.2f,Rig.GroundMask,QueryTriggerInteraction.Ignore);
        float distance=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var hit=Rig.Hits[i];
            if (Rig.IsGround(hit) && hit.normal.y>0.35f) distance=Math.Min(distance,hit.distance);
        }
        float drop=distance/MathF.Sqrt(1+0.24f*0.24f);
        reason="No ground in reach of the ladder";
        if (drop < 0.3f || drop > 4f) return false;
        float left=-0.44f*(2*a/3.11f), right=2*a+0.07f;
        // Include the arc of the lid during the book phase.
        float height=MathF.Max(a+spec.Closed/2+0.1f,1.35f);
        reason="No room for the roof tent or ladder";
        if(Blocked(new Vector3((left+right)/2,(height+0.08f)/2,0),new Vector3((right-left)/2,(height-0.08f)/2,spec.H/2+0.12f))) return false;
        if(drop>0.4f && Blocked(new Vector3(1.62f*a+0.12f*drop,-drop/2+0.15f,0),new Vector3(0.12f*drop+0.08f,(drop-0.3f)/2,0.27f))) return false;
        spec.Drop=drop;
        reason=null;
        return true;
    }

    private bool Blocked(Vector3 center, Vector3 half) => room.Blocked(frame.TransformPoint(center),half,frame.rotation);

    public void Resume(ITrailerTent was)
    {
        if (was is not RoofTent before || !before.Raised) return;
        spec.Drop=before.spec.Drop;
        CanOpen(out _);             // the ladder's drop as it stands now
        kitchen?.Resume(before.kitchen);
        Step(before.progress);
    }

    public void Animate(bool up) => Step(Mathf.MoveTowards(progress,up?1:0,Time.unscaledDeltaTime/3f));

    private void Step(float next)
    {
        if (progress==0 && next>0)
        {
            var shape=Shape.Build(spec);
            animation=new Unfold(shape,spec);
            points=new Il2CppStructArray<Vector3>(animation.Count);
            var (min,max)=animation.Bounds();
            bounds=new Bounds((min+max)*0.5f,max-min);
            mesh.Clear();
            mesh.vertices=shape.Positions.ToArray();
            mesh.uv=shape.Uvs.ToArray();
            mesh.subMeshCount=2;
            mesh.SetTriangles(shape.Triangles.ToArray(),0);
            mesh.SetTriangles(shape.Cover.ToArray(),1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
        }
        if(kitchen!=null && (next>0 || progress>0))
        {
            if(progress==0) kitchenOut=kitchen.KitchenRoom();
            kitchen.Show(kitchenOut?next:0);
        }
        if(next!=progress)
        {
            if(next>0)
            {
                animation.At(next).AsSpan().CopyTo(points.AsSpan());
                mesh.vertices=points;
                mesh.RecalculateNormals();
                mesh.bounds=bounds;
            }
            if(progress==0 || next==0)
            {
                bodyMesh.SetTriangles(next>0?Array.Empty<int>():original,slot,false);
                open.SetActive(next>0);
                nextDirt=0;
            }
            progress=next;
        }
        if(progress>0 && Time.unscaledTimeAsDouble>=nextDirt)
        {
            body.GetPropertyBlock(dirt);
            renderer.SetPropertyBlock(dirt);
            nextDirt=Time.unscaledTimeAsDouble+0.5;
        }
    }

    public void Dispose()
    {
        kitchen?.Dispose();
        if(Raised && bodyMesh!=null) bodyMesh.SetTriangles(original,slot,false);
        if(open!=null) {open.SetActive(false); UObject.Destroy(open);}
        if(mesh!=null) UObject.Destroy(mesh);
        if(fabric!=null) UObject.Destroy(fabric);
    }
}
