using System;
using System.Linq;
using Xunit;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace TestTrailer.Tests
{
    // The car's mud flaps on the trailer (spec 47): their places on the bodies, and their swing
    public class FlapTests
    {
        private const float Frame = 1f / 60f;

        // Drives a flap: its hinge's velocity at each time
        private static FlapSwing Drive(float seconds, Func<float, N3> velocity, Action<FlapSwing> each = null, float frame = Frame, NQ? rotation = null)
        {
            var flap = new FlapSwing();
            var at = new N3(5000f, 300f, -2000f);
            for (float t = 0f; t < seconds; t += frame)
            {
                flap.Move(at, rotation ?? NQ.Identity, frame);
                each?.Invoke(flap);
                at += velocity(t) * frame;
            }
            return flap;
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void TheAuthorsPlatesAreGoneAndTheHingeIsBehindTheWheel(string name)
        {
            var model = TrailerModel.Get(name, out string why);
            Assert.True(model != null, why);
            var hinge = FlapPlace.Of(name).Value;
            // nothing of the body in the box the plate stood in
            Assert.DoesNotContain(model.Positions, p => Math.Abs(Math.Abs(p.X) - hinge.X) < 0.16f && p.Y < hinge.Y - 0.1f && p.Y > hinge.Y - 0.26f &&
                                                        Math.Abs(p.Z - hinge.Z) < 0.03f);
            float tyresBack = -model.AxlesFromFront.Max() - 0.40f;
            Assert.InRange(tyresBack - hinge.Z, 0.03f, 0.15f);
            Assert.InRange(hinge.X - model.WheelX, -0.02f, 0.02f);
            // the flap's lower edge (0.34 m under its hinge) well off the ground (0.67 m under the body's floor)
            Assert.InRange(hinge.Y - 0.34f + 0.67f, 0.15f, 0.40f);
        }

        [Fact]
        public void NoPlaceOnAnUnknownBody() => Assert.Null(FlapPlace.Of("XL"));

        [Fact]
        public void HangsStillStandingAndLeansBackWithTheRide()
        {
            var standing = Drive(3f, _ => N3.Zero);
            Assert.Equal(0f, standing.Upper, 4);
            Assert.Equal(0f, standing.Lower, 4);
            var slow = Drive(6f, _ => new N3(0f, 0f, 5f));
            var fast = Drive(6f, _ => new N3(0f, 0f, 20f));
            Assert.InRange(slow.Upper, 0.001f, 0.1f);
            Assert.True(fast.Upper > slow.Upper * 2f, $"{fast.Upper} at 20 m/s, {slow.Upper} at 5");
            Assert.True(fast.Upper < FlapSwing.Back);
        }

        [Fact]
        public void SwingsBackStartingAndForwardBrakingAndComesToRest()
        {
            float most = 0f, least = 0f;
            // 6 m/s² for a second, then as hard to a stop, then still
            var flap = Drive(8f, t => new N3(0f, 0f, t < 1f ? 6f * t : t < 2f ? 6f * (2f - t) : 0f), f =>
            {
                most = Math.Max(most, f.Upper);
                least = Math.Min(least, f.Upper);
            });
            Assert.True(most > 0.15f, $"most {most}");
            Assert.True(least < -0.03f, $"least {least}");
            Assert.InRange(flap.Upper, -0.005f, 0.005f);
            Assert.InRange(flap.Lower, -0.005f, 0.005f);
        }

        [Theory]
        [InlineData(1f / 15f)]
        [InlineData(1f / 60f)]
        [InlineData(1f / 144f)]
        public void NeverPastItsLimitsOnTheRoughestRoad(float frame)
        {
            var random = new Random(47);
            Drive(20f, _ => new N3(Rough(), Rough(), 10f + Rough()), f =>
            {
                Assert.InRange(f.Upper, FlapSwing.Ahead, FlapSwing.Back);
                Assert.InRange(f.Lower, FlapSwing.LowerAhead, FlapSwing.LowerBack);
            }, frame);
            float Rough() => (float)(random.NextDouble() * 12.0 - 6.0);
        }

        [Fact]
        public void AJumpElsewhereOrAPauseDoesNotSwingIt()
        {
            var flap = new FlapSwing();
            for (int i = 0; i < 60; i++)
                flap.Move(new N3(0f, 0f, 0f), NQ.Identity, Frame);
            flap.Move(new N3(900f, 40f, -700f), NQ.Identity, Frame);
            flap.Move(new N3(900f, 40f, -700f), NQ.Identity, 0f);
            for (int i = 0; i < 10; i++)
                flap.Move(new N3(900f, 40f, -700f), NQ.Identity, Frame);
            Assert.Equal(0f, flap.Upper, 4);
        }

        [Fact]
        public void HangsDownOnATrailerThatLeans()
        {
            // the nose up 15°: the flap hangs toward its back; the nose down: forward, held off the tyre
            static NQ Nose(float degrees) => NQ.CreateFromAxisAngle(new N3(1f, 0f, 0f), -degrees * (float)Math.PI / 180f);
            Assert.True(N3.Transform(new N3(0f, 0f, 1f), Nose(15f)).Y > 0.2f, "the nose is up");
            Assert.InRange(Drive(5f, _ => N3.Zero, null, Frame, Nose(15f)).Upper, 0.1f, 0.26f);
            Assert.InRange(Drive(5f, _ => N3.Zero, null, Frame, Nose(-15f)).Upper, FlapSwing.Ahead, -0.02f);
        }

        [Fact]
        public void TheBonesTurnTheLowerEdgeBackward()
        {
            // the upper bone runs down from the hinge: its own y is the flap's down
            var down = N3.Transform(new N3(0f, 1f, 0f), FlapSwing.UpperBone(0f));
            Assert.True((down - new N3(0f, -1f, 0f)).Length() < 1e-4f);
            var swung = N3.Transform(new N3(0f, 1f, 0f), FlapSwing.UpperBone(0.3f));
            Assert.True(swung.Z < -0.25f && swung.Y < -0.9f, $"{swung}");
            var both = N3.Transform(new N3(0f, 1f, 0f), FlapSwing.UpperBone(0.3f) * FlapSwing.LowerBone(0.2f));
            Assert.Equal(-Math.Sin(0.5), both.Z, 3);
        }
    }
}
