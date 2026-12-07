using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TestTrailer
{
    // UserData/TestTrailer/Parked.cfg: one line per parked trailer, never the game's save. Read once; written whole to a
    // temporary file and moved over (a crash leaves the old one whole), the previous one kept as .1 … .5 before each write.
    // A file that cannot be read is set aside as .bad-<date> and the newest readable backup used; a line that cannot be
    // read is skipped and logged. Unity-free, its folder, log and clocks given (Store gives the mod's; the tests their own).
    internal sealed class ParkedFile
    {
        public const string Header = "# TestTrailer Parked.cfg v1: profile;map;size;x,y,z;yaw;pitch;roll;time (the ground under the coupling, Unity's Euler angles)";
        public const int Rotations = 5;
        public const double RotateMinutes = 10.0;

        private readonly string _folder;
        private readonly Action<string> _msg, _warn;
        private readonly Func<DateTime> _utcNow, _now;
        private List<Record> _all;
        private string _written;
        // The previous file kept as .1 … .5 on an event (park, hitch, remove), or for a pose alone at most every 10 minutes,
        // so the copies reach further back
        private DateTime _rotated = DateTime.MinValue;

        public ParkedFile(string folder, Action<string> msg, Action<string> warn, Func<DateTime> utcNow = null, Func<DateTime> now = null)
        {
            _folder = folder;
            _msg = msg ?? (_ => { });
            _warn = warn ?? (_ => { });
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _now = now ?? (() => DateTime.Now);
        }

        public string Folder => _folder;
        public string FilePath => Path.Combine(_folder, "Parked.cfg");

        public List<Record> All
        {
            get
            {
                if (_all == null)
                    Load();
                return _all;
            }
        }

        public Record Of(string profile, string owner) => All.FirstOrDefault(r => r.Profile == profile && r.OwnerName == (owner ?? ""));

        // A profile's trailer for one player (this game's own: owner "") kept, or (null) taken out; written when it changed.
        // No profile name read: nothing kept, never under a made-up name (a guest's game is refused by Store before this).
        public void Put(string profile, string owner, Record record, string why, bool rotate = true)
        {
            if (profile == null)
                return;
            owner ??= "";
            All.RemoveAll(r => r.Profile == profile && r.OwnerName == owner);
            if (record != null && record.Parked)
                All.Add(record);
            Write(profile, owner, why, rotate);
        }

        private void Load()
        {
            _all = new List<Record>();
            string path = FilePath;
            try
            {
                if (!File.Exists(path))
                {
                    _msg($"Test Trailer: kept: no Parked.cfg yet ('{path}')");
                    return;
                }
            }
            catch (Exception e)
            {
                _warn($"Test Trailer: kept: Parked.cfg not looked at ({e.Message}); nothing loaded");
                return;
            }
            if (Read(path, out var records, out string why))
            {
                _all = records;
                _written = Text(_all);
                return;
            }
            // Unreadable: set aside, never deleted, and the newest backup that reads used instead
            string aside = $"{path}.bad-{_now():yyyy-MM-dd_HH-mm-ss}";
            try
            {
                File.Move(path, aside);
            }
            catch (Exception e)
            {
                aside = $"not set aside ({e.Message})";
            }
            for (int i = 1; i <= Rotations; i++)
            {
                if (File.Exists($"{path}.{i}") && Read($"{path}.{i}", out records, out _))
                {
                    _all = records;
                    _warn($"Test Trailer: kept: Parked.cfg unreadable ({why}), set aside as '{aside}'; its backup .{i} used ({records.Count} trailers)");
                    return;
                }
            }
            _warn($"Test Trailer: kept: Parked.cfg unreadable ({why}), set aside as '{aside}'; no readable backup, no trailers loaded");
        }

        private bool Read(string path, out List<Record> records, out string why)
        {
            records = new List<Record>();
            why = null;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch (Exception e)
            {
                why = $"{e.GetType().Name}: {e.Message}";
                return false;
            }
            var content = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            // This mod always writes its header: an empty file is a write that did not finish
            if (content.Count == 0)
            {
                why = "empty (not even its header line)";
                return false;
            }
            if (!content[0].StartsWith("# TestTrailer Parked.cfg", StringComparison.Ordinal))
            {
                why = "no header line (not a file of this mod's)";
                return false;
            }
            int n = 1;
            foreach (var line in content.Skip(1))
            {
                n++;
                if (line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                var record = Record.Parse(line.Trim(), out string bad);
                if (record == null)
                {
                    _warn($"Test Trailer: kept: line {n} of '{Path.GetFileName(path)}' skipped: {bad}");
                    continue;
                }
                records.RemoveAll(r => r.Profile == record.Profile && r.OwnerName == record.OwnerName);
                records.Add(record);
            }
            return true;
        }

        public static string Text(List<Record> records)
        {
            var text = new StringBuilder().AppendLine(Header);
            foreach (var r in records)
                text.AppendLine(r.Line());
            return text.ToString();
        }

        private void Write(string profile, string owner, string why, bool rotate)
        {
            string text = Text(All);
            if (text == _written)
                return;
            string path = FilePath;
            try
            {
                Directory.CreateDirectory(_folder);
                string temporary = path + ".tmp";
                // on the disk itself before it is moved over the old one
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                rotate |= (_utcNow() - _rotated).TotalMinutes >= RotateMinutes;
                bool kept = rotate && File.Exists(path);
                if (kept)
                {
                    _rotated = _utcNow();
                    if (File.Exists($"{path}.{Rotations}"))
                        File.Delete($"{path}.{Rotations}");
                    for (int i = Rotations - 1; i >= 1; i--)
                        if (File.Exists($"{path}.{i}"))
                            File.Move($"{path}.{i}", $"{path}.{i + 1}");
                    File.Copy(path, $"{path}.1", true);
                }
                File.Move(temporary, path, true);
                _written = text;
                int here = All.Count(r => r.Profile == profile);
                var mine = All.FirstOrDefault(r => r.Profile == profile && r.OwnerName == owner);
                _msg($"Test Trailer: kept: {here} trailer{(here == 1 ? "" : "s")} in Parked.cfg for '{profile}'{(owner.Length > 0 ? $" (this one {owner}'s)" : "")}{(mine != null ? $" on '{mine.Map}'" : "")} " +
                     $"({All.Count} in all{(kept ? ", the previous file kept as .1" : "")}) – {why}");
            }
            catch (Exception e)
            {
                _warn($"Test Trailer: kept: Parked.cfg not written ({e.GetType().Name}: {e.Message}); the old one stays");
            }
        }
    }
}
