namespace TestTrailer
{
    // Spec 57: T on a trailer hitched less than 1.5 s ago keeps it hitched. Pressing T again and again while backing up
    // to catch the coupling is how a player hitches; the press after the one that hitched it must not park it again.
    // 12 December 2026 (log 107, 12:32:26.7): a guest's T hitched a new M and its next T, 0.6 s later at the host,
    // parked it; the player saw the trailer come off "by itself". One way only: hitching is never held back.
    internal static class UnhitchGuard
    {
        public const double Seconds = 1.5;

        public static bool Holds(double now, double hitchedAt) => now - hitchedAt < Seconds;
    }
}
