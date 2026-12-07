using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace TestTrailer
{
    // Spec 39, from the owner's beta log of 6 December 2026 (Latest (87)): the first trailer of the run froze the game for
    // 8.5 s on the December 2026 beta (on the game before it the first build took 0.25–0.4 s), every step of the build many
    // times slower; the second, right after it, took 0.05 s.
    //
    // FirstStep: the physics step must call the wheels within 1.5 s – counted from the END of the build, and only after 30
    // frames: 0.0.36 counted from its start, so the 8.5 s build itself took the trailer off at once («Fusion's physics step
    // never called the wheels in 1.5 s», 05:17:02).
    internal static class FirstStep
    {
        public const double Seconds = 1.5;
        public const int Frames = 30;

        public static bool Silent(int steps, double secondsSinceBuilt, int framesSinceBuilt) =>
            steps == 0 && secondsSinceBuilt > Seconds && framesSinceBuilt >= Frames;
    }

    // BuildClock: the milliseconds of each step of a build, said in one line for the first build of the run and for any
    // build of 250 ms or more, the slowest steps first – to find what the beta makes slow before moving it out of play.
    internal sealed class BuildClock
    {
        public const double TellFrom = 250.0, ShowFrom = 5.0;

        private readonly Stopwatch _watch = new();
        private readonly List<(string Name, double Ms)> _laps = new();
        private long _last;

        public bool Running => _watch.IsRunning;
        public double TotalMs => _watch.Elapsed.TotalMilliseconds;

        public void Start()
        {
            _laps.Clear();
            _last = 0;
            _watch.Restart();
        }

        // The time since the last lap, under this name (a name met again adds to its own)
        public void Lap(string name)
        {
            if (!_watch.IsRunning)
                return;
            long now = _watch.ElapsedTicks;
            Add(name, (now - _last) * 1000.0 / Stopwatch.Frequency);
            _last = now;
        }

        public void Add(string name, double ms)
        {
            int i = _laps.FindIndex(l => l.Name == name);
            if (i >= 0)
                _laps[i] = (name, _laps[i].Ms + ms);
            else
                _laps.Add((name, ms));
        }

        public void Stop() => _watch.Stop();

        public static bool Tell(double totalMs, bool first) => first || totalMs >= TellFrom;

        // «8512 ms: tracks 2731, model 2400, …; 9 steps under 5 ms, 12 ms in all»
        public string Report(double totalMs)
        {
            var shown = _laps.Where(l => l.Ms >= ShowFrom).OrderByDescending(l => l.Ms).ToList();
            var small = _laps.Where(l => l.Ms < ShowFrom).ToList();
            double unnamed = totalMs - _laps.Sum(l => l.Ms);
            string text = $"{totalMs:0} ms: " + (shown.Count > 0 ? string.Join(", ", shown.Select(l => $"{l.Name} {l.Ms:0}")) : "no step of 5 ms or more");
            if (small.Count > 0)
                text += $"; {small.Count} step{(small.Count == 1 ? "" : "s")} under {ShowFrom:0} ms, {small.Sum(l => l.Ms):0} ms in all";
            if (unnamed >= ShowFrom)
                text += $"; {unnamed:0} ms outside the named steps";
            return text;
        }
    }
}
