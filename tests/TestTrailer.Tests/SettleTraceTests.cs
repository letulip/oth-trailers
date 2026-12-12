using Xunit;

namespace TestTrailer.Tests
{
    // Spec 41: after the unhitch, every 2 s how the parked trailer moved – a shake shows as turns back, a slide as a net move
    public class SettleTraceTests
    {
        private const float Dt = 0.01f;

        [Fact]
        public void CountsTurnsBackOnlyPastTheDeadband()
        {
            int last = 0;
            Assert.Equal(0, SettleTrace.Turn(ref last, 0.05f, 0.01f));
            Assert.Equal(0, SettleTrace.Turn(ref last, -0.005f, 0.01f)); // inside the deadband: no turn, the sign kept
            Assert.Equal(1, SettleTrace.Turn(ref last, -0.05f, 0.01f));
            Assert.Equal(0, SettleTrace.Turn(ref last, -0.02f, 0.01f));
            Assert.Equal(1, SettleTrace.Turn(ref last, 0.02f, 0.01f));
        }

        [Fact]
        public void SaysAShakeEveryTwoSeconds()
        {
            var t = new SettleTrace();
            t.Start(10.0, "unhitched by the key", SettleTrace.Window);
            Assert.Null(t.Line(10.5, 0f, 0f, 0f, "awake"));
            // 1 s of shaking: 0.1 m/s back and forth every 0.1 s, the left wheel sliding
            for (int i = 0; i < 100; i++)
            {
                t.Step(Dt, (i / 10) % 2 == 0 ? 0.1f : -0.1f, 0f, 0f);
                t.Touch("left", true, true);
                t.Touch("right", true, false);
                t.Touch("jockey", false, false);
            }
            string line = t.Line(12.0, 0.002f, -0.001f, 0.3f, "awake");
            Assert.NotNull(line);
            Assert.Contains("+2.0 s (unhitched by the key)", line);
            Assert.Contains("path 10.0 cm", line);
            Assert.Contains("turns back 9 along, 0 across, 0 in yaw", line);
            Assert.Contains("left 100/100 (0.00 kN, 0.0 cm, 0.00 kN), right 0/100 (0.00 kN, 0.0 cm, 0.00 kN), jockey off the ground", line);
            Assert.Contains("net 0.2 cm forward and 0.1 cm left", line);
            Assert.Null(t.Line(13.0, 0f, 0f, 0f, "awake"));
        }

        [Fact]
        public void StaysQuietWhenStillAndEndsWithASummary()
        {
            var t = new SettleTrace();
            t.Start(0.0, "unhitched by the key", SettleTrace.Window);
            for (int i = 0; i < 50; i++)
                t.Step(Dt, 0.0005f, 0f, 0f);
            Assert.Equal(string.Empty, t.Line(2.0, 0f, 0f, 0f, "awake"));
            t.Asleep(3.5);
            Assert.Equal(string.Empty, t.Line(4.0, 0f, 0f, 0f, "asleep"));
            string end = t.Line(61.0, 0f, 0f, 0f, "asleep");
            Assert.Contains("done after 61 s (unhitched by the key)", end);
            Assert.Contains("first asleep at +3.5 s", end);
            Assert.Contains("0 lines of movement", end);
            Assert.False(t.Started);
            Assert.Null(t.Line(70.0, 0f, 0f, 0f, "asleep"));
        }

        [Fact]
        public void AWakeLengthensTheOpenWindowAndAMarkIsSaidAtOnce()
        {
            var t = new SettleTrace();
            t.Start(0.0, "unhitched by the key", SettleTrace.Window);
            t.Start(50.0, "woke", SettleTrace.AfterWake);
            Assert.True(t.Active(79.0));
            Assert.Equal(0.0, t.StartedAt);
            string mark = t.Line(50.5, 0f, 0f, 0f, "awake", marked: true);
            Assert.StartsWith("Test Trailer: settling: the player's mark: +50.5 s (unhitched by the key, then woke)", mark);
        }
    
        [Fact]
        public void SaysTheStartSpeedOnceTheAnglesAndTheGrips()
        {
            var t = new SettleTrace();
            t.Start(0.0, "unhitched by the key", SettleTrace.Window, 0.5f, -0.1f);
            t.Step(Dt, 0.5f, -0.1f, 0f, -1.0f, 2.0f);
            t.Step(Dt, 0.4f, -0.1f, 0f, 1.5f, -0.5f);
            t.Touch("left", true, false, 1230f, 0.034f, 1900f);
            t.Touch("left", true, false, 800f, 0.010f, 2100f);
            string first = t.Line(2.0, 0f, 0f, 0f, "awake, calmed 1.3/s");
            Assert.Contains("at the start 50.0 cm/s forward and 10.0 cm/s left; ", first);
            Assert.Contains("pitch -1.0…+1.5°, roll -0.5…+2.0°", first);
            Assert.Contains("left 0/2 (1.23 kN, 3.4 cm, 2.10 kN)", first);
            Assert.EndsWith("; awake, calmed 1.3/s", first);
            t.Step(Dt, 0.1f, 0f, 0f);
            Assert.DoesNotContain("at the start", t.Line(4.0, 0f, 0f, 0f, "awake"));
        }

        [Theory]
        [InlineData(0.0, 0.5f, 4f)]       // at the unhitch: full
        [InlineData(1.5, 0.5f, 2f)]       // half way: half
        [InlineData(3.0, 0.5f, 0f)]       // past 3 s: none
        [InlineData(1.0, 1.5f, 0f)]       // a real roll or fall: none
        [InlineData(-1.0, 0.1f, 0f)]      // not parked yet
        public void CalmsOnlyTheFirstSecondsAndOnlyTheSlow(double seconds, float speed, float rate) =>
            Assert.Equal(rate, Calm.Rate(seconds, speed), 3);
    }
}
