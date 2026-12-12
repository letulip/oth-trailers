using System;
using System.Collections.Generic;
using Il2CppFusion;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // A guest's trailers (spec 13, 0.0.9): no physics here – every trailer the host lists drawn (Rig in its ghost mode),
    // hitched ones behind the car this game draws for that network id, parked ones at the host's pose, eased over 0.2 s.
    // This player's own prompts come from the host's list and the car drawn here: «T – hitch» near its parked trailer,
    // «Your trailer is parked x m away» far from it. While this player's own trailer is hitched, once a second: how often
    // this game's own car was corrected (below).
    internal static class Ghosts
    {
        private sealed class Ghost
        {
            public Rig Rig;
            public string Shape;
            public Coop.Listed Item;
        }

        private static readonly Dictionary<string, Ghost> Drawn = new();
        private static readonly HashSet<string> Told = new();
        private static int _version = -1, _hitched = -1, _parked = -1;
        private static double _nextHint, _nextRetry;
        // the parked line once per approach: again after more than 25 m away (or a new park)
        private static bool _reminderArmed = true;
        private static bool _hinted;

        // This player's own parked trailer as drawn here, or null
        internal static Rig Own => Coop.Me < 0 ? null : Drawn.Values.FirstOrDefault(g => g.Item?.Owner == Coop.Me)?.Rig;

#if TRAILER_TENT
        internal static IEnumerable<(Rig rig,int owner)> CampRigs()
        {
            foreach(var g in Drawn.Values)
                if(g.Item!=null && g.Rig!=null) yield return (g.Rig,g.Item.Owner);
        }
#endif
        public static Rig OwnParked
        {
            get
            {
                foreach (var ghost in Drawn.Values)
                    if (ghost.Item.Owner == Coop.Me && ghost.Item.Parked && ghost.Rig != null)
                        return ghost.Rig;
                return null;
            }
        }

        // Every parked trailer drawn here, for the map: its id, its drawn copy, its owner
        public static System.Collections.Generic.IEnumerable<(string id, Rig rig, int owner)> ParkedAll()
        {
            foreach (var (id, ghost) in Drawn)
                if (ghost.Rig != null && ghost.Item.Parked)
                    yield return (id, ghost.Rig, ghost.Item.Owner);
        }

        // Whether the host lists a trailer of this player's
        public static bool HasOwn => Coop.HostList.Exists(i => i.Owner == Coop.Me);

        public static void Tick()
        {
            double now = Time.unscaledTimeAsDouble;
            if (Coop.HostState != 1)
            {
                if (Drawn.Count > 0)
                    Clear("the host lists no trailers here");
                return;
            }
            if (Coop.ListVersion != _version || now >= _nextRetry)
            {
                _version = Coop.ListVersion;
                _nextRetry = now + 2.0;
                Follow();
            }
            Hint(now);
        }

        // The drawn copies made, rebuilt or taken away as the host's list says; a parked one's pose eased to
        private static void Follow()
        {
            var listed = new HashSet<string>();
            int hitched = 0, parked = 0;
            foreach (var item in Coop.HostList)
            {
                listed.Add(item.Id);
                // a parked copy wears this player's own car's wheels: built again when this player changes car
                string shape = $"{item.Size}|{item.Owner}|{(item.Parked ? $"parked|{Cars.Mine()?.NetId ?? 0u}" : item.Car.ToString())}";
                Drawn.TryGetValue(item.Id, out var ghost);
                if (ghost != null && (ghost.Shape != shape || ghost.Rig == null || ghost.Rig.Gone))
                {
                    Destroy(ghost, "the host's list changed it");
                    ghost = null;
                }
                if (ghost == null)
                {
                    ghost = Build(item, shape);
                    if (ghost == null)
                        continue;
                    Drawn[item.Id] = ghost;
                }
                ghost.Item = item;
                if (item.Parked)
                {
                    ghost.Rig.GhostPark(item.Base, Rig.Q(Quaternion.Euler(item.Pitch, item.Yaw, item.Roll)));
                    parked++;
                }
                else
                    hitched++;
            }
            foreach (var id in new List<string>(Drawn.Keys))
                if (!listed.Contains(id))
                {
                    Destroy(Drawn[id], "no longer in the host's list");
                    Drawn.Remove(id);
                }
            if (hitched != _hitched || parked != _parked)
            {
                _hitched = hitched;
                _parked = parked;
                MelonLogger.Msg($"Test Trailer: guest: drawing {hitched + parked} trailer{(hitched + parked == 1 ? "" : "s")} (hitched {hitched}, parked {parked}) of the host's {Coop.HostList.Count}");
            }
        }

        private static Ghost Build(Coop.Listed item, string shape)
        {
            // Behind its car as this game has it; a parked one built from any car here (the looks and the Z only)
            var car = item.Parked ? Cars.Mine() ?? Cars.OfPlayer(item.Owner) : Cars.OfNetwork(item.Car);
            if (car == null)
            {
                if (Told.Add(shape))
                    MelonLogger.Msg($"Test Trailer: guest: trailer {item.Id} ({item.Size}, player {item.Owner}) not drawn yet: " +
                                    (item.Parked ? "no car in this game to build its looks from" : $"its car (network id {item.Car}) is not in this game"));
                return null;
            }
            int size = Array.FindIndex(Look.Presets, p => p.Name == item.Size);
            var place = new Placement
            {
                Ghost = true,
                GhostHitched = !item.Parked,
                Base = item.Base,
                Rotation = Rig.Q(Quaternion.Euler(item.Pitch, item.Yaw, item.Roll)),
            };
            try
            {
                var rig = Rig.Create(car, Probe.Runner(), Look.Presets[Math.Max(0, size)], place, out string refusal, out _);
                if (rig == null)
                {
                    if (Told.Add(shape + refusal))
                        MelonLogger.Msg($"Test Trailer: guest: trailer {item.Id} not drawn: {refusal}");
                    return null;
                }
                // this player's own newly parked trailer: the host has just said the keys' line
                if (item.Owner == Coop.Me && item.Parked)
                    _reminderArmed = false;
                MelonLogger.Msg($"Test Trailer: guest: drawing player {item.Owner}'s trailer {item.Size} ({item.Id}) " +
                                (item.Parked ? $"parked at {Measure.F(item.Base)}" : $"behind '{car.Name}' (network id {item.Car})"));
                return new Ghost { Rig = rig, Shape = shape, Item = item };
            }
            catch (Exception e)
            {
                if (Told.Add(shape + "!"))
                    MelonLogger.Warning($"Test Trailer: guest: trailer {item.Id} not drawn: {e}");
                return null;
            }
        }

        private static void Destroy(Ghost ghost, string why)
        {
            try
            {
                ghost.Rig?.Destroy();
            }
            catch (Exception e)
            {
                Once.Warn("ghost destroy", $"a drawn copy not fully taken away: {e.Message}");
            }
            ghost.Rig = null;
        }

        public static void Clear(string why)
        {
            if (Drawn.Count == 0)
                return;
            foreach (var ghost in Drawn.Values)
                Destroy(ghost, why);
            Drawn.Clear();
            _hitched = _parked = -1;
            _version = -1;
            MelonLogger.Msg($"Test Trailer: guest: the drawn trailers taken away – {why}");
        }

        // Every drawn frame: each copy drawn; a copy that fails to draw goes (said once)
        public static void LateTick()
        {
            Coop.Listed ownHitched = null;
            foreach (var (id, ghost) in new List<KeyValuePair<string, Ghost>>(Drawn))
            {
                if (ghost.Rig == null)
                    continue;
                try
                {
                    ghost.Rig.DrawGhost();
                    ghost.Rig.Weather(Cars.OfPlayer(ghost.Item.Owner));
                    if (ghost.Item.Owner == Coop.Me && !ghost.Item.Parked)
                        ownHitched = ghost.Item;
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"Test Trailer: guest: drawing trailer {id} failed, taken away: {e}");
                    Destroy(ghost, "drawing it failed");
                    Drawn.Remove(id);
                }
            }
            // the count every frame on a guest, towing or not, so the trailer's share can be read against the baseline
            if (Coop.Seat == Seat.Guest)
                Corrections.Frame(ownHitched?.Size);
        }

        // T on a guest: far from its own parked trailer, said here; else told to the host (which checks with its copy)
        public static void PressT()
        {
            var own = OwnParked;
            var car = Cars.Mine();
            if (Coop.HostState == 1 && own != null && car != null)
            {
                float d = N3.Distance(Rig.N(car.Root.position), own.LastCoupling);
                if (d > 6f)
                {
                    string text = $"Your trailer is parked {d:0} m away (Ctrl+T removes it)";
                    MelonLogger.Msg($"Test Trailer: guest: {text} (from the host's list)");
                    Look.Say(text);
                    return;
                }
            }
            Coop.Press("T");
        }

        // «T – hitch» once this player's drawn car is in reach of its parked trailer's coupling (from the host's pose)
        private static void Hint(double now)
        {
            if (now < _nextHint)
                return;
            _nextHint = now + 0.2;
            var own = OwnParked;
            var car = Cars.Mine();
            float near = own != null && car != null ? N3.Distance(Rig.N(car.Root.position), own.LastCoupling) : float.MaxValue;
            if (near > 25f || own == null)
                _reminderArmed = true;
            if (near <= 15f && _reminderArmed && !_hinted)
            {
                _reminderArmed = false;
                MelonLogger.Msg($"Test Trailer: guest: {near:0.0} m from this player's parked trailer: «{Keeper.ParkedLine}»");
                Look.Say(Keeper.ParkedLine);
            }
            if (own == null || car == null || near > 8f || !own.Reach(car, out var reach))
            {
                _hinted = false;
                return;
            }
            float speed = car.Speed(out _);
            bool ready = reach.Across <= Keeper.HitchAcross && reach.Height <= own.HitchHeightLimit && Math.Abs(reach.Yaw) <= Keeper.HitchYaw &&
                         !float.IsNaN(speed) && speed < Keeper.HitchSpeed;
            if (ready && !_hinted)
            {
                _hinted = true;
                MelonLogger.Msg($"Test Trailer: guest: '{car.Name}''s hitch in reach of this player's parked trailer as drawn here: {reach.Across:0.00} m across, " +
                                $"{reach.Height:0.00} m in height – «{Mod.Key.Value} – hitch» (the host checks again on T)");
                Look.Say($"{Mod.Key.Value} – hitch");
            }
            else if (!ready && (reach.Across > 2f * Keeper.HitchAcross || reach.Height > 2f * own.HitchHeightLimit))
                _hinted = false;
        }
    }

    // How often this guest's own car is corrected, towing or not (the baseline). The host runs the car's physics with the
    // trailer's pull; this game predicts the car without it, and Fusion rolls it back to the host's snapshot and simulates
    // it again. Seen from the drawn frames with one or two new Fusion ticks (others are not judged): the car's rigid body
    // should stand where its velocity and its acceleration over the last ticks take it in those ticks (runner.Tick ×
    // DeltaTime); a frame where it stands more than 5 cm off that path counts as a correction. It measures the
    // corrections a player sees, not Fusion's own count. Logged each second while the car moves faster than 1 m/s.
    internal static class Corrections
    {
        private const float Off = 0.05f, Moving = 1f;
        private static Rigidbody _body;
        private static IntPtr _bodyPointer;
        private static N3 _pos, _vel, _acc;
        private static int _tick = int.MinValue, _count, _frames, _countAt;
        private static double _written = double.NegativeInfinity;
        private static bool _quiet;
        private static float _largest;
        private static double _next;
        private static bool _broken;
        private static string _towing = "-";

        public static void Frame(string towing)
        {
            if (_broken)
                return;
            try
            {
                var car = Cars.Mine();
                var runner = Probe.Runner();
                if (car == null || runner == null)
                    return;
                if (_body == null || car.Root.Pointer != _bodyPointer)
                {
                    _body = car.Root.GetComponent<Rigidbody>();
                    _bodyPointer = car.Root.Pointer;
                    _tick = int.MinValue;
                }
                if (_body == null)
                    return;
                if (towing != _towing)
                {
                    // towing began or ended: a fresh count
                    _towing = towing;
                    _count = _frames = 0;
                    _largest = 0f;
                }
                int tick = runner.Tick.Raw;
                if (tick == _tick)
                    return;
                float dt = runner.DeltaTime;
                var pos = Rig.N(_body.position);
                var vel = Rig.N(_body.linearVelocity);
                int ticks = _tick == int.MinValue ? 0 : tick - _tick;
                if (ticks >= 1 && ticks <= 2)
                {
                    float t = ticks * dt;
                    var expected = _pos + _vel * t + _acc * (0.5f * t * t);
                    float off = N3.Distance(pos, expected);
                    _frames++;
                    if (off > Off)
                    {
                        _count++;
                        _largest = Math.Max(_largest, off);
                    }
                }
                _acc = ticks >= 1 && ticks <= 10 ? (vel - _vel) / (ticks * dt) : N3.Zero;
                _tick = tick;
                _pos = pos;
                _vel = vel;
                double now = Time.unscaledTimeAsDouble;
                if (now < _next)
                    return;
                _next = now + 1.0;
                if (!(vel.Length() > Moving || towing != null))
                {
                    _count = _frames = 0;
                    _largest = 0f;
                    _written = double.NegativeInfinity;
                    return;
                }
                // spec 27: every 5 s moving, every 30 s standing, the counts over the time since the line before
                bool quiet = vel.Length() < TelemetryGate.StillSpeed && _count == _countAt;
                _countAt = _count;
                double covered = double.IsInfinity(_written) ? 1.0 : now - _written;
                bool write = TelemetryGate.Write(quiet, _quiet, covered);
                _quiet = quiet;
                if (!write)
                    return;
                _written = now;
                MelonLogger.Msg($"Test Trailer: guest: {(towing != null ? $"towing {towing} behind '{car.Name}'" : $"'{car.Name}'")} ({vel.Length() * 3.6f:0.0} km/h); " +
                                $"own car corrected {_count} times{(towing != null ? "" : " (not towing)")} in the last {covered:0} s in {_frames} frames with one or two new ticks " +
                                $"(its body more than {Off * 100f:0} cm off the path its velocity and acceleration gave; the largest {_largest:0.00} m)");
                _count = _frames = _countAt = 0;
                _largest = 0f;
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: guest: the corrections' count stopped ({e.GetType().Name}: {e.Message})");
            }
        }
    }
}
