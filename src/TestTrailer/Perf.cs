using System;
using System.Diagnostics;
using MelonLoader;
using UnityEngine;

namespace TestTrailer
{
    // Spec 37: players said the game slows with a trailer about. Every 10 s, with or without a trailer, one line: the
    // frames per second (average, and the 1 % low), the frame time's median, 95th percentile and worst, the mod's own cost
    // per frame (its Update and LateUpdate, its physics steps for every trailer) and per physics step, the trailers here
    // (hitched, parked, drawn copies), the game's mode (solo, host, guest) and the players. tools/log_check.py compares the
    // windows with a trailer against those without.
    internal static class PerfProbe
    {
        public const double Window = 10.0;
        private const int MaxFrames = 4096;

        private static readonly float[] Frames = new float[MaxFrames];
        private static int _frames;
        private static double _start = -1.0;
        private static long _updateTicks, _stepTicks;
        private static int _steps;
        private static bool _broken;

        public static void AddUpdate(long ticks) => _updateTicks += ticks;

        public static void AddStep(long ticks)
        {
            _stepTicks += ticks;
            _steps++;
        }

        // Once a frame, first thing in Update
        public static void Frame()
        {
            if (_broken)
                return;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (_start < 0.0)
                {
                    _start = now;
                    return;
                }
                if (_frames < MaxFrames)
                    Frames[_frames++] = Time.unscaledDeltaTime;
                if (now - _start < Window)
                    return;
                Say(now - _start);
                _start = now;
                _frames = 0;
                _updateTicks = _stepTicks = 0;
                _steps = 0;
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: perf: the frame-rate line stopped (said once): {e.Message}");
            }
        }

        private static void Say(double seconds)
        {
            if (_frames == 0)
                return;
            var sorted = new float[_frames];
            Array.Copy(Frames, sorted, _frames);
            Array.Sort(sorted);
            double sum = 0.0;
            foreach (float f in sorted)
                sum += f;
            float Pct(double q) => sorted[Math.Min(_frames - 1, (int)(q * _frames))] * 1000f;
            // the 1 % low: the frame rate of the slowest 1 % of frames
            int low = Math.Max(1, _frames / 100);
            double lowSum = 0.0;
            for (int i = _frames - low; i < _frames; i++)
                lowSum += sorted[i];
            double fps = _frames / sum, lowFps = low / Math.Max(1e-6, lowSum);
            double toMs = 1000.0 / Stopwatch.Frequency;
            double modFrame = (_updateTicks + _stepTicks) * toMs / _frames;
            double perStep = _steps > 0 ? _stepTicks * toMs / _steps : 0.0;
            var (hitched, parked, drawn) = TrailerHooks.Count();
            string mode = "?";
            int players = 0;
            try
            {
                var runner = Probe.Runner();
                if (runner != null)
                {
                    mode = runner.IsSinglePlayer ? "solo" : runner.IsServer ? "host" : runner.IsClient ? "guest" : "?";
                    var session = runner.SessionInfo;
                    players = session != null && session.IsValid ? session.PlayerCount : 1;
                }
                else
                    mode = "no session";
            }
            catch (Exception)
            {
                // the runner unread: the mode stays «?»
            }
            MelonLogger.Msg($"Test Trailer: perf: {seconds:0} s, {fps:0.0} fps (1 % low {lowFps:0.0}), frame {Pct(0.5):0.0} / {Pct(0.95):0.0} / {sorted[_frames - 1] * 1000f:0} ms (median / 95 % / worst); " +
                            $"the mod {modFrame:0.000} ms a frame ({_updateTicks * toMs / _frames:0.000} update, {_stepTicks * toMs / _frames:0.000} physics, {perStep:0.000} ms a step over {_steps} steps); " +
                            $"trailers {hitched + parked + drawn} (hitched {hitched}, parked {parked}, drawn copies {drawn}); {mode}, {players} player{(players == 1 ? "" : "s")}");
        }
    }
}
