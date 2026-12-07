using System;

namespace TestTrailer
{
    // One of the car's lamp groups as a level (0.0.20, spec 13; Latest (69): the car's reverse light read 0.28 for 0.3 s,
    // then nothing, so the trailer's reverse lamp never lit), Unity-free so the tests cover it (tests/TestTrailer.Tests).
    // Its source, the first that reads: the group's first light (its intensity over the configured one, while it is on);
    // the car shader's value in the LightsController's block; the car shader's value in the car's PropertyBlockSetter;
    // the LightsController's on flag; the car's gear (the reverse lamp only); else 0. A level is held 0.3 s against
    // flicker: it rises at once and falls only after 0.3 s with nothing higher.
    internal sealed class LampLevel
    {
        public const double Hold = 0.3;

        public const string FromLight = "its first light's intensity over the configured one",
            FromBlock = "the car shader's value (the LightsController's block)",
            FromSetter = "the car shader's value (the car's PropertyBlockSetter)",
            FromFlag = "the LightsController's on flag",
            FromGear = "the car's gear",
            FromNothing = "nothing readable: 0";

        public float Level { get; private set; }
        public string Source { get; private set; }
        private double _since = double.NegativeInfinity;

        // light, block, setter: below 0 when unread (the light: also when off); flag, gear: null when unread
        public static (float level, string source) Pick(float light, float block, float setter, bool? flag, bool? gear)
        {
            if (light >= 0f)
                return (light, FromLight);
            if (block >= 0f)
                return (block, FromBlock);
            if (setter >= 0f)
                return (setter, FromSetter);
            if (flag.HasValue)
                return (flag.Value ? 1f : 0f, FromFlag);
            if (gear.HasValue)
                return (gear.Value ? 1f : 0f, FromGear);
            return (0f, FromNothing);
        }

        // A frame's reading at `now` (s); true when the level's source changed (said in the log)
        public bool Step(float raw, string source, double now)
        {
            raw = Math.Clamp(raw, 0f, 2f);
            if (raw >= Level || now - _since >= Hold)
            {
                if (raw >= Level)
                    _since = now;
                Level = raw;
                if (source != Source)
                {
                    Source = source;
                    return true;
                }
            }
            return false;
        }
    }
}
