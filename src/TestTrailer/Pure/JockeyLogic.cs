using System;

namespace TestTrailer
{
    // Spec 33 (the owner's run of 0.0.29, `Latest (78).log`): a jockey wheel armed with its clamp on a rock held a leg of
    // -0.04 m; winched off onto level ground the drawbar lay on it, the coupling 0.8–1.1 m under the car's ball. The leg is
    // at least 0.3 m (and at most 1.3 m) whenever it is set; after a rope, a put-back on the wheels, or a push it is set
    // again (spec 34 below; 0.0.30 levelled it to the horizon).
    //
    // Spec 34 (the owner's run of 0.0.30, `Latest (79).log`): level to the horizon was wrong on a slope – unhitched on 17°,
    // the S slid 1 m, its leg went 0.67 → 1.30 m and the coupling stood 0.43–0.84 m over the car's ball. The owner: the
    // drawbar at the ball's height. The leg is now set to its stance: the clamp as high over the ground under it as when
    // the trailer stands on its wheels with the coupling at the towing car's ball height (the layout's Ground) – the drawbar
    // along the ground, the coupling where a car on that ground has its ball. A push counts from 2 m, and not in the first
    // 5 s after unhitching by the key.
    internal static class JockeyLogic
    {
        public const float MinRest = 0.3f, MaxRest = 1.3f, MovedFar = 2f;
        public const double SettleAfterKey = 5.0;

        // The clamp's height over the ground at the stance: mountY and ground in the trailer's space (ground negative)
        public static float StanceRest(float mountY, float ground) => Math.Clamp(mountY - ground, MinRest, MaxRest);

        public static float ArmRest(float distance) => Math.Clamp(distance, MinRest, MaxRest);

    }
}
