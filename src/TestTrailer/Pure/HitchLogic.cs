using System;

namespace TestTrailer
{
    // Spec 31: hitching a parked trailer whose coupling stands above or below the car's ball (the owner, 1 December 2026:
    // on a rise it would not hitch at 0.41–0.49 m in height with the hitch 7–9 cm across). The coupling goes to the ball
    // as the trailer turns about its axle(s): the height it may take is what the drawbar's pitch allows – the axle's
    // distance from the coupling × tan 12° (S 0.60 m, M 0.76, L 0.91) – at least the old 0.25 m. Across it stays 0.2 m.
    // The gap closes over 0.5 s for every 0.25 m of it, at least 0.5 s (0.0.27: always 0.5 s).
    internal static class HitchLogic
    {
        public const float PitchDegrees = 12f, MinHeight = 0.25f, CloseFor = 0.5f, ClosePer = 0.25f;

        public static float HeightLimit(float axleFromCoupling) =>
            Math.Max(MinHeight, Math.Abs(axleFromCoupling) * (float)Math.Tan(PitchDegrees * Math.PI / 180.0));

        public static float CloseSeconds(float gap) => Math.Max(CloseFor, CloseFor * gap / ClosePer);
    }
}
