using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace TestTrailer
{
    // The game's saves copied as they are (Backups starts it on a thread of its own), Unity- and MelonLoader-free so the
    // tests run it on temporary folders (tests/TestTrailer.Tests): every save folder found, into <root>/<date time>/, one
    // subfolder each. The sources are only read, never written, moved or deleted. The last 5 copies are kept, and the
    // oldest one at least 7 days older than the newest (other older ones of ours deleted, only folders named by our
    // stamp); no new copy when the saves are as in the newest one; a folder over 500 MB, or one whose copy fails, is
    // skipped and named; folders that are links (reparse points) left out. It never throws past Make's own catch.
    internal sealed class BackupCopier
    {
        public const int Keep = 5;
        public const long MaxBytes = 500L * 1024 * 1024;
        public const string Stamp = "yyyy-MM-dd_HH-mm-ss";
        public const double OldDays = 7.0;

        private readonly string _root;
        private readonly Func<List<(string name, string path)>> _sources;
        // The size and file count of a source folder (the tests fake a big one) and the clock the copy is named by
        public Func<string, (long size, int count)> Size = Measure;
        public Func<DateTime> Now = () => DateTime.Now;

        public BackupCopier(string root, Func<List<(string name, string path)>> sources)
        {
            _root = root;
            _sources = sources;
        }

        // Where this game keeps its saves on Windows: Documents (also when OneDrive holds it) and, from the 17 November 2026
        // update, LocalLow – the Steam account's folder for each account found, and the old My Games one there
        public static List<(string name, string path)> GameSources()
        {
            var found = new List<(string name, string path)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string name, string path)
            {
                try
                {
                    if (string.IsNullOrEmpty(path))
                        return;
                    string full = Path.GetFullPath(path);
                    if (Directory.Exists(full) && seen.Add(full.TrimEnd('\\', '/')))
                        found.Add((name, full));
                }
                catch (Exception)
                {
                    // a path this system cannot have
                }
            }
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            string myGames = Path.Combine("My Games", "over the hill", "Saves");
            Add("Documents", string.IsNullOrEmpty(documents) ? null : Path.Combine(documents, myGames));
            Add("UserDocuments", string.IsNullOrEmpty(user) ? null : Path.Combine(user, "Documents", myGames));
            Add("OneDriveDocuments", string.IsNullOrEmpty(user) ? null : Path.Combine(user, "OneDrive", "Documents", myGames));
            Add("OneDrive", string.IsNullOrEmpty(oneDrive) ? null : Path.Combine(oneDrive, "Documents", myGames));
            if (!string.IsNullOrEmpty(user))
            {
                string game = Path.Combine(user, "AppData", "LocalLow", "Funselektor", "over the hill");
                Add("LocalLow-MyGames", Path.Combine(game, myGames));
                string steam = Path.Combine(game, "Steam");
                try
                {
                    if (Directory.Exists(steam))
                        foreach (var id in Directory.GetDirectories(steam))
                            Add("Steam-" + Path.GetFileName(id), Path.Combine(id, "Saves"));
                }
                catch (Exception)
                {
                    // the Steam folder unreadable: the others still go
                }
            }
            return found;
        }

        public string Make()
        {
            var sources = _sources();
            if (sources.Count == 0)
                return "backups: no game save folder found (Documents\\My Games\\over the hill\\Saves, OneDrive's, " +
                       "AppData\\LocalLow\\Funselektor\\over the hill\\Steam\\<id>\\Saves); nothing copied";
            string root = _root;
            // The saves as they are now: no new copy when they are the newest copy's (the same files, sizes and times), so
            // restarts after a broken save do not push the good copies out
            string newest = Ours(root).FirstOrDefault();
            if (newest != null && Same(sources, newest, out int same))
                return $"backups: the game's saves are as in the newest copy '{newest}' ({same} files, the same sizes and times): no new copy; {Prune(root)}";
            // a second start within the same second: the stamp with _2, _3 … (still ours: Stamped reads it)
            string stamp = Now().ToString(Stamp, CultureInfo.InvariantCulture);
            string target = Path.Combine(root, stamp);
            for (int n = 2; Directory.Exists(target); n++)
                target = Path.Combine(root, $"{stamp}_{n}");
            int copied = 0, files = 0;
            long bytes = 0;
            var notes = new List<string>();
            foreach (var (name, path) in sources)
            {
                long size;
                int count;
                try
                {
                    (size, count) = Size(path);
                }
                catch (Exception e)
                {
                    notes.Add($"'{path}' skipped, unreadable ({e.Message})");
                    continue;
                }
                if (size > MaxBytes)
                {
                    notes.Add($"'{path}' skipped: {size / 1048576.0:0.0} MB, over {MaxBytes / 1048576} MB");
                    continue;
                }
                string into = Path.Combine(target, name);
                try
                {
                    var skipped = new List<string>();
                    Copy(path, into, skipped);
                    copied++;
                    files += count - skipped.Count;
                    bytes += size;
                    notes.Add($"'{path}' ({count - skipped.Count} files{(skipped.Count > 0 ? $"; {skipped.Count} skipped, unreadable twice: {string.Join(", ", skipped)}" : "")})");
                }
                catch (Exception e)
                {
                    notes.Add($"'{path}' failed ({e.GetType().Name}: {e.Message})");
                    try
                    {
                        // nothing half-copied left as if it were a backup
                        if (Directory.Exists(into))
                            Directory.Delete(into, true);
                    }
                    catch (Exception)
                    {
                        // left as it is; the next start keeps or drops it with the rest
                    }
                }
            }
            if (copied == 0)
            {
                try
                {
                    if (Directory.Exists(target))
                        Directory.Delete(target, true);
                }
                catch (Exception)
                {
                    // an empty folder of ours, left
                }
            }
            string kept = Prune(root);
            return copied > 0
                ? $"backups: game saves {copied} folder{(copied == 1 ? "" : "s")}, {files} files, {bytes / 1048576.0:0.0} MB, to '{target}' – {string.Join("; ", notes)}; {kept}"
                : $"backups: nothing copied – {string.Join("; ", notes)}; {kept}";
        }

        private static bool Linked(string folder)
        {
            try
            {
                return (new DirectoryInfo(folder).Attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return true;
            }
        }

        // Every file under a folder, its path relative to it; folders that are links (reparse points) left out
        private static IEnumerable<(string relative, FileInfo file)> Files(string root, string folder = null)
        {
            folder ??= root;
            foreach (var file in Directory.GetFiles(folder))
                yield return (Path.GetRelativePath(root, file), new FileInfo(file));
            foreach (var sub in Directory.GetDirectories(folder))
            {
                if (Linked(sub))
                    continue;
                foreach (var item in Files(root, sub))
                    yield return item;
            }
        }

        public static (long size, int count) Measure(string path)
        {
            long size = 0;
            int count = 0;
            foreach (var (_, file) in Files(path))
            {
                size += file.Length;
                count++;
            }
            return (size, count);
        }

        private static Dictionary<string, FileInfo> Index(string folder)
        {
            var index = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var (relative, file) in Files(folder))
                index[relative] = file;
            return index;
        }

        // Whether every source is in the newest copy as it is now: the same folders, files, sizes and last-write times
        private static bool Same(List<(string name, string path)> sources, string newest, out int count)
        {
            count = 0;
            try
            {
                var copies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in Directory.GetDirectories(newest))
                    copies.Add(Path.GetFileName(folder));
                if (copies.Count != sources.Count)
                    return false;
                foreach (var (name, path) in sources)
                {
                    string copy = Path.Combine(newest, name);
                    if (!copies.Contains(name))
                        return false;
                    var theirs = Index(path);
                    var ours = Index(copy);
                    if (theirs.Count != ours.Count)
                        return false;
                    foreach (var pair in theirs)
                    {
                        var file = pair.Value;
                        if (!ours.TryGetValue(pair.Key, out var mine) || mine.Length != file.Length ||
                            Math.Abs((mine.LastWriteTimeUtc - file.LastWriteTimeUtc).TotalSeconds) > 1.0)
                            return false;
                        count++;
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // As it is: every file and folder under it, each game file only read – opened sharing read, write and delete,
        // held only while it is copied, its last-write time kept on the copy; a file unreadable twice (200 ms apart) is
        // skipped and named; folders that are links left out
        private static void Copy(string from, string to, List<string> skipped)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                string into = Path.Combine(to, Path.GetFileName(file));
                if (!CopyFile(file, into) && !(Pause() && CopyFile(file, into)))
                    skipped.Add(Path.GetFileName(file));
            }
            foreach (var folder in Directory.GetDirectories(from))
                if (!Linked(folder))
                    Copy(folder, Path.Combine(to, Path.GetFileName(folder)), skipped);
        }

        private static bool Pause()
        {
            Thread.Sleep(200);
            return true;
        }

        private static bool CopyFile(string from, string to)
        {
            try
            {
                DateTime written;
                using (var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var target = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(target);
                    target.Flush(true);
                    written = File.GetLastWriteTimeUtc(from);
                }
                File.SetLastWriteTimeUtc(to, written);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Our own copies (folders named by the stamp), newest first
        public static List<string> Ours(string root)
        {
            if (!Directory.Exists(root))
                return new List<string>();
            return Directory.GetDirectories(root)
                .Where(d => Stamped(d, out _))
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .ToList();
        }

        // A folder named by our stamp, or by our stamp and _<n> (two copies in one second)
        public static bool Stamped(string folder, out DateTime at)
        {
            string name = Path.GetFileName(folder);
            if (DateTime.TryParseExact(name, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out at))
                return true;
            int cut = Stamp.Length;
            return name.Length > cut + 1 && name[cut] == '_' && name.Substring(cut + 1).All(char.IsDigit) &&
                   DateTime.TryParseExact(name.Substring(0, cut), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out at);
        }

        // The newest 5 kept, and besides them the oldest copy at least 7 days older than the newest (a good copy from
        // before a run of broken starts)
        public static string Prune(string root)
        {
            try
            {
                var ours = Ours(root);
                if (ours.Count == 0)
                    return "none kept";
                Stamped(ours[0], out var newest);
                string old = null;
                DateTime oldAt = default;
                for (int i = ours.Count - 1; i >= Keep; i--)
                    if (Stamped(ours[i], out var at) && (newest - at).TotalDays >= OldDays)
                    {
                        old = ours[i];
                        oldAt = at;
                        break;
                    }
                int deleted = 0;
                for (int i = Keep; i < ours.Count; i++)
                {
                    if (ours[i] == old)
                        continue;
                    try
                    {
                        Directory.Delete(ours[i], true);
                        deleted++;
                    }
                    catch (Exception)
                    {
                        // in use: the next start tries again
                    }
                }
                return $"{Math.Min(Keep, ours.Count)} newest kept" +
                       (old != null ? $", and '{Path.GetFileName(old)}' ({(newest - oldAt).TotalDays:0} days older than the newest)" : "") +
                       (deleted > 0 ? $", {deleted} older deleted" : "");
            }
            catch (Exception e)
            {
                return $"the old copies not pruned ({e.Message})";
            }
        }
    }
}
