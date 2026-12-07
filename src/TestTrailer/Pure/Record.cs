using System;
using System.Globalization;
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
            if (Array.FindIndex(Sizes.Presets, p => p.Name == parts[2]) < 0)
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

        public int SizeIndex => Math.Max(0, Array.FindIndex(Sizes.Presets, p => p.Name == Size));

        private static string F(float v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        private static bool TryF(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        private static string Escape(string s) => (s ?? "?").Replace("%", "%25").Replace(";", "%3B").Replace("\n", " ").Replace("\r", " ");

        private static string Unescape(string s) => s.Replace("%3B", ";").Replace("%25", "%");
    }
}
