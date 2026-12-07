using System;

namespace TestTrailer
{
    // The overrun brake's state (specs 17 and 20), Unity-free so the tests drive it with made-up pushes
    // (tests/TestTrailer.Tests); Rig.Overrun feeds it once a physics step and shares what it returns over the wheels.
    // The push: the joint's force on the trailer along its drawbar toward the trailer's back, low-passed over 0.4 s. On
    // over 0.08 of the trailer's weight once it has stayed over that line for 0.3 s, off under 0.04. While on, up to 60 %
    // of the push, faded in and out over 0.2 s; fading out once a wheel has been off the ground 0.1 s; none at once in
    // reverse; unread (or re-hitching): no push, no brake.
    internal sealed class OverrunBrake
    {
        public const float BrakeOn = 0.08f, BrakeOff = 0.04f, BrakeShare = 0.6f, BrakeFade = 0.2f, PushFilter = 0.4f, BrakeHold = 0.3f;
        public const float AirHold = 0.1f;

        public float Push, PushMax, Fade, OverFor, AirFor;
        public bool On;

        // One step: `read` false when the joint's force is unread or the gap is closing; `push` the force along the
        // drawbar toward the trailer's back (N); returns the brake force for all the wheels together (N)
        public float Step(bool read, float push, float weight, bool inAir, bool reverse, float dt)
        {
            if (read)
            {
                Push += (push - Push) * (dt / (PushFilter + dt));
                PushMax = Math.Max(PushMax, Push);
            }
            else
            {
                Push = 0f;
                On = false;
                Fade = 0f;
            }
            OverFor = Push > BrakeOn * weight ? OverFor + dt : 0f;
            if (!On && OverFor >= BrakeHold)
                On = true;
            else if (On && Push < BrakeOff * weight)
                On = false;
            // a wheel off the ground for 0.1 s: the brake fades out (a wheel on its stop, as the outer one in a downhill
            // turn, still brakes)
            AirFor = inAir ? AirFor + dt : 0f;
            bool unsettled = AirFor >= AirHold;
            if (reverse)
                Fade = 0f;
            else
                Fade = Math.Clamp(Fade + (On && !unsettled ? dt : -dt) / BrakeFade, 0f, 1f);
            return Fade * BrakeShare * Math.Max(0f, Push);
        }
    }
}
