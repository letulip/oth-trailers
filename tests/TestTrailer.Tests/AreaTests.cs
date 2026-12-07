using Xunit;
using static TestTrailer.AreaNames;

namespace TestTrailer.Tests
{
    // Which names are an area's (Pure/AreaNames.cs, spec 22)
    public class AreaTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("?")]
        [InlineData("Unknown")]
        [InlineData(" none ")]
        [InlineData("FusionLevelLoader")]
        [InlineData("fusionlevelloader")]
        [InlineData("MainMenu")]
        [InlineData("Bootstrap")]
        [InlineData(" PersistentObjects ")]
        public void PlaceholdersAreNoName(string name) => Assert.True(Placeholder(name));

        [Theory]
        [InlineData("Wanaka")]
        [InlineData("Kyrgyzstan Highlands")]
        [InlineData("Overland")]
        // whole names only: a name that merely contains a placeholder's is a name
        [InlineData("SceneLoader")]
        [InlineData("Menu Valley")]
        [InlineData("Unknown Pass")]
        public void RealNames(string name) => Assert.False(Placeholder(name));

        [Theory]
        [InlineData(" Wanaka ", "FusionLevelLoader", "Overland", "Wanaka")]
        [InlineData("Unknown", "FusionLevelLoader", "Overland", "Overland")]
        [InlineData(null, "Patagonia", "Overland", "Patagonia")]
        [InlineData("", "FusionLevelLoader", "MainMenu", "?")]
        [InlineData("Bootstrap", "PersistentObjects", "None", "?")]
        public void ChoosesTheFirstRealName(string area, string loader, string active, string chosen) =>
            Assert.Equal(chosen, Choose(area, loader, active));

        [Theory]
        // the old shared name, or any placeholder, adopted into a real area; never a real name, never into a placeholder
        [InlineData("FusionLevelLoader", "Wanaka", true)]
        [InlineData("?", "Wanaka", true)]
        [InlineData("FusionLevelLoader", "Unknown", false)]
        [InlineData("FusionLevelLoader", "FusionLevelLoader", false)]
        [InlineData("Patagonia", "Wanaka", false)]
        [InlineData("Wanaka", "Wanaka", false)]
        public void OldSharedLineAdoption(string kept, string area, bool adopts) => Assert.Equal(adopts, Adopts(kept, area));

        [Theory]
        // a new real name: known at once
        [InlineData("Wanaka", "Patagonia", 2.0, 0.0, false, "Known")]
        [InlineData("Wanaka", null, 2.0, 0.0, true, "Known")]
        // the previous world's name: a portal's lag – wait; with no portal 15 s later it is a reload into the same area
        [InlineData("Wanaka", "Wanaka", 5.0, 3.0, false, "Wait")]
        [InlineData("Wanaka", "Wanaka", 15.0, 13.0, false, "Known")]
        [InlineData("Wanaka", "Wanaka", 15.0, 13.0, true, "Wait")]
        // no real name 15 s after the car came: the old shared name (a name arriving later takes over)
        [InlineData("Unknown", "Wanaka", 20.0, 15.0, false, "Legacy")]
        [InlineData("Wanaka", "Wanaka", 20.0, 15.0, true, "Legacy")]
        [InlineData("Unknown", null, 20.0, 14.9, false, "Wait")]
        public void AreaKnownWhen(string area, string previous, double waited, double sinceCar, bool portal, string verdict) =>
            Assert.Equal(verdict, Decide(area, previous, waited, sinceCar, portal).ToString());

        [Theory]
        [InlineData("Wanaka", "Patagonia", true, true)]
        [InlineData("Wanaka", "Wanaka", false, true)]
        [InlineData("Wanaka", "Wanaka", true, false)]
        [InlineData("Unknown", "Wanaka", false, false)]
        public void LaterNameTakesOver(string area, string previous, bool portal, bool takes) =>
            Assert.Equal(takes, TakesOver(area, previous, portal));

        [Fact]
        public void LoaderSceneIsTheOldSharedName() => Assert.Equal("FusionLevelLoader", LoaderScene);
    }
}
