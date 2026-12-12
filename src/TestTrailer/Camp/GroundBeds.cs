using Il2Cpp;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace TestTrailer.Camping;

// A camp placed on another client may already contain networked ground tents. Only hide a
// visible surplus locally. Leave their network objects and the camp manager's teardown intact.
internal static class GroundBeds
{
    private static readonly HashSet<int> trailers = new();
    private static readonly List<Renderer> hidden = new();
    private static bool active;
    private static int attempts, hiddenTents;
    private static double nextLook;

    internal static void Tick(bool outdoor, Vector3 fire)
    {
        if (!outdoor)
        {
            if (active) Reset();
            return;
        }
        double now = Time.unscaledTimeAsDouble;
        if (!active)
        {
            TrailerCamp.CollectBeds(fire, trailers);
            active = true;
            // Let UnfoldingTent finish its three visibility passes when both mods are present.
            nextLook = now + (CarRoofBeds.Loaded ? 3.0 : 0.35);
        }
        if (trailers.Count == 0 || attempts >= 3 || now < nextLook) return;
        attempts++;
        nextLook = now + 1.5;
        try { HideSurplus(fire); }
        catch (Exception e) { Once.Warn("trailer camp ground tents", e.Message); }
    }

    private static void HideSurplus(Vector3 fire)
    {
        var runner = Probe.Runner();
        if (runner == null) return;
        var party = new HashSet<int>();
        var players = runner.ActivePlayers.GetEnumerator();
        var iterator = players.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (iterator.MoveNext()) party.Add(players.Current.Raw);
        if (party.Count == 0) return;

        var covered = new HashSet<int>(trailers);
        if (party.Count == 1 && covered.Remove(-1)) covered.UnionWith(party);
        CarRoofBeds.AddOpenOwners(covered);
        covered.IntersectWith(party);

        var positions = new List<Vector3>();
        foreach (var (rig, owner) in Trailer.CampRigs())
            if (rig != null && !rig.Gone && rig.Root != null && trailers.Contains(owner) &&
                (covered.Contains(owner) || (owner == -1 && party.Count == 1)))
                positions.Add(rig.Place);
        if (positions.Count == 0) return;

        var ground = new List<(float distance, Renderer[] renderers)>();
        foreach (var tent in UObject.FindObjectsByType<TentAnimation>(FindObjectsSortMode.None))
        {
            if (tent == null || Vector3.Distance(tent.transform.position, fire) > 20f) continue;
            var visible = tent.GetComponentsInChildren<Renderer>(true)
                .Where(r => r != null && r.enabled && !r.forceRenderingOff).ToArray();
            if (visible.Length == 0) continue;
            float distance = positions.Min(p => Vector3.Distance(p, tent.transform.position));
            ground.Add((distance, visible));
        }
        int extra = Math.Min(trailers.Count - hiddenTents, ground.Count - (party.Count - covered.Count));
        foreach (var item in ground.OrderBy(t => t.distance).Take(extra))
        {
            hiddenTents++;
            foreach (var renderer in item.renderers)
            {
                renderer.forceRenderingOff = true;
                hidden.Add(renderer);
            }
        }
    }

    internal static void Reset()
    {
        foreach (var renderer in hidden)
            if (renderer != null) renderer.forceRenderingOff = false;
        hidden.Clear();
        trailers.Clear();
        attempts = hiddenTents = 0;
        active = false;
    }
}
