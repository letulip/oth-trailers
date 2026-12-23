using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // An author's trailer body baked by tools/bake_model.py and embedded in the DLL (Models/<name>.bin): its mesh in the
    // trailer's space with the body's bottom at y 0 and its front at z 0 (back toward -z), one submesh per colour, a
    // collider mesh of the body, and the measures the layout places it by (docs/specs/14-three-models.md). Read once;
    // nothing of Unity's is touched here, the meshes are made at hitching (Look.ModelMesh, Look.ModelHull).
    internal sealed class TrailerModel
    {
        public readonly string Name;
        public float Length, Width, Height, WheelX, RailX, ArchFront, ArchBack, ArchTop, RailFront, RailBack;
        // Each axle behind the body's front, the foremost first; and where a spare wheel hangs: the middle of its inner
        // face against the body's back
        public float[] AxlesFromFront;
        public N3[] Spares;
        // The rear corner stands (OTHM v4): a post that slides down through its mount and a foot under it, as baked (the
        // stand up, as for the road); the mod lowers them to the ground when parked
        public readonly List<Stand> Stands = new();

        public sealed class Stand
        {
            public float PostX, PostZ, PostBottom, PostTop, PostHalf, FootX, FootZ, FootHalfX, FootHalfZ, FootThick;
        }
        public N3[] Positions, Normals;
        // The texture layout: a box projection, 1 per 4 m (the car's dirt and damage textures go on it)
        public System.Numerics.Vector2[] Uvs;
        public readonly List<(float r, float g, float b, float a, string material, int[] indices)> Parts = new();
        // Of Parts, those drawn apart from the part of their name for the snow's scale (SnowScale), at the end
        public readonly HashSet<int> Apart = new();
        public N3[] ColliderPositions;
        public int[] ColliderIndices;
        public int Triangles;
        public byte[] AoPng;
        // Parts named so (spec 53, tools/author_parts.py) lie on no atlas: no livery and no shadow map go on them
        public const string Plain = "PLAIN_";

        // The OTHM version this build reads (tools/bake_model.py writes it; tools/check.py compares Models/*.bin with it)
        public const int Version = 5;

        private static readonly Dictionary<string, TrailerModel> Cache = new();
        private static readonly Dictionary<string, string> Failures = new();

        private TrailerModel(string name) => Name = name;

        // The model, or null with why (logged once by the caller)
        public static TrailerModel Get(string name, out string why)
        {
            why = null;
            if (Cache.TryGetValue(name, out var model))
                return model;
            if (Failures.TryGetValue(name, out why))
                return null;
            try
            {
                string resource = $"TestTrailer.Models.{name}.bin";
                using var stream = typeof(TrailerModel).Assembly.GetManifestResourceStream(resource)
                                   ?? throw new InvalidDataException($"no embedded resource '{resource}'");
                using var reader = new BinaryReader(stream, Encoding.UTF8);
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "OTHM")
                    throw new InvalidDataException("not a baked model (no OTHM header)");
                int version = reader.ReadInt32();
                if (version != Version)
                    throw new InvalidDataException($"version {version}, this build reads {Version}");
                model = new TrailerModel(name)
                {
                    Length = reader.ReadSingle(), Width = reader.ReadSingle(), Height = reader.ReadSingle(),
                    WheelX = reader.ReadSingle(), RailX = reader.ReadSingle(),
                    ArchFront = reader.ReadSingle(), ArchBack = reader.ReadSingle(), ArchTop = reader.ReadSingle(),
                    RailFront = reader.ReadSingle(), RailBack = reader.ReadSingle(),
                };
                model.AxlesFromFront = new float[reader.ReadInt32()];
                for (int i = 0; i < model.AxlesFromFront.Length; i++)
                    model.AxlesFromFront[i] = reader.ReadSingle();
                if (model.AxlesFromFront.Length == 0)
                    throw new InvalidDataException("no axle");
                model.Spares = new N3[reader.ReadInt32()];
                for (int i = 0; i < model.Spares.Length; i++)
                    model.Spares[i] = new N3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                int stands = reader.ReadInt32();
                for (int i = 0; i < stands; i++)
                    model.Stands.Add(new Stand
                    {
                        PostX = reader.ReadSingle(), PostZ = reader.ReadSingle(), PostBottom = reader.ReadSingle(), PostTop = reader.ReadSingle(),
                        PostHalf = reader.ReadSingle(), FootX = reader.ReadSingle(), FootZ = reader.ReadSingle(), FootHalfX = reader.ReadSingle(),
                        FootHalfZ = reader.ReadSingle(), FootThick = reader.ReadSingle(),
                    });
                int vertices = reader.ReadInt32();
                model.Positions = new N3[vertices];
                model.Normals = new N3[vertices];
                model.Uvs = new System.Numerics.Vector2[vertices];
                for (int i = 0; i < vertices; i++)
                {
                    model.Positions[i] = new N3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    model.Normals[i] = new N3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    model.Uvs[i] = new System.Numerics.Vector2(reader.ReadSingle(), reader.ReadSingle());
                }
                int parts = reader.ReadInt32();
                for (int p = 0; p < parts; p++)
                {
                    float r = reader.ReadSingle(), g = reader.ReadSingle(), b = reader.ReadSingle(), a = reader.ReadSingle();
                    reader.ReadSingle();   // metallic: not used by the car's shader here
                    reader.ReadSingle();   // smoothness
                    string material = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                    var indices = new int[reader.ReadInt32()];
                    for (int i = 0; i < indices.Length; i++)
                    {
                        indices[i] = reader.ReadInt32();
                        if (indices[i] < 0 || indices[i] >= vertices)
                            throw new InvalidDataException($"index {indices[i]} out of {vertices} vertices in part '{material}'");
                    }
                    model.Parts.Add((r, g, b, a, material, indices));
                    model.Triangles += indices.Length / 3;
                }
                for (int p = 0; p < parts; p++)
                {
                    var part = model.Parts[p];
                    if (SnowScale.Split(name, part.material, model.Positions, model.Uvs, part.indices) is not { } two)
                        continue;
                    model.Parts[p] = (part.r, part.g, part.b, part.a, part.material, two.left);
                    model.Apart.Add(model.Parts.Count);
                    model.Parts.Add((part.r, part.g, part.b, part.a, part.material, two.apart));
                }
                int hull = reader.ReadInt32();
                model.ColliderPositions = new N3[hull];
                for (int i = 0; i < hull; i++)
                    model.ColliderPositions[i] = new N3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                model.ColliderIndices = new int[reader.ReadInt32()];
                for (int i = 0; i < model.ColliderIndices.Length; i++)
                    model.ColliderIndices[i] = reader.ReadInt32();
                // OTHM v5: the ambient-occlusion map baked on the atlas (PNG), the car shader's _AO_Texture
                model.AoPng = reader.ReadBytes(reader.ReadInt32());
                Cache[name] = model;
                return model;
            }
            catch (Exception e)
            {
                why = $"{e.GetType().Name}: {e.Message}";
                Failures[name] = why;
                return null;
            }
        }

        // The axles' middle behind the body's front
        public float AxleFromFront
        {
            get
            {
                float sum = 0f;
                foreach (float a in AxlesFromFront)
                    sum += a;
                return sum / AxlesFromFront.Length;
            }
        }

        public string Describe() =>
            $"model '{Name}' (baked from the author's FBX: {Positions.Length} vertices, {Triangles} triangles, {Parts.Count} colours; " +
            $"body {Length:0.00} x {Width:0.00} x {Height:0.00} m, axle{(AxlesFromFront.Length > 1 ? "s" : "")} {string.Join(", ", Array.ConvertAll(AxlesFromFront, a => a.ToString("0.00")))} m behind its front under the arches " +
            $"(z {ArchFront:0.00}..{ArchBack:0.00} from the front, {ArchTop:0.00} m high), wheels at ±{WheelX:0.000} m, rails at ±{RailX:0.00} m (z {RailFront:0.00}..{RailBack:0.00}, as its own chassis), {Spares.Length} spare wheel{(Spares.Length == 1 ? "" : "s")})";
    }
}
