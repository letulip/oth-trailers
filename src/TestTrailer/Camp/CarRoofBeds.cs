using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine.Rendering.Universal;

namespace TestTrailer.Camping;

// UnfoldingTent reuses a stock decal for a successful car reservation and clones one for a
// blocked car. Observe those decisions once per preview so a car and trailer share one bed.
internal static class CarRoofBeds
{
    internal static readonly HashSet<int> Owners = new();
    private static readonly HashSet<IntPtr> vanilla = new();
    private static StateCampTool current;
    private static FieldInfo car;
    private static MethodInfo player, worn;
    private static PropertyInfo open;
    internal static bool Loaded => worn != null;
    internal static IntPtr Tool { get; private set; }

    internal static void Initialize(HarmonyLib.Harmony harmony)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "UnfoldingTent");
        if (mod == null) return;
        try
        {
            var tent = mod.GetType("UnfoldingTent.Tent", true);
            car = AccessTools.Field(tent, "_car");
            player = AccessTools.Method(car.FieldType, "Player", new[] { typeof(UnityEngine.Transform) });
            worn = AccessTools.Method(mod.GetType("UnfoldingTent.Tents", true), "WornByPlayers");
            open = AccessTools.Property(car.FieldType, "AnyOpen");
            var mark = AccessTools.Method(tent, "Mark");
            var reduce = AccessTools.Method(mod.GetType("UnfoldingTent.CampTool", true), "Reduce");
            if (player == null || mark == null || reduce == null) return;
            harmony.Patch(mark, prefix: new HarmonyMethod(typeof(CarRoofBeds), nameof(Mark)));
            harmony.Patch(reduce, prefix: new HarmonyMethod(typeof(CarRoofBeds), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(CarRoofBeds), nameof(End)));
        }
        catch (Exception e) { Once.Warn("car roof bed integration", e.Message); }
    }

    internal static void AddOpenOwners(HashSet<int> owners)
    {
        if (worn == null || open == null || player == null) return;
        var args = new object[] { null };
        if (worn.Invoke(null, args) is not System.Collections.IEnumerable cars) return;
        foreach (System.Runtime.CompilerServices.ITuple pair in cars)
        {
            var vehicle = pair[0];
            if ((bool)open.GetValue(vehicle) && player.Invoke(vehicle, args) is int owner && owner >= 0)
                owners.Add(owner);
        }
    }

    private static void Begin(StateCampTool __0)
    {
        Clear();
        current = __0;
        Tool = current.Pointer;
        var places = current.tentDecalProjectors;
        if (places != null)
            for (int i = 0; i < places.Count; i++)
                if (places[i] != null) vanilla.Add(places[i].Pointer);
    }

    private static void Mark(object __instance, DecalProjector __0)
    {
        if (current == null || __0 == null || !vanilla.Remove(__0.Pointer)) return;
        try
        {
            int owner = (int)player.Invoke(car.GetValue(__instance), new object[] { current.playerCarTransform });
            if (owner >= 0) Owners.Add(owner);
        }
        catch (Exception e) { Once.Warn("car roof bed owner", e.Message); }
    }

    private static void End() { current = null; vanilla.Clear(); }
    internal static void Clear() { End(); Tool = IntPtr.Zero; Owners.Clear(); }
}
