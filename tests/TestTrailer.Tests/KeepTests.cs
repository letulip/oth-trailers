using System;
using System.IO;
using System.Linq;
using Xunit;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    // Parked.cfg (Pure/Record.cs, Pure/ParkedFile.cs): the line, the file, its .1 … .5 copies and what an unreadable file does
    public class KeepTests
    {
        private static Record Sample(string profile = "Rover", string map = "Wanaka", string size = "L", string owner = "", float x = 12.5f) => new()
        {
            Profile = profile, Map = map, Size = size, Parked = true, OwnerName = owner,
            Base = new N3(x, -3.25f, 401.0625f), Yaw = 271.5f, Pitch = -2.25f, Roll = 1.125f,
            Time = new DateTime(2026, 11, 28, 18, 30, 15, DateTimeKind.Utc),
        };

        private static ParkedFile File(Temp temp, Log log, Clock clock = null) =>
            new(temp.Path, log.Msg, log.Warn, clock != null ? clock.Get : null, clock != null ? clock.Get : null);

        private static void SameRecord(Record a, Record b)
        {
            Assert.Equal(a.Profile, b.Profile);
            Assert.Equal(a.Map, b.Map);
            Assert.Equal(a.Size, b.Size);
            Assert.Equal(a.OwnerName, b.OwnerName);
            Assert.Equal(a.Base, b.Base);
            Assert.Equal(a.Yaw, b.Yaw);
            Assert.Equal(a.Pitch, b.Pitch);
            Assert.Equal(a.Roll, b.Roll);
            Assert.Equal(a.Time, b.Time);
            Assert.True(b.Parked);
        }

        [Fact]
        public void LineRoundTrips()
        {
            var r = Sample(profile: "Pro;file %1", map: "Area;one");
            string line = r.Line();
            Assert.Equal(8, line.Split(';').Length);
            var back = Record.Parse(line, out string why);
            Assert.Null(why);
            SameRecord(r, back);
            Assert.Equal(2, back.SizeIndex);
        }

        [Fact]
        public void GuestLineHasNineFields()
        {
            var r = Sample(owner: "Guest;name%");
            string line = r.Line();
            Assert.Equal(9, line.Split(';').Length);
            var back = Record.Parse(line, out string why);
            Assert.Null(why);
            Assert.Equal("Guest;name%", back.OwnerName);
            SameRecord(r, back);
        }

        [Theory]
        [InlineData("Rover;Wanaka;L;1,2,3;0;0;0", "7 fields")]
        [InlineData("Rover;Wanaka;L;1,2,3;0;0;0;2026-11-28T18:30:15Z;a;b", "10 fields")]
        [InlineData("Rover;Wanaka;L;1,2;0;0;0;2026-11-28T18:30:15Z", "unreadable")]
        [InlineData("Rover;Wanaka;L;1,NaN,3;0;0;0;2026-11-28T18:30:15Z", "unreadable")]
        [InlineData("Rover;Wanaka;L;1,2,3;x;0;0;2026-11-28T18:30:15Z", "angles")]
        [InlineData("Rover;Wanaka;XL;1,2,3;0;0;0;2026-11-28T18:30:15Z", "no size 'XL'")]
        public void BadLinesRefused(string line, string reason)
        {
            Assert.Null(Record.Parse(line, out string why));
            Assert.Contains(reason, why);
        }

        [Fact]
        public void FileRoundTrips()
        {
            using var temp = new Temp();
            var log = new Log();
            var file = File(temp, log);
            Assert.Empty(file.All);
            file.Put("Rover", "", Sample(), "parked");
            file.Put("Rover", "Guest", Sample(owner: "Guest", size: "S"), "the guest's parked");
            string text = System.IO.File.ReadAllText(file.FilePath);
            Assert.StartsWith("# TestTrailer Parked.cfg v1", text);
            Assert.False(System.IO.File.Exists(file.FilePath + ".tmp"));

            var again = File(temp, new Log());
            Assert.Equal(2, again.All.Count);
            SameRecord(Sample(), again.Of("Rover", ""));
            SameRecord(Sample(owner: "Guest", size: "S"), again.Of("Rover", "Guest"));
        }

        [Fact]
        public void ProfilesAndOwnersKeptApart()
        {
            using var temp = new Temp();
            var file = File(temp, new Log());
            file.Put("Rover", "", Sample(x: 1f), "a");
            file.Put("Rover", "Guest", Sample(owner: "Guest", x: 2f), "b");
            file.Put("Other", "", Sample(profile: "Other", x: 3f), "c");
            Assert.Equal(1f, file.Of("Rover", null).Base.X);
            Assert.Equal(2f, file.Of("Rover", "Guest").Base.X);
            Assert.Equal(3f, file.Of("Other", "").Base.X);
            Assert.Null(file.Of("Nobody", ""));
            // replaced, not added
            file.Put("Rover", "", Sample(x: 4f), "moved");
            Assert.Equal(3, file.All.Count);
            Assert.Equal(4f, file.Of("Rover", "").Base.X);
            // taken out: only that player's
            file.Put("Rover", "", null, "hitched");
            Assert.Null(file.Of("Rover", ""));
            Assert.NotNull(file.Of("Rover", "Guest"));
            Assert.NotNull(file.Of("Other", ""));
            // a hitched record is not kept
            file.Put("Other", "", new Record { Profile = "Other", Parked = false }, "hitched");
            Assert.Null(file.Of("Other", ""));
        }

        [Fact]
        public void NoProfileKeepsNothing()
        {
            using var temp = new Temp();
            var file = File(temp, new Log());
            file.Put(null, "", Sample(), "parked");
            Assert.False(System.IO.File.Exists(file.FilePath));
        }

        [Fact]
        public void RotatesOnEventsOrEveryTenMinutes()
        {
            using var temp = new Temp();
            var clock = new Clock();
            var log = new Log();
            var file = File(temp, log, clock);
            string path = file.FilePath;
            bool Copy(int i) => System.IO.File.Exists($"{path}.{i}");

            file.Put("Rover", "", Sample(x: 1f), "pose", rotate: false);
            Assert.False(Copy(1));
            // no previous file: none said kept
            Assert.DoesNotContain("kept as .1", log.Messages[^1]);
            // the first pose write in this session: never rotated before, so it rotates
            file.Put("Rover", "", Sample(x: 2f), "pose", rotate: false);
            Assert.True(Copy(1));
            Assert.Contains("the previous file kept as .1", log.Messages[^1]);
            Assert.Contains("1.0000,", System.IO.File.ReadAllText($"{path}.1"));
            // a pose a minute later: no rotation
            clock.Now = clock.Now.AddMinutes(1);
            file.Put("Rover", "", Sample(x: 3f), "pose", rotate: false);
            Assert.False(Copy(2));
            Assert.DoesNotContain("kept as .1", log.Messages[^1]);
            Assert.Contains("1.0000,", System.IO.File.ReadAllText($"{path}.1"));
            // an event (park, hitch, remove): rotation
            clock.Now = clock.Now.AddMinutes(1);
            file.Put("Rover", "", Sample(x: 4f), "parked", rotate: true);
            Assert.True(Copy(2));
            Assert.Contains("3.0000,", System.IO.File.ReadAllText($"{path}.1"));
            // poses: none within 10 minutes of the last rotation, one at 10
            clock.Now = clock.Now.AddMinutes(9);
            file.Put("Rover", "", Sample(x: 5f), "pose", rotate: false);
            Assert.False(Copy(3));
            clock.Now = clock.Now.AddMinutes(1);
            file.Put("Rover", "", Sample(x: 6f), "pose", rotate: false);
            Assert.True(Copy(3));
            // never more than five copies
            for (int i = 0; i < 6; i++)
                file.Put("Rover", "", Sample(x: 10f + i), "parked", rotate: true);
            Assert.True(Copy(5));
            Assert.False(Copy(6));
            // the same text again: not written at all
            int said = log.Messages.Count;
            file.Put("Rover", "", Sample(x: 15f), "parked", rotate: true);
            Assert.Equal(said, log.Messages.Count);
        }

        [Theory]
        [InlineData("", "empty")]
        [InlineData("\n\n  \n", "empty")]
        [InlineData("garbage\u0000\u0001 not a file of ours", "no header")]
        [InlineData("Rover;Wanaka;L;1,2,3;0;0;0;2026-11-28T18:30:15Z", "no header")]
        public void UnreadableFileSetAsideNewestReadableBackupUsed(string content, string why)
        {
            using var temp = new Temp();
            var clock = new Clock { Now = new DateTime(2026, 11, 29, 9, 8, 7) };
            var log = new Log();
            string path = Path.Combine(temp.Path, "Parked.cfg");
            System.IO.File.WriteAllText(path, content);
            System.IO.File.WriteAllText(path + ".1", "not ours either");
            System.IO.File.WriteAllText(path + ".2", ParkedFile.Text(new() { Sample(x: 7f) }));
            System.IO.File.WriteAllText(path + ".3", ParkedFile.Text(new() { Sample(x: 8f) }));
            var file = File(temp, log, clock);
            Assert.Single(file.All);
            Assert.Equal(7f, file.All[0].Base.X);
            Assert.False(System.IO.File.Exists(path));
            Assert.Equal(content, System.IO.File.ReadAllText(path + ".bad-2026-11-29_09-08-07"));
            Assert.Contains(log.Warnings, w => w.Contains(why) && w.Contains("its backup .2 used"));
        }

        [Fact]
        public void UnreadableWithoutBackupLoadsNothing()
        {
            using var temp = new Temp();
            var log = new Log();
            string path = Path.Combine(temp.Path, "Parked.cfg");
            System.IO.File.WriteAllText(path, "");
            var file = File(temp, log);
            Assert.Empty(file.All);
            Assert.Single(Directory.GetFiles(temp.Path, "Parked.cfg.bad-*"));
            Assert.Contains(log.Warnings, w => w.Contains("no readable backup"));
        }

        [Fact]
        public void BadLineSkippedRestKept()
        {
            using var temp = new Temp();
            var log = new Log();
            string path = Path.Combine(temp.Path, "Parked.cfg");
            System.IO.File.WriteAllText(path, ParkedFile.Header + "\n# a note\n" + Sample(x: 1f).Line() + "\nbroken;line\n" +
                                              Sample(profile: "Other").Line() + "\n" + Sample(x: 2f).Line() + "\n");
            var file = File(temp, log);
            Assert.Equal(2, file.All.Count);
            // the later line of the same profile and player wins
            Assert.Equal(2f, file.Of("Rover", "").Base.X);
            Assert.Contains(log.Warnings, w => w.Contains("line 4 of 'Parked.cfg' skipped"));
            Assert.True(System.IO.File.Exists(path));
        }
    }
}
