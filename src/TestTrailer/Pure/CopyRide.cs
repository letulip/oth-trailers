using System;

namespace TestTrailer
{
    // How a guest's drawn copy rides its springs (spec 52): no physics there, so the height of each of its sides follows
    // the ground under that side's wheels as a spring and a damper of the host's trailer would carry it. The wheels are
    // drawn on the ground, the body by these heights: the difference is the travel seen. Nothing of Unity's here.
    internal sealed class CopyRide
    {
        // the host's damper over its spring (Gains.DampingK), the longest step, the ground's fastest climb counted, and
        // what is no ride any more but the car put elsewhere
        private const float Damping = Gains.DampingK, MaxStep = 0.01f, MaxClimb = 3f, Jump = 1f, LongFrame = 0.25f;

        private sealed class Side
        {
            public float Y, V, Ground = float.NaN;

            public float Step(float ground, float dt, float omega, float rise, float droop)
            {
                if (float.IsNaN(ground))
                    return float.IsNaN(Ground) ? float.NaN : Y;
                if (float.IsNaN(Ground) || Math.Abs(ground - Ground) > Jump || dt > LongFrame)
                {
                    Y = Ground = ground;
                    V = 0f;
                    return Y;
                }
                int steps = Math.Max(1, (int)Math.Ceiling(dt / MaxStep));
                float h = dt / steps, from = Ground;
                if (h <= 0f)
                    return Y;
                float climb = Math.Clamp((ground - from) / dt, -MaxClimb, MaxClimb);
                for (int i = 1; i <= steps; i++)
                {
                    float g = from + (ground - from) * i / steps;
                    V += (-omega * omega * (Y - g) - Damping * omega * (V - climb)) * h;
                    Y += V * h;
                    // never past the bump stop, nor further up than the wheels reach down
                    if (Y < g - rise)
                    {
                        Y = g - rise;
                        V = Math.Max(V, climb);
                    }
                    else if (Y > g + droop)
                    {
                        Y = g + droop;
                        V = Math.Min(V, climb);
                    }
                }
                Ground = ground;
                return Y;
            }
        }

        private readonly Side _left = new(), _right = new();

        // The heights the two sides' wheels would stand at with the springs at rest, from the ground under them now (NaN:
        // not known this frame). omega: the springs'; rise and droop: how far a wheel goes up and down from its rest.
        public (float left, float right) Step(float groundLeft, float groundRight, float dt, float omega, float rise, float droop) =>
            (_left.Step(groundLeft, dt, omega, rise, droop), _right.Step(groundRight, dt, omega, rise, droop));
    }
}
