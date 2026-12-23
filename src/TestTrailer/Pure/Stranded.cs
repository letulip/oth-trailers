using System;
using System.Collections.Generic;

namespace TestTrailer
{
    // Spec 32, from the logs of 1 December 2026 (11 trailers taken away on their own, nearly all among rocks).
    //
    // A trailer with no wheel on the ground is let go of (hitched) or taken away (parked) only when it falls: 2 s with no
    // wheel down and sinking faster than 3 m/s. One sitting on its belly on a rock, its wheels in the air, stays – the car
    // drags it off, a winch pulls it (0.0.28 let go of it or took it away after 2 s: 5 times in the logs).
    internal static class Stranded
    {
        public const float NoGroundSeconds = 2f, FallSpeed = 3f;

        public static bool Falling(float noGround, float verticalSpeed) => noGround >= NoGroundSeconds && verticalSpeed < -FallSpeed;
    }

    // A turned-over trailer with no free place to stand on its wheels stays lying where it is (0.0.28 took it away with
    // its line: 5 times in the logs) and is tried again every 5 s; three tries in a row – no place, or put back and over
    // again within 10 s – and it is left lying 60 s before the next; after a put-back the next try waits 5 s as well (22:18 on 1 December: six put-backs on a steep rock in
    // three seconds). The winch's points work on it lying; Ctrl+T removes it.
    internal sealed class UprightTries
    {
        public const double Every = 5.0, Pause = 60.0, StaysFor = 10.0;
        public const int InARow = 3;

        private double _next = double.NegativeInfinity, _lastPut = double.NegativeInfinity;
        private int _row;

        public bool Due(double now) => now >= _next;
        public double Next => _next;
        public int Row => _row;

        // No free place: the next try in 5 s, or 60 s after the third in a row
        public void NoPlace(double now) => Count(now);

        // Put back on its wheels: in a row with the last when it turned over again within 10 s
        public void PutBack(double now)
        {
            if (now - _lastPut >= StaysFor)
                _row = 0;
            _lastPut = now;
            Count(now);
        }

        private void Count(double now)
        {
            _row++;
            if (_row >= InARow)
            {
                _row = 0;
                _next = now + Pause;
            }
            else
                _next = now + Every;
        }
    }

    // Spec 48: a parked trailer found under the ground is put back on it, at most three times within a minute
    internal sealed class Rescues
    {
        public const int Most = 3;
        public const double Within = 60.0;
        private readonly Queue<double> _taken = new();

        public bool Take(double now)
        {
            while (_taken.Count > 0 && now - _taken.Peek() > Within)
                _taken.Dequeue();
            if (_taken.Count >= Most)
                return false;
            _taken.Enqueue(now);
            return true;
        }
    }
}
