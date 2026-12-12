using System;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace TestTrailer
{
    // Where the mud flaps hang on each body (spec 47): the hinge in the body's space (x right, y up from its floor, z toward
    // the car from its front), where the author's own plates had their tops (on S 7 cm higher, up under the fender: its
    // plates hung in the air); null: none on a body of that name. The right one; the left is its mirror.
    internal static class FlapPlace
    {
        public static N3? Of(string preset) => preset switch
        {
            "S" => new N3(0.86f, -0.058f, -2.135f),
            "M" => new N3(1.105f, -0.008f, -2.557f),
            "L" => new N3(1.105f, 0.017f, -3.727f),
            _ => null,
        };
    }

    // One mud flap's swing (spec 47), for the eye only: two rubber halves on hinges, as the car's. Moved by the way the
    // hinge is drawn moving – gravity, the bumps and braking, the wind of the ride. Angles in radians, the lower edge
    // backward positive; Lower on top of Upper.
    internal sealed class FlapSwing
    {
        // the upper half's limits and the lower's on top of it: forward little, the tyre is there
        public const float Back = 0.52f, Ahead = -0.07f, LowerBack = 0.44f, LowerAhead = -0.1f;
        private const float Step = 1f / 120f, Longest = 0.1f, Fastest = 70f, Hardest = 25f, Smooth = 0.06f, Gravity = 9.81f;

        public float Upper { get; private set; }
        public float Lower { get; private set; }
        private float _upperSpeed, _lowerSpeed;
        private N3 _at, _velocity;
        private bool _started;

        public void Reset()
        {
            Upper = Lower = _upperSpeed = _lowerSpeed = 0f;
            _started = false;
        }

        // A frame on: the hinge's place and the trailer's rotation in the world
        public void Move(N3 at, NQ rotation, float dt)
        {
            if (!(dt > 1e-5f))
                return;
            var seen = (at - _at) / dt;
            _at = at;
            bool jump = !(seen.Length() < Fastest);
            if (!_started || jump)
            {
                Reset();
                _started = !jump;
                _velocity = jump ? N3.Zero : new N3(float.NaN);
                return;
            }
            // the first speed seen is taken whole: a trailer built on the move does not jerk its flaps
            var velocity = float.IsNaN(_velocity.X) ? seen : _velocity + (seen - _velocity) * (1f - (float)Math.Exp(-dt / Smooth));
            var push = float.IsNaN(_velocity.X) ? N3.Zero : (velocity - _velocity) / dt;
            _velocity = velocity;
            float hard = push.Length();
            if (hard > Hardest)
                push *= Hardest / hard;
            var inverse = NQ.Conjugate(rotation);
            var pull = N3.Transform(new N3(0f, -Gravity, 0f) - push, inverse);
            float ahead = N3.Transform(velocity, inverse).Z;
            pull.Z -= 0.012f * ahead * Math.Abs(ahead);
            dt = Math.Min(dt, Longest);
            int steps = (int)Math.Ceiling(dt / Step);
            for (int i = 0; i < steps; i++)
                Swing(pull.Y, pull.Z, dt / steps);
        }

        // How hard a pull (up y, ahead z) turns a half hanging at an angle
        private static float Turn(float y, float z, float angle) => y * (float)Math.Sin(angle) - z * (float)Math.Cos(angle);

        private void Swing(float y, float z, float dt)
        {
            _upperSpeed += (5f * Turn(y, z, Upper) - 30f * Upper - 5f * _upperSpeed) * dt;
            (Upper, _upperSpeed) = Held(Upper + _upperSpeed * dt, _upperSpeed, Ahead, Back);
            _lowerSpeed += (8f * Turn(y, z, Upper + Lower) - 20f * Lower - 5f * _lowerSpeed) * dt;
            (Lower, _lowerSpeed) = Held(Lower + _lowerSpeed * dt, _lowerSpeed, LowerAhead, LowerBack);
        }

        private static (float angle, float speed) Held(float angle, float speed, float low, float high) =>
            angle < low ? (low, Math.Max(speed, -0.2f * speed)) : angle > high ? (high, Math.Min(speed, -0.2f * speed)) : (angle, speed);

        // The two bones' turns in their parents, as the game's prefab has them at rest (the upper one upside down)
        public static NQ UpperBone(float angle) => new(0f, -(float)Math.Sin(angle / 2f), (float)Math.Cos(angle / 2f), 0f);
        public static NQ LowerBone(float angle) => new(-(float)Math.Sin(angle / 2f), 0f, 0f, (float)Math.Cos(angle / 2f));
    }
}
