using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 58: the lines on the screen in Chinese, by their English
    public class ZhTests
    {
        [Theory]
        [InlineData("Trailer M hitched", "拖车M已挂上")]
        [InlineData("Trailer parked: T – hitch, Ctrl+T twice – remove", "拖车已停放：T – 挂上，按两次 Ctrl+T – 移除")]
        [InlineData("Back up to the coupling: 0.93 m across, 0.22 m high", "倒车靠近拖车钩：横向差0.93米，高度差0.22米")]
        [InlineData("Trailer unhitched and parked: the car turned over (on its side, 72° rolled)", "拖车已脱钩并停放：车辆翻倒（侧翻72°）")]
        [InlineData("Trailer unhitched and parked: the car is gone", "拖车已脱钩并停放：车辆已不在")]
        [InlineData("Trailer: 1 repair kit left", "拖车：还剩1个修理包")]
        [InlineData("Trailer: 4 repair kits left", "拖车：还剩4个修理包")]
        [InlineData("Trailer L · Brick red", "拖车L · 砖红")]
        [InlineData("T – hitch", "T – 挂上")]
        [InlineData("Your trailer is parked 42 m away (Ctrl+T removes it)", "你的拖车停在42米外（按 Ctrl+T 移除）")]
        [InlineData("Waiting for the host's trailer mod…", "正在等待主机的拖车模组…")]
        public void Line(string english, string chinese) => Assert.Equal(chinese, Zh.Line(english));

        [Fact]
        public void UnknownReasonStaysEnglishInside() =>
            Assert.Equal("拖车已脱钩并停放：something new", Zh.Line("Trailer unhitched and parked: something new"));

        [Fact]
        public void UnknownLineIsNull() => Assert.Null(Zh.Line("Something the table does not have"));

        [Fact]
        public void IdsAreUnique()
        {
            var ids = Zh.Entries().Select(e => e.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }

        // every {name} of the English is in the Chinese, and no other
        [Fact]
        public void NamesMatch()
        {
            var name = new System.Text.RegularExpressions.Regex(@"\{(\w+)\}");
            foreach (var e in Zh.Entries())
            {
                var en = name.Matches(e.English).Select(m => m.Value).OrderBy(x => x).ToList();
                var zh = name.Matches(e.Chinese).Select(m => m.Value).OrderBy(x => x).ToList();
                Assert.True(en.SequenceEqual(zh), e.Id);
            }
        }

        // every entry's own English, its names filled with a sample, comes back as that entry's Chinese (no earlier entry
        // takes it)
        [Fact]
        public void EachEntryWinsItsOwnLine()
        {
            var name = new System.Text.RegularExpressions.Regex(@"\{(\w+)\}");
            foreach (var e in Zh.Entries())
            {
                if (e.English.Contains("{reason}") || e.English.Contains("{livery}"))
                    continue;
                string english = name.Replace(e.English, "7");
                Assert.True(Zh.Line(english) == name.Replace(e.Chinese, "7"), e.Id);
            }
        }
    }
}
