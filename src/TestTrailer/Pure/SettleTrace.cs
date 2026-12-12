using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TestTrailer
{
    // Spec 41, from the owner's word of 9 December 2026: unhitched, the trailer sometimes slid in place and could not settle –
    // it shook, went one way, then the other. Logs 64 to 91 never showed it: a parked trailer said only how far it drifted in
    // a minute (net, so a shake back and forth reads as nothing) and when it woke.
    //
    // SettleTrace: for 60 s after the unhitch, and 30 s after every wake (or the player's mark, the probe key), every physics
    // step adds the body's velocity in the trailer's own axes and each contact's state; every 2 s one line says how it moved
    // in those 2 s – its path, its net move along and across, how many times it turned back along, across and in yaw, its
    // fastest, and which contacts slid in how many of their steps. A shake is many turns back with a long path and a short
    // net move; a slide is one direction and a long net move; the contacts say which of them let go.
    internal sealed class SettleTrace
    {
        public const double Window = 60.0, AfterWake = 30.0, Every = 2.0;
        // under these it counts as still: a turn back is counted only between moves faster than them
        public const float Deadband = 0.01f, YawDeadband = 0.5f;
        // a chunk with less path than this, no turn and nothing sliding is not said
        public const float Quiet = 0.0005f;

        private sealed class Contact
        {
            public int Steps, Grounded, Slid;
            // 0.0.42: its largest grip in the ground's plane (N), its stick point's largest offset (m), its largest load (N)
            public float Grip, Held, Load;
        }

        private double _until = double.NegativeInfinity, _startedAt, _chunkAt, _firstAsleep = -1.0;
        private string _why;
        private readonly Dictionary<string, Contact> _contacts = new();
        private readonly List<string> _order = new();
        private int _signAlong, _signAcross, _signYaw;
        private int _flipsAlong, _flipsAcross, _flipsYaw, _steps;
        private float _path, _fastest;
        // 0.0.42: the body's pitch and roll range in the chunk (°), its velocity at the window's start (m/s)
        private float _pitchLow, _pitchHigh, _rollLow, _rollHigh;
        private float _startAlong, _startAcross;
        private bool _startSaid = true;
        // the whole window's totals, for its last line
        private int _allFlips, _allSteps, _lines;
        private float _allPath, _allFastest;

        public bool Active(double now) => now < _until;
        public bool Started => _why != null;
        public double StartedAt => _startedAt;

        // A new window (unhitched), or a longer one (a wake, the mark): a window already open keeps its totals
        public void Start(double now, string why, double seconds, float along = 0f, float across = 0f)
        {
            if (!Active(now))
            {
                _startAlong = along;
                _startAcross = across;
                _startSaid = false;
                _startedAt = now;
                _chunkAt = now;
                _firstAsleep = -1.0;
                _allFlips = _allSteps = _lines = 0;
                _allPath = _allFastest = 0f;
                _signAlong = _signAcross = _signYaw = 0;
                ResetChunk();
                _why = why;
            }
            else
                _why = _why + ", then " + why;
            _until = Math.Max(_until, now + seconds);
        }

        // One physics step while awake: the body's velocity along (+ forward) and across (+ right), its yaw rate (°/s)
        public void Step(float dt, float along, float across, float yawRate, float pitch = 0f, float roll = 0f)
        {
            if (_steps == 0)
            {
                _pitchLow = _pitchHigh = pitch;
                _rollLow = _rollHigh = roll;
            }
            _pitchLow = Math.Min(_pitchLow, pitch);
            _pitchHigh = Math.Max(_pitchHigh, pitch);
            _rollLow = Math.Min(_rollLow, roll);
            _rollHigh = Math.Max(_rollHigh, roll);
            _steps++;
            float speed = (float)Math.Sqrt(along * along + across * across);
            _path += speed * dt;
            _fastest = Math.Max(_fastest, speed);
            _flipsAlong += Turn(ref _signAlong, along, Deadband);
            _flipsAcross += Turn(ref _signAcross, across, Deadband);
            _flipsYaw += Turn(ref _signYaw, yawRate, YawDeadband);
        }

        // A turn back: the sign of a move faster than the deadband against the last such move
        public static int Turn(ref int last, float value, float deadband)
        {
            if (Math.Abs(value) <= deadband)
                return 0;
            int sign = value > 0f ? 1 : -1;
            int turned = last != 0 && sign != last ? 1 : 0;
            last = sign;
            return turned;
        }

        // One contact in this step: a wheel, the jockey wheel, a stand
        public void Touch(string name, bool grounded, bool sliding, float grip = 0f, float held = 0f, float load = 0f)
        {
            if (!_contacts.TryGetValue(name, out var c))
            {
                c = new Contact();
                _contacts[name] = c;
                _order.Add(name);
            }
            c.Steps++;
            if (grounded)
                c.Grounded++;
            if (sliding)
                c.Slid++;
            c.Grip = Math.Max(c.Grip, grip);
            c.Held = Math.Max(c.Held, held);
            c.Load = Math.Max(c.Load, load);
        }

        public void Asleep(double now)
        {
            if (_firstAsleep < 0.0 && Active(now))
                _firstAsleep = now - _startedAt;
        }

        // Every frame: null when no line is due; else the 2 s line (empty when nothing moved: the caller starts its next chunk
        // either way), and the window's last line once it ended.
        // net: its move since the chunk began in its own axes (m), turned: its yaw since then (°), state: asleep/awake/held
        public string Line(double now, float netAlong, float netAcross, float turned, string state, bool marked = false, string prefix = "Test Trailer: settling: ")
        {
            if (_why == null)
                return null;
            bool ended = !Active(now);
            if (!marked && !ended && now - _chunkAt < Every)
                return null;
            string line = string.Empty;
            bool moved = _path >= Quiet || _flipsAlong + _flipsAcross + _flipsYaw > 0 || AnySlid();
            if (marked || moved)
            {
                line = prefix + (marked ? "the player's mark: " : "") + Chunk(now, netAlong, netAcross, turned, state);
                _lines++;
            }
            _allFlips += _flipsAlong + _flipsAcross + _flipsYaw;
            _allSteps += _steps;
            _allPath += _path;
            _allFastest = Math.Max(_allFastest, _fastest);
            ResetChunk();
            _chunkAt = now;
            if (ended)
            {
                string end = prefix + $"done after {F(now - _startedAt, "0")} s ({_why}): path {Cm(_allPath)} cm over {_allSteps} awake steps, " +
                             $"{_allFlips} turns back, fastest {Cm(_allFastest)} cm/s, " +
                             (_firstAsleep >= 0.0 ? $"first asleep at +{F(_firstAsleep, "0.0")} s" : $"not asleep in the window (now {state})") +
                             $", {_lines} line{(_lines == 1 ? "" : "s")} of movement";
                _why = null;
                line = line.Length == 0 ? end : line + "\n" + end;
            }
            return line;
        }

        private string Chunk(double now, float netAlong, float netAcross, float turned, string state)
        {
            var sb = new StringBuilder();
            sb.Append($"+{F(now - _startedAt, "0.0")} s ({_why}), the last {F(now - _chunkAt, "0.0")} s: ");
            if (!_startSaid)
            {
                _startSaid = true;
                sb.Append($"at the start {Cm(Math.Abs(_startAlong))} cm/s {(_startAlong >= 0f ? "forward" : "back")} and {Cm(Math.Abs(_startAcross))} cm/s {(_startAcross >= 0f ? "right" : "left")}; ");
            }
            sb.Append($"path {Cm(_path)} cm, net {Cm(Math.Abs(netAlong))} cm {(netAlong >= 0f ? "forward" : "back")} and {Cm(Math.Abs(netAcross))} cm {(netAcross >= 0f ? "right" : "left")}, ");
            sb.Append($"turned {F(turned, "+0.0;-0.0")}°; turns back {_flipsAlong} along, {_flipsAcross} across, {_flipsYaw} in yaw; ");
            sb.Append($"fastest {Cm(_fastest)} cm/s over {_steps} awake steps; ");
            if (_steps > 0)
                sb.Append($"pitch {F(_pitchLow, "+0.0;-0.0")}…{F(_pitchHigh, "+0.0;-0.0")}°, roll {F(_rollLow, "+0.0;-0.0")}…{F(_rollHigh, "+0.0;-0.0")}°; ");
            sb.Append("slid (of the steps on the ground; the largest grip, stick point's offset, load): ");
            var parts = new List<string>();
            foreach (var name in _order)
            {
                var c = _contacts[name];
                if (c.Steps == 0)
                    continue;
                parts.Add(c.Grounded == 0 ? $"{name} off the ground"
                                          : $"{name} {c.Slid}/{c.Grounded} ({F(c.Grip / 1000f, "0.00")} kN, {Cm(c.Held)} cm, {F(c.Load / 1000f, "0.00")} kN)");
            }
            sb.Append(parts.Count == 0 ? "no contact stepped" : string.Join(", ", parts));
            sb.Append($"; {state}");
            return sb.ToString();
        }

        private bool AnySlid()
        {
            foreach (var c in _contacts.Values)
                if (c.Slid > 0)
                    return true;
            return false;
        }

        private void ResetChunk()
        {
            _flipsAlong = _flipsAcross = _flipsYaw = _steps = 0;
            _path = _fastest = 0f;
            foreach (var c in _contacts.Values)
            {
                c.Steps = c.Grounded = c.Slid = 0;
                c.Grip = c.Held = c.Load = 0f;
            }
        }

        private static string Cm(float metres) => F(metres * 100f, "0.0");
        private static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
    }

    // Spec 42, from the owner's Latest (93) of 9 December 2026: unhitched, the S trailer lurched 20–35 cm at up to 0.8 m/s and
    // rocked 2–3 times, 10–20 cm to the sides, asleep only after 8–9 s – nothing slid. For its first 3 s parked, while slower
    // than 1.5 m/s and with no rope on it, a drag against its motion and its turning: 4 per second at the unhitch, fading to
    // none at 3 s (a body left to it keeps under 4 % of a speed after the first second), so a rocking dies out and a real roll or fall
    // is not held once the 3 s are over.
    internal static class Calm
    {
        public const float Seconds = 3f, Strength = 4f, Below = 1.5f;

        // the drag per second now: 0 past the 3 s, at 1.5 m/s or faster, or before the park
        public static float Rate(double secondsParked, float speed)
        {
            if (secondsParked < 0.0 || secondsParked >= Seconds || speed >= Below)
                return 0f;
            return Strength * (1f - (float)secondsParked / Seconds);
        }
    }
}
