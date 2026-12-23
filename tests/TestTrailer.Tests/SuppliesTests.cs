using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace TestTrailer.Tests
{
    // The campfires and the repair kits out of a trailer (spec 49), and the weather on a parked one
    public class SuppliesTests
    {
        private static readonly int[] Nights = { 3, 4, 6 };

        [Theory]
        [InlineData("3, 4, 6", "S", 3)]
        [InlineData("3, 4, 6", "M", 4)]
        [InlineData("3, 4, 6", "L", 6)]
        [InlineData("1/2/3", "L", 3)]
        [InlineData("5", "M", 4)]      // a number missing: the standard
        [InlineData("a, b, c", "S", 3)]
        [InlineData("", "L", 6)]
        [InlineData(null, "S", 3)]
        [InlineData("-5, 4, 6", "S", 0)]
        [InlineData("500, 4, 6", "S", 99)]
        [InlineData("3, 4, 6", "XL", 0)]
        [InlineData("3, 4, 6", null, 0)]
        public void CarriedBySize(string setting, string size, int expected) =>
            Assert.Equal(expected, Supplies.Carried(setting, Nights, size));

        [Fact]
        public void TheSameUsedLeavesLessInASmallerTrailer()
        {
            Assert.Equal(2, Supplies.Left(6, 4));
            Assert.Equal(0, Supplies.Left(4, 4));
            Assert.Equal(0, Supplies.Left(3, 4));
        }

        private static string Folder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "supplies-" + Guid.NewGuid().ToString("N"))).FullName;

        [Fact]
        public void WrittenAndReadBackByProfile()
        {
            string folder = Folder();
            var warned = new List<string>();
            var file = new SuppliesFile(folder, warned.Add);
            file.Of("Player 1").Nights = 2;
            file.Of("Игорь").Kits = 1;
            file.Of(null).Nights = 3; // no profile read: this session only
            file.Save();
            var again = new SuppliesFile(folder, warned.Add);
            Assert.Equal((2, 0), (again.Of("Player 1").Nights, again.Of("Player 1").Kits));
            Assert.Equal((0, 1), (again.Of("Игорь").Nights, again.Of("Игорь").Kits));
            Assert.False(again.Of(null).Any);
            Assert.False(again.Of("another").Any);
            Assert.Empty(warned);
            Assert.False(File.Exists(Path.Combine(folder, "Supplies.cfg.new")));
        }

        [Fact]
        public void RefilledIsNotKept()
        {
            string folder = Folder();
            var file = new SuppliesFile(folder, _ => { });
            file.Of("P").Nights = 2;
            file.Save();
            file.Of("P").Nights = 0;
            file.Save();
            Assert.Equal("", File.ReadAllText(Path.Combine(folder, "Supplies.cfg")));
        }

        [Fact]
        public void ABrokenFileIsAsIfNothingWasUsed()
        {
            string folder = Folder();
            File.WriteAllText(Path.Combine(folder, "Supplies.cfg"), "junk\n-1 2 P\n1\n99999999999 1 P\n2 1 \n\n1 2 Good one\n");
            var file = new SuppliesFile(folder, _ => { });
            Assert.False(file.Of("P").Any);
            Assert.False(file.Of("").Any);
            Assert.Equal((1, 2), (file.Of("Good one").Nights, file.Of("Good one").Kits));
        }

        [Fact]
        public void SnowFallsAndMeltsWithTheCarsALittleAtATime()
        {
            float snow = 0f;
            double seconds = 0;
            while (snow < 1f && seconds < 60)
            {
                float next = Weathering.Fallen(snow, 1f);
                Assert.InRange(next - snow, 0f, Weathering.Step + 1e-6f);
                snow = next;
                seconds += Weathering.Every;
            }
            Assert.InRange(seconds, 15, 25);
            Assert.Equal(0.3f, Weathering.Fallen(0.3f, 0.3f));
            Assert.Equal(0.31f, Weathering.Fallen(0.3f, 0.31f), 5);
            Assert.True(Weathering.Fallen(1f, 0f) < 1f);
        }

        [Fact]
        public void ACarInAFordDoesNotWetIt()
        {
            Assert.Equal(0.2f, Weathering.Wet(0.2f, 0.9f));
            Assert.True(Weathering.Wet(0.9f, 0f) < 0.9f);
        }
    }
}
