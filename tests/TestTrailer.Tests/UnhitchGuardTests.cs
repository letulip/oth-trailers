using Xunit;

namespace TestTrailer.Tests
{
    // Spec 57: T right after hitching keeps the trailer hitched
    public class UnhitchGuardTests
    {
        [Theory]
        [InlineData(100.0, 100.6, true)]   // log 107: the next T 0.6 s after the one that hitched
        [InlineData(100.0, 101.49, true)]
        [InlineData(100.0, 101.5, false)]  // a deliberate T after a breath parks it
        [InlineData(100.0, 130.0, false)]
        [InlineData(-10.0, 0.5, false)]    // never hitched in this session: T parks as before
        public void Holds(double hitchedAt, double now, bool holds) =>
            Assert.Equal(holds, UnhitchGuard.Holds(now, hitchedAt));
    }
}
