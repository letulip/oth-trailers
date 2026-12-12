using System;
using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 48: a parked trailer does not go over its axle nor under the ground
    public class ParkedOverTests
    {
        // Tipped back round its rearmost wheels its rear edge meets the ground (the body's collider does, parked) long
        // before its centre of mass is past that edge, even standing nose up on a 35° slope
        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void ItsRearEdgeCarriesItBeforeItGoesOver(string size)
        {
            foreach (float hitch in LayoutTests.HitchHeights)
            {
                var l = LayoutTests.Make(size, hitch, 0.4f, 0.28f);
                float axle = l.Axles.Min();
                double least = double.MaxValue, edgeZ = 0, edgeY = 0;
                foreach (var p in l.Preset.Model.ColliderPositions)
                {
                    double z = p.Z + l.Front, y = p.Y + l.FloorY - l.Ground;
                    Assert.True(y > 0.15, $"{size}: its body {y:0.00} m over the ground under it standing level");
                    if (z >= axle - 0.05)
                        continue;
                    double angle = Math.Atan2(y, axle - z);
                    if (angle < least)
                        (least, edgeZ, edgeY) = (angle, z, y);
                }
                double degrees = least * 180 / Math.PI;
                Assert.True(degrees < 45, $"{size} at {hitch}: its rear meets the ground at {degrees:0}°");
                // the edge from the centre of mass, turned by the tip and by a 35° slope
                double dz = l.Com.Z - edgeZ, dy = l.Com.Y - l.Ground - edgeY, turn = least + 35 * Math.PI / 180;
                double ahead = dz * Math.Cos(turn) - dy * Math.Sin(turn);
                Assert.True(ahead > 0, $"{size} at {hitch}: tipped {degrees:0}° on 35°, the centre of mass {ahead:0.00} m ahead of the edge");
            }
        }

        [Fact]
        public void TheHandbrakeTakesHoldOfARollingTrailerOverASecondAndAHalf()
        {
            Assert.Equal(ParkHold.SoftShare, ParkHold.Share(0f), 3);
            Assert.InRange(ParkHold.Share(0.75f), 0.6f, 0.75f);
            Assert.Equal(1f, ParkHold.Share(ParkHold.SoftSeconds));
            Assert.Equal(1f, ParkHold.Share(float.MaxValue));
            Assert.Equal(12.0, Math.Acos(ParkHold.LeanCos) * 180 / Math.PI, 1);
        }

        [Fact]
        public void PutBackFromUnderTheGroundThreeTimesAMinute()
        {
            var r = new Rescues();
            Assert.True(r.Take(0));
            Assert.True(r.Take(5));
            Assert.True(r.Take(10));
            Assert.False(r.Take(20));
            Assert.True(r.Take(61));
            Assert.False(r.Take(62));
        }
    }
}
