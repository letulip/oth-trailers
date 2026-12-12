using System.Numerics;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 44: the spare stands upright on the trailer's back, its outer face (the wheel's -x) to the back (-z)
    public class SparePoseTests
    {
        [Fact]
        public void OuterFaceBackAndUpright()
        {
            var outer = Vector3.Transform(new Vector3(-1f, 0f, 0f), SparePose.Turn);
            Assert.Equal(-1f, outer.Z, 4);
            Assert.Equal(0f, outer.X, 4);
            var up = Vector3.Transform(new Vector3(0f, 1f, 0f), SparePose.Turn);
            Assert.Equal(1f, up.Y, 4);
        }
    }
}
