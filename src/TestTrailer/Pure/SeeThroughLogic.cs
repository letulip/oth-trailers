using System;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // Spec 38: the game's see-through for trees (The Visual Engine's global capsule, GlobalCapsuleMask): vegetation within
    // TVE_CapsuleRadius of the segment from the camera (TVE_CapsuleAPos) to the player's car (TVE_CapsuleBPos) dithers
    // away. With a trailer hitched, the segment's far end goes to whichever of the car and the trailer body's two ends is
    // farthest from the camera, and the radius grows just enough to hold the car as the game held it and the body's ends
    // with its half width and 0.3 m to spare – at most 8 m. With the trailer already inside, nothing changes.
    internal static class SeeThroughLogic
    {
        public const float Margin = 0.3f, MaxRadius = 8f;

        public static float Distance(N3 p, N3 a, N3 b)
        {
            var ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 > 1e-8f ? Math.Clamp(N3.Dot(p - a, ab) / len2, 0f, 1f) : 0f;
            return N3.Distance(p, a + ab * t);
        }

        public static (N3 far, float radius) Cover(N3 camera, N3 car, float radius, N3 front, N3 back, float halfWidth)
        {
            var far = car;
            float best = N3.Distance(camera, car);
            foreach (var p in new[] { front, back })
            {
                float d = N3.Distance(camera, p);
                if (d > best)
                {
                    best = d;
                    far = p;
                }
            }
            float r = Math.Max(radius + Distance(car, camera, far),
                      Math.Max(Distance(front, camera, far), Distance(back, camera, far)) + halfWidth + Margin);
            r = Math.Max(radius, Math.Min(r, MaxRadius));
            return (far, r);
        }
    }
}
