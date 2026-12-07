using Xunit;

namespace TestTrailer.Tests
{
    // Spec 32: let go of or taken away only when falling; a turned-over trailer with no place stays lying, tried again
    public class StrandedTests
    {
        [Theory]
        [InlineData(2.5f, 0.0f, false)]   // on its belly on a rock: stays
        [InlineData(2.5f, -0.5f, false)]  // sliding off slowly: stays
        [InlineData(2.5f, -5f, true)]     // falling: let go
        [InlineData(1.0f, -10f, false)]   // a jump, not yet 2 s
        public void OnlyFallingLetsGo(float noGround, float vy, bool falls) => Assert.Equal(falls, Stranded.Falling(noGround, vy));

        [Fact]
        public void NoPlaceTriedEveryFiveSecondsThenPaused()
        {
            var t = new UprightTries();
            Assert.True(t.Due(0));
            t.NoPlace(0);
            Assert.False(t.Due(4.9));
            Assert.True(t.Due(5));
            t.NoPlace(5);
            t.NoPlace(10);
            // the third in a row: 60 s lying
            Assert.False(t.Due(15));
            Assert.False(t.Due(69.9));
            Assert.True(t.Due(70));
        }

        [Fact]
        public void PutBackAndOverAgainCountsInARow()
        {
            var t = new UprightTries();
            t.PutBack(0);
            Assert.False(t.Due(1));     // over again at once: waits 5 s lying
            t.PutBack(5);
            t.PutBack(10);              // the third within 10 s of each other
            Assert.False(t.Due(30));
            Assert.True(t.Due(70));
            // standing 10 s or more between put-backs: a new row
            var u = new UprightTries();
            u.PutBack(0);
            u.PutBack(20);
            u.PutBack(40);
            Assert.True(u.Due(45));
        }

        // spec 35: a jump past 50 m in one frame is a physics fault (a free fall needs over 3 s for that)
        [Theory]
        [InlineData(0.5f, false)]
        [InlineData(49f, false)]
        [InlineData(5183f, true)]
        public void JumpIsAFault(float metres, bool fault) => Assert.Equal(fault, JumpGuard.Jumped(metres));
    }
}
