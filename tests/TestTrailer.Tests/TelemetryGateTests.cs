using Xunit;

namespace TestTrailer.Tests
{
    // Spec 26: the telemetry line every second while anything moves, every 30 s standing still (Pure/TelemetryGate.cs)
    public class TelemetryGateTests
    {
        [Fact]
        public void QuietOnlyWhenNothingMoves()
        {
            Assert.True(TelemetryGate.Quiet(0f, 0.1f, 0, 0, 0));
            Assert.False(TelemetryGate.Quiet(0.6f, 0f, 0, 0, 0));
            Assert.False(TelemetryGate.Quiet(0f, 0.6f, 0, 0, 0));
            Assert.False(TelemetryGate.Quiet(0f, 0f, 1, 0, 0));
            Assert.False(TelemetryGate.Quiet(0f, 0f, 0, 1, 0));
            Assert.False(TelemetryGate.Quiet(0f, 0f, 0, 0, 1));
        }

        [Fact]
        public void EveryFiveSecondsMovingThirtyStanding()
        {
            // a minute of driving, then ten minutes standing, then a minute of driving: 12 lines, the first still second and
            // one every 30 s (20), then moving again at once and every 5 s (12)
            int written = 0;
            bool wasQuiet = false;
            double last = double.NegativeInfinity;
            for (int second = 0; second < 720; second++)
            {
                bool quiet = second >= 60 && second < 660;
                if (TelemetryGate.Write(quiet, wasQuiet, second - last))
                {
                    written++;
                    last = second;
                }
                wasQuiet = quiet;
            }
            Assert.Equal(12 + 20 + 12, written);
            Assert.True(TelemetryGate.Write(false, true, 1.0));
            Assert.True(TelemetryGate.Write(true, false, 1.0));
            Assert.False(TelemetryGate.Write(false, false, 4.0));
            Assert.True(TelemetryGate.Write(false, false, 5.0));
        }
    }
}
