using Xunit;

namespace TestTrailer.Tests
{
    // Spec 33: the jockey wheel's leg (at least 0.3 m, level to the horizon after a rope) and the light trailer's anti-roll link
    public class JockeyAndRollTests
    {
        [Theory]
        [InlineData(-0.04f, 0.3f)]   // armed with its clamp on a rock (Latest (78).log, 11:44:21)
        [InlineData(0.72f, 0.72f)]
        [InlineData(2.0f, 1.3f)]
        public void ArmedLegWithinItsRange(float distance, float rest) => Assert.Equal(rest, JockeyLogic.ArmRest(distance), 3);

        [Fact]
        public void StanceHoldsTheCouplingAtTheBallsHeight()
        {
            // spec 34: the clamp as high over the ground as the coupling stands on the ball (the layout's Ground), on
            // every size and car case; never under 0.3 m nor over 1.3 m
            foreach (var preset in Sizes.Presets)
                foreach (float hitch in LayoutTests.HitchHeights)
                {
                    var l = LayoutTests.Make(preset.Name, hitch, LayoutTests.CarWheels[1].Item1, LayoutTests.CarWheels[1].Item2);
                    float rest = JockeyLogic.StanceRest(Gains.JockeyMount.Y, l.Ground);
                    Assert.Equal(System.Math.Clamp(Gains.JockeyMount.Y - l.Ground, JockeyLogic.MinRest, JockeyLogic.MaxRest), rest, 4);
                    Assert.InRange(rest, JockeyLogic.MinRest, JockeyLogic.MaxRest);
                }
            Assert.Equal(2f, JockeyLogic.MovedFar);
        }

        [Fact]
        public void AntiRollOnlyOnALightTrailer()
        {
            foreach (float heavy in new[] { 300f, 312f, 356f })
                Assert.Equal(0f, Gains.AntiRoll(heavy));
            // S (178 kg a wheel): as stiff again as its spring
            float s = 178f, w = Gains.SpringOmega(s);
            Assert.Equal(s * w * w, Gains.AntiRoll(s), 0);
        }
    }
}
