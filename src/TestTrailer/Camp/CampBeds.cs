using HarmonyLib;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Decals = Il2CppSystem.Collections.Generic.List<UnityEngine.Rendering.Universal.DecalProjector>;

namespace TestTrailer.Camping;

internal static class CampBeds
{
    private static StateCampTool tool;
    private static int partySize, told;
    private static Decals places;
    private static readonly List<DecalProjector> removed = new();
    private static readonly HashSet<int> owners = new();

    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.ShowTentDecalProjectors))]
    private static class Party
    {
        private static void Prefix() => Reset();
        private static void Postfix(StateCampTool __instance, int __0)
        {
            tool = __instance;
            partySize = __0;
        }
    }

    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.UpdatePlacementPreview))]
    private static class Preview
    {
        private static void Prefix(StateCampTool __instance) => UpdatePreview(__instance);
    }

    // Every frame the tool is open, whether or not the game drew its preview anew (0.0.49)
    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.Update))]
    private static class Frame
    {
        private static void Postfix(StateCampTool __instance)
        {
            if (tool == null || __instance.Pointer != tool.Pointer) return;
            UpdatePreview(__instance);
            // a tent place taken out stays out of sight, whatever the game does with it
            foreach (var decal in removed)
                if (decal != null && decal.gameObject.activeSelf) decal.gameObject.SetActive(false);
        }
    }

    private static bool UpdatePreview(StateCampTool instance)
    {
        var car = instance.playerCarTransform;
        if (car == null) car = Cars.Mine()?.Root;
        Vector3? here = car != null ? car.position : null;
        if (!instance.HasCursorHit) return here != null && Adjust(instance, here.Value);
        var point = instance.candidatePoint;
        // Where no camp can be put (the red circle), as out of reach of the trailer and the car, no tent will stand: the
        // trailers by the car count as they do there, so its red tent place does not come back. Asked only when it matters.
        if (here != null && Beds(point) < Beds(here.Value) && !Placeable(instance, point)) point = here.Value;
        return Adjust(instance, point);
    }

    private static int Beds(Vector3 fire)
    {
        TrailerCamp.CollectBeds(fire, owners);
        return owners.Count;
    }

    private static bool Placeable(StateCampTool instance, Vector3 point)
    {
        try
        {
            return instance.IsPlacementDistanceValid(point) && instance.IsPlacementHeightValid(point)
                && instance.HasObstacleClearance(point) && !instance.IsCampfireInWater();
        }
        catch (Exception e) { Once.Warn("camp place check", e.Message); return true; }
    }

    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.PlaceObjectIfValidPoint))]
    private static class Confirm
    {
        private static void Prefix(StateCampTool __instance)
        {
            if (UpdatePreview(__instance)) __instance.UpdatePlacementPreview();
        }
    }

    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.PerformObjectPlacement))]
    private static class Placing
    {
        private static void Prefix(StateCampTool __instance, Vector3 __0) => Adjust(__instance, __0);
    }

    private static bool Adjust(StateCampTool instance, Vector3 fire)
    {
        if (tool == null || instance.Pointer != tool.Pointer) return false;
        try
        {
            var all = instance.tentDecalProjectors;
            if (all == null) return false;
            if (places != null && places.Pointer != all.Pointer) Restore();
            places = all;
            TrailerCamp.CollectBeds(fire, owners);
            int available = all.Count + removed.Count;
            int reserved = Math.Max(0, partySize - available);
            int identified = 0;
            if (CarRoofBeds.Tool == instance.Pointer && CarRoofBeds.Owners.Count <= reserved)
            {
                owners.ExceptWith(CarRoofBeds.Owners);
                identified = CarRoofBeds.Owners.Count;
            }
            // Unknown reservations may already cover a trailer owner.
            int wanted = Math.Clamp(owners.Count - (reserved - identified), 0, available);
            bool changed = wanted != removed.Count;
            while (removed.Count < wanted)
            {
                var decal = all[all.Count - 1];
                all.RemoveAt(all.Count - 1);
                removed.Add(decal);
                if (decal != null) decal.gameObject.SetActive(false);
            }
            while (removed.Count > wanted) ReturnLast();
            if (changed && told++ < 12)
                MelonLoader.MelonLogger.Msg($"Test Trailer: camp tool: {all.Count} ground tents to place, {removed.Count} left out for trailers " +
                    $"(the place {(instance.HasCursorHit ? "hit" : "not hit")}, {(Cars.Mine() is { } c && c.Root != null ? $"{Vector3.Distance(c.Root.position, instance.candidatePoint):0.0} m from the car" : "no car")})");
            return changed;
        }
        catch (Exception e) { Once.Warn("trailer camp beds", e.Message); return false; }
    }

    private static void ReturnLast()
    {
        var decal = removed[removed.Count - 1];
        removed.RemoveAt(removed.Count - 1);
        if (decal == null) return;
        places.Add(decal);
        decal.gameObject.SetActive(true);
    }

    private static void Restore()
    {
        while (removed.Count > 0) ReturnLast();
        places = null;
    }

    [HarmonyPatch(typeof(StateCampTool), nameof(StateCampTool.HideTentDecalProjectors))]
    private static class Hiding
    {
        private static void Prefix(StateCampTool __instance)
        {
            if (tool != null && tool.Pointer == __instance.Pointer) Reset();
        }
    }

    internal static void Reset()
    {
        try { Restore(); }
        finally { tool = null; places = null; told = 0; removed.Clear(); CarRoofBeds.Clear(); }
    }
}
