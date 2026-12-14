using System.Collections.Generic;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 55: a spot under the terrain or inside a rock, and the ground on top of it
    public class BuriedTests
    {
        private static Buried.Hit Terrain(float height) => new() { Height = height, Kind = Buried.Kind.Terrain, Ground = true };

        private static Buried.Hit Rock(float height, bool fromBelow = false, bool ground = true) =>
            new() { Height = height, Kind = Buried.Kind.Rock, Ground = ground, FromBelow = fromBelow };

        [Fact]
        public void OnTheTerrainIsNotBuried()
        {
            Assert.False(Buried.At(89.2f, new List<Buried.Hit> { Terrain(89.4f) }, out float top, out string how));
            Assert.Null(how);
            Assert.Equal(89.4f, top, 3);
        }

        [Fact]
        public void UnderTheHillGoesOnTop()
        {
            // Latest (107).log: at rest at 47–49 m with the mesa's top at 89
            var hits = new List<Buried.Hit> { Rock(91f), Terrain(89f), Rock(47.3f) };
            Assert.True(Buried.At(47.3f, hits, out float top, out string how));
            Assert.StartsWith("under the terrain", how);
            Assert.Equal(91f, top, 3);
        }

        [Fact]
        public void InsideARockIsBuried()
        {
            // the terrain under the rock, the rock's top 29.6 m over it and not met from below
            var hits = new List<Buried.Hit> { Rock(119.6f), Terrain(90f) };
            Assert.True(Buried.At(90f, hits, out float top, out string how));
            Assert.StartsWith("inside a rock", how);
            Assert.Equal(119.6f, top, 3);
        }

        [Fact]
        public void UnderAnOverhangIsNot()
        {
            var hits = new List<Buried.Hit> { Rock(95f, fromBelow: true), Terrain(90f) };
            Assert.False(Buried.At(90f, hits, out _, out _));
        }

        [Fact]
        public void WithinAMetreIsNot()
        {
            // a trailer pitched on a slope: the ground under its coupling a little under the terrain
            Assert.False(Buried.At(90f, new List<Buried.Hit> { Terrain(90.9f), Rock(90.8f) }, out _, out _));
        }

        [Fact]
        public void ASteepRockFaceIsNoGroundOnTop()
        {
            var hits = new List<Buried.Hit> { Rock(100f, ground: false), Terrain(95f), Terrain(60f) };
            Assert.True(Buried.At(60f, hits, out float top, out _));
            Assert.Equal(95f, top, 3);
        }

        [Theory]
        [InlineData(89f, true, 89f, true)]
        [InlineData(89f, true, 88.2f, true)]
        [InlineData(89f, true, 90f, true)]
        // put back on an edge: the wheel's own ray finds the ground 16 m lower
        [InlineData(89f, true, 72.8f, false)]
        [InlineData(89f, false, 0f, false)]
        public void AWheelsOwnRayMustAgree(float fromAbove, bool found, float own, bool agrees) =>
            Assert.Equal(agrees, Buried.WheelAgrees(fromAbove, found, own));
    }
}
