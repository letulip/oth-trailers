namespace TestTrailer
{
    // What the weather does to a parked trailer (0.0.50): its snow and rain go towards its owner's car's, a little at a
    // time (the car may come back from where it snowed harder), and its wet only dries – a car in a ford near it does not
    // wet it. Dust, mud, sand and damage are not the weather's: they stay as they were at the unhitching.
    internal static class Weathering
    {
        // Looked at this often, and at most this much of the whole each time: from clean to white in some 20 s at the
        // fastest; the game's own takes longer, so beside its car the trailer keeps up with it
        public const double Every = 0.5;
        public const float Step = 0.025f;
        // the car no further than this: the same weather over both
        public const float Near = 100f;

        public static float Fallen(float has, float car) => has + Clamp(car - has, -Step, Step);

        public static float Wet(float has, float car) => car < has ? Fallen(has, car) : has;

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
