using System;

namespace TestTrailer
{
    // Spec 26 and 27: the telemetry line (and a guest's line about its own car) every 5 s while anything moves, every 30 s
    // while it stands still (car and trailer under 0.5 m/s, no wheel in the air, none at its bump stop, the roll stop idle
    // in that second). 0.0.22's log was 4.8 MB, 4.2 of it this line every second; 0.0.23's 2.8 MB in 43 minutes, 2.1 of it
    // this line every second while driving. A change between moving and standing is written at once; the first still
    // line says the next come every 30 s. Each line's counts and largest values cover the time since the line before.
    internal static class TelemetryGate
    {
        public const float StillSpeed = 0.5f;
        public const double MovingEvery = 5.0, StillEvery = 30.0;

        public static bool Quiet(float carSpeed, float trailerSpeed, int airSteps, int stopSteps, int rollStopSteps) =>
            carSpeed < StillSpeed && trailerSpeed < StillSpeed && airSteps == 0 && stopSteps == 0 && rollStopSteps == 0;

        public static bool Write(bool quiet, bool wasQuiet, double sinceWritten) =>
            quiet != wasQuiet || sinceWritten >= (quiet ? StillEvery : MovingEvery) - 1e-6;
    }
}
