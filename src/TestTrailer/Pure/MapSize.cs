using System;

namespace TestTrailer
{
    // Spec 40, from the owner's beta playtest of 6 December 2026 (Latest (89), a screenshot of the map): our icon kept
    // the game's icons' world scale at every zoom, but at the map icon prefab's own size (100×100) it stood about 2.5
    // times as big on the screen as the game's icons beside it (its round background about 76 px against their 30 in a
    // 1280-wide picture). Now ours is sized by the game's: the width on the screen of a game icon's round background (or,
    // with no background shown, of its picture) against ours, each in its icon's own units – so the factor does not
    // depend on the zoom, and the zoom keeps working as before.
    internal static class MapSize
    {
        public const float Least = 0.1f, Most = 3f;

        // The factor for our icon: their width over ours, each divided by its icon's world scale; 1 when unmeasured
        public static float Factor(float theirWidth, float theirScale, float ourWidth, float ourScale)
        {
            if (!(theirWidth > 0f) || !(ourWidth > 0f) || !(Math.Abs(theirScale) > 1e-6f) || !(Math.Abs(ourScale) > 1e-6f))
                return 1f;
            float f = theirWidth / Math.Abs(theirScale) / (ourWidth / Math.Abs(ourScale));
            return Math.Clamp(f, Least, Most);
        }
    }
}
