using System.Numerics;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 43: the joint handbrake – 3 Hz on the whole trailer, at most the tyres' grip, its target dragged past it
    public class ParkHoldTests
    {
        [Fact]
        public void ThreeHertzCriticallyDampedOnTheWholeTrailer()
        {
            var (k, c) = ParkHold.Gains(178f);
            Assert.Equal(178f * ParkHold.Omega * ParkHold.Omega, k, 1);
            Assert.Equal(2f * 178f * ParkHold.Omega, c, 1);
            // some 30 times the 0.0.42 wheel spring's 1.9 kN/m: on the 22° slope of Latest (94) under 2 cm, not 95
            Assert.True(k > 60000f);
            Assert.True(1660f / k < 0.03f);
        }

        [Fact]
        public void HoldsUpToTheGripThenGivesNoMore()
        {
            float max = ParkHold.MaxForce(178f, 9.81f, 0.7f);
            Assert.Equal(0.7f * 178f * 9.81f, max, 2);
            Assert.Equal(0f, ParkHold.MaxForce(178f, 9.81f, -1f));
            var (k, _) = ParkHold.Gains(178f);
            Assert.InRange(ParkHold.Reach(k, max), 0.015f, 0.025f);
            Assert.Equal(0f, ParkHold.Reach(0f, max));
        }

        [Fact]
        public void TheTargetStaysWhileItHoldsAndIsDraggedWhenItSlides()
        {
            Assert.Equal(Vector3.Zero, ParkHold.Follow(new Vector3(0.025f, 0f, 0f), 0.02f));  // within 1.5 reaches
            var move = ParkHold.Follow(new Vector3(0.5f, 0f, 0f), 0.02f);                     // slid half a metre
            Assert.Equal(0.48f, move.X, 4);
            Assert.Equal(Vector3.Zero, ParkHold.Follow(new Vector3(1f, 0f, 0f), 0f));
        }
    }
}
