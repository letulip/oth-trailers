using System;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // Spec 43, from the owner's Latest (94) of 9 December 2026 (0.0.42): parked, no wheel ever slid, yet the stick points of
    // the handbrake stretched 24–33 cm on flat ground and up to 95 cm on a 22° side slope (1.66 kN on the left wheel): the
    // trailer hung on soft springs and went 0.5–1.5 m down the slope in 4 s. Those springs are ours, a force once a step,
    // and stay steady only under about 2 kN/m a wheel at the game's step (Gains.Parked).
    //
    // The joint handbrake (the preferences' JointHandbrake, on by default; off = 0.0.42's springs): parked, one
    // ConfigurableJoint to the world at the ground under the centre of mass, its drives along and across the trailer and in
    // yaw – the physics engine's own, steady at any stiffness: 3 Hz on the whole trailer, critically damped, each way at most
    // the tyres' peak grip on its weight. The wheels and the jockey wheel then give only their load. Past that grip the drive
    // gives no more and the trailer slides; its target is dragged along, so it stops where the slope lets it, not pulled back.
    internal static class ParkHold
    {
        public const float Hz = 3f, Zeta = 1f, Grip = 0.7f;
        // the target dragged along once it is this many times the drive's reach behind the trailer
        public const float FollowPast = 1.5f;

        // spec 48, from Latest (96) (0.0.47): half a second after a winch's rope came off on a slope the joint took hold at
        // once of an 800 kg trailer rolling back at 1.5 m/s, and it went over its axle backwards. Made while the trailer
        // rolls faster than SoftFrom (m/s) it gives SoftShare of its grip at first and all of it SoftSeconds later. None
        // holds a trailer lying over 60°, nor one with no wheel on the ground for OffGround seconds; one that leans 12°
        // otherwise than when the joint was made gets it anew.
        public const float SoftFrom = 0.3f, SoftShare = 0.35f, SoftSeconds = 1.5f, OffGround = 0.5f, UprightCos = 0.5f, LeanCos = 0.9781f;

        public static float Share(float seconds) => seconds >= SoftSeconds ? 1f : SoftShare + (1f - SoftShare) * Math.Max(0f, seconds) / SoftSeconds;

        public static float Omega => 2f * (float)Math.PI * Hz;

        // spring and damper on a mass (N/m, N·s/m) or an inertia (N·m/rad, N·m·s/rad)
        public static (float k, float c) Gains(float mass) => (mass * Omega * Omega, 2f * Zeta * Omega * mass);

        // the most each way: the tyres' peak grip on the trailer's weight (N), and in yaw that at half the track (N·m)
        public static float MaxForce(float mass, float gravity, float grip) => Math.Max(0f, grip) * mass * gravity;

        // How far the drive pulls before it gives its most (m)
        public static float Reach(float k, float max) => k > 0f ? max / k : 0f;

        // Where the target goes: kept while the trailer is within 1.5 reaches of it in the ground's plane; past that dragged
        // to one reach behind it (the slide's grip, as a sliding tyre's). offset: the trailer's anchor less the target, in
        // the plane. Returns the target's move.
        public static N3 Follow(N3 offset, float reach)
        {
            float length = offset.Length();
            if (reach <= 0f || length <= FollowPast * reach)
                return N3.Zero;
            return offset * ((length - reach) / length);
        }
    }
}
