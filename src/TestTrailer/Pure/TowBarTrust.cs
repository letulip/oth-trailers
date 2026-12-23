using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // Spec 45: whether a fitted tow bar is where the car wears it. On all 21 cars of the game the tow ball is within 0.5 m
    // of the winch's rear attach point; one further off has been moved by a mod that moves cosmetics, and the trailer
    // would hang on it in the bed or on the roof – then the winch's rear point is the hitch, as with no tow bar.
    internal static class TowBarTrust
    {
        public const float Reach = 0.7f;

        // rear: the winch's rear attach point in car space; ball: the tow ball there, its x the bar's own middle
        public static bool Ok(N3 rear, N3 ball) => N3.Distance(rear, ball) <= Reach;
    }
}
