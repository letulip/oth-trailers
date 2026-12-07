using Xunit;

namespace TestTrailer.Tests
{
    // Spec 31: the height a parked trailer hitches at from the drawbar's pitch, and the gap's closing time
    public class HitchLogicTests
    {
        [Fact]
        public void HeightFromTheDrawbarsPitch()
        {
            // the sizes as built: S about 0.60 m, M 0.76, L 0.91; never under the old 0.25 m
            var expected = new System.Collections.Generic.Dictionary<string, float> { ["S"] = 0.60f, ["M"] = 0.76f, ["L"] = 0.91f };
            foreach (var preset in Sizes.Presets)
            {
                var l = LayoutTests.Make(preset.Name, LayoutTests.HitchHeights[2], LayoutTests.CarWheels[1].Item1, LayoutTests.CarWheels[1].Item2);
                float limit = HitchLogic.HeightLimit(l.AxleZ);
                Assert.InRange(limit, expected[preset.Name] - 0.03f, expected[preset.Name] + 0.03f);
                // the owner's case: S at 0.41–0.49 m now hitches
                if (preset.Name == "S")
                    Assert.True(0.49f <= limit);
            }
            Assert.Equal(HitchLogic.MinHeight, HitchLogic.HeightLimit(0.5f), 3);
        }

        [Theory]
        [InlineData(0.1f, 0.5f)]
        [InlineData(0.25f, 0.5f)]
        [InlineData(0.5f, 1.0f)]
        [InlineData(0.9f, 1.8f)]
        public void GapClosesOverHalfASecondPerQuarterMetre(float gap, float seconds) =>
            Assert.Equal(seconds, HitchLogic.CloseSeconds(gap), 3);
    }
}
