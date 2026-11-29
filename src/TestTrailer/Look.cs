using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // The test trailer's sizes and how it looks (docs/test-trailer.md, sections 3 and 7): a plain box on a drawbar and
    // wheels, built in code, in the trailer's own space – its origin the coupling (the hitch), +z toward the car, +y up,
    // the ground at Ground (the car's, measured) – with a plain copy of the car body's material.
    internal sealed class Preset
    {
        public string Name;
        public float Length, Width, Height, Drawbar, Mass;
        public int Axles;
        // An author's body in place of the box (spec 11), and why not when it could not be read
        public TrailerModel Model;
        public string ModelWhy;

        // The size takes the model's body: its length, width, height and axles, and the drawbar that puts the model's axle
        // (under its arches) where 11 % of the mass on the ball puts it with the centre of mass at the body's middle, at
        // least the size's own drawbar (then the load is packed a little forward, Layout.LoadZ). Without the model the box
        // stays, and why is logged.
        public static Preset Modelled(Preset preset, string model)
        {
            preset.Model = TrailerModel.Get(model, out preset.ModelWhy);
            var m = preset.Model;
            if (m == null)
                return preset;
            preset.Length = m.Length;
            preset.Width = m.Width;
            preset.Height = m.Height;
            // axle behind the body's middle by a; com z = a / (1 - 1 / (1 - tongue)); the front at -(-com z - L / 2)
            float a = m.AxleFromFront - m.Length / 2f;
            float comZ = a / (1f - 1f / (1f - Layout.Tongue));
            preset.Drawbar = Math.Max(preset.Drawbar, -comZ - m.Length / 2f);
            preset.Axles = m.AxlesFromFront.Length;
            return preset;
        }
    }

    // The trailer's wheels (spec 12): one set on every car – radius 0.40 m, travel 0.35 m – drawn as the towing car's own
    // rear wheel scaled as a whole to that radius (Scale = 0.40 / the car's), its tyre's width scaled with it
    internal sealed class WheelSpec
    {
        public const float Standard = 0.40f, MaxTravel = 0.35f;
        public float Radius, Width, Travel, Track, CarRadius, CarWidth, Scale;
        public string From;
    }

    // Where the parts of a size go in the trailer's space (the coupling at the origin) for a ground height under the
    // coupling (spec 04): each axle hangs under the frame on leaf springs as a car's body on its axles – the axle's
    // centre at ground + the wheel's radius (static), the frame rails' underside 0.15 m over it, the rails 0.12 m deep,
    // the drawbar's line at their middle, the floor on them; the body on the frame between the wheels, the wheels beside
    // it under fenders 0.13 m over their static top. The drawbar runs level from the frame and steps to the hitch's
    // height at 45° near the coupling (a Z). The axle (the tandem's middle) where the body's centre of mass puts 11 % of
    // the mass on the ball.
    internal sealed class Layout
    {
        public const float TandemSpacing = 0.9f, TandemGap = 0.12f, TyreGap = 0.04f, Tongue = 0.11f;
        public const float BarHalf = 0.05f, HeadLength = 0.2f, Chamfer = 0.25f;
        public const float Springs = 0.15f, Frame = 0.12f, FenderGap = 0.13f, MaxStep = 0.6f;
        // The lift (spec 12): the hangers 0.10 m (4") longer when the Z's step would be over 0.40 m
        public const float LiftHeight = 0.10f, LiftAt = 0.40f;
        public const float ChassisShare = 0.20f, ShellShare = 0.15f, LoadShare = 0.65f;

        public readonly Preset Preset;
        public readonly WheelSpec Wheels;
        public readonly float Ground, AxleY, RailBottom, LineY, FloorY, Step, StepStart, FenderY, Front, Back, AxleZ, WheelX, HubY, RailX;
        public readonly float ComTarget, LoadHeight, LoadZ, Spacing, Lift, UnliftedStep;
        public readonly float[] Axles;
        public readonly N3 BodyCentre, BodySize, Com;
        public readonly bool Chamfered;

        public Layout(Preset preset, float ground, WheelSpec wheels)
        {
            Preset = preset;
            Wheels = wheels;
            Ground = ground;
            HubY = AxleY = ground + wheels.Radius;
            // The Z: from the drawbar's line up (or down) to the coupling's height (0) at 45°, its run |step|, beginning
            // 0.2 + |step| before the coupling. A step over 0.40 m up to the ball lifts the frame on 0.10 m longer hangers.
            UnliftedStep = 0f - (AxleY + Springs + Frame / 2f);
            Lift = UnliftedStep > LiftAt ? LiftHeight : 0f;
            RailBottom = AxleY + Springs + Lift;
            LineY = RailBottom + Frame / 2f;
            FloorY = RailBottom + Frame;
            Step = 0f - LineY;
            StepStart = -(HeadLength + Math.Abs(Step));
            FenderY = AxleY + wheels.Radius + FenderGap;
            Front = -preset.Drawbar;
            Back = Front - preset.Length;
            BodyCentre = new N3(0f, FloorY + preset.Height / 2f, (Front + Back) / 2f);
            BodySize = new N3(preset.Width, preset.Height, preset.Length);
            // The weight low (spec 10), the mass as it is: the chassis (frame, axles, drawbar, floor) at the rails' middle,
            // the shell (walls, roof) at the box's centre, the load packed on the floor as a box of the body's width and
            // length, as high as puts the whole at the floor + 0.2 of the box's height (S: 0.15)
            ComTarget = (preset.Name == "S" ? 0.15f : 0.2f) * preset.Height;
            float loadMiddle = (ComTarget - ChassisShare * (LineY - FloorY) - ShellShare * preset.Height / 2f) / LoadShare;
            LoadHeight = Math.Clamp(2f * loadMiddle, 0.05f, preset.Height);
            float comY = ChassisShare * LineY + ShellShare * (FloorY + preset.Height / 2f) + LoadShare * (FloorY + LoadHeight / 2f);
            Com = new N3(0f, comY, BodyCentre.Z);
            // tongue share = (com z - axle z) / (0 - axle z)  =>  axle z = com z / (1 - share)
            AxleZ = Com.Z / (1f - Tongue);
            // A tandem's axles the wheel's diameter and 0.12 m between the tyres apart, at least 0.9 m (0.92 with the 0.40 m
            // wheels of spec 12)
            Spacing = Math.Max(TandemSpacing, 2f * wheels.Radius + TandemGap);
            Axles = preset.Axles > 1 ? new[] { AxleZ + Spacing / 2f, AxleZ - Spacing / 2f } : new[] { AxleZ };
            // Beside the body by the tyre's width, on every car the same (spec 12: L no longer widens to the car's track)
            WheelX = preset.Width / 2f + TyreGap + wheels.Width / 2f;
            RailX = preset.Width / 2f - 0.2f;
            Chamfered = preset.Name != "S";
            // A model's wheels go under its arches, its rails inside its wheel wells; it has no chamfers of ours
            if (preset.Model != null)
            {
                WheelX = preset.Model.WheelX;
                RailX = preset.Model.RailX;
                Chamfered = false;
                // ... and its axles are where its arches are: the load goes fore or aft of the body's middle for the 11 %
                Axles = Array.ConvertAll(preset.Model.AxlesFromFront, a => Front - a);
                AxleZ = Front - preset.Model.AxleFromFront;
                Spacing = Axles.Length > 1 ? Axles[0] - Axles[1] : 0f;
                float want = AxleZ * (1f - Tongue);
                LoadZ = Math.Clamp((want - BodyCentre.Z) / LoadShare, -preset.Length / 4f, preset.Length / 4f);
                Com = new N3(0f, comY, BodyCentre.Z + LoadShare * LoadZ);
            }
        }

        // The lower edges' chamfer (M and L), and where the frame's rails end: square, as long as the body's flat bottom
        // (where the chamfers meet the floor); S's rails run full length. The ends stay square for lamps or shackles later.
        public float ChamferSize => Chamfered ? Math.Min(Chamfer, Preset.Height / 3f) : 0f;
        // Under a model they are as long as its own chassis' rails were.
        public float RailFront => Preset.Model != null ? Front + Preset.Model.RailFront : Front - ChamferSize;
        public float RailBack => Preset.Model != null ? Front + Preset.Model.RailBack : Back + ChamferSize;

        public float TonguePercent => 100f * (Com.Z - AxleZ) / (0f - AxleZ);

        // The step the Z must make, and whether it is within what the trailer can take (±0.6 m)
        public bool StepFits => Math.Abs(Step) <= MaxStep;
    }

    // The axle's look: its leaf springs (0.7 m long) and their top over the axle's centre at rest. Each spring hangs
    // from its two hangers by its ends and rests on the axle by its middle: the ends stay under the hangers, the middle
    // moves with the axle (its arch shortening as the axle rises), never higher than just under the frame's rails.
    internal static class AxleLook
    {
        public const float SpringHalf = 0.35f, SpringTop = 0.095f, Leaf = 0.03f, LeafWidth = 0.07f;
    }

    internal static class Look
    {
        public static readonly Preset[] Presets =
        {
            Preset.Modelled(new() { Name = "S", Length = 2.4f, Width = 1.4f, Height = 0.9f, Drawbar = 1.2f, Axles = 1, Mass = 350f }, "S"),
            Preset.Modelled(new() { Name = "M", Length = 3.6f, Width = 1.8f, Height = 1.6f, Drawbar = 1.35f, Axles = 1, Mass = 800f }, "M"),
            Preset.Modelled(new() { Name = "L", Length = 4.6f, Width = 2.0f, Height = 2.2f, Drawbar = 1.5f, Axles = 2, Mass = 1400f }, "L"),
        };

        private static readonly int[] Textures =
        {
            Shader.PropertyToID("_Main_Texture"), Shader.PropertyToID("_Livery_Texture"), Shader.PropertyToID("_AO_Texture"),
            Shader.PropertyToID("_BaseMap"), Shader.PropertyToID("_MainTex"),
        };
        private static readonly string[] TextureNames = { "_Main_Texture", "_Livery_Texture", "_AO_Texture", "_BaseMap", "_MainTex" };
        private static readonly int Mask = Shader.PropertyToID("_Mask_Texture");
        private static readonly int[] Colours = { Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color") };
        private static readonly string[] ColourNames = { "_BaseColor", "_Color" };
        private static readonly Color Grey = new(0.75f, 0.75f, 0.75f, 1f);
        // The coupling head: the drawbar's tube 0.12 m wide, as high as the bar, after a 0.03 m taper
        public const float HeadHalfX = 0.06f, HeadHalfY = 0.05f, HeadTaper = 0.03f;

        // The body, the drawbar from the body's front to the coupling head (its tip on the origin) and the axle beams
        // The body (its lower front and rear edges chamfered on M and L), the level drawbar from the body's front to the
        // coupling head (its tip on the origin), a fender over each side's wheels, and the hangers from the floor down to
        // the axles
        // The body (its lower front and rear edges chamfered on M and L) on its frame rails, the Z drawbar from the
        // frame to the coupling head (its tip on the origin), the spring hangers under the rails, a fender over each
        // side's wheels. The axles and their springs are drawn with the wheels (AxleLook), as they move with them.
        // The body's side profile in (z, y), going round: front top, front low, (chamfer), back low, (chamfer), back top
        public static List<(float z, float y)> Profile(Layout l)
        {
            float bottom = l.FloorY, top = l.FloorY + l.Preset.Height, c = l.ChamferSize;
            if (c <= 0f)
                return new List<(float z, float y)> { (l.Front, top), (l.Front, bottom), (l.Back, bottom), (l.Back, top) };
            return new List<(float z, float y)>
            {
                (l.Front, top), (l.Front, bottom + c), (l.Front - c, bottom), (l.Back + c, bottom), (l.Back, bottom + c), (l.Back, top),
            };
        }

        // An author's model as one mesh, a submesh per colour, in the model's own space (the body's bottom and front at 0)
        public static Mesh ModelMesh(TrailerModel model)
        {
            var mesh = new Mesh { name = "TestTrailer model " + model.Name };
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (model.Positions.Length > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var points = new Vector3[model.Positions.Length];
            var normals = new Vector3[model.Positions.Length];
            var uvs = new Vector2[model.Positions.Length];
            for (int i = 0; i < points.Length; i++)
            {
                uvs[i] = new Vector2(model.Uvs[i].X, model.Uvs[i].Y);
                var p = model.Positions[i];
                var n = model.Normals[i];
                points[i] = new Vector3(p.X, p.Y, p.Z);
                normals[i] = new Vector3(n.X, n.Y, n.Z);
            }
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.subMeshCount = model.Parts.Count;
            for (int i = 0; i < model.Parts.Count; i++)
                mesh.SetTriangles(model.Parts[i].indices, i);
            mesh.RecalculateBounds();
            return mesh;
        }

        // The model's collider mesh (its body, roof and front box) moved to where the model stands in the trailer's space
        public static Mesh ModelHull(TrailerModel model, N3 at)
        {
            var mesh = new Mesh { name = "TestTrailer model hull " + model.Name };
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var points = new Vector3[model.ColliderPositions.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var p = model.ColliderPositions[i] + at;
                points[i] = new Vector3(p.X, p.Y, p.Z);
            }
            mesh.vertices = points;
            mesh.SetTriangles(model.ColliderIndices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // A copy of the trailer's material in one of the model's colours (sRGB, as the author painted it): its colour, and
        // (spec 16) its main and livery textures a tiny texture of that colour, so a painted area (the mask's B) wears the
        // part's colour whether the shader takes it from the colour or from those textures
        public static Material Tinted(Material source, float r, float g, float b, string name)
        {
            var material = new Material(source) { name = "TestTrailer " + name };
            var colour = new Color(r, g, b, 1f);
            for (int i = 0; i < Colours.Length; i++)
                if (material.HasProperty(Colours[i]))
                    material.SetColor(Colours[i], colour);
            Paint(material, colour);
            // spec 20: on painted areas the car shader multiplies the main texture by _Color, so the colour came twice
            // (sand turned olive): the car shader's paint keeps its colour in the textures and a white _Color; glass sets
            // its colour back (SetGlassColour)
            if (material.HasProperty(MainTexture))
                SetColour(material, Color.white);
            return material;
        }

        public static void SetColour(Material material, Color colour)
        {
            for (int i = 0; i < Colours.Length; i++)
                if (material.HasProperty(Colours[i]))
                    material.SetColor(Colours[i], colour);
        }

        private static readonly int MainTexture = Shader.PropertyToID("_Main_Texture"), LiveryTexture = Shader.PropertyToID("_Livery_Texture");
        private static readonly Dictionary<int, Texture2D> ColourTextures = new();

        // The main and livery textures of a material a plain texture of one colour (cached per colour)
        public static void Paint(Material material, Color colour)
        {
            if (material == null)
                return;
            var texture = ColourTexture(colour);
            if (material.HasProperty(MainTexture))
                material.SetTexture(MainTexture, texture);
            if (material.HasProperty(LiveryTexture))
                material.SetTexture(LiveryTexture, texture);
        }

        public static Texture2D ColourTexture(Color colour)
        {
            int key = ((int)(colour.r * 255f + 0.5f) << 16) | ((int)(colour.g * 255f + 0.5f) << 8) | (int)(colour.b * 255f + 0.5f);
            if (ColourTextures.TryGetValue(key, out var known) && known != null)
                return known;
            // sRGB, as the colour is: RGBA32 without the linear flag
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, false) { name = $"TestTrailer colour {key:X6}" };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    texture.SetPixel(x, y, colour);
            texture.Apply(false, false);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            ColourTextures[key] = texture;
            return texture;
        }

        // The collider's mesh: the chamfered body exactly (a convex prism), for a convex MeshCollider (spec 10)
        public static Mesh Hull(Layout l)
        {
            var shape = new Shape();
            shape.Prism(Profile(l), l.Preset.Width / 2f);
            return ToMesh(shape, "TestTrailer hull");
        }

        public static Shape Body(Layout l)
        {
            var shape = new Shape();
            var p = l.Preset;
            // The box, or nothing here when an author's model is the body (drawn as its own part, Look.ModelMesh)
            if (p.Model == null)
                shape.Prism(Profile(l), p.Width / 2f);
            // The frame: two rails under the body's flat bottom (spec 10: as long as it, square ends), 0.12 m deep, a cross
            // member at each end
            float railY = l.RailBottom + Layout.Frame / 2f;
            foreach (float side in new[] { -1f, 1f })
                shape.Box(new N3(side * l.RailX, railY, (l.RailFront + l.RailBack) / 2f), new N3(0.04f, Layout.Frame / 2f, (l.RailFront - l.RailBack) / 2f));
            foreach (float z in new[] { l.RailFront - 0.04f, l.RailBack + 0.04f })
                shape.Box(new N3(0f, railY, z), new N3(l.RailX, Layout.Frame / 2f - 0.01f, 0.04f));
            // The Z drawbar as one piece (spec 15): a square tube swept from the frame's front cross member along its line,
            // a 45° step to the coupling's height, level again into the coupling head – mitred at each bend (the rings
            // shared, nothing overlapping) – and the head itself the same tube a little wider for its last 0.17 m, after a
            // short taper
            var rail = new N3(0f, l.LineY, l.RailFront - 0.04f);
            var low = new N3(0f, l.LineY, l.StepStart);
            var high = new N3(0f, 0f, -Layout.HeadLength);
            var path = new List<(N3 at, float halfX, float halfY)> { (rail, Layout.BarHalf, Layout.BarHalf) };
            if (Math.Abs(l.Step) > 0.01f && low.Z > rail.Z + 0.05f)
                path.Add((low, Layout.BarHalf, Layout.BarHalf));
            path.Add((high, Layout.BarHalf, Layout.BarHalf));
            path.Add((high + new N3(0f, 0f, HeadTaper), HeadHalfX, HeadHalfY));
            path.Add((new N3(0f, 0f, 0f), HeadHalfX, HeadHalfY));
            shape.Sweep(path);
            // The spring hangers: under the rails at each spring's ends, from the rails down to the springs' top at rest
            foreach (float z in l.Axles)
                foreach (float side in new[] { -1f, 1f })
                    foreach (float end in new[] { -AxleLook.SpringHalf, AxleLook.SpringHalf })
                        shape.Box(new N3(side * l.RailX, (l.RailBottom + l.AxleY + AxleLook.SpringTop) / 2f, z + end),
                            new N3(0.025f, Math.Max(0.005f, (l.RailBottom - l.AxleY - AxleLook.SpringTop) / 2f), 0.025f));
            // Fenders 0.13 m over the wheels' static top, joined to the body (a model has its own arches)
            if (p.Model != null)
                return shape;
            var w = l.Wheels;
            float first = l.Axles[0] + w.Radius + 0.05f, last = l.Axles[l.Axles.Length - 1] - w.Radius - 0.05f;
            foreach (float side in new[] { -1f, 1f })
            {
                shape.Box(new N3(side * l.WheelX, l.FenderY, (first + last) / 2f), new N3(w.Width / 2f + 0.04f, 0.02f, (first - last) / 2f));
                float inner = p.Width / 2f, outer = l.WheelX - w.Width / 2f - 0.04f;
                if (outer > inner + 0.01f)
                    shape.Box(new N3(side * (inner + outer) / 2f, l.FenderY, (first + last) / 2f), new N3((outer - inner) / 2f, 0.02f, (first - last) / 2f));
            }
            return shape;
        }

        // One axle as it moves with its wheels, round its own centre: the beam across from hub to hub
        public static Shape Axle(Layout l)
        {
            var shape = new Shape();
            shape.Box(new N3(0f, 0f, 0f), new N3(l.WheelX - l.Wheels.Width / 2f, 0.035f, 0.035f));
            return shape;
        }

        // A unit box (1 m each way round its centre): a leaf spring's half, scaled and turned every frame
        public static Shape Unit()
        {
            var shape = new Shape();
            shape.Box(new N3(0f, 0f, 0f), new N3(0.5f, 0.5f, 0.5f));
            return shape;
        }

        // One wheel round its own centre, its axis along x
        public static Shape Wheel(float radius, float width)
        {
            var shape = new Shape();
            shape.Wheel(new N3(0f, 0f, 0f), radius, width / 2f, 12);
            return shape;
        }

        public static Mesh ToMesh(Shape shape, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var points = new Vector3[shape.Positions.Count];
            var uvs = new Vector2[shape.Positions.Count];
            for (int i = 0; i < points.Length; i++)
            {
                var p = shape.Positions[i];
                points[i] = new Vector3(p.X, p.Y, p.Z);
                var uv = shape.Uvs[i];
                uvs[i] = new Vector2(uv.u, uv.v);
            }
            mesh.vertices = points;
            mesh.uv = uvs;
            mesh.SetTriangles(shape.Triangles.ToArray(), 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // A copy of the car body's material (its largest renderer under Parts) with the textures plain white and the
        // colour light grey; or Unity's URP Lit when the copy has none of those properties or the preferences ask for it
        public static Material MakeMaterial(Transform root, out string how)
        {
            string why = "the preferences ask for it (LitShader)";
            Material copy = null;
            if (!Mod.LitShader.Value)
            {
                var body = BodyRenderer(root);
                var source = body != null ? body.sharedMaterial : null;
                if (source == null)
                    why = "no body renderer under Parts";
                else
                {
                    var material = new Material(source) { name = "TestTrailer" };
                    try
                    {
                        if (Plain(material, out var set))
                        {
                            how = $"a copy of '{body.name}''s material '{source.name}' (shader '{(material.shader != null ? material.shader.name : "?")}'): {string.Join(", ", set)}";
                            return material;
                        }
                        copy = material;
                        why = $"'{body.name}''s material '{source.name}' has none of {string.Join(", ", TextureNames)}, {string.Join(", ", ColourNames)}";
                    }
                    catch (Exception e)
                    {
                        // Nothing half-made left behind: the copy goes, URP Lit instead
                        Object.Destroy(material);
                        why = $"the copy of '{body.name}''s material failed ({e.Message})";
                    }
                }
            }
            Material lit = null;
            try
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    if (copy != null)
                    {
                        how = $"the body material's copy as it is: {why}, and Shader.Find(\"Universal Render Pipeline/Lit\") found nothing";
                        return copy;
                    }
                    shader = Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Standard");
                    if (shader == null)
                        throw new InvalidOperationException($"no material for the box: {why}, and no URP Lit, Simple Lit or Standard shader found");
                    why += ", and Shader.Find(\"Universal Render Pipeline/Lit\") found nothing";
                }
                lit = new Material(shader) { name = "TestTrailer" };
                if (lit.HasProperty(Colours[0]))
                    lit.SetColor(Colours[0], Grey);
                how = $"{shader.name}, light grey: {why}";
            }
            catch (Exception)
            {
                if (copy != null)
                    Object.Destroy(copy);
                if (lit != null)
                    Object.Destroy(lit);
                throw;
            }
            if (copy != null)
                Object.Destroy(copy);
            return lit;
        }

        // The copy's textures plain white, its colour light grey, its glass and paint mask black; whether any of the
        // texture or colour properties was there
        private static bool Plain(Material material, out List<string> set)
        {
            set = new List<string>();
            for (int i = 0; i < Textures.Length; i++)
                if (material.HasProperty(Textures[i]))
                {
                    material.SetTexture(Textures[i], Texture2D.whiteTexture);
                    set.Add(TextureNames[i] + " white");
                }
            bool painted = set.Count > 0;
            for (int i = 0; i < Colours.Length; i++)
                if (material.HasProperty(Colours[i]))
                {
                    material.SetColor(Colours[i], Grey);
                    set.Add(ColourNames[i] + " grey");
                    painted = true;
                }
            // spec 16: the main and livery textures the box's grey, as the tinted parts wear their own colour; spec 20: the
            // colour white on the car shader's paint, so the grey is not applied twice
            Paint(material, Grey);
            set.Add("_Main_Texture and _Livery_Texture grey");
            if (material.HasProperty(MainTexture))
            {
                SetColour(material, Color.white);
                set.Add("_Color white (paint: the colour in the textures)");
            }
            if (material.HasProperty(Mask))
            {
                // spec 16: the car shader's mask is R lights, G glass, B paint (the Protector's masks texture); black made the
                // whole trailer «no paint», so the car's dirt and damage never showed on it. Painted now (B = 1)
                material.SetTexture(Mask, MaskTexture(MaskKind.Paint));
                set.Add("_Mask_Texture paint (B)");
            }
            return painted;
        }

        // The car's units (spec 19): the game's car bodies are meshes in 0.01-units (the Protector's body spans about 0.02 in
        // height) drawn ×100 by their node, their object space's origin the car root, about 0.12 m over the ground. The car
        // shader's dirt grows by object-space height in those units, so a trailer mesh wearing the car material is drawn
        // the same way: its vertices ×0.01 from an origin like the car's, its renderer at that origin scaled 100
        public const float CarUnit = 0.01f, CarScale = 100f, CarOriginOverGround = 0.12f;

        public static Mesh InCarUnits(Mesh mesh, N3 origin)
        {
            var vertices = mesh.vertices;
            var moved = new Vector3[vertices.Length];
            for (int i = 0; i < moved.Length; i++)
            {
                var v = vertices[i];
                moved[i] = new Vector3((v.x - origin.X) * CarUnit, (v.y - origin.Y) * CarUnit, (v.z - origin.Z) * CarUnit);
            }
            mesh.vertices = moved;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Whether a material copy still holds the car's damage textures (the scratches: R scratches, G cracks, B dents, and
        // their normal map), by name, for the log
        public static string DamageTextures(Material material)
        {
            string One(string name)
            {
                try
                {
                    if (!material.HasProperty(name))
                        return $"{name} none (no such property)";
                    var texture = material.GetTexture(name);
                    return texture != null ? $"{name} '{texture.name}'" : $"{name} empty";
                }
                catch (Exception e)
                {
                    return $"{name} unread ({e.Message})";
                }
            }
            return material == null ? "no material" : $"{One("_Damage_Texture")}, {One("_Damage_Normal")}";
        }

        // The car shader's mask (R lights, G glass, B paint) as a tiny plain texture of one kind each
        public enum MaskKind
        {
            Paint,
            Glass,
            Lights,
        }

        private static readonly Dictionary<MaskKind, Texture2D> MaskTextures = new();

        public static Texture2D MaskTexture(MaskKind kind)
        {
            if (MaskTextures.TryGetValue(kind, out var known) && known != null)
                return known;
            var colour = kind switch
            {
                MaskKind.Glass => new Color(0f, 1f, 0f, 1f),
                MaskKind.Lights => new Color(1f, 0f, 0f, 1f),
                _ => new Color(0f, 0f, 1f, 1f),
            };
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "TestTrailer mask " + kind };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    texture.SetPixel(x, y, colour);
            texture.Apply(false, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            MaskTextures[kind] = texture;
            return texture;
        }

        // A model part's mask: glass for the author's window colours (by name, or a very dark colour), paint otherwise
        public static MaskKind PartMask(string name, float r, float g, float b)
        {
            string lower = (name ?? "").ToLowerInvariant();
            bool dark = Math.Max(r, Math.Max(g, b)) < 0.05f && !lower.Contains("charcoal") && !lower.Contains("black") && !lower.Contains("tyre") && !lower.Contains("tire");
            if (lower.Contains("glass") || lower.Contains("window") || lower == "material.013" || dark)
                return MaskKind.Glass;
            return MaskKind.Paint;
        }

        // A model's baked ambient-occlusion map (OTHM v5) as a texture, once per model: the car shader's _AO_Texture, where
        // its dirt gathers (spec 18)
        private static readonly int AoTextureId = Shader.PropertyToID("_AO_Texture");
        private static readonly Dictionary<string, Texture2D> AoTextures = new();

        public static string SetAo(Material material, TrailerModel model)
        {
            if (material == null || model?.AoPng == null || model.AoPng.Length == 0 || !material.HasProperty(AoTextureId))
                return "white (no map)";
            if (!AoTextures.TryGetValue(model.Name, out var texture) || texture == null)
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = "TestTrailer AO " + model.Name };
                if (!ImageConversion.LoadImage(texture, new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(model.AoPng), false))
                    return "white (the map did not load)";
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                AoTextures[model.Name] = texture;
            }
            material.SetTexture(AoTextureId, texture);
            return $"the model's baked map ({texture.width}×{texture.height})";
        }

        public static void SetMask(Material material, MaskKind kind)
        {
            if (material != null && material.HasProperty(Mask))
                material.SetTexture(Mask, MaskTexture(kind));
        }

        // The car's largest drawn mesh under Parts: its body
        internal static MeshRenderer BodyRenderer(Transform root)
        {
            var parts = root.Find("Parts");
            if (parts == null)
                return null;
            MeshRenderer best = null;
            float most = -1f;
            foreach (var renderer in parts.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (renderer == null || !renderer.enabled)
                    continue;
                var e = renderer.bounds.extents;
                float volume = e.x * e.y * e.z;
                if (volume > most)
                {
                    most = volume;
                    best = renderer;
                }
            }
            return best;
        }

        // A line on the screen, the game's own notification
        public static void Say(string text)
        {
            try
            {
                var hud = HUDManager.Instance;
                if (hud != null)
                    hud.ShowNotification(new Color(0.85f, 0.7f, 0.45f), text);
            }
            catch (Exception e)
            {
                Once.Warn("notification", $"the notification not shown: {e.Message}");
            }
        }
    }

    // A mesh made of flat faces, each face its own vertices
    internal sealed class Shape
    {
        public readonly List<N3> Positions = new();
        public readonly List<(float u, float v)> Uvs = new();
        public readonly List<int> Triangles = new();

        // A quad from its four corners laid out as c-e1-e2, c+e1-e2, c-e1+e2, c+e1+e2, facing outward. Its UVs span a
        // hair round the texture's middle: the plain textures read one colour, and the tangents still come out right.
        public void Quad(N3 a, N3 b, N3 c, N3 d, N3 outward)
        {
            int first = Positions.Count;
            Positions.Add(a);
            Positions.Add(b);
            Positions.Add(c);
            Positions.Add(d);
            Uvs.Add((0.5f, 0.5f));
            Uvs.Add((0.501f, 0.5f));
            Uvs.Add((0.5f, 0.501f));
            Uvs.Add((0.501f, 0.501f));
            bool flip = N3.Dot(N3.Cross(b - a, c - a), outward) < 0f;
            if (!flip)
            {
                Triangles.Add(first); Triangles.Add(first + 1); Triangles.Add(first + 2);
                Triangles.Add(first + 1); Triangles.Add(first + 3); Triangles.Add(first + 2);
            }
            else
            {
                Triangles.Add(first); Triangles.Add(first + 2); Triangles.Add(first + 1);
                Triangles.Add(first + 1); Triangles.Add(first + 2); Triangles.Add(first + 3);
            }
        }

        public void Triangle(N3 a, N3 b, N3 c, N3 outward)
        {
            int first = Positions.Count;
            Positions.Add(a);
            Positions.Add(b);
            Positions.Add(c);
            Uvs.Add((0.5f, 0.5f));
            Uvs.Add((0.501f, 0.5f));
            Uvs.Add((0.5f, 0.501f));
            bool flip = N3.Dot(N3.Cross(b - a, c - a), outward) < 0f;
            Triangles.Add(first);
            Triangles.Add(flip ? first + 2 : first + 1);
            Triangles.Add(flip ? first + 1 : first + 2);
        }

        // An axis-aligned box
        public void Box(N3 centre, N3 half) =>
            Box(centre, new N3(1f, 0f, 0f), new N3(0f, 1f, 0f), new N3(0f, 0f, 1f), half);

        // A box around centre on three axes (unit, square to each other) with half sizes along them
        public void Box(N3 centre, N3 ax, N3 ay, N3 az, N3 half)
        {
            var axes = new[] { ax * half.X, ay * half.Y, az * half.Z };
            for (int k = 0; k < 3; k++)
                foreach (float sign in new[] { -1f, 1f })
                {
                    var n = axes[k] * sign;
                    var e1 = axes[(k + 1) % 3];
                    var e2 = axes[(k + 2) % 3];
                    var c = centre + n;
                    Quad(c - e1 - e2, c + e1 - e2, c - e1 + e2, c + e1 + e2, n);
                }
        }

        // A prism across the trailer: a convex side profile in (z, y), from x - halfWidth to x + halfWidth, with its ends
        public void Prism(List<(float z, float y)> profile, float halfWidth, float x = 0f)
        {
            float cz = 0f, cy = 0f;
            foreach (var (z, y) in profile)
            {
                cz += z;
                cy += y;
            }
            cz /= profile.Count;
            cy /= profile.Count;
            for (int i = 0; i < profile.Count; i++)
            {
                var (z0, y0) = profile[i];
                var (z1, y1) = profile[(i + 1) % profile.Count];
                var outward = new N3(0f, (y0 + y1) / 2f - cy, (z0 + z1) / 2f - cz);
                Quad(new N3(x - halfWidth, y0, z0), new N3(x - halfWidth, y1, z1), new N3(x + halfWidth, y0, z0), new N3(x + halfWidth, y1, z1), outward);
                foreach (float side in new[] { -1f, 1f })
                    Triangle(new N3(x + side * halfWidth, cy, cz), new N3(x + side * halfWidth, y0, z0), new N3(x + side * halfWidth, y1, z1), new N3(side, 0f, 0f));
            }
        }

        // A rectangular tube swept along a path in the trailer's (y, z) plane (x across): each point a ring of four corners,
        // its half sizes across (x) and square to the path (in the plane); at a bend the ring lies on the bisecting plane,
        // its corners pushed out by 1/cos of half the bend (a mitre), so neighbouring sections share it and nothing
        // overlaps; both ends capped
        public void Sweep(List<(N3 at, float halfX, float halfY)> path)
        {
            int n = path.Count;
            if (n < 2)
                return;
            var across = new N3(1f, 0f, 0f);
            var rings = new List<N3[]>();
            for (int i = 0; i < n; i++)
            {
                // the section's own directions in, out and the mitre's normal (square to the path, in the plane)
                var d0 = i > 0 ? N3.Normalize(path[i].at - path[i - 1].at) : N3.Normalize(path[1].at - path[0].at);
                var d1 = i < n - 1 ? N3.Normalize(path[i + 1].at - path[i].at) : d0;
                var n0 = N3.Normalize(N3.Cross(d0, across));
                var n1 = N3.Normalize(N3.Cross(d1, across));
                var m = n0 + n1;
                m = m.LengthSquared() > 1e-6f ? N3.Normalize(m) : n0;
                float stretch = 1f / Math.Max(0.3f, N3.Dot(m, n0));
                var (at, hx, hy) = path[i];
                var up = m * (hy * stretch);
                var side = across * hx;
                rings.Add(new[] { at + side + up, at - side + up, at - side - up, at + side - up });
            }
            for (int i = 0; i < n - 1; i++)
            {
                var a = rings[i];
                var b = rings[i + 1];
                var middle = (path[i].at + path[i + 1].at) / 2f;
                for (int k = 0; k < 4; k++)
                {
                    int k1 = (k + 1) % 4;
                    var face = (a[k] + a[k1] + b[k] + b[k1]) / 4f;
                    Quad(a[k], a[k1], b[k], b[k1], face - middle);
                }
            }
            Cap(rings[0], path[0].at - path[1].at);
            Cap(rings[n - 1], path[n - 1].at - path[n - 2].at);
        }

        private void Cap(N3[] ring, N3 outward) => Quad(ring[0], ring[1], ring[3], ring[2], outward);

        // A square bar from a to b
        public void Rod(N3 a, N3 b, float half)
        {
            var d = b - a;
            float length = d.Length();
            if (length < 1e-4f)
                return;
            var z = d / length;
            var x = N3.Cross(z, new N3(0f, 1f, 0f));
            if (x.Length() < 1e-3f)
                x = N3.Cross(z, new N3(1f, 0f, 0f));
            x = N3.Normalize(x);
            var y = N3.Normalize(N3.Cross(z, x));
            Box((a + b) * 0.5f, x, y, z, new N3(half, half, length / 2f));
        }

        // A tyre ring round the x axis: from the inner radius out to the outer, its outer edges chamfered, the profile
        // swept round in `sides` steps (the inner face left open: a hub fills it)
        public void Tyre(float inner, float outer, float halfWidth, float chamfer, int sides)
        {
            var profile = new (float r, float x)[]
            {
                (inner, -halfWidth), (outer - chamfer, -halfWidth), (outer, -halfWidth + chamfer),
                (outer, halfWidth - chamfer), (outer - chamfer, halfWidth), (inner, halfWidth),
            };
            float middle = (inner + outer) / 2f;
            for (int i = 0; i < sides; i++)
            {
                double t0 = 2.0 * Math.PI * i / sides, t1 = 2.0 * Math.PI * (i + 1) / sides, tm = (t0 + t1) / 2.0;
                N3 At((float r, float x) p, double t) => new(p.x, p.r * (float)Math.Cos(t), p.r * (float)Math.Sin(t));
                var centre = new N3(0f, middle * (float)Math.Cos(tm), middle * (float)Math.Sin(tm));
                for (int j = 0; j < profile.Length - 1; j++)
                {
                    var a = At(profile[j], t0);
                    var b = At(profile[j + 1], t0);
                    var c = At(profile[j], t1);
                    var d = At(profile[j + 1], t1);
                    Quad(a, b, c, d, (a + b + c + d) / 4f - centre);
                }
            }
        }

        // A wheel: a cylinder across the car (its axis along x) with closed sides
        public void Wheel(N3 centre, float radius, float halfWidth, int sides)
        {
            for (int i = 0; i < sides; i++)
            {
                double t0 = 2.0 * Math.PI * i / sides, t1 = 2.0 * Math.PI * (i + 1) / sides, tm = (t0 + t1) / 2.0;
                N3 At(double t, float x) => new(centre.X + x, centre.Y + radius * (float)Math.Cos(t), centre.Z + radius * (float)Math.Sin(t));
                Quad(At(t0, -halfWidth), At(t1, -halfWidth), At(t0, halfWidth), At(t1, halfWidth),
                    new N3(0f, (float)Math.Cos(tm), (float)Math.Sin(tm)));
                foreach (float side in new[] { -1f, 1f })
                    Triangle(new N3(centre.X + side * halfWidth, centre.Y, centre.Z), At(t0, side * halfWidth), At(t1, side * halfWidth), new N3(side, 0f, 0f));
            }
        }
    }
}
