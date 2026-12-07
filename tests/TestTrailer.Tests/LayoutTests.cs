using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    // Where a size's parts go (Pure/Layout.cs): every size with its author's body, on cars from a low hatch to a high
    // truck, with small, standard and big rear wheels
    public class LayoutTests
    {
        // The sizes' own drawbars before a model's body moves them (Sizes.Presets)
        public static readonly Dictionary<string, float> OwnDrawbar = new() { ["S"] = 1.2f, ["M"] = 1.35f, ["L"] = 1.5f };

        // the hitch's height over the ground (m) and the car's rear wheel as read (radius, width; 0 when not found)
        public static readonly float[] HitchHeights = { 0.30f, 0.45f, 0.55f, 0.75f, 1.05f, 1.25f };
        public static readonly (float radius, float width)[] CarWheels = { (0.30f, 0.18f), (0.36f, 0.24f), (0.45f, 0.30f), (0f, 0f) };

        public static IEnumerable<object[]> Cases()
        {
            foreach (var preset in Sizes.Presets)
                foreach (float hitch in HitchHeights)
                    foreach (var (radius, width) in CarWheels)
                        yield return new object[] { preset.Name, hitch, radius, width };
        }

        internal static Preset Size(string name) => Sizes.Presets.Single(p => p.Name == name);

        internal static Layout Make(string size, float hitch, float radius, float width) =>
            new(Size(size), -hitch, WheelSpec.For(radius, width, 1.6f));

        [Fact]
        public void EveryModelReadsIntoItsSize()
        {
            foreach (var preset in Sizes.Presets)
            {
                Assert.True(preset.Model != null, $"{preset.Name}: {preset.ModelWhy}");
                Assert.Equal(preset.Model.Length, preset.Length);
                Assert.Equal(preset.Model.AxlesFromFront.Length, preset.Axles);
            }
            Assert.Equal(new[] { 1, 1, 2 }, Sizes.Presets.Select(p => p.Axles));
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void PartsWhereTheSpecPutsThem(string size, float hitch, float radius, float width)
        {
            var l = Make(size, hitch, radius, width);
            var preset = l.Preset;
            // the wheels: one set on every car, the car's tyre's width scaled with it
            Assert.Equal(WheelSpec.Standard, l.Wheels.Radius);
            Assert.Equal(WheelSpec.MaxTravel, l.Wheels.Travel);
            Assert.InRange(l.Wheels.Width, 0.1f, 0.45f);
            // the drawbar at least the size's own
            Assert.True(preset.Drawbar >= OwnDrawbar[size] - 1e-5f, $"drawbar {preset.Drawbar} under {OwnDrawbar[size]}");
            // 11 % of the mass on the ball
            Assert.InRange(l.TonguePercent, 10.9f, 11.1f);
            // the axles where the model's arches are
            var model = preset.Model;
            Assert.Equal(model.AxlesFromFront.Length, l.Axles.Length);
            for (int i = 0; i < l.Axles.Length; i++)
                Assert.Equal(l.Front - model.AxlesFromFront[i], l.Axles[i], 4);
            Assert.InRange(l.AxleZ, l.Back, l.Front);
            // a tandem's tyres never touch
            if (l.Axles.Length > 1)
            {
                Assert.Equal(l.Axles[0] - l.Axles[1], l.Spacing, 5);
                Assert.True(l.Spacing >= 2f * l.Wheels.Radius, $"tandem spacing {l.Spacing} under a wheel's diameter");
            }
            // the axle at ground + the radius; the frame on its springs; the lift only when the step would pass 0.40 m
            Assert.Equal(-hitch + WheelSpec.Standard, l.AxleY, 5);
            Assert.Equal(l.UnliftedStep > Layout.LiftAt ? Layout.LiftHeight : 0f, l.Lift);
            Assert.Equal(l.AxleY + Layout.Springs + l.Lift, l.RailBottom, 5);
            Assert.Equal(-l.LineY, l.Step, 5);
            Assert.Equal(Math.Abs(l.Step) <= Layout.MaxStep, l.StepFits);
            // the load on the floor, within the body
            Assert.InRange(l.LoadHeight, 0.05f, preset.Height);
            Assert.InRange(l.Com.Y, l.FloorY, l.FloorY + preset.Height);
            Assert.InRange(Math.Abs(l.LoadZ), 0f, preset.Length / 4f + 1e-5f);
        }

        [Fact]
        public void LiftAndStepLimits()
        {
            // step = hitch − (0.40 + 0.15 + 0.06) unlifted: the lift from a hitch over 1.01 m
            Assert.Equal(0f, Make("M", 1.00f, 0.36f, 0.24f).Lift);
            var high = Make("M", 1.05f, 0.36f, 0.24f);
            Assert.Equal(Layout.LiftHeight, high.Lift);
            Assert.True(high.StepFits);
            Assert.True(Make("M", 0.30f, 0.36f, 0.24f).StepFits);
            Assert.False(Make("M", 1.40f, 0.36f, 0.24f).StepFits);
            Assert.False(Make("M", -0.05f, 0.36f, 0.24f).StepFits);
        }

        [Fact]
        public void BoxSizesWithoutModels()
        {
            // the plain box (a model that does not read): its own drawbar, 11 %, the tandem 0.92 m apart with 0.40 m wheels
            foreach (var (name, length, width, height, drawbar, axles, mass) in new[]
                     {
                         ("S", 2.4f, 1.4f, 0.9f, 1.2f, 1, 400f), ("M", 3.6f, 1.8f, 1.6f, 1.35f, 1, 800f), ("L", 4.6f, 2.0f, 2.2f, 1.5f, 2, 1400f),
                     })
            {
                var box = new Preset { Name = name, Length = length, Width = width, Height = height, Drawbar = drawbar, Axles = axles, Mass = mass };
                var l = new Layout(box, -0.5f, WheelSpec.For(0.36f, 0.24f, 1.6f));
                Assert.InRange(l.TonguePercent, 10.99f, 11.01f);
                Assert.Equal(axles, l.Axles.Length);
                if (axles > 1)
                    Assert.Equal(Math.Max(Layout.TandemSpacing, 2f * WheelSpec.Standard + Layout.TandemGap), l.Spacing, 5);
                Assert.Equal(name != "S", l.Chamfered);
            }
        }

        [Fact]
        public void WheelSpecForTheCar()
        {
            var read = WheelSpec.For(0.32f, 0.20f, 1.5f);
            Assert.Equal(WheelSpec.Standard / 0.32f, read.Scale, 5);
            Assert.Equal(0.20f * WheelSpec.Standard / 0.32f, read.Width, 5);
            var plain = WheelSpec.For(0f, 0f, 0f);
            Assert.Equal(1f, plain.Scale);
            Assert.Equal(0.25f, plain.Width);
            Assert.StartsWith("plain", plain.From);
        }
    }
}
