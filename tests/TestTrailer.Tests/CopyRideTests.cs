using System;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 52: a guest's drawn copy on its springs
    public class CopyRideTests
    {
        private const float Omega = 7f, Rise = 0.1f, Droop = 0.2f;

        private static float Run(CopyRide ride, float ground, float seconds, float frame, Action<float> each = null)
        {
            float left = 0f;
            for (float t = 0f; t < seconds; t += frame)
            {
                (left, _) = ride.Step(ground, 0f, frame, Omega, Rise, Droop);
                each?.Invoke(left);
            }
            return left;
        }

        [Theory]
        [InlineData(1f / 30f)]
        [InlineData(1f / 60f)]
        [InlineData(1f / 144f)]
        public void ABumpIsTakenByTheSpringAndThenLevelled(float frame)
        {
            var ride = new CopyRide();
            Run(ride, 0f, 0.5f, frame);
            var (first, _) = ride.Step(0.08f, 0f, frame, Omega, Rise, Droop);
            Assert.InRange(0.08f - first, 0.03f, Rise);             // the body lags: the wheel is pushed in
            float most = 0f;
            float end = Run(ride, 0.08f, 2f, frame, y => most = Math.Max(most, y));
            Assert.InRange(most, 0.08f, 0.13f);                      // it goes over a little
            Assert.InRange(end, 0.079f, 0.081f);
        }

        [Fact]
        public void TheOtherSideStays()
        {
            var ride = new CopyRide();
            ride.Step(0f, 0f, 0.016f, Omega, Rise, Droop);
            float right = 1f;
            for (int i = 0; i < 30; i++)
                (_, right) = ride.Step(0.1f, 0f, 0.016f, Omega, Rise, Droop);
            Assert.Equal(0f, right, 4);
        }

        [Theory]
        [InlineData(0.4f)]
        [InlineData(-0.4f)]
        public void NeverPastTheWheelsTravel(float step)
        {
            var ride = new CopyRide();
            Run(ride, 0f, 0.2f, 0.016f);
            Run(ride, step, 1f, 0.016f, y => Assert.InRange(y - step, -Rise - 1e-4f, Droop + 1e-4f));
        }

        [Fact]
        public void ASlopeIsFollowed()
        {
            var ride = new CopyRide();
            float y = 0f, g = 0f;
            for (int i = 0; i < 200; i++)
                (y, _) = ride.Step(g = i * 0.02f, 0f, 0.016f, Omega, Rise, Droop);       // 1.25 m/s up
            Assert.InRange(y - g, -0.02f, 0.02f);
        }

        [Fact]
        public void ElsewhereAtOnceAndUnknownAsItWas()
        {
            var ride = new CopyRide();
            Assert.True(float.IsNaN(ride.Step(float.NaN, float.NaN, 0.016f, Omega, Rise, Droop).left));
            ride.Step(5f, 5f, 0.016f, Omega, Rise, Droop);
            Assert.Equal(50f, ride.Step(50f, 5f, 0.016f, Omega, Rise, Droop).left);
            Assert.Equal(50f, ride.Step(float.NaN, 5f, 0.016f, Omega, Rise, Droop).left);
        }
    }
}
