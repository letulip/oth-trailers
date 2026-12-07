using Xunit;

namespace TestTrailer.Tests
{
    // A keep waiting for the area's name (Pure/KeepQueue.cs) and the car's lamp levels (Pure/LampLevel.cs)
    public class QueueAndLampTests
    {
        [Fact]
        public void KeepWrittenAtOnceWhenTheAreaIsKnown()
        {
            var q = new KeepQueue<string>();
            Assert.True(q.Ask("parked", true, out bool tell));
            Assert.False(tell);
            Assert.False(q.Has);
        }

        [Fact]
        public void KeepWaitsForTheAreaTheLatestWins()
        {
            var q = new KeepQueue<string>();
            Assert.False(q.Ask("parked", false, out bool first));
            Assert.True(first);
            Assert.False(q.Ask("moved", false, out bool second));
            Assert.False(second);
            Assert.False(q.Due(false, out _));
            Assert.True(q.Due(true, out var item));
            Assert.Equal("moved", item);
            Assert.False(q.Has);
        }

        [Fact]
        public void QueuedKeepNeverCrossesWorlds()
        {
            // a keep queued in a world whose area never became known, then the scene changes: nothing is written in the
            // next world, even once its area is known
            var q = new KeepQueue<string>();
            q.Ask("leaving the world", false, out _);
            Assert.True(q.Drop(out var dropped));
            Assert.Equal("leaving the world", dropped);
            Assert.False(q.Due(true, out _));
            Assert.False(q.Drop(out _));
            // and the next world's first wait is said again
            q.Ask("parked", false, out bool tell);
            Assert.True(tell);
        }

        [Fact]
        public void LampSourcesInOrder()
        {
            Assert.Equal((0.8f, LampLevel.FromLight), LampLevel.Pick(0.8f, 0.2f, 0.3f, false, false));
            Assert.Equal((0.2f, LampLevel.FromBlock), LampLevel.Pick(-1f, 0.2f, 0.3f, false, false));
            Assert.Equal((0.3f, LampLevel.FromSetter), LampLevel.Pick(-1f, -1f, 0.3f, false, false));
            Assert.Equal((1f, LampLevel.FromFlag), LampLevel.Pick(-1f, -1f, -1f, true, false));
            Assert.Equal((1f, LampLevel.FromGear), LampLevel.Pick(-1f, -1f, -1f, null, true));
            Assert.Equal((0f, LampLevel.FromNothing), LampLevel.Pick(-1f, -1f, -1f, null, null));
        }

        [Fact]
        public void LampHeldAgainstFlicker()
        {
            // Latest (69): the light read 0.28, then nothing a frame later – the level is held 0.3 s, then falls
            var lamp = new LampLevel();
            double t = 0.0;
            Assert.True(lamp.Step(0.28f, LampLevel.FromLight, t));
            Assert.False(lamp.Step(0f, LampLevel.FromNothing, t += 0.02));
            Assert.Equal(0.28f, lamp.Level);
            Assert.Equal(LampLevel.FromLight, lamp.Source);
            lamp.Step(0f, LampLevel.FromNothing, t = 0.29);
            Assert.Equal(0.28f, lamp.Level);
            Assert.True(lamp.Step(0f, LampLevel.FromNothing, t = 0.31));
            Assert.Equal(0f, lamp.Level);
            // flickering on and off every frame stays lit
            for (int i = 0; i < 50; i++)
            {
                lamp.Step(i % 2 == 0 ? 1f : 0f, i % 2 == 0 ? LampLevel.FromSetter : LampLevel.FromNothing, t += 0.02);
                if (i > 0)
                    Assert.Equal(1f, lamp.Level);
            }
            // a rise is taken at once, above 2 clamped
            lamp.Step(5f, LampLevel.FromSetter, t += 0.02);
            Assert.Equal(2f, lamp.Level);
        }
    }
}
