using System;
using System.Collections.Generic;

namespace TestTrailer
{
    // The liveries a player has chosen, a size each, as the room hears them (spec 50): "S:red,M:file%2FMy%20stripes"
    internal static class PaintNames
    {
        private const int Longest = 200;

        public static string Write(IEnumerable<KeyValuePair<string, string>> chosen)
        {
            var parts = new List<string>();
            foreach (var (size, id) in chosen)
            {
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                string name = Uri.EscapeDataString(id);
                if (name.Length <= Longest)
                    parts.Add($"{size}:{name}");
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join(",", parts);
        }

        public static Dictionary<string, string> Read(string text)
        {
            var chosen = new Dictionary<string, string>();
            foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int at = part.IndexOf(':');
                if (at <= 0 || at == part.Length - 1 || part.Length - at - 1 > Longest)
                    continue;
                string size = part.Substring(0, at);
                if (size is "S" or "M" or "L")
                    chosen[size] = Uri.UnescapeDataString(part.Substring(at + 1));
            }
            return chosen;
        }
    }
}
