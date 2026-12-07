using Xunit;

namespace TestTrailer.Tests
{
    // Spec 40: our map icon as big on the screen as the game's
    public class MapSizeTests
    {
        [Fact]
        public void TheBetaScreenshot() => Assert.Equal(0.4f, MapSize.Factor(45f, 1f, 112.5f, 1f), 3);

        [Fact]
        public void TheZoomDoesNotChangeIt()
        {
            // the map zoomed in twice: both icons' world scales follow, the factor stays
            Assert.Equal(MapSize.Factor(45f, 1f, 112.5f, 1f), MapSize.Factor(90f, 2f, 225f, 2f), 4);
            // ours already scaled by the factor: measured again, the same factor
            Assert.Equal(0.4f, MapSize.Factor(45f, 1f, 45f, 0.4f), 3);
        }

        [Theory]
        [InlineData(0f, 1f, 100f, 1f, 1f)]    // theirs hidden: unmeasured
        [InlineData(45f, 1f, 0f, 1f, 1f)]     // ours hidden
        [InlineData(1f, 1f, 1000f, 1f, 0.1f)] // a stray tiny picture: no smaller than a tenth
        [InlineData(900f, 1f, 100f, 1f, 3f)]  // a stray huge one: no more than three times
        public void Bounded(float tw, float ts, float ow, float os, float want) => Assert.Equal(want, MapSize.Factor(tw, ts, ow, os), 3);
    }
}
