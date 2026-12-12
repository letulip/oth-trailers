using System;
using UnityEngine;

namespace TestTrailer.Camping
{
    // How the tent opens, as one time from 0 (folded, in the box's place) to 1 (open); folding runs the same back. As a
    // fold-over roof tent opens:
    // 1. the book: the half that opens lies upside down on the half that stays and turns over the hinge to beside the car,
    //    the cloth folded thin between the two halves and bending round the hinge like a book's spine;
    // 2. the house: the frame stands up, from the middle outwards – the roof rises off the floor to its height with a
    //    little snap at the end, the awning and the hems go out past the floor;
    // 3. the ladder slides out of the floor and down to the ground.
    // Every point of the open mesh moves from where Shape put it: the folded tent is the open one pressed flat, so the
    // folding needs no other mesh.
    internal sealed class Unfold
    {
        // The phases, as parts of the whole time
        private const float BookEnd = 0.42f;
        private const float RiseStart = 0.32f, RiseEnd = 0.78f, RiseLag = 0.06f;
        private const float SpreadStart = 0.40f, SpreadEnd = 0.82f;
        private const float LadderStart = 0.74f;
        private const float Snap = 0.9f;        // the frame's overshoot (easeOutBack's c1): 3 % of the height
        private const float Spine = 0.15f;      // half the width of the cloth that bends round the hinge, metres
        private const float Inside = 0.04f;     // how far into the floor the ladder waits, metres

        private readonly Vector3[] _open, _now;
        private readonly int _clothEnd, _stayEnd, _turnEnd;
        private readonly float _a, _hz, _floorT, _hingeY, _flat, _ladderLength;
        private readonly Vector3 _ladderTop, _ladderAxis;

        public Unfold(Shape shape, Spec spec)
        {
            _open = shape.Positions.ToArray();
            _now = new Vector3[_open.Length];
            _clothEnd = shape.ClothEnd;
            _stayEnd = shape.StayEnd;
            _turnEnd = shape.TurnEnd;
            _a = spec.A;
            _hz = spec.H / 2f;
            _floorT = shape.FloorThickness;
            // Folded, the half that opens lies on the other one, its floor's underside at the box's top: it turns over a
            // hinge half the box's height up
            _hingeY = Math.Max(spec.Closed, 2f * _floorT + 0.1f) / 2f;
            // The cloth pressed into the room between the two floors: each half's below the hinge, less a gap
            float high = 0.1f;
            for (int i = 0; i < _clothEnd; i++)
                high = Math.Max(high, _open[i].y - _floorT);
            _flat = Math.Clamp((_hingeY - _floorT - 0.008f) / high, 0.02f, 0.25f);
            _ladderTop = shape.LadderTop;
            var down = shape.LadderFoot - shape.LadderTop;
            _ladderLength = down.magnitude;
            _ladderAxis = _ladderLength > 1e-4f ? down / _ladderLength : new Vector3(0f, -1f, 0f);
        }

        public int Count => _open.Length;

        // The space every state takes: the open tent and the half that opens on its way over
        public (Vector3 min, Vector3 max) Bounds()
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in _open)
            {
                min = new Vector3(Math.Min(min.x, p.x), Math.Min(min.y, p.y), Math.Min(min.z, p.z));
                max = new Vector3(Math.Max(max.x, p.x), Math.Max(max.y, p.y), Math.Max(max.z, p.z));
            }
            max = new Vector3(Math.Max(max.x, _a + _hingeY + 0.1f), Math.Max(max.y, _hingeY + _a + 0.1f), max.z);
            return (min, max);
        }

        public Vector3[] At(float t)
        {
            t = Clamp01(t);
            // 1. the book: the half that opens turns from on top (pi) to beside the car (0)
            float turn = MathF.PI * (1f - InOut(Part(t, 0f, BookEnd)));
            float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
            // 2. the house: how far the hems and the awning are out
            float spread = Smooth(Part(t, SpreadStart, SpreadEnd));
            for (int i = 0; i < _clothEnd; i++)
            {
                var p = _open[i];
                // the frame stands up from the hinge outwards
                float lag = RiseLag * Math.Min(1f, Math.Abs(p.x - _a) / _a);
                float rise = _flat + (1f - _flat) * Back(Part(t, RiseStart + lag, RiseEnd + lag));
                var q = new Vector3(
                    Lerp(Math.Clamp(p.x, 0f, 2f * _a), p.x, spread),
                    _floorT + (p.y - _floorT) * rise,
                    Lerp(Math.Clamp(p.z, -_hz, _hz), p.z, spread));
                // on the half that stays, on the half that turns, or bending round the hinge between them
                float w = SmoothStep(_a - Spine, _a + Spine, p.x);
                _now[i] = w <= 0f ? q : w >= 1f ? Turn(q, cos, sin) : q * (1f - w) + Turn(q, cos, sin) * w;
            }
            for (int i = _clothEnd; i < _stayEnd; i++)
                _now[i] = _open[i];
            for (int i = _stayEnd; i < _turnEnd; i++)
                _now[i] = Turn(_open[i], cos, sin);
            // 3. the ladder: out of the floor, its foot first, to the ground (waiting all of it inside the floor, its foot too)
            float length = (_ladderLength + Inside) * Out(Part(t, LadderStart, 1f));
            for (int i = _turnEnd; i < _open.Length; i++)
            {
                var p = _open[i] - _ladderTop;
                float d = Vector3.Dot(p, _ladderAxis);
                var off = p - _ladderAxis * d;
                float now = Math.Max(-Inside, d - (_ladderLength + Inside - length));
                _now[i] = Turn(_ladderTop + _ladderAxis * now + off, cos, sin);
            }
            return _now;
        }

        // Over the hinge: round the line along Z at the hinge's height over the box's edge
        private Vector3 Turn(Vector3 p, float cos, float sin)
        {
            float x = p.x - _a, y = p.y - _hingeY;
            return new Vector3(_a + x * cos - y * sin, _hingeY + x * sin + y * cos, p.z);
        }

        private static float Part(float t, float from, float to) => Clamp01((t - from) / (to - from));

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float Smooth(float s) => s * s * (3f - 2f * s);

        private static float SmoothStep(float from, float to, float v) => Smooth(Clamp01((v - from) / (to - from)));

        private static float InOut(float s) => s < 0.5f ? 4f * s * s * s : 1f - MathF.Pow(2f - 2f * s, 3f) / 2f;

        private static float Out(float s) => 1f - MathF.Pow(1f - s, 3f);

        private static float Back(float s)
        {
            float u = s - 1f;
            return 1f + (Snap + 1f) * u * u * u + Snap * u * u;
        }
    }
}
