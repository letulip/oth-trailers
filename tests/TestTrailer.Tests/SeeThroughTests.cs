using Xunit;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    // Spec 38: the trees' see-through capsule stretched over a hitched trailer
    public class SeeThroughTests
    {
        private static readonly N3 Camera = new(0f, 3f, -12f), Car = new(0f, 1f, 0f);

        [Fact]
        public void TrailerOnTheLineChangesNothingButTheEnd()
        {
            // the camera behind the trailer: the car is the far end, the trailer near the line – the game's radius holds
            var (far, r) = SeeThroughLogic.Cover(Camera, Car, 2f, new N3(0f, 1f, -1.5f), new N3(0f, 1f, -4.5f), 0.9f);
            Assert.Equal(Car, far);
            Assert.InRange(r, 2f, 2.5f);
        }

        [Fact]
        public void TrailerToTheSideWidensIt()
        {
            // the camera beside: the trailer off the line, the radius grows to hold its body
            var cam = new N3(-12f, 3f, -3f);
            var (_, r) = SeeThroughLogic.Cover(cam, Car, 2f, new N3(0f, 1f, -1.5f), new N3(0f, 1f, -4.5f), 0.9f);
            Assert.True(r > 2f);
            Assert.True(r <= SeeThroughLogic.MaxRadius);
        }

        [Fact]
        public void NeverPastEightMetresNorUnderTheGames()
        {
            var (_, r) = SeeThroughLogic.Cover(Camera, Car, 2f, new N3(30f, 1f, 0f), new N3(40f, 1f, 0f), 0.9f);
            Assert.Equal(SeeThroughLogic.MaxRadius, r, 3);
            var (_, r2) = SeeThroughLogic.Cover(Camera, Car, 9f, new N3(0f, 1f, -1f), new N3(0f, 1f, -2f), 0.9f);
            Assert.Equal(9f, r2, 3);
        }

        [Fact]
        public void DistanceToASegment()
        {
            Assert.Equal(1f, SeeThroughLogic.Distance(new N3(1f, 0f, 5f), N3.Zero, new N3(0f, 0f, 10f)), 4);
            Assert.Equal(5f, SeeThroughLogic.Distance(new N3(0f, 0f, 15f), N3.Zero, new N3(0f, 0f, 10f)), 4);
        }
    }
}
