using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TestTrailer
{
    // What a trailer carries (0.0.50): so many nights at a campfire and so many repair kits, by its size. Only what was
    // used since the last refill is kept, so another size of trailer carries its own number less the same used.
    internal sealed class Supplies
    {
        public int Nights, Kits; // used

        public bool Any => Nights > 0 || Kits > 0;

        public static int Left(int carried, int used) => Math.Max(0, carried - used);

        // "3, 4, 6" – S, M and L; a number missing or not a number is the standard one
        public static int Carried(string setting, int[] standard, string size)
        {
            int i = "SML".IndexOf(string.IsNullOrEmpty(size) ? '?' : size[0]);
            if (i < 0)
                return 0;
            var parts = (setting ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
            return i < parts.Length && int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
                ? Math.Clamp(n, 0, 99)
                : standard[i];
        }
    }

    // UserData/TestTrailer/Supplies.cfg: a line a profile – the nights and the kits used, then the profile's name. The
    // game's save never holds any of it.
    internal sealed class SuppliesFile
    {
        private readonly string _path;
        private readonly Action<string> _warn;
        private readonly Dictionary<string, Supplies> _all = new();

        public SuppliesFile(string folder, Action<string> warn)
        {
            _path = Path.Combine(folder, "Supplies.cfg");
            _warn = warn;
            try
            {
                if (!File.Exists(_path))
                    return;
                foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
                {
                    var parts = line.Split(' ', 3);
                    if (parts.Length == 3 && parts[2].Length > 0 && Number(parts[0], out int nights) && Number(parts[1], out int kits))
                        _all[parts[2]] = new Supplies { Nights = nights, Kits = kits };
                }
            }
            catch (Exception e)
            {
                _warn($"supplies: {_path} unread ({e.Message}): as if nothing was used");
            }
        }

        private static bool Number(string text, out int n) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n <= 9999;

        // A profile's own; with no profile name read, one for this session only (never written)
        public Supplies Of(string profile)
        {
            string key = Key(profile);
            if (!_all.TryGetValue(key, out var supplies))
                _all[key] = supplies = new Supplies();
            return supplies;
        }

        private static string Key(string profile) => (profile ?? "").Replace('\r', ' ').Replace('\n', ' ');

        public void Save()
        {
            try
            {
                var text = new StringBuilder();
                foreach (var (profile, s) in _all)
                    if (profile.Length > 0 && s.Any)
                        text.Append(s.Nights.ToString(CultureInfo.InvariantCulture)).Append(' ')
                            .Append(s.Kits.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(profile).Append('\n');
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllText(_path + ".new", text.ToString(), new UTF8Encoding(false));
                File.Move(_path + ".new", _path, true);
            }
            catch (Exception e)
            {
                _warn($"supplies: {_path} not written ({e.Message})");
            }
        }
    }
}
