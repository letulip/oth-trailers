namespace TestTrailer
{
    // Spec 35: a parked trailer that moves more than 50 m from one drawn frame to the next did not fall – a free fall
    // takes over 3 s for that – it was thrown by a physics fault (16:05:21 on 3 December 2026: 5183 m below in 55 ms, as a
    // winch hooked its drawbar). It is put back where it last stood settled instead of being taken away.
    internal static class JumpGuard
    {
        public const float Metres = 50f;

        public static bool Jumped(float metresSinceLastFrame) => metresSinceLastFrame > Metres;
    }
}
