using System;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace TestTrailer
{
    // Spec 44: how a spare wheel stands on the trailer's back, whatever the car's own spare does. In the game's files every
    // car's rear spare (21 of 21: 'spare_wheel_rear' on 14, named for the car on 7) is made alike: its axle along its own
    // x, its outer face to -x. So this one turn
    // stands any of them upright, the outer face to the back, and nothing is read from where the car wears it now – a mod
    // that lays the car's spare in its bed laid the trailer's down too (the owner's friend, 9 December 2026).
    internal static class SparePose
    {
        // the wheel's x (its axle, inward) to the trailer's z (forward)
        public static readonly NQ Turn = NQ.CreateFromAxisAngle(new N3(0f, 1f, 0f), (float)(-Math.PI / 2.0));
    }
}
