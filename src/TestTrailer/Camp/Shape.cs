using System;
using System.Collections.Generic;
using UnityEngine;

namespace TestTrailer.Camping
{
    // A piece of the atlas: pixels of the 2048 texture from its top left
    internal readonly struct Region
    {
        public readonly float X, Y, W, H;

        public Region(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }
    }

    // Where the pieces lie in the texture tools/build_unfolding_tent.py paints (change both together), and the breaks
    // along the long pieces that stay put whatever the box: the eaves, the apex, the rib's top, the break, the hoops
    internal static class Atlas
    {
        public const float Size = 2048f;
        public static readonly Region Fly = new(0, 0, 2048, 896), Shell = new(0, 896, 2048, 512),
            CapOpen = new(0, 1408, 1024, 512), CapShut = new(1024, 1408, 1024, 512), Flap = new(0, 1920, 768, 128),
            Roll = new(768, 1920, 128, 128), Strap = new(896, 1920, 128, 128), Alu = new(1024, 1920, 128, 128),
            Floor = new(1152, 1920, 128, 128), Under = new(1280, 1920, 128, 128);
        // the floor at the car, its eave, the apex, the rib's top, the break, the end wall's top, the floor at the ladder
        public static readonly float[] ShellX = { 0f, 0.225f, 0.403f, 0.577f, 0.725f, 0.861f, 1f };
        // the awning's edge, the car's eave, the apex, the rib's top, the end wall's top, the hem
        public static readonly float[] FlyX = { 0f, 0.236f, 0.436f, 0.63f, 0.95f, 1f };
        public static readonly float[] FlyY = { 0f, 0.052f, 0.948f, 1f };

        // A point of a piece (fx across, fy down, 0..1) in the texture's UV (v up), kept 2 pixels inside the piece
        public static Vector2 Uv(Region r, float fx, float fy) =>
            new((r.X + 2f + Clamp01(fx) * (r.W - 4f)) / Size, 1f - (r.Y + 2f + Clamp01(fy) * (r.H - 4f)) / Size);

        public static Vector2 Centre(Region r) => Uv(r, 0.5f, 0.5f);

        // x on the broken line through (metres[i], fracs[i])
        public static float Piecewise(float x, float[] metres, float[] fracs)
        {
            if (x <= metres[0])
                return fracs[0];
            for (int i = 1; i < metres.Length; i++)
                if (x <= metres[i])
                    return fracs[i - 1] + (fracs[i] - fracs[i - 1]) * (x - metres[i - 1]) / Math.Max(1e-6f, metres[i] - metres[i - 1]);
            return fracs[^1];
        }

        public static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    }

    // What a tent is built for
    internal struct Spec
    {
        public float A, H;      // the folded box: across the hinge (the half that stays) and along it, metres
        public int CabEnd;      // +1 / -1: the end along +Z / -Z faces a cab: its window stays zipped, the fly ends flush
        public bool Awning;     // the fly's awning over the car (none on a tent opening backwards out of a bed)
        public float Drop;      // from the floor's underside to the ground under the ladder, metres
        public float Closed;    // the folded box's height: the two halves lie one on the other in it, metres
    }

    // The open tent as one mesh: X across the hinge (the half that stayed from 0 to A, the half that opened from A to
    // 2A), Y up from the floor's underside, Z along the hinge (0 in the box's middle). Its profile across the hinge is
    // the one the owner traced from BeneHike's soft shell on a car: a trapezoid sleeping module – the car's side a wall
    // leaning in, the apex over the car's half, a stiff rib slanting from under the roof to the floor – and beyond the
    // rib a vestibule over the ladder, a low end wall with the door and a roof that sags to a break. Two stiff poles run
    // along the tent at the car's eave and at the rib's top; the cloth only turns over them, as on the photographs.
    // A grey fly lies over it all with an awning over the car on two bowed rods; an eyebrow window under the apex in each
    // end. Cloth the way the game's camp tents are: the apex sags between the end hoops, the fly gives between the
    // poles and more over the vestibule, every free hem is cut in a curve between the points pulling it, the corners
    // are pulled out; the texture adds flat colours and soft shade. A tent in a bed keeps the window at the cab zipped
    // and its fly flush with that end (the cab stands a few centimetres off it), and one opening backwards from a bed has
    // no awning (the cab is right behind its wall).
    internal sealed class Shape
    {
        // The profile: from the floor's edge at the car's side, and the heights over the floor, for the Protector's box
        // (the open floor 3.11 m); other boxes scale it across (2A / 3.11) and in height (k)
        private static readonly (float d, float h)[] Profile =
        {
            (0.00f, 0.00f),   // C0 the car's side: the wall's foot
            (0.45f, 0.87f),   // C1 its eave: a pole along the tent
            (1.15f, 1.20f),   // C2 the apex
            (1.87f, 0.98f),   // C3 the rib's top: a pole along the tent
            (2.43f, 0.66f),   // C4 the vestibule's break: no pole, the roof sags to it
            (3.02f, 0.60f),   // C5 the vestibule's end wall's top
            (3.11f, 0.00f),   // C6 its foot
        };
        private static readonly float[] Radii = { 0f, 0.05f, 0.035f, 0.05f, 0.015f, 0.03f, 0f };
        private static readonly float[] Give = { 0.02f, 0.02f, 0.02f, 0.02f, 0.035f, 0.015f };   // the inner tent's, per piece
        private const float FloorWidth = 3.11f, RibFoot = 2.32f, AwningTipD = -0.44f, AwningTipH = 0.67f;
        private const float FloorT = 0.06f, RefWidth = 1.556f, REnd = 0.035f;
        private const float FlyLift = 0.025f, Overhang = 0.12f, OverhangLadder = 0.07f, Flush = 0.01f;
        private const float FlyGiveModule = 0.025f, FlyGiveVestibule = 0.05f, BreakDrop = 0.05f, RidgeSag = 0.03f;
        private const float PoleRise = 0.004f, PoleWidth = 0.06f;

        public readonly List<Vector3> Positions = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<int> Triangles = new();
        // Where the parts end in Positions, in the order they are made: the cloth (with its rods and the door's roll),
        // the floor's half that stays, the half that turns over; the ladder after them, from its top to its foot
        public int ClothEnd, StayEnd, TurnEnd;
        public Vector3 LadderTop, LadderFoot;
        public float FloorThickness => FloorT;
        // The second submesh, drawn with the folded box's own material: the underside of the half that turns over, the
        // box's lid when folded (so the box opening looks like the box), under the floor beside the car when open
        public readonly List<int> Cover = new();
        // A plain spot of the box's top panel in its own texture (its AO light there, no strap's groove)
        public static readonly Vector2 BoxUv = new(0.3f, 0.6f);

        private readonly Spec _spec;
        private readonly float _k, _sx, _u0, _um, _h, _hs, _apexH, _ribH;
        private readonly float[] _pu = new float[7], _py = new float[7];

        private Shape(Spec spec)
        {
            _spec = spec;
            // Smaller boxes (the Grizzly's, the Polyana's) get a lower tent, as far as 0.7
            _k = Math.Clamp(Math.Max(spec.A, spec.H * 0.75f) / RefWidth, 0.7f, 1f);
            _sx = 2f * spec.A / FloorWidth;
            _u0 = -spec.A / 2f;
            _um = spec.A / 2f;
            _h = spec.H / 2f;
            _hs = _h - REnd;
            _apexH = Profile[2].h * _k;
            _ribH = Profile[3].h * _k;
            for (int i = 0; i < Profile.Length; i++)
            {
                _pu[i] = _u0 + Profile[i].d * _sx;
                _py[i] = FloorT + Profile[i].h * _k;
            }
        }

        public static Shape Build(Spec spec)
        {
            var shape = new Shape(spec);
            shape.Make();
            return shape;
        }

        // --- the frame's give ---------------------------------------------------------------------------------------
        private float Hoops(float v) => MathF.Sin(MathF.PI * Atlas.Clamp01((v + _hs) / (2f * _hs)));

        // Only the apex sags along the tent: the poles at the eave and the rib's top keep straight
        private float RidgeSagAt(float v, float aboveFloor)
        {
            float t = Atlas.Clamp01((aboveFloor - _ribH) / (_apexH - _ribH));
            return RidgeSag * _spec.H / 2.07f * Hoops(v) * t * t;
        }

        private float PoleAt(float u)
        {
            float a = (u - _pu[1]) / PoleWidth, b = (u - _pu[3]) / PoleWidth;
            return PoleRise * (MathF.Exp(-a * a) + MathF.Exp(-b * b));
        }

        // How far into the vestibule's sag: 0 at the rib's top and at the end wall's top, 1 at the break
        private float BreakWeight(float u) => u < _pu[4]
            ? Atlas.Clamp01((u - _pu[3]) / (_pu[4] - _pu[3]))
            : Atlas.Clamp01((_pu[5] - u) / (_pu[5] - _pu[4]));

        // The inner tent's roof at u, v (the profile less its give and sags), for keeping the fly on it
        private float InnerTop(float u, float v)
        {
            int seg = 0;
            while (seg < 5 && u > _pu[seg + 1])
                seg++;
            float sig = Atlas.Clamp01((u - _pu[seg]) / (_pu[seg + 1] - _pu[seg]));
            float y = _py[seg] + (_py[seg + 1] - _py[seg]) * sig;
            y -= Give[seg] * MathF.Sin(MathF.PI * sig) * Hoops(v) + BreakDrop * BreakWeight(u) * Hoops(v);
            return y - RidgeSagAt(v, y - FloorT) + PoleAt(u);
        }

        // A point of the tent's own frame (U across from the box's middle, Y up, V along) in the mesh's (X from the far
        // edge of the half that stayed)
        private Vector3 P(float u, float y, float v) => new(u - _u0, y, v);

        private void Make()
        {
            var inside = P(_u0 + 1.4f * _sx, 0.4f * _apexH, 0f);
            var points = new (float u, float y)[Profile.Length];
            for (int i = 0; i < points.Length; i++)
                points[i] = (_pu[i], _py[i]);
            var section = Fillet(points, Radii, 0.06f, 0.015f);
            InnerTent(section, inside);
            GableEnds(section, inside);
            Fly();
            Flaps();
            Door();
            ClothEnd = Positions.Count;
            FloorAndLadder();
        }

        // --- the inner tent: the car's wall, the module's slopes, the vestibule's roof and end wall as one sheet --------
        private void InnerTent(Section sec, Vector3 inside)
        {
            float total = sec.S[^1];
            var breaks = new[] { 0f, sec.Corners[0], sec.Corners[1], sec.Corners[2], sec.Corners[3], sec.Corners[4], total };
            var vs = Spaced(-_h, _h, 0.1f, 0.012f, REnd);
            var pts = new Vector3[sec.Count, vs.Count];
            var uvs = new Vector2[sec.Count, vs.Count];
            for (int i = 0; i < sec.Count; i++)
            {
                float give = Give[Math.Clamp(sec.Seg[i], 0, Give.Length - 1)] *
                             (sec.Sig[i] >= 0f ? MathF.Sin(MathF.PI * Atlas.Clamp01(sec.Sig[i])) : 0f);
                float fx = Atlas.Piecewise(sec.S[i], breaks, Atlas.ShellX);
                for (int j = 0; j < vs.Count; j++)
                {
                    float v = vs[j];
                    float x = MathF.Max(0f, MathF.Abs(v) - _hs);
                    float e = REnd - MathF.Sqrt(MathF.Max(0f, REnd * REnd - x * x)) + give * Hoops(v);
                    float u = sec.U[i] - e * sec.NU[i];
                    float y = sec.Y[i] - e * sec.NY[i];
                    y -= BreakDrop * BreakWeight(u) * Hoops(v) + RidgeSagAt(v, y - FloorT);
                    y += PoleAt(u);
                    pts[i, j] = P(u, y, v);
                    uvs[i, j] = Atlas.Uv(Atlas.Shell, fx, (v + _h) / _spec.H);
                }
            }
            Grid(pts, uvs, inside, true);
        }

        // --- the ends: the module's panel and the vestibule's, each giving inward, the rib holding the fold between ------
        private void GableEnds(Section sec, Vector3 inside)
        {
            var edge = new List<(float u, float y)>();
            for (int i = 0; i < sec.Count; i++)
                edge.Add((sec.U[i] - REnd * sec.NU[i], sec.Y[i] - REnd * sec.NY[i]));
            int i3 = 0;
            for (int i = 1; i < sec.Count; i++)
                if (MathF.Abs(sec.S[i] - sec.Corners[2]) < MathF.Abs(sec.S[i3] - sec.Corners[2]))
                    i3 = i;
            var top = edge[i3];
            var foot = (u: _u0 + RibFoot * _sx, y: FloorT);
            const int ribSteps = 8;
            var rib = new List<(float u, float y)>();
            for (int t = 0; t <= ribSteps; t++)
                rib.Add((top.u + (foot.u - top.u) * t / ribSteps, top.y + (foot.y - top.y) * t / ribSteps));
            var module = new List<(float u, float y)>();
            for (int i = 0; i <= i3; i++)
                module.Add(edge[i]);
            for (int t = 1; t <= ribSteps; t++)
                module.Add(rib[t]);
            for (int i = 1; i < 8; i++)
                module.Add((foot.u + (edge[0].u - foot.u) * i / 8f, FloorT));
            var vestibule = new List<(float u, float y)>();
            for (int i = i3; i < edge.Count; i++)
                vestibule.Add(edge[i]);
            for (int i = 1; i < 4; i++)
                vestibule.Add((edge[^1].u + (foot.u - edge[^1].u) * i / 4f, FloorT));
            for (int t = ribSteps; t >= 1; t--)
                vestibule.Add(rib[t]);
            float topH = FloorT + _apexH;
            foreach (int sv in new[] { -1, 1 })
            {
                var piece = sv == _spec.CabEnd ? Atlas.CapShut : Atlas.CapOpen;
                Panel(module, 0.03f, sv, piece, topH, inside);
                Panel(vestibule, 0.045f, sv, piece, topH, inside);
            }
        }

        // A flat panel of an end as rings round its middle, giving inward most in the middle
        private void Panel(List<(float u, float y)> outline, float slack, int sv, Region piece, float topH, Vector3 inside)
        {
            var loop = new List<(float u, float y)>(outline) { outline[0] };
            float cu = 0f, cy = 0f;
            foreach (var p in outline)
            {
                cu += p.u;
                cy += p.y;
            }
            cu /= outline.Count;
            cy /= outline.Count;
            const int rings = 7;
            var pts = new Vector3[rings + 1, loop.Count];
            var uvs = new Vector2[rings + 1, loop.Count];
            for (int r = 0; r <= rings; r++)
            {
                float rho = (float)r / rings;
                float give = slack * (1f - rho * rho);
                for (int i = 0; i < loop.Count; i++)
                {
                    float u = cu + (loop[i].u - cu) * rho, y = cy + (loop[i].y - cy) * rho;
                    pts[r, i] = P(u, y, sv * (_h - give));
                    uvs[r, i] = Atlas.Uv(piece, (u - _u0) / (FloorWidth * _sx), (topH - y) / (_apexH + 0.02f));
                }
            }
            Grid(pts, uvs, inside, true);
        }

        // --- the fly ---------------------------------------------------------------------------------------------------
        private float OvPlus => _spec.CabEnd == 1 ? Flush : Overhang;
        private float OvMinus => _spec.CabEnd == -1 ? Flush : Overhang;

        // Broad creases the pulled corners draw in the fly, standing out of it this much
        private static float Crease(float x, float y, float ax, float ay, float bx, float by, float w, float a)
        {
            float l = Hypot(bx - ax, by - ay), ux = (bx - ax) / l, uy = (by - ay) / l;
            float t = ((x - ax) * ux + (y - ay) * uy) / l;
            if (t < 0f || t > 1f)
                return 0f;
            float d = (x - ax) * -uy + (y - ay) * ux;
            return a * MathF.Exp(-(d / w) * (d / w)) * MathF.Pow(1f - t, 1.1f) * Atlas.Clamp01(t / 0.04f);
        }

        // A point of the fly where it lies over the frame (u, y on its section, s along it, on its piece seg, sig of the
        // way between that piece's roundings), moved to where the cloth hangs
        private Vector3 FlyPoint(float u, float y, float s, int seg, float sig, float v, float[] fc, float total, float startU)
        {
            float ov = v > 0f ? OvPlus : OvMinus, ovn = OvMinus;
            float hvn = _h + OvMinus - 0.03f, hvp = _h + OvPlus - 0.03f, hf = 2f * _h + OvMinus + OvPlus;
            // it gives between the poles: a little over the module and from the rib down to the break, more on to the end
            float give = seg >= 1 && seg <= 3 ? FlyGiveModule : seg == 4 ? FlyGiveVestibule : 0f;
            if (sig >= 0f)
                y -= give * MathF.Sin(MathF.PI * Atlas.Clamp01(sig)) * Hoops(v);
            y -= (BreakDrop + 0.01f) * BreakWeight(u) * Hoops(v);
            y -= RidgeSagAt(v, y - FloorT) * 1.1f;
            y += PoleAt(u);
            // the free ends hang, cut in a curve between the corners and the apex
            float over = MathF.Max(0f, MathF.Abs(v) - _h) / ov;
            y -= 0.035f * (ov / Overhang) * over * over;
            float span = s <= fc[1] ? s / fc[1] : (total - s) / (total - fc[1]);
            v = MathF.Sign(v) * (MathF.Min(MathF.Abs(v), _h) + ov * over * (1f - 0.65f * MathF.Sin(MathF.PI * Atlas.Clamp01(span))));
            // the awning, from the car's eave out over the car on two rods: it sags between them, its edge curves in
            float c1 = _pu[1], awLength = MathF.Max(0.01f, c1 - startU);
            float awn = _spec.Awning ? Atlas.Clamp01((c1 - u) / awLength) : 0f;
            float rods = MathF.Sin(MathF.PI * Atlas.Clamp01((v + hvn) / (hvn + hvp)));
            y -= 0.09f * rods * MathF.Pow(awn, 1.4f);
            u = c1 - (c1 - u) * (1f - 0.16f * rods * awn);
            // the vestibule's end: the hem cut in a curve between the corners, the corners strapped down
            float end = _pu[6];
            float cut = 0.10f * MathF.Sin(MathF.PI * Atlas.Clamp01((v + _h + ovn) / hf)) * Atlas.Clamp01((u - end) / OverhangLadder);
            u -= cut;
            y += 0.6f * cut;
            float lad = Atlas.Clamp01((u - (end - 0.35f)) / (0.35f + OverhangLadder)) *
                        Atlas.Clamp01((MathF.Abs(v) - (_h - 0.35f)) / (0.35f + ov));
            y -= 0.09f * lad;
            // kept on the inner tent where it would sag into it
            if (u >= _u0 && u <= end + 0.02f && MathF.Abs(v) <= _h + 0.01f)
                y = MathF.Max(y, InnerTop(Math.Clamp(u, _u0, end), v) + 0.015f);
            return P(u, y, v);
        }

        private void Fly()
        {
            float lift = FlyLift, end = _pu[6] + OverhangLadder;
            var start = _spec.Awning
                ? (u: _u0 + AwningTipD * _sx, y: FloorT + AwningTipH * _k)
                : (u: _pu[1] - 0.03f, y: _py[1] + lift - 0.02f);
            var line = new[]
            {
                start, (_pu[1], _py[1] + lift), (_pu[2], _py[2] + lift), (_pu[3], _py[3] + lift), (_pu[4], _py[4] + lift),
                (_pu[5], _py[5] + lift), (end, _py[5] + lift - 0.05f), (end, _py[5] + lift - 0.08f),
            };
            var sec = Fillet(line, new[] { 0f, 0.07f, 0.05f, 0.06f, 0.02f, 0.03f, 0.02f, 0f }, 0.06f, 0.02f);
            float total = sec.S[^1];
            var fc = sec.Corners.ToArray();             // the car's eave, apex, rib's top, break, end wall's top, hem
            var breaksX = new[] { 0f, fc[0], fc[1], fc[2], fc[4], total };
            float ovn = OvMinus, hf = 2f * _h + OvMinus + OvPlus;
            var breaksY = new[] { -_h - OvMinus, -_h, _h, _h + OvPlus };
            var vs = Spaced(-_h - OvMinus, _h + OvPlus, 0.1f, 0.02f, 0.06f);
            // the creases from the corners: in the fly's own metres (along it, and across from one end's hem)
            var creases = new List<(float ax, float ay, float bx, float by, float w, float a)>();
            foreach (var (yc, ys) in new[] { (0.03f, 1f), (hf - 0.03f, -1f) })
            {
                creases.Add((total - 0.05f, yc, fc[2] + 0.10f, yc + ys * (ovn + 0.30f), 0.07f, 0.02f));
                creases.Add((total - 0.05f, yc, fc[3] + 0.10f, yc + ys * (ovn + 0.70f), 0.06f, 0.016f));
                if (_spec.Awning)
                    creases.Add((0.05f, yc, fc[0] + 0.10f, yc + ys * (ovn + 0.30f), 0.07f, 0.02f));
            }
            var pts = new Vector3[sec.Count, vs.Count];
            var uvs = new Vector2[sec.Count, vs.Count];
            for (int i = 0; i < sec.Count; i++)
            {
                float fx = Atlas.Piecewise(sec.S[i], breaksX, Atlas.FlyX);
                for (int j = 0; j < vs.Count; j++)
                {
                    var p = FlyPoint(sec.U[i], sec.Y[i], sec.S[i], sec.Seg[i], sec.Sig[i], vs[j], fc, total, start.u);
                    float rise = 0f;
                    foreach (var c in creases)
                        rise += Crease(sec.S[i], vs[j] + _h + ovn, c.ax, c.ay, c.bx, c.by, c.w, c.a);
                    pts[i, j] = p + new Vector3(rise * sec.NU[i], rise * sec.NY[i], 0f);
                    uvs[i, j] = Atlas.Uv(Atlas.Fly, fx, Atlas.Piecewise(vs[j], breaksY, Atlas.FlyY));
                }
            }
            TwoSided(pts, uvs, Atlas.Under);
            if (!_spec.Awning)
                return;
            // the awning's two rods, bowed out from the floor's corners to the awning's corners
            foreach (float v in new[] { -(_h + OvMinus - 0.03f), _h + OvPlus - 0.03f })
                Bowed(P(_u0, FloorT + 0.02f, v), P(start.u + 0.02f, start.y - 0.03f, v), 0.10f, 0.007f);
        }

        // --- eyebrow flaps over the windows under the apex, held out on two rods; none at a cab --------------------------
        private void Flaps()
        {
            float xw = _u0 + Profile[2].d * _sx, ww = 1.0f * _sx;
            float lo = FloorT + 0.30f * _k, hi = FloorT + 0.62f * _k, top = FloorT + 0.80f * _k, reachOut = 0.32f * _k;
            float a = xw - ww / 2f - 0.03f, c = xw + ww / 2f + 0.03f;
            const int ni = 9, nj = 5;
            foreach (int sv in new[] { -1, 1 })
            {
                if (sv == _spec.CabEnd)
                    continue;
                var pts = new Vector3[ni, nj];
                var uvs = new Vector2[ni, nj];
                for (int i = 0; i < ni; i++)
                {
                    float ti = (float)i / (ni - 1);
                    for (int j = 0; j < nj; j++)
                    {
                        float tj = (float)j / (nj - 1);
                        float u = a + (c - a) * ti;
                        float reach = reachOut * tj * (1f - 0.14f * MathF.Sin(MathF.PI * ti) * tj);
                        float y = top + (hi - 0.04f - top) * tj - 0.015f * MathF.Sin(MathF.PI * ti) * MathF.Pow(tj, 1.5f) -
                                  0.010f * MathF.Sin(MathF.PI * tj);
                        pts[i, j] = P(u, y, sv * (_h + 0.005f + reach));
                        uvs[i, j] = Atlas.Uv(Atlas.Flap, ti, tj);
                    }
                }
                TwoSided(pts, uvs, Atlas.Roll);
                foreach (float x in new[] { a + 0.03f, c - 0.03f })
                    Rod(P(x, hi - 0.045f, sv * (_h + reachOut - 0.01f)), P(x, lo, sv * (_h + 0.01f)), 0.006f, Atlas.Alu);
            }
        }

        // --- the door's canvas rolled up above it on the vestibule's end wall, tied with two straps ----------------------
        private void Door()
        {
            float wall = _py[5] - FloorT, rollH = 0.83f * wall;
            float u = _pu[6] - (_pu[6] - _pu[5]) * (rollH / wall) + 0.03f, y = FloorT + rollH, dw = 0.42f * _spec.H;
            var a = P(u, y, -dw / 2f - 0.04f);
            var b = P(u, y, dw / 2f + 0.04f);
            Tube(a, b, 0.032f, Atlas.Roll);
            foreach (float t in new[] { 0.2f, 0.8f })
            {
                var m = a + (b - a) * t;
                Tube(m - new Vector3(0f, 0f, 0.012f), m + new Vector3(0f, 0f, 0.012f), 0.036f, Atlas.Strap);
            }
        }

        // --- the floor (the hard base, folded half and opened half) and the ladder to the ground --------------------------
        private void FloorAndLadder()
        {
            var x = new Vector3(1f, 0f, 0f);
            var y = new Vector3(0f, 1f, 0f);
            var z = new Vector3(0f, 0f, 1f);
            Box(P(0f, FloorT / 2f, 0f), x, y, z, new Vector3(_spec.A / 2f, FloorT / 2f, _h), Atlas.Floor);
            StayEnd = Positions.Count;
            Box(P(_spec.A, FloorT / 2f, 0f), x, y, z, new Vector3(_spec.A / 2f, FloorT / 2f, _h), Atlas.Floor, boxUnder: true);
            TurnEnd = Positions.Count;
            float drop = Math.Clamp(_spec.Drop, 0.3f, 4f);
            var top = P(_um + 0.62f * _spec.A, 0f, 0f);
            var bottom = top + new Vector3(0.24f * drop, -drop, 0f);
            LadderTop = top;
            LadderFoot = bottom;
            const float half = 0.22f;
            foreach (float side in new[] { -1f, 1f })
                Rod(top + z * (side * half), bottom + z * (side * half), 0.017f, Atlas.Alu);
            int rungs = Math.Max(3, (int)(drop / 0.3f));
            var along = (bottom - top).normalized;
            var across = Vector3.Cross(along, z).normalized;
            for (int i = 1; i <= rungs; i++)
                Box(top + (bottom - top) * ((float)i / (rungs + 1)), z, along, across, new Vector3(half, 0.012f, 0.035f), Atlas.Alu);
        }

        // --- building blocks ----------------------------------------------------------------------------------------------
        private sealed class Section
        {
            public readonly List<float> U = new(), Y = new(), NU = new(), NY = new(), S = new(), Sig = new(), Corners = new();
            public readonly List<int> Seg = new();
            public int Count => U.Count;
        }

        // An open broken line in the (U, Y) plane with its corners rounded: its points, outward normals (the left of the
        // way), arc length, which straight piece each point is on and how far along it (0..1 between the roundings, -1
        // on a rounding), and the arc length at each corner's middle
        private static Section Fillet((float u, float y)[] pts, float[] radii, float step, float arcStep)
        {
            var sec = new Section();
            var corners = new List<int>();
            float pu = pts[0].u, py = pts[0].y;

            void Line(float au, float ay, float bu, float by, int piece)
            {
                float len = MathF.Max(1e-6f, Hypot(bu - au, by - ay));
                int n = Math.Max(1, (int)MathF.Ceiling(len / step));
                float du = (bu - au) / len, dy = (by - ay) / len;
                for (int i = 0; i < n; i++)
                {
                    sec.U.Add(au + (bu - au) * i / n);
                    sec.Y.Add(ay + (by - ay) * i / n);
                    sec.NU.Add(-dy);
                    sec.NY.Add(du);
                    sec.Seg.Add(piece);
                    sec.Sig.Add((float)i / n);
                }
            }

            for (int i = 1; i < pts.Length - 1; i++)
            {
                float d1u = pts[i].u - pts[i - 1].u, d1y = pts[i].y - pts[i - 1].y, l1 = Hypot(d1u, d1y);
                float d2u = pts[i + 1].u - pts[i].u, d2y = pts[i + 1].y - pts[i].y, l2 = Hypot(d2u, d2y);
                d1u /= l1; d1y /= l1; d2u /= l2; d2y /= l2;
                float r = radii[i];
                float th = MathF.Acos(Math.Clamp(d1u * d2u + d1y * d2y, -1f, 1f));
                float t = r * MathF.Tan(th / 2f);
                float au = pts[i].u - d1u * t, ay = pts[i].y - d1y * t, bu = pts[i].u + d2u * t, by = pts[i].y + d2y * t;
                Line(pu, py, au, ay, i - 1);
                float cross = d1u * d2y - d1y * d2u;
                float niu = cross > 0f ? -d1y : d1y, niy = cross > 0f ? d1u : -d1u;
                float cu = au + niu * r, cy = ay + niy * r;
                float a0 = MathF.Atan2(ay - cy, au - cu), a1 = MathF.Atan2(by - cy, bu - cu);
                float da = a1 - a0;
                while (da > MathF.PI) da -= 2f * MathF.PI;
                while (da <= -MathF.PI) da += 2f * MathF.PI;
                int m = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(da) * r / arcStep));
                for (int j = 0; j < m; j++)
                {
                    float ang = a0 + da * j / m;
                    float u = cu + r * MathF.Cos(ang), y = cy + r * MathF.Sin(ang);
                    sec.U.Add(u);
                    sec.Y.Add(y);
                    sec.NU.Add((u - cu) / r);
                    sec.NY.Add((y - cy) / r);
                    sec.Seg.Add(i - 1);
                    sec.Sig.Add(-1f);
                    if (j == m / 2)
                        corners.Add(sec.Count - 1);
                }
                pu = bu;
                py = by;
            }
            var end = pts[^1];
            Line(pu, py, end.u, end.y, pts.Length - 2);
            {
                float du = end.u - pts[^2].u, dy = end.y - pts[^2].y, l = Hypot(du, dy);
                sec.U.Add(end.u);
                sec.Y.Add(end.y);
                sec.NU.Add(-dy / l);
                sec.NY.Add(du / l);
                sec.Seg.Add(pts.Length - 2);
                sec.Sig.Add(1f);
            }
            sec.S.Add(0f);
            for (int i = 1; i < sec.Count; i++)
                sec.S.Add(sec.S[i - 1] + Hypot(sec.U[i] - sec.U[i - 1], sec.Y[i] - sec.Y[i - 1]));
            for (int piece = 0; piece < pts.Length - 1; piece++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < sec.Count; i++)
                    if (sec.Seg[i] == piece && sec.Sig[i] >= 0f)
                    {
                        lo = MathF.Min(lo, sec.S[i]);
                        hi = MathF.Max(hi, sec.S[i]);
                    }
                if (hi > lo)
                    for (int i = 0; i < sec.Count; i++)
                        if (sec.Seg[i] == piece && sec.Sig[i] >= 0f)
                            sec.Sig[i] = (sec.S[i] - lo) / (hi - lo);
            }
            foreach (int i in corners)
                sec.Corners.Add(sec.S[i]);
            return sec;
        }

        // The arc length where the section passes u, on its first half (the car's side) or its second
        private static float ArcAt(Section sec, float u, bool firstHalf)
        {
            int from = firstHalf ? 0 : sec.Count / 2, to = firstHalf ? sec.Count / 2 : sec.Count - 1;
            for (int i = from; i < to; i++)
            {
                float a = sec.U[i], b = sec.U[i + 1];
                if ((a - u) * (b - u) <= 0f && MathF.Abs(b - a) > 1e-6f)
                    return sec.S[i] + (sec.S[i + 1] - sec.S[i]) * (u - a) / (b - a);
            }
            return firstHalf ? sec.S[0] : sec.S[^1];
        }

        private static List<float> Spaced(float a, float b, float step, float fine, float fineLength)
        {
            var xs = new List<float>();
            for (float x = a; x < a + fineLength - 1e-5f; x += fine)
                xs.Add(x);
            int n = Math.Max(1, (int)MathF.Ceiling((b - a - 2f * fineLength) / step));
            for (int i = 0; i <= n; i++)
                xs.Add(a + fineLength + (b - a - 2f * fineLength) * i / n);
            for (float x = b - fineLength + fine; x < b - 1e-5f; x += fine)
                xs.Add(x);
            xs.Add(b);
            xs.Sort();
            var out_ = new List<float>();
            foreach (float x in xs)
                if (out_.Count == 0 || x - out_[^1] > 1e-4f)
                    out_.Add(x);
            return out_;
        }

        private static float Hypot(float a, float b) => MathF.Sqrt(a * a + b * b);

        // A grid of points as quads, its faces turned away from inside (outward) or towards it
        private void Grid(Vector3[,] pts, Vector2[,] uvs, Vector3 inside, bool outward)
        {
            int ni = pts.GetLength(0), nj = pts.GetLength(1), first = Positions.Count;
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < nj; j++)
                {
                    Positions.Add(pts[i, j]);
                    Uvs.Add(uvs[i, j]);
                }
            float facing = 0f;
            for (int i = 0; i < ni - 1; i++)
                for (int j = 0; j < nj - 1; j++)
                {
                    var a = pts[i, j];
                    var n = Vector3.Cross(pts[i + 1, j] - a, pts[i, j + 1] - a);
                    facing += Vector3.Dot(n, a - inside);
                }
            bool flip = (facing < 0f) == outward;
            for (int i = 0; i < ni - 1; i++)
                for (int j = 0; j < nj - 1; j++)
                {
                    int a = first + i * nj + j, b = a + nj, c = a + 1, d = b + 1;
                    Quad(a, b, c, d, flip);
                }
        }

        // A sheet seen from both sides: the top as painted, the underside one colour (the fly's dark underside, the
        // flaps' canvas)
        private void TwoSided(Vector3[,] pts, Vector2[,] uvs, Region underside)
        {
            int ni = pts.GetLength(0), nj = pts.GetLength(1);
            var below = new Vector3(0f, -100f, 0f);
            Grid(pts, uvs, below, true);
            var flat = new Vector2[ni, nj];
            var centre = Atlas.Centre(underside);
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < nj; j++)
                    flat[i, j] = centre;
            Grid(pts, flat, below, false);
        }

        private void Quad(int a, int b, int c, int d, bool flip)
        {
            if (!flip)
            {
                Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
                Triangles.Add(b); Triangles.Add(d); Triangles.Add(c);
            }
            else
            {
                Triangles.Add(a); Triangles.Add(c); Triangles.Add(b);
                Triangles.Add(b); Triangles.Add(c); Triangles.Add(d);
            }
        }

        // A box around centre on three axes (unit, square to each other) with half sizes along them, flat faces
        private void Box(Vector3 centre, Vector3 ax, Vector3 ay, Vector3 az, Vector3 half, Region piece, bool boxUnder = false)
        {
            var uv = Atlas.Centre(piece);
            var axes = new[] { ax * half.x, ay * half.y, az * half.z };
            for (int k = 0; k < 3; k++)
                foreach (float sign in new[] { -1f, 1f })
                {
                    var n = axes[k] * sign;
                    var e1 = axes[(k + 1) % 3];
                    var e2 = axes[(k + 2) % 3];
                    var c = centre + n;
                    int first = Positions.Count;
                    Positions.Add(c - e1 - e2);
                    Positions.Add(c + e1 - e2);
                    Positions.Add(c - e1 + e2);
                    Positions.Add(c + e1 + e2);
                    bool cover = boxUnder && k == 1 && sign < 0f;
                    for (int i = 0; i < 4; i++)
                        Uvs.Add(cover ? BoxUv : uv);
                    bool flip = Vector3.Dot(Vector3.Cross(e1, e2), n) < 0f;
                    Quad(first, first + 1, first + 2, first + 3, flip);
                    if (!cover)
                        continue;
                    // drawn with the folded box's own material: moved to the second submesh
                    Cover.AddRange(Triangles.GetRange(Triangles.Count - 6, 6));
                    Triangles.RemoveRange(Triangles.Count - 6, 6);
                }
        }

        // A thin square rod from a to b
        private void Rod(Vector3 a, Vector3 b, float r, Region piece)
        {
            var d = b - a;
            float length = d.magnitude;
            if (length < 1e-4f)
                return;
            var z = d / length;
            var x = Vector3.Cross(z, new Vector3(0f, 1f, 0f));
            if (x.magnitude < 1e-3f)
                x = Vector3.Cross(z, new Vector3(1f, 0f, 0f));
            x = x.normalized;
            var y = Vector3.Cross(z, x).normalized;
            Box((a + b) * 0.5f, x, y, z, new Vector3(r, r, length / 2f), piece);
        }

        // A rod bowed out between a and c (the awning's rods), as a few straight pieces
        private void Bowed(Vector3 a, Vector3 c, float sag, float r)
        {
            var d = c - a;
            var side = Vector3.Cross(d, new Vector3(0f, 1f, 0f)).normalized;
            var up = Vector3.Cross(side, d).normalized;
            if (up.y < 0f)
                up = up * -1f;
            const int n = 6;
            var prev = a;
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                var p = a + d * t + up * (sag * MathF.Sin(MathF.PI * t));
                Rod(prev, p, r, Atlas.Alu);
                prev = p;
            }
        }

        // A round tube from a to b with closed ends
        private void Tube(Vector3 a, Vector3 b, float r, Region piece)
        {
            const int sides = 10;
            var uv = Atlas.Centre(piece);
            var z = (b - a).normalized;
            var x = Vector3.Cross(z, new Vector3(0f, 1f, 0f));
            if (x.magnitude < 1e-3f)
                x = Vector3.Cross(z, new Vector3(1f, 0f, 0f));
            x = x.normalized;
            var y = Vector3.Cross(z, x).normalized;
            int first = Positions.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = 2f * MathF.PI * i / sides;
                var off = (x * MathF.Cos(ang) + y * MathF.Sin(ang)) * r;
                Positions.Add(a + off);
                Positions.Add(b + off);
                Uvs.Add(uv);
                Uvs.Add(uv);
            }
            var mid = (a + b) * 0.5f;
            var probe = Vector3.Cross(Positions[first + 2] - Positions[first], Positions[first + 1] - Positions[first]);
            bool flip = Vector3.Dot(probe, Positions[first] - mid) < 0f;
            for (int i = 0; i < sides; i++)
            {
                int p = first + 2 * i;
                Quad(p, p + 2, p + 1, p + 3, flip);
            }
            foreach (var (centre, k) in new[] { (a, 0), (b, 1) })
            {
                int c = Positions.Count;
                Positions.Add(centre);
                Uvs.Add(uv);
                for (int i = 0; i < sides; i++)
                {
                    int p = first + 2 * i + k, q = first + 2 * (i + 1) + k;
                    var n = Vector3.Cross(Positions[p] - centre, Positions[q] - centre);
                    bool outward = Vector3.Dot(n, centre - mid) > 0f;
                    if (outward)
                    {
                        Triangles.Add(c); Triangles.Add(p); Triangles.Add(q);
                    }
                    else
                    {
                        Triangles.Add(c); Triangles.Add(q); Triangles.Add(p);
                    }
                }
            }
        }
    }
}
