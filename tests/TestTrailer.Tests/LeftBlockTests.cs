using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    public class LeftBlockTests
    {
        // Spec 51: the S's box behind its left wheel is all in the painted part (tools/paint_block.py was run after a bake)
        [Fact]
        public void TheBoxIsPaintedAllOver()
        {
            var m = TrailerModel.Get("S", out _);
            int OfBox(string part) => m.Parts.Where(p => p.material == part).Sum(p => Enumerable.Range(0, p.indices.Length / 3).Count(t =>
            {
                var c = new[] { p.indices[3 * t], p.indices[3 * t + 1], p.indices[3 * t + 2] };
                return c.Distinct().Count() == 3 && c.All(i =>
                    m.Positions[i].X is > -0.895f and < -0.68f && m.Positions[i].Y is > 0.015f and < 0.73f && m.Positions[i].Z is > -2.55f and < -2.05f);
            }));
            Assert.Equal(24, OfBox("Dark_Green_Greyw/Wrap"));
            Assert.Equal(0, OfBox("Charcoal"));
        }
    }
}
