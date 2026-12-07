using Xunit;

namespace TestTrailer.Tests
{
    // Spec 39: the first-step watchdog counts from the end of the build; the build's steps timed
    public class BuildClockTests
    {
        [Theory]
        [InlineData(0, 0.1, 1, false)]    // the frame after an 8.5 s build: not silent (0.0.36 took the trailer off here)
        [InlineData(0, 2.0, 5, false)]    // a hitch of 2 s right after: too few frames
        [InlineData(0, 2.0, 60, true)]    // 2 s and 60 frames without a step: silent
        [InlineData(0, 1.0, 60, false)]   // under 1.5 s
        [InlineData(3, 5.0, 300, false)]  // it steps
        public void SilentOnlyAfterTheBuild(int steps, double seconds, int frames, bool silent) =>
            Assert.Equal(silent, FirstStep.Silent(steps, seconds, frames));

        [Fact]
        public void TellsTheFirstAndTheSlow()
        {
            Assert.True(BuildClock.Tell(40, first: true));
            Assert.False(BuildClock.Tell(249, first: false));
            Assert.True(BuildClock.Tell(250, first: false));
        }

        [Fact]
        public void ReportsTheSlowestFirstAndSumsTheSmall()
        {
            var c = new BuildClock();
            c.Add("material", 30);
            c.Add("tracks", 2731);
            c.Add("tyre", 2);
            c.Add("model", 2400);
            c.Add("tyre", 1);
            c.Add("surfaces", 1);
            string r = c.Report(5200);
            Assert.StartsWith("5200 ms: tracks 2731, model 2400, material 30", r);
            Assert.Contains("2 steps under 5 ms, 4 ms in all", r);
            Assert.Contains("35 ms outside the named steps", r);
        }

        [Fact]
        public void LapsOnlyWhileRunning()
        {
            var c = new BuildClock();
            c.Lap("before");
            Assert.Equal("0 ms: no step of 5 ms or more", c.Report(0));
            c.Start();
            c.Lap("a");
            c.Stop();
            Assert.False(c.Running);
        }
    }
}
