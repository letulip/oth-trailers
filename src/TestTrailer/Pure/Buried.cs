using System.Collections.Generic;

namespace TestTrailer
{
    // Spec 55: a spot under the world. The owner's playtest of 12 December 2026 (Latest (107).log, 12:25–12:36, a mesa
    // near (-1300, 89, -1150)): trailers tumbled off it at 15–20 m/s and came to rest 40 m lower, at 47–49 m, under the
    // terrain, on rocks inside the hill. Standing there on their wheels they counted as settled, so every rescue «where it
    // last stood settled» put them back inside, and the ray from 30 m over them never reached the surface 40 m up.
    //
    // A spot is buried when, along one vertical ray from high above down to it:
    // - the terrain lies more than 1 m over it (under the hill), or
    // - a rock's surface lies more than 1 m over it and a ray from the spot straight up does not meet that rock from
    //   below – it is inside the rock (a rock seen from below is an overhang, which is fine).
    // The way out is the highest ground on that ray: terrain or a rock's top facing up.
    internal static class Buried
    {
        public const float Over = 1f;
        // A placement's wheel: its own ray (the one that lets a held trailer go) must find ground at most this much lower
        // than the ground the placement found from above for it (Latest (107).log: put back with the lowest 7–24 m under
        // the coupling's ground; it fell off at once)
        public const float EdgeDrop = 1f;

        public enum Kind
        {
            Terrain,
            Rock,
        }

        public struct Hit
        {
            public float Height;
            public Kind Kind;
            // a surface the wheels could stand on: facing up, not loose
            public bool Ground;
            // the ray from the spot straight up meets this collider (seen from below: an overhang, not inside it)
            public bool FromBelow;
        }

        public static bool At(float y, IEnumerable<Hit> hits, out float top, out string how)
        {
            top = float.NaN;
            how = null;
            float terrainOver = float.NaN, rockOver = float.NaN;
            foreach (var hit in hits)
            {
                if (hit.Ground && (float.IsNaN(top) || hit.Height > top))
                    top = hit.Height;
                if (hit.Height <= y + Over)
                    continue;
                if (hit.Kind == Kind.Terrain)
                    terrainOver = float.IsNaN(terrainOver) ? hit.Height : System.Math.Max(terrainOver, hit.Height);
                else if (!hit.FromBelow)
                    rockOver = float.IsNaN(rockOver) ? hit.Height : System.Math.Max(rockOver, hit.Height);
            }
            if (!float.IsNaN(terrainOver))
                how = $"under the terrain ({terrainOver - y:0.0} m of it over)";
            else if (!float.IsNaN(rockOver))
                how = $"inside a rock (its top {rockOver - y:0.0} m over)";
            return how != null;
        }

        // A wheel's own ray against the ground found from above for it: false when it finds none, or ground more than
        // EdgeDrop lower (an edge, a hole)
        public static bool WheelAgrees(float fromAbove, bool found, float ownRay) => found && ownRay >= fromAbove - EdgeDrop;
    }
}
