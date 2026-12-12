using System.Linq;
using Xunit;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    public class SnowScaleTests
    {
        [Fact]
        public void EveryEntryIsAPartOfItsModel()
        {
            foreach (var (model, part) in SnowScale.Parts)
            {
                var m = TrailerModel.Get(model, out _);
                bool apart = part.EndsWith("~");
                string name = part.TrimEnd('~');
                Assert.Contains(Enumerable.Range(0, m.Parts.Count), i => m.Parts[i].material == name && m.Apart.Contains(i) == apart);
            }
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void EveryBigPartHasItsScale(string name)
        {
            var m = TrailerModel.Get(name, out _);
            for (int i = 0; i < m.Parts.Count; i++)
                if (Area(m.Positions, m.Parts[i].indices) > 1f)
                    Assert.NotEqual(SnowScale.Game, SnowScale.For(name, m.Parts[i].material, m.Apart.Contains(i)));
        }

        // What is drawn apart is no less and no more than before, and nothing that unfolds is among it
        [Theory]
        [InlineData("S", 1)]
        [InlineData("M", 0)]
        [InlineData("L", 1)]
        public void SplitPartsKeepWhatUnfolds(string name, int splits)
        {
            var m = TrailerModel.Get(name, out _);
            Assert.Equal(splits, m.Apart.Count);
            Assert.All(m.Apart, i => Assert.True(i >= m.Parts.Count - splits));
            foreach (int i in m.Apart)
                Assert.Contains(m.Parts.Take(m.Parts.Count - splits), p => p.material == m.Parts[i].material);
            var fold = Fold.Get(name, out _);
            foreach (var (_, part, triangles) in fold.Cuts)
            {
                var all = m.Parts.First(p => p.material == part).indices;
                Assert.All(triangles, t => Assert.False(all[3 * t] == all[3 * t + 1] && all[3 * t] == all[3 * t + 2], $"{part} {t}"));
            }
        }

        [Fact]
        public void SplitKeepsTheNumbersAndEveryTriangle()
        {
            var m = TrailerModel.Get("L", out _);
            int at = m.Apart.Single();
            var whole = m.Parts.First(p => p.material == m.Parts[at].material).indices;
            int empty = Enumerable.Range(0, whole.Length / 3).Count(t => whole[3 * t] == whole[3 * t + 1] && whole[3 * t] == whole[3 * t + 2]);
            Assert.Equal(m.Parts[at].indices.Length / 3, empty);
            Assert.InRange(Area(m.Positions, whole), 24f, 26f);
            Assert.InRange(Area(m.Positions, m.Parts[at].indices), 27f, 28f);
        }

        private static float Area(N3[] p, int[] t) => Enumerable.Range(0, t.Length / 3)
            .Sum(i => N3.Cross(p[t[3 * i + 1]] - p[t[3 * i]], p[t[3 * i + 2]] - p[t[3 * i]]).Length() / 2f);
    }

    public class PaintNamesTests
    {
        [Fact]
        public void ThereAndBack()
        {
            var chosen = new System.Collections.Generic.Dictionary<string, string> { ["M"] = "red", ["S"] = "file/Моя; окраска=1|2,3:4" };
            string told = PaintNames.Write(chosen);
            Assert.DoesNotContain(";", told);
            Assert.DoesNotContain("|", told);
            Assert.DoesNotContain("=", told);
            Assert.Equal(chosen.OrderBy(c => c.Key), PaintNames.Read(told).OrderBy(c => c.Key));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("M:")]
        [InlineData(":red")]
        [InlineData("X:red")]
        [InlineData("red")]
        public void NothingOfNonsense(string told) => Assert.Empty(PaintNames.Read(told));

        [Fact]
        public void TooLongANameIsNotTold() =>
            Assert.Equal("", PaintNames.Write(new System.Collections.Generic.Dictionary<string, string> { ["M"] = new string('ж', 100) }));
    }
}
