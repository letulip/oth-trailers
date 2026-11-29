using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine.SceneManagement;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // One player's trailer as the mod knows it, apart from Unity's objects, so it can be kept between sessions and later
    // shared between players (spec 13): an id, the owner, the size, hitched or parked, and the parked pose – the point on
    // the ground under the coupling in the trailer's own frame (the same for every towing car, as every car's trailer
    // stands at the same height: spec 12) and the trailer's yaw, pitch and roll (Unity's Euler angles)
    internal sealed class Record
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public int Owner = -1;
        // The player the host keeps it for: "" this game's own player, else a guest's name (Photon's nickname)
        public string OwnerName = "";
        public string Profile = "?", Map = "?", Size = "M";
        public bool Parked;
        public N3 Base;
        public float Yaw, Pitch, Roll;
        public DateTime Time = DateTime.UtcNow;

        // The 0.0.8 line, and a guest's trailer (0.0.9) with its owner's name as a ninth field
        public string Line() => string.Join(";", Escape(Profile), Escape(Map), Size,
            $"{F(Base.X)},{F(Base.Y)},{F(Base.Z)}", F(Yaw), F(Pitch), F(Roll), Time.ToString("o", CultureInfo.InvariantCulture)) +
            (string.IsNullOrEmpty(OwnerName) ? "" : ";" + Escape(OwnerName));

        public static Record Parse(string line, out string why)
        {
            why = null;
            var parts = line.Split(';');
            if (parts.Length != 8 && parts.Length != 9)
            {
                why = $"{parts.Length} fields, 8 or 9 wanted (profile;map;size;x,y,z;yaw;pitch;roll;time[;owner])";
                return null;
            }
            var xyz = parts[3].Split(',');
            if (xyz.Length != 3 || !TryF(xyz[0], out float x) || !TryF(xyz[1], out float y) || !TryF(xyz[2], out float z))
            {
                why = $"the place '{parts[3]}' unreadable";
                return null;
            }
            if (!TryF(parts[4], out float yaw) || !TryF(parts[5], out float pitch) || !TryF(parts[6], out float roll))
            {
                why = "the angles unreadable";
                return null;
            }
            if (Array.FindIndex(Look.Presets, p => p.Name == parts[2]) < 0)
            {
                why = $"no size '{parts[2]}'";
                return null;
            }
            if (!DateTime.TryParse(parts[7], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
                time = DateTime.UtcNow;
            return new Record
            {
                Profile = Unescape(parts[0]), Map = Unescape(parts[1]), Size = parts[2], Parked = true,
                OwnerName = parts.Length > 8 ? Unescape(parts[8]) : "",
                Base = new N3(x, y, z), Yaw = yaw, Pitch = pitch, Roll = roll, Time = time,
            };
        }

        public int SizeIndex => Math.Max(0, Array.FindIndex(Look.Presets, p => p.Name == Size));

        private static string F(float v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        private static bool TryF(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        private static string Escape(string s) => (s ?? "?").Replace("%", "%25").Replace(";", "%3B").Replace("\n", " ").Replace("\r", " ");

        private static string Unescape(string s) => s.Replace("%3B", ";").Replace("%25", "%");
    }

    // UserData/TestTrailer/Parked.cfg: one line per parked trailer, never the game's save. Read once; written whole to a
    // temporary file and moved over (a crash leaves the old one whole), the previous one kept as .1 … .5 before each write.
    // A file that cannot be read is set aside as .bad-<date> and the newest readable backup used; a line that cannot be
    // read is skipped and logged.
    internal static class Store
    {
        private const string Header = "# TestTrailer Parked.cfg v1: profile;map;size;x,y,z;yaw;pitch;roll;time (the ground under the coupling, Unity's Euler angles)";
        private const int Rotations = 5;
        private static List<Record> _all;
        private static string _written;

        public static string Folder => Path.Combine(MelonEnvironment.UserDataDirectory, "TestTrailer");
        public static string FilePath => Path.Combine(Folder, "Parked.cfg");

        public static List<Record> All
        {
            get
            {
                if (_all == null)
                    Load();
                return _all;
            }
        }

        public static Record Of(string profile, string owner) => All.FirstOrDefault(r => r.Profile == profile && r.OwnerName == (owner ?? ""));

        // A profile's trailer for one player (this game's own: owner "") kept, or (null) taken out; written when it changed
        public static void Put(string profile, string owner, Record record, string why, bool rotate = true)
        {
            // No profile name read: nothing kept, never under a made-up name; a guest's game keeps nothing
            if (profile == null)
                return;
            try
            {
                var runner = Probe.Runner();
                if (runner != null && runner.IsClient && !runner.IsServer)
                {
                    Once.Warn("guest keeps none", "kept: nothing written – this game is a guest (the host keeps the session's trailers)");
                    return;
                }
            }
            catch (Exception)
            {
                // the session unread: as alone
            }
            owner ??= "";
            All.RemoveAll(r => r.Profile == profile && r.OwnerName == owner);
            if (record != null && record.Parked)
                All.Add(record);
            Write(profile, owner, why, rotate);
        }

        private static void Load()
        {
            _all = new List<Record>();
            string path = FilePath;
            try
            {
                if (!File.Exists(path))
                {
                    MelonLogger.Msg($"Test Trailer: kept: no Parked.cfg yet ('{path}')");
                    return;
                }
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: kept: Parked.cfg not looked at ({e.Message}); nothing loaded");
                return;
            }
            if (Read(path, out var records, out string why))
            {
                _all = records;
                _written = Text(_all);
                return;
            }
            // Unreadable: set aside, never deleted, and the newest backup that reads used instead
            string aside = $"{path}.bad-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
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
                    MelonLogger.Warning($"Test Trailer: kept: Parked.cfg unreadable ({why}), set aside as '{aside}'; its backup .{i} used ({records.Count} trailers)");
                    return;
                }
            }
            MelonLogger.Warning($"Test Trailer: kept: Parked.cfg unreadable ({why}), set aside as '{aside}'; no readable backup, no trailers loaded");
        }

        private static bool Read(string path, out List<Record> records, out string why)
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
                    MelonLogger.Warning($"Test Trailer: kept: line {n} of '{Path.GetFileName(path)}' skipped: {bad}");
                    continue;
                }
                records.RemoveAll(r => r.Profile == record.Profile && r.OwnerName == record.OwnerName);
                records.Add(record);
            }
            return true;
        }

        private static string Text(List<Record> records)
        {
            var text = new StringBuilder().AppendLine(Header);
            foreach (var r in records)
                text.AppendLine(r.Line());
            return text.ToString();
        }

        // The previous file kept as .1 … .5 on an event (park, hitch, remove), or for a pose alone at most every 10 minutes,
        // so the copies reach further back
        private static DateTime _rotated = DateTime.MinValue;

        private static void Write(string profile, string owner, string why, bool rotate)
        {
            string text = Text(All);
            if (text == _written)
                return;
            string path = FilePath;
            try
            {
                Directory.CreateDirectory(Folder);
                string temporary = path + ".tmp";
                // on the disk itself before it is moved over the old one
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                rotate |= (DateTime.UtcNow - _rotated).TotalMinutes >= 10.0;
                if (rotate && File.Exists(path))
                {
                    _rotated = DateTime.UtcNow;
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
                MelonLogger.Msg($"Test Trailer: kept: {here} trailer{(here == 1 ? "" : "s")} in Parked.cfg for '{profile}'{(owner.Length > 0 ? $" (this one {owner}'s)" : "")}{(mine != null ? $" on '{mine.Map}'" : "")} " +
                                $"({All.Count} in all{(rotate ? ", the previous file kept as .1" : "")}) – {why}");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: kept: Parked.cfg not written ({e.GetType().Name}: {e.Message}); the old one stays");
            }
        }
    }

    // Which world this is: the game's profile name and the map's scene name
    internal static class World
    {
        // The profile's name, which our mods keep their own files under: Profile.Name before the beta of 17 November
        // 2026; after it the name the profile had before its save moved (Profile.LegacyName), or a new profile's own
        // (ProfileSave.Header.Name) – read by reflection, as their members differ between the game's builds (RealFuel's
        // GameCompat.ProfileName)
        public static string Profile()
        {
            try
            {
                var save = OverlandSaver.CurrentProfileSave;
                if (save == null)
                    return null;
                string name = Text(Value(save, "Profile"), "Name");
                if (string.IsNullOrEmpty(name))
                    name = Text(Value(save, "Profile"), "LegacyName");
                if (string.IsNullOrEmpty(name))
                    name = Text(Value(save, "Header"), "Name");
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static object Value(object target, string property) =>
            target?.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target);

        private static string Text(object target, string property) => Value(target, property) as string;

        // The map: the game's own current game scene (SceneLoader.CurrentScene), else Unity's active scene
        public static string Map(out string how)
        {
            string loader = null, active = null;
            try
            {
                loader = SceneLoader.CurrentScene.name;
            }
            catch (Exception)
            {
                // unread: the active scene
            }
            try
            {
                active = SceneManager.GetActiveScene().name;
            }
            catch (Exception)
            {
                // unread
            }
            how = $"SceneLoader.CurrentScene '{loader ?? "unread"}', active scene '{active ?? "unread"}'";
            return !string.IsNullOrEmpty(loader) ? loader : !string.IsNullOrEmpty(active) ? active : "?";
        }
    }
}
