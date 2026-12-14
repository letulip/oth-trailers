using System;
using System.Globalization;
using System.Numerics;

namespace TestTrailer
{
    // Spec 54: how far across the car's ball may stand from a parked trailer's coupling for T to hitch it. 0.3 m by
    // default (0.0.54 had 0.2 fixed; the friends found it too tight, 13 December 2026); each player's own in [TestTrailer] HitchReach, kept between 0.1 and 1 m. In co-op the host hitches, so a
    // guest tells its own as reach=<metres>; a guest of an older version is taken at the default.
    internal static class HitchReach
    {
        public const float Default = 0.3f, Min = 0.1f, Max = 1f;

        public static float Clamp(float metres) =>
            float.IsNaN(metres) || float.IsInfinity(metres) ? Default : Math.Clamp(metres, Min, Max);

        public static string Write(float metres) => Clamp(metres).ToString("0.00", CultureInfo.InvariantCulture);

        public static float Read(string text) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float metres) ? Clamp(metres) : Default;
    }

    // Spec 54: when a hitched trailer comes off because the car or the trailer turned over. 0.0.54 took any 60° off
    // upright, so a car nosing 61° down over a crest, or up a bank with the trailer hanging below it, let the trailer go
    // (the owner's playtest of 12 December 2026, Latest (107).log: 10 of 17 detaches «the car turned over», on its wheels).
    // Now only on its side or its roof: its right axis more than 60° off level, or upside down: past 150°, or past 100° leaning 45° or more to a side (spec 59: it was any
    // 100°, and a car hanging on its winch backwards down a cliff, a little past vertical, let the trailer go – Latest (109).log,
    // 07:23:43). Pitch alone, however steep, keeps it on the ball; the hitch's overload and the coupling's 2 m drop still
    // let it go.
    internal static class TurnOver
    {
        public const float SideDegrees = 60f, RoofDegrees = 150f, SteepDegrees = 100f, RolledDegrees = 45f, FoldDegrees = 60f;

        // its right axis off level: 0 standing or pitched, 90 on its side
        public static float Roll(Quaternion rotation)
        {
            var right = Vector3.Transform(Vector3.UnitX, rotation);
            return (float)(Math.Asin(Math.Clamp(Math.Abs(right.Y), 0f, 1f)) * 180.0 / Math.PI);
        }

        // its up axis off the world's up: 0 standing, 180 on its roof
        public static float Tilt(Quaternion rotation)
        {
            var up = Vector3.Transform(Vector3.UnitY, rotation);
            return (float)(Math.Acos(Math.Clamp(up.Y, -1f, 1f)) * 180.0 / Math.PI);
        }

        // Spec 59: the jackknife's turn, in the car's own frame: the trailer's forward seen from the car, its angle round the
        // car's up. Judged only while the trailer lies within 60° of the car's floor; folded further up or down (a car nosing
        // past vertical off a cliff with the trailer still on top) it is a fold in pitch, not a jackknife – false, yaw 0.
        // 0.0.55 before took both forwards flattened onto the world's ground: past vertical the car's flipped, and 120° came
        // out with the trailer straight behind it (Latest (109).log, 07:19:16).
        public static bool Yaw(Quaternion car, Quaternion trailer, out float yaw)
        {
            yaw = 0f;
            var seen = Vector3.Transform(Vector3.Transform(Vector3.UnitZ, trailer), Quaternion.Inverse(car));
            float pitch = (float)(Math.Asin(Math.Clamp(seen.Y, -1f, 1f)) * 180.0 / Math.PI);
            if (Math.Abs(pitch) > FoldDegrees)
                return false;
            yaw = Math.Abs((float)(Math.Atan2(seen.X, seen.Z) * 180.0 / Math.PI));
            return true;
        }

        public static bool Over(Quaternion rotation, out string how)
        {
            float roll = Roll(rotation), tilt = Tilt(rotation);
            how = tilt > SteepDegrees ? $"{tilt:0}° off upright, on its roof" : $"on its side, {roll:0}° rolled";
            // past 100° and leaning 45° or more to a side (rolled onto the roof) – pitch alone past vertical is a car hanging
            // on its winch or nosing off a cliff (spec 59)
            return roll > SideDegrees || tilt > RoofDegrees || (tilt > SteepDegrees && roll >= RolledDegrees);
        }
    }
}
