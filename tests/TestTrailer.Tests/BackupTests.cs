using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    // The saves' copies (Pure/BackupCopier.cs), on temporary folders only
    public class BackupTests
    {
        private static readonly DateTime Start = new(2026, 11, 29, 12, 0, 0);

        private static (string a, string b) Saves(Temp temp)
        {
            string a = temp.Sub("saves-a"), b = temp.Sub("saves-b");
            File.WriteAllText(Path.Combine(a, "profile.json"), "{\"name\":\"Rover\"}");
            Directory.CreateDirectory(Path.Combine(a, "Worlds"));
            File.WriteAllBytes(Path.Combine(a, "Worlds", "w1.sav"), new byte[] { 1, 2, 3, 4, 5 });
            File.WriteAllText(Path.Combine(b, "settings.ini"), "x=1");
            File.SetLastWriteTimeUtc(Path.Combine(a, "profile.json"), new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc));
            return (a, b);
        }

        private static Dictionary<string, (string text, DateTime written)> Snapshot(string folder) =>
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(folder, f), f => (Convert.ToBase64String(File.ReadAllBytes(f)), File.GetLastWriteTimeUtc(f)));

        private static string[] Stamped(string root) => Directory.Exists(root)
            ? Directory.GetDirectories(root).Where(d => BackupCopier.Stamped(d, out _)).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

        [Fact]
        public void CopiesAsTheyAreSourcesOnlyRead()
        {
            using var temp = new Temp();
            var (a, b) = Saves(temp);
            var beforeA = Snapshot(a);
            var beforeB = Snapshot(b);
            string root = Path.Combine(temp.Path, "Backups");
            var copier = new BackupCopier(root, () => new() { ("Documents", a), ("Steam-1", b) }) { Now = () => Start };
            string said = copier.Make();
            Assert.Contains("game saves 2 folders, 3 files", said);
            string copy = Path.Combine(root, "2026-11-29_12-00-00");
            Assert.Equal(beforeA.Keys.OrderBy(k => k), Snapshot(Path.Combine(copy, "Documents")).Keys.OrderBy(k => k));
            foreach (var (relative, (text, written)) in Snapshot(Path.Combine(copy, "Documents")))
            {
                Assert.Equal(beforeA[relative].text, text);
                Assert.True(Math.Abs((beforeA[relative].written - written).TotalSeconds) <= 1.0);
            }
            Assert.Single(Snapshot(Path.Combine(copy, "Steam-1")));
            // the sources as they were: the same files, bytes and times, nothing added
            Assert.Equal(beforeA, Snapshot(a));
            Assert.Equal(beforeB, Snapshot(b));
        }

        [Fact]
        public void IdenticalSavesMakeNoNewCopy()
        {
            using var temp = new Temp();
            var (a, _) = Saves(temp);
            string root = Path.Combine(temp.Path, "Backups");
            var now = Start;
            var copier = new BackupCopier(root, () => new() { ("Documents", a) }) { Now = () => now };
            copier.Make();
            now = now.AddSeconds(30);
            Assert.Contains("no new copy", copier.Make());
            Assert.Single(Stamped(root));
            // a changed save: a new copy
            File.WriteAllText(Path.Combine(a, "profile.json"), "{\"name\":\"Rover\",\"more\":1}");
            now = now.AddSeconds(30);
            Assert.Contains("game saves 1 folder,", copier.Make());
            Assert.Equal(2, Stamped(root).Length);
        }

        [Fact]
        public void PrunesToFiveAndTheOldestWeekOlderOnlyStampedFolders()
        {
            using var temp = new Temp();
            string root = temp.Sub("Backups");
            var ages = new[] { 0, 1, 2, 3, 4, 5, 8, 10, 12 };
            foreach (int days in ages)
                Directory.CreateDirectory(Path.Combine(root, Start.AddDays(-days).ToString(BackupCopier.Stamp, CultureInfo.InvariantCulture)));
            Directory.CreateDirectory(Path.Combine(root, "notes"));
            Directory.CreateDirectory(Path.Combine(root, "2026-11-01"));
            File.WriteAllText(Path.Combine(root, "readme.txt"), "mine");
            string said = BackupCopier.Prune(root);
            var left = Stamped(root);
            var want = new[] { 12, 4, 3, 2, 1, 0 }.Select(d => Start.AddDays(-d).ToString(BackupCopier.Stamp, CultureInfo.InvariantCulture)).OrderBy(n => n);
            Assert.Equal(want, left);
            Assert.Contains("3 older deleted", said);
            Assert.True(Directory.Exists(Path.Combine(root, "notes")));
            Assert.True(Directory.Exists(Path.Combine(root, "2026-11-01")));
            Assert.True(File.Exists(Path.Combine(root, "readme.txt")));
        }

        [Fact]
        public void NoOldCopyUnderAWeek()
        {
            using var temp = new Temp();
            string root = temp.Sub("Backups");
            foreach (int days in new[] { 0, 1, 2, 3, 4, 5, 6 })
                Directory.CreateDirectory(Path.Combine(root, Start.AddDays(-days).ToString(BackupCopier.Stamp, CultureInfo.InvariantCulture)));
            BackupCopier.Prune(root);
            Assert.Equal(BackupCopier.Keep, Stamped(root).Length);
        }

        [Fact]
        public void OverFiveHundredMegabytesSkipped()
        {
            using var temp = new Temp();
            var (a, b) = Saves(temp);
            string root = Path.Combine(temp.Path, "Backups");
            var copier = new BackupCopier(root, () => new() { ("Documents", a), ("Steam-1", b) })
            {
                Now = () => Start,
                Size = p => p == b ? (BackupCopier.MaxBytes + 1, 1) : BackupCopier.Measure(p),
            };
            string said = copier.Make();
            Assert.Contains($"'{b}' skipped: {(BackupCopier.MaxBytes + 1) / 1048576.0:0.0} MB, over 500 MB", said);
            Assert.True(Directory.Exists(Path.Combine(root, "2026-11-29_12-00-00", "Documents")));
            Assert.False(Directory.Exists(Path.Combine(root, "2026-11-29_12-00-00", "Steam-1")));
        }

        [Fact]
        public void SameSecondGetsASuffixStillOurs()
        {
            using var temp = new Temp();
            var (a, _) = Saves(temp);
            string root = Path.Combine(temp.Path, "Backups");
            var copier = new BackupCopier(root, () => new() { ("Documents", a) }) { Now = () => Start };
            copier.Make();
            File.WriteAllText(Path.Combine(a, "profile.json"), "changed in the same second");
            Assert.Contains("2026-11-29_12-00-00_2", copier.Make());
            Assert.Equal(new[] { "2026-11-29_12-00-00", "2026-11-29_12-00-00_2" }, Stamped(root));
            Assert.True(BackupCopier.Stamped(Path.Combine(root, "2026-11-29_12-00-00_2"), out var at));
            Assert.Equal(Start, at);
            Assert.False(BackupCopier.Stamped(Path.Combine(root, "2026-11-29_12-00-00_x"), out _));
            // the newest is the suffixed one: no new copy when the saves are as in it
            Assert.Contains("no new copy", copier.Make());
        }

        [Fact]
        public void NoSourcesNothingCopied()
        {
            using var temp = new Temp();
            string root = Path.Combine(temp.Path, "Backups");
            string said = new BackupCopier(root, () => new()).Make();
            Assert.Contains("no game save folder found", said);
            Assert.False(Directory.Exists(root));
        }

        [Fact]
        public void LinkedFoldersLeftOut()
        {
            using var temp = new Temp();
            var (a, _) = Saves(temp);
            string elsewhere = temp.Sub("elsewhere");
            File.WriteAllText(Path.Combine(elsewhere, "big.bin"), "not a save");
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(a, "Linked"), elsewhere);
            }
            catch (Exception)
            {
                return;   // links not allowed here: nothing to test
            }
            string root = Path.Combine(temp.Path, "Backups");
            var copier = new BackupCopier(root, () => new() { ("Documents", a) }) { Now = () => Start };
            Assert.Equal(2, BackupCopier.Measure(a).count);
            copier.Make();
            Assert.False(Directory.Exists(Path.Combine(root, "2026-11-29_12-00-00", "Documents", "Linked")));
            Assert.True(File.Exists(Path.Combine(elsewhere, "big.bin")));
        }
    }
}
