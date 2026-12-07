using System;
using N3 = System.Numerics.Vector3;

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

        // The set for a car (Rig.Create): the car's rear wheels as read (radius, width; 0 when not found) drawn scaled to
        // the standard radius
        public static WheelSpec For(float carRadiusRead, float carWidthRead, float track)
        {
            bool found = carRadiusRead > 0.1f;
            float carRadius = found ? carRadiusRead : Standard;
            float carWidth = carWidthRead > 0.05f ? carWidthRead : 0.25f;
            float scale = Standard / carRadius;
            return new WheelSpec
            {
                Radius = Standard,
                Width = carWidth * scale,
                Travel = MaxTravel,
                Track = track,
                CarRadius = carRadius,
                CarWidth = carWidth,
                Scale = scale,
                From = found ? "the car's rear wheels, scaled" : "plain (the car's rear wheels not found)",
            };
        }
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

    // The three sizes (spec 03), each with its author's body (spec 11) when it reads. Unity-free, so the tests build them
    // as the mod does (tests/TestTrailer.Tests); Look.Presets is this array.
    internal static class Sizes
    {
        public static readonly Preset[] Presets =
        {
            Preset.Modelled(new() { Name = "S", Length = 2.4f, Width = 1.4f, Height = 0.9f, Drawbar = 1.2f, Axles = 1, Mass = 400f }, "S"),
            Preset.Modelled(new() { Name = "M", Length = 3.6f, Width = 1.8f, Height = 1.6f, Drawbar = 1.35f, Axles = 1, Mass = 800f }, "M"),
            Preset.Modelled(new() { Name = "L", Length = 4.6f, Width = 2.0f, Height = 2.2f, Drawbar = 1.5f, Axles = 2, Mass = 1400f }, "L"),
        };
    }
}
