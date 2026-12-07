using System;

namespace TestTrailer
{
    // Spec 36: the winch's «pull-through» for a stuck trailer (the owner, 3 December 2026: on rocks a parked S could be
    // neither towed nor winched up – the rope gave it only its mass's share of the winch, 20 % or 6.4 kN behind a 2000 kg
    // car). While the rope is tense (the game's pull at least 1 kN) and the trailer barely moves (under 0.1 m/s) for 2 s,
    // the share rises over 2 s to the winch's whole force (32 kN at most); crawling (under 0.3 m/s) it stays; once the
    // trailer goes (0.3 m/s or more) or the rope slackens it falls back over 0.5 s. On level ground, rolling, it never
    // rises – no jerks there (0.0.26's 23 kN on 400 kg).
    internal sealed class WinchBoost
    {
        public const float TenseForce = 1000f, StuckSpeed = 0.1f, StuckFor = 2f, RampFor = 2f, MovingSpeed = 0.3f, DropFor = 0.5f;

        private float _stuck, _level;
        public float Level => _level;

        public float Step(float dt, float pull, float speed)
        {
            bool tense = pull >= TenseForce;
            if (tense && speed < StuckSpeed)
                _stuck += dt;
            else if (!tense || speed >= MovingSpeed)
                _stuck = 0f;
            if (_stuck >= StuckFor)
                _level = Math.Min(1f, _level + dt / RampFor);
            else if (!tense || speed >= MovingSpeed)
                _level = Math.Max(0f, _level - dt / DropFor);
            return _level;
        }

        public static float Share(float baseShare, float level) => baseShare + (1f - baseShare) * Math.Clamp(level, 0f, 1f);
    }
}
