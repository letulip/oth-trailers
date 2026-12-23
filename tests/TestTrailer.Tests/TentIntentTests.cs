using TestTrailer.Camping;
using Xunit;

namespace TestTrailer.Tests
{
    public class TentIntentTests
    {
        [Fact]
        public void AJoltInCampDoesNotKeepItFolded()
        {
            var t = new TentIntent();
            t.Camp(true);
            t.Moved();
            t.Camp(true);
            Assert.True(t.Wants);
            t.Camp(false);
            Assert.False(t.Wants);
        }

        [Fact]
        public void ClosedByHandInCampItStaysClosedTillTheCampEnds()
        {
            var t = new TentIntent();
            t.Camp(true);
            t.Close();
            t.Camp(true);
            Assert.False(t.Wants);
            t.Camp(false);
            t.Camp(true);
            Assert.True(t.Wants);
        }

        [Fact]
        public void OpenedByHandItFoldsWhenDrivenAway()
        {
            var t = new TentIntent();
            t.Toggle();
            Assert.True(t.Wants);
            t.Moved();
            Assert.False(t.Wants);
        }
    }
}
