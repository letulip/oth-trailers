using Xunit;

namespace TestTrailer.Tests
{
    // Spec 36: the pull-through rises only for a stuck trailer on a tense rope, and falls back once it goes
    public class WinchBoostTests
    {
        private const float Dt = 0.02f;

        private static float Run(WinchBoost b, float seconds, float pull, float speed)
        {
            float level = b.Level;
            for (int i = 0; i < (int)(seconds / Dt + 0.5f); i++)
                level = b.Step(Dt, pull, speed);
            return level;
        }

        [Fact]
        public void StuckRisesToTheWholeWinch()
        {
            var b = new WinchBoost();
            Assert.Equal(0f, Run(b, 1.9f, 5000f, 0.02f));        // not yet 2 s
            Assert.InRange(Run(b, 1.1f, 5000f, 0.02f), 0.4f, 0.6f); // 1 s into the 2 s ramp
            Assert.Equal(1f, Run(b, 2f, 5000f, 0.02f));
            Assert.Equal(1f, WinchBoost.Share(0.2f, 1f), 4);
            Assert.Equal(0.2f, WinchBoost.Share(0.2f, 0f), 4);
        }

        [Fact]
        public void CrawlingKeepsItGoingFallsIt()
        {
            var b = new WinchBoost();
            Run(b, 4f, 5000f, 0f);
            Assert.Equal(1f, Run(b, 3f, 5000f, 0.2f));           // crawling up the rock: kept
            Assert.Equal(0f, Run(b, 0.6f, 5000f, 0.5f));         // going: back to the share in 0.5 s
        }

        [Fact]
        public void RollingOrSlackNeverRises()
        {
            var b = new WinchBoost();
            Assert.Equal(0f, Run(b, 10f, 5000f, 0.5f));          // rolling on level ground
            Assert.Equal(0f, Run(b, 10f, 500f, 0f));             // a slack rope
        }
    }
}
