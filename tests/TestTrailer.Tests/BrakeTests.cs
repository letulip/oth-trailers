using System;
using Xunit;

namespace TestTrailer.Tests
{
    // The overrun brake's state machine (Pure/OverrunBrake.cs, specs 17 and 20) with made-up pushes, step by step at 50 Hz
    public class BrakeTests
    {
        private const float Dt = 0.02f, Gravity = 9.81f;

        public static TheoryData<string> Sizes()
        {
            var data = new TheoryData<string>();
            foreach (var p in TestTrailer.Sizes.Presets)
                data.Add(p.Name);
            return data;
        }

        private static float Weight(string size) => LayoutTests.Size(size).Mass * Gravity;

        // a push of `share` of the trailer's weight for `seconds`, all wheels on the ground, going forward
        private static void Push(OverrunBrake brake, float weight, float share, float seconds, Action<float, float> each = null, bool inAir = false, bool reverse = false)
        {
            int steps = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                float total = brake.Step(true, share * weight, weight, inAir, reverse, Dt);
                each?.Invoke((i + 1) * Dt, total);
            }
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void BumpSpikeNeverBrakes(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            for (int bump = 0; bump < 5; bump++)
            {
                // 0.1 s of half the trailer's weight (a bump), then a second of nothing
                Push(brake, weight, 0.5f, 0.1f, (_, total) => Assert.Equal(0f, total));
                Assert.False(brake.On);
                Push(brake, weight, 0f, 1.0f, (_, total) => Assert.Equal(0f, total));
                Assert.False(brake.On);
            }
            Assert.True(brake.PushMax > OverrunBrake.BrakeOn * weight, "the spike did cross the on line, only not for 0.3 s");
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void SustainedPushBrakesAfterTheHold(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            float firstOn = -1f, crossed = -1f, lastTotal = 0f;
            Push(brake, weight, 0.3f, 2.0f, (t, total) =>
            {
                if (crossed < 0f && brake.Push > OverrunBrake.BrakeOn * weight)
                    crossed = t;
                if (firstOn < 0f && brake.On)
                {
                    firstOn = t;
                    Assert.True(brake.OverFor >= OverrunBrake.BrakeHold - 1e-4f);
                }
                if (!brake.On)
                    Assert.Equal(0f, total);
                lastTotal = total;
            });
            Assert.True(brake.On);
            // on 0.3 s after the filtered push crossed the line
            Assert.InRange(firstOn - crossed, OverrunBrake.BrakeHold - Dt - 1e-4f, OverrunBrake.BrakeHold + Dt + 1e-4f);
            // faded in fully: 60 % of the push, the push filtered up to the 0.3 of the weight pushed
            Assert.Equal(1f, brake.Fade);
            float expected = OverrunBrake.BrakeShare * brake.Push;
            Assert.InRange(lastTotal, 0.999f * expected, 1.001f * expected);
            // the first-order filter's closed form after 100 steps
            float filtered = 0.3f * weight * (1f - (float)Math.Pow(OverrunBrake.PushFilter / (OverrunBrake.PushFilter + Dt), 100));
            Assert.InRange(brake.Push, 0.999f * filtered, 1.001f * filtered);
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void ReverseLetsGoAtOnce(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            Push(brake, weight, 0.3f, 2.0f);
            Assert.True(brake.Fade > 0.99f);
            Assert.Equal(0f, brake.Step(true, 0.3f * weight, weight, false, true, Dt));
            Assert.Equal(0f, brake.Fade);
            // forward again: faded back in by one step's share of 0.2 s, not at once
            float total = brake.Step(true, 0.3f * weight, weight, false, false, Dt);
            float expected = Dt / OverrunBrake.BrakeFade * OverrunBrake.BrakeShare * brake.Push;
            Assert.InRange(total, 0.999f * expected, 1.001f * expected);
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void WheelInTheAirFadesItOut(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            Push(brake, weight, 0.3f, 2.0f);
            // 0.06 s in the air: nothing changes
            Push(brake, weight, 0.3f, 0.06f, inAir: true);
            Assert.Equal(1f, brake.Fade);
            Push(brake, weight, 0.3f, 0.5f);
            // over 0.1 s: fading over 0.2 s, still on (the push is there)
            float faded = -1f;
            Push(brake, weight, 0.3f, 0.6f, (t, total) =>
            {
                if (t < OverrunBrake.AirHold - 1e-4f)
                    Assert.Equal(1f, brake.Fade);
                if (faded < 0f && brake.Fade == 0f)
                    faded = t;
            }, inAir: true);
            Assert.True(brake.On);
            Assert.InRange(faded, OverrunBrake.AirHold + OverrunBrake.BrakeFade - Dt, OverrunBrake.AirHold + OverrunBrake.BrakeFade + 2 * Dt);
            // back on the ground: faded in again
            Push(brake, weight, 0.3f, 0.3f);
            Assert.Equal(1f, brake.Fade);
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void UnreadForceLetsGo(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            Push(brake, weight, 0.3f, 2.0f);
            Assert.True(brake.On);
            Assert.Equal(0f, brake.Step(false, 0f, weight, false, false, Dt));
            Assert.False(brake.On);
            Assert.Equal(0f, brake.Push);
            Assert.Equal(0f, brake.Fade);
        }

        [Theory]
        [MemberData(nameof(Sizes))]
        public void OffUnderTheOffLine(string size)
        {
            float weight = Weight(size);
            var brake = new OverrunBrake();
            Push(brake, weight, 0.3f, 2.0f);
            // between the lines it stays on (hysteresis), under 0.04 of the weight it lets go
            Push(brake, weight, 0.06f, 3.0f);
            Assert.True(brake.On);
            Push(brake, weight, 0.02f, 3.0f);
            Assert.False(brake.On);
            Assert.Equal(0f, brake.Fade);
            // pulling (negative push) never brakes
            Push(brake, weight, -0.5f, 2.0f, (_, total) => Assert.Equal(0f, total));
        }
    }
}
