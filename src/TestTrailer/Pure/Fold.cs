using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    internal enum FoldKind { Roof, Canvas, Awning, Leg, Kitchen }

    // What unfolds on a trailer (spec 46), baked by tools/bake_fold.py beside its body (Fold/<name>.bin), in the body's
    // own space and in the open position. Nothing of Unity's here.
    internal sealed class Fold
    {
        public const int Version = 1;

        public float Rise, Slide;                                  // the roof's way up; the drawer's way out, along x
        public float WallX, HangY, OuterX, AwningZ0, AwningZ1;     // the awning, all 0: none
        public N3 RoomLow, RoomHigh;                               // what the drawer takes outside the wall
        public bool HasRoof => Rise > 0f;

        public readonly List<(float X, float Z, float Top, float Length)> Legs = new();
        // The body's own triangles that move with a kind: the lid, the drawer's hatch
        public readonly List<(FoldKind Kind, string Part, int[] Triangles)> Cuts = new();
        public readonly List<Piece> Pieces = new();

        public sealed class Piece
        {
            public FoldKind Kind;
            public N3[] Positions, Normals;
            public N2[] Uvs;
            // Worn: wears the body's part of that name, so a livery covers it too
            public readonly List<(string Name, bool Worn, float R, float G, float B, int[] Indices)> Groups = new();
        }

        private static readonly Dictionary<string, (Fold fold, string why)> Cache = new();

        // What unfolds, or null with why
        public static Fold Get(string name, out string why)
        {
            if (!Cache.TryGetValue(name, out var known))
            {
                try
                {
                    string resource = $"TestTrailer.Fold.{name}.bin";
                    using var stream = typeof(Fold).Assembly.GetManifestResourceStream(resource)
                                       ?? throw new InvalidDataException($"no embedded resource '{resource}'");
                    using var reader = new BinaryReader(stream, Encoding.UTF8);
                    known = (Read(reader), null);
                }
                catch (Exception e)
                {
                    known = (null, $"{e.GetType().Name}: {e.Message}");
                }
                Cache[name] = known;
            }
            why = known.why;
            return known.fold;
        }

        private static Fold Read(BinaryReader r)
        {
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "OTHF")
                throw new InvalidDataException("no OTHF header");
            int version = r.ReadInt32();
            if (version != Version)
                throw new InvalidDataException($"version {version}, this build reads {Version}");
            string Text() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
            N3 Point() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            int[] Ints()
            {
                var all = new int[r.ReadInt32()];
                for (int i = 0; i < all.Length; i++)
                    all[i] = r.ReadInt32();
                return all;
            }
            var fold = new Fold
            {
                Rise = r.ReadSingle(), Slide = r.ReadSingle(),
                WallX = r.ReadSingle(), HangY = r.ReadSingle(), OuterX = r.ReadSingle(),
                AwningZ0 = r.ReadSingle(), AwningZ1 = r.ReadSingle(),
                RoomLow = Point(), RoomHigh = Point(),
            };
            for (int i = r.ReadInt32(); i > 0; i--)
                fold.Legs.Add((r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            for (int i = r.ReadInt32(); i > 0; i--)
                fold.Cuts.Add(((FoldKind)r.ReadInt32(), Text(), Ints()));
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var piece = new Piece { Kind = (FoldKind)r.ReadInt32() };
                int n = r.ReadInt32();
                piece.Positions = new N3[n];
                piece.Normals = new N3[n];
                piece.Uvs = new N2[n];
                for (int v = 0; v < n; v++)
                {
                    piece.Positions[v] = Point();
                    piece.Normals[v] = Point();
                    piece.Uvs[v] = new N2(r.ReadSingle(), r.ReadSingle());
                }
                for (int g = r.ReadInt32(); g > 0; g--)
                    piece.Groups.Add((Text(), r.ReadInt32() == 1, r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), Ints()));
                fold.Pieces.Add(piece);
            }
            return fold;
        }
    }

    // Where each kind is at a time from 0 (folded) to 1 (open); folding runs the same back. The roof goes up with its
    // canvas, the drawer slides out, the awning rolls out of the wall, its legs go down last.
    internal readonly struct FoldPose
    {
        public readonly float Roof, Kitchen, Awning, Legs;     // each from 0 to 1

        private FoldPose(float roof, float kitchen, float awning, float legs)
        {
            Roof = roof;
            Kitchen = kitchen;
            Awning = awning;
            Legs = legs;
        }

        public static FoldPose At(float t) =>
            new(Ease(t, 0f, 0.45f), Ease(t, 0.25f, 0.65f), Ease(t, 0.40f, 0.85f), Ease(t, 0.75f, 1f));

        private static float Ease(float t, float from, float to)
        {
            float s = Math.Clamp((t - from) / (to - from), 0f, 1f);
            return s * s * (3f - 2f * s);
        }

        // A kind's scale about the point it hangs at, and its shift from where it is baked: the pieces in the open position,
        // the body's own lid and hatch (cut) in the closed one
        public (N3 scale, N3 pivot, N3 shift, bool shown) Place(Fold fold, FoldKind kind, int leg = 0, float legLength = 1f, bool cut = false)
        {
            switch (kind)
            {
                case FoldKind.Roof:
                    return (N3.One, N3.Zero, new N3(0f, fold.Rise * Roof, 0f), true);
                case FoldKind.Canvas:
                    return (new N3(1f, Math.Max(Roof, 0.001f), 1f), new N3(0f, CanvasBase, 0f), N3.Zero, Roof > 0.01f);
                case FoldKind.Awning:
                    // the cloth's hang grows as it comes out
                    float u = Math.Max(Awning, 0.001f);
                    return (new N3(u, u, 1f), new N3(fold.WallX, fold.HangY, 0f), N3.Zero, Awning > 0.01f);
                case FoldKind.Leg:
                    var at = fold.Legs[leg];
                    return (new N3(1f, Math.Max(Legs * legLength, 0.001f), 1f), new N3(at.X, at.Top, at.Z),
                            new N3((fold.WallX - at.X) * (1f - Awning), 0f, 0f), Legs > 0.01f);
                default:
                    return (N3.One, N3.Zero, new N3(fold.Slide * (cut ? Kitchen : Kitchen - 1f), 0f, 0f), cut || Kitchen > 0.01f);
            }
        }

        // The wall's top the canvas stands on (M and L alike), in the body's space
        public const float CanvasBase = 1.4f;
    }
}
