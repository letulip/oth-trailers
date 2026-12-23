using System.Collections;
using System.Reflection;
using UnityEngine;
using N2 = System.Numerics.Vector2;

namespace TrailerLiveries;

// TestTrailer 0.0.38 exposes no public mod API. Keep all access to its internal types here.
internal sealed class TrailerBridge
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private readonly FieldInfo mine, drawn, ghostItem, ghostRig, owner, renderer, preset, model, name, parts, uvs;
    private readonly PropertyInfo keeperRig, seat, me;
    public readonly Func<bool> Driving;
    public readonly Action<string> Say;

    public TrailerBridge(Assembly assembly)
    {
        Type TypeOf(string type) => assembly.GetType("TestTrailer." + type, true);
        FieldInfo Field(string type, string member) => TypeOf(type).GetField(member, Members) ?? throw new MissingFieldException(type, member);
        PropertyInfo Prop(string type, string member) => TypeOf(type).GetProperty(member, Members) ?? throw new MissingMemberException(type, member);
        mine = Field("Trailer", "_mine"); keeperRig = Prop("Keeper", "Rig");
        seat = Prop("Coop", "Seat"); me = Prop("Coop", "Me"); drawn = Field("Ghosts", "Drawn");
        ghostItem = Field("Ghosts+Ghost", "Item"); ghostRig = Field("Ghosts+Ghost", "Rig"); owner = Field("Coop+Listed", "Owner");
        renderer = Field("Rig", "_modelRenderer"); preset = Field("Rig", "Preset");
        name = Field("Preset", "Name"); model = Field("Preset", "Model");
        parts = Field("TrailerModel", "Parts"); uvs = Field("TrailerModel", "Uvs");
        Driving = TypeOf("Keys").GetMethod("Driving", Members).CreateDelegate<Func<bool>>();
        Say = TypeOf("Look").GetMethod("Say", Members).CreateDelegate<Action<string>>();
    }

    public object OwnedRig()
    {
        if (seat.GetValue(null).ToString() != "Guest")
        {
            var keeper = mine.GetValue(null);
            return keeper == null ? null : keeperRig.GetValue(keeper);
        }
        int local = (int)me.GetValue(null);
        if (local < 0) return null;
        foreach (var ghost in ((IDictionary)drawn.GetValue(null)).Values)
        {
            var item = ghostItem.GetValue(ghost);
            if (item != null && (int)owner.GetValue(item) == local) return ghostRig.GetValue(ghost);
        }
        return null;
    }

    public PaintTarget Bind(object rig)
    {
        if (rig == null) return null;
        var body = (MeshRenderer)renderer.GetValue(rig);
        var settings = preset.GetValue(rig);
        var mesh = model.GetValue(settings);
        if (body == null || mesh == null) return null;
        return new PaintTarget((string)name.GetValue(settings), body,
            (List<(float, float, float, float, string, int[])>)parts.GetValue(mesh), (N2[])uvs.GetValue(mesh));
    }
}
