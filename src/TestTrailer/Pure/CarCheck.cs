using System;
using System.Collections.Generic;

namespace TestTrailer
{
    // Spec 45: what a trailer took from the car it was hitched to, and what of it looks odd – one log line a hitching
    // («car check: …»), so a drive round many cars is read from the log, not by eye alone.
    internal sealed class CarCheck
    {
        public float HitchHeight, Step;
        public bool TowBarIgnored, HasRear, TyreRead, Tracks, OwnSpare, HasSpares;
        public int CarWheels, Wheels, WheelsCopied, Spares, SparesCopied;
        public int Tail, Brake, Reverse;
        public float DrawnRadius;               // the copied wheel's tyre as drawn on the trailer, 0 unread
        public float WheelRadius;               // what the physics has
        public float CarMass, TrailerMass;
        public string Body, Shader;             // the car's renderer the colour and the dirt come from; null none
        public bool BodyIsCosmetic;

        public const string CarShader = "CarMainShader";
        // a drawn wheel within 15 % of the physics' radius: its tread's corners and flex inside that
        public const float RadiusOff = 0.15f;
        // the cars of the game and ours hitch at 0.45 to 1.13 m
        public const float Low = 0.40f, High = 1.20f;

        public List<string> Odd()
        {
            var odd = new List<string>();
            if (!HasRear)
                odd.Add("no winch rear point on the car: the hitch is a guess");
            if (TowBarIgnored)
                odd.Add("its tow bar is away from its place, not used");
            if (HitchHeight < Low || HitchHeight > High)
                odd.Add($"the hitch {HitchHeight:0.00} m over the ground, out of {Low:0.00} to {High:0.00}");
            if (CarWheels != 4)
                odd.Add($"{CarWheels} wheels read on the car, not 4");
            if (WheelsCopied < Wheels)
                odd.Add($"{WheelsCopied} of {Wheels} wheels are the car's own");
            if (DrawnRadius > 0f && Math.Abs(DrawnRadius - WheelRadius) > RadiusOff * WheelRadius)
                odd.Add($"the wheel drawn with radius {DrawnRadius:0.000} m over {WheelRadius:0.000} m of physics");
            if (HasSpares && SparesCopied < Spares)
                odd.Add($"{SparesCopied} of {Spares} spares are the car's own");
            else if (HasSpares && !OwnSpare)
                odd.Add("the spare is a road wheel (no spare of the car's found)");
            if (Body == null)
                odd.Add("no car body found: no colour or dirt of its own");
            else if (BodyIsCosmetic)
                odd.Add($"colour and dirt from a cosmetic, '{Body}'");
            else if (Shader == null || Shader.IndexOf(CarShader, StringComparison.Ordinal) < 0)
                odd.Add($"the body's shader '{Shader ?? "none"}' is not the car's");
            if (Tail == 0)
                odd.Add("no tail lamps read");
            if (Brake == 0)
                odd.Add("no brake lamps read");
            if (Reverse == 0)
                odd.Add("no reverse lamps read");
            if (!TyreRead)
                odd.Add("the car's tyre unread, its friction a default");
            if (!Tracks)
                odd.Add("no tracks in mud");
            if (TrailerMass > CarMass)
                odd.Add($"the trailer ({TrailerMass:0} kg) is heavier than the car ({CarMass:0} kg)");
            return odd;
        }
    }
}
