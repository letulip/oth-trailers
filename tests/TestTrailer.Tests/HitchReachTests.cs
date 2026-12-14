using System;
using System.Numerics;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 54: the hitch's reach across as a setting and as the room hears it; a turned-over car or trailer by its roll
    public class HitchReachTests
    {
        [Theory]
        [InlineData(0.2f, 0.2f)]
        [InlineData(0.5f, 0.5f)]
        [InlineData(0.01f, HitchReach.Min)]
        [InlineData(-3f, HitchReach.Min)]
        [InlineData(5f, HitchReach.Max)]
        [InlineData(float.NaN, HitchReach.Default)]
        [InlineData(float.PositiveInfinity, HitchReach.Default)]
        public void KeptBetweenATenthAndAMetre(float set, float used) => Assert.Equal(used, HitchReach.Clamp(set), 4);

        [Theory]
        [InlineData("0.50", 0.5f)]
        [InlineData("0.2", 0.2f)]
        [InlineData("2", HitchReach.Max)]
        [InlineData("", HitchReach.Default)]
        [InlineData(null, HitchReach.Default)]
        [InlineData("0,5", HitchReach.Default)]
        [InlineData("abc", HitchReach.Default)]
        public void ReadFromTheRoom(string text, float metres) => Assert.Equal(metres, HitchReach.Read(text), 4);

        [Fact]
        public void WrittenWithAPointWhateverTheCulture()
        {
            var was = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
                Assert.Equal("0.45", HitchReach.Write(0.45f));
                Assert.Equal(0.45f, HitchReach.Read(HitchReach.Write(0.45f)), 4);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = was;
            }
        }

        private static Quaternion Pose(float pitch, float roll) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll * MathF.PI / 180f);

        [Theory]
        [InlineData(0f, 0f, false)]
        [InlineData(-61f, 0f, false)]   // the log's case: nosing down over a crest
        [InlineData(75f, 5f, false)]    // up a steep bank
        [InlineData(-89f, 0f, false)]   // straight down, still on its wheels
        [InlineData(0f, 59f, false)]
        [InlineData(0f, 61f, true)]     // on its side
        [InlineData(20f, 70f, true)]
        [InlineData(0f, 180f, true)]    // on its roof
        [InlineData(0f, -120f, true)]
        [InlineData(0f, 130f, true)]    // rolled 130°: onto its roof, 50° to a side
        [InlineData(110f, 20f, false)]  // past vertical, hanging, a little rolled
        public void OverOnlyOnItsSideOrRoof(float pitch, float roll, bool over)
        {
            Assert.Equal(over, TurnOver.Over(Pose(pitch, roll), out string how));
            Assert.False(string.IsNullOrEmpty(how));
        }

        // spec 59: hanging a little past vertical on the winch (log 109, 07:23:43: 100°) keeps the trailer on; upside down is
        // the roof
        [Theory]
        [InlineData(100f, false)]
        [InlineData(120f, false)]
        [InlineData(-110f, false)]
        [InlineData(160f, true)]
        [InlineData(180f, true)]
        public void PitchedPastVerticalIsNotTheRoof(float pitch, bool over)
        {
            Assert.Equal(over, TurnOver.Over(Pose(pitch, 0f), out string how));
            if (over)
                Assert.Contains("roof", how);
        }

        private static Quaternion Yawed(float yaw, float pitch) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * MathF.PI / 180f);

        // spec 59: the jackknife's turn in the car's own frame
        [Theory]
        [InlineData(0f, 0f, 0f, 0f, true, 0f)]
        [InlineData(0f, 0f, 120f, 0f, true, 120f)]     // a real jackknife on level ground
        [InlineData(30f, 20f, 30f, 20f, true, 0f)]     // both on the same slope
        [InlineData(0f, 100f, 0f, 0f, false, 0f)]      // log 109, 07:19:16: the car past vertical off a cliff, the trailer on top
        [InlineData(0f, -70f, 0f, 0f, false, 0f)]      // the car nose up, the trailer hanging level
        [InlineData(0f, 40f, 90f, 0f, true, 90f)]      // nosing down 40° with the trailer turned 90°: still judged
        public void YawInTheCarsFrame(float carYaw, float carPitch, float trailerYaw, float trailerPitch, bool judged, float yaw)
        {
            Assert.Equal(judged, TurnOver.Yaw(Yawed(carYaw, carPitch), Yawed(trailerYaw, trailerPitch), out float got));
            Assert.InRange(got, yaw - 15f, yaw + 15f);
        }
    }
}
