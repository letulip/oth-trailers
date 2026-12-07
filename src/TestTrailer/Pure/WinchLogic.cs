using System;
using System.Collections.Generic;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // spec 23: another car's winch hooked to a towing car's rear pulls the trailer's rear instead. Unity-free so the tests
    // cover the decision and the attach point's restore (tests/TestTrailer.Tests); Winch.cs does the game's side.
    internal static class WinchRedirect
    {
        // How near the rope's end on the car must be to the moved Rear point
        public const float Within = 0.5f;

        // Whether a rope's pull (VehicleWinchSystem.ApplyAlongRope) goes to the trailer: only where the trailer has physics
        // (host or alone), only when the pulled body is the car that tows it, and only at its moved Rear point
        public static bool Redirects(bool hasPhysics, bool bodyIsTowingCar, N3 pB, N3 rearWorld, out float distance)
        {
            distance = N3.Distance(pB, rearWorld);
            return hasPhysics && bodyIsTowingCar && distance <= Within;
        }
    }

    // Where the towing car's Winch/WinchAttachPoints/Rear stands (0.0.22): at the trailer's tail only while hitched, the car's
    // own winch not in use (not attached, no point being chosen) and another car's winch is in reach – so the car's own
    // winch, which takes its rope's start from the car's points at the moment it attaches, never starts at the trailer's
    // tail (Latest of 29 November 11:13: the rope ran from the trailer's tail and dragged the pulled car into it)
    internal static class WinchModes
    {
        public enum Mode
        {
            AtBumper,
            AtTrailer,
        }

        public static Mode Decide(bool hitched, bool ownWinchInUse, bool otherWinchNear) =>
            hitched && !ownWinchInUse && otherWinchNear ? Mode.AtTrailer : Mode.AtBumper;

        public static string Why(bool hitched, bool ownWinchInUse, bool otherWinchNear) =>
            !hitched ? "not hitched" : ownWinchInUse ? "this car's own winch in use: its rope starts at the car's own rear"
                : !otherWinchNear ? "no other car's winch in reach" : "another car's winch in reach: its rope on the car's rear pulls the trailer";
    }

    // Every towing car's Rear point moved by a trailer here (0.0.22: one registry for all, not one per keeper – 0.0.21's
    // per-keeper poll never put it back): its original pose remembered once per car, who moved it (the rig's id), and put
    // back exactly by Back – called at every end of hitching (park, remove, rebuild, the car gone) and, as a net, by
    // Stale: any point whose mover is no longer hitched to that car.
    internal sealed class RearRegistry<TPose>
    {
        private readonly Dictionary<int, TPose> _originals = new();
        private readonly Dictionary<int, int> _movedBy = new();

        public int Count => _movedBy.Count;
        public bool IsMoved(int car) => _movedBy.ContainsKey(car);
        public bool MovedBy(int car, out int owner) => _movedBy.TryGetValue(car, out owner);
        public IEnumerable<int> MovedCars => _movedBy.Keys;

        // A hitched frame of `owner` on `car` with the point at the trailer: true the first time it is moved (say so)
        public bool Move(int car, int owner, Func<TPose> read)
        {
            if (!_originals.ContainsKey(car))
                _originals[car] = read();
            bool first = !_movedBy.ContainsKey(car);
            _movedBy[car] = owner;
            return first;
        }

        // The car's point back: its original pose, or false when it was not moved
        public bool Back(int car, out TPose original)
        {
            original = default;
            if (!_movedBy.Remove(car))
                return false;
            original = _originals[car];
            return true;
        }

        // A rig's own end of hitching: back only when that rig moved it (a rebuild's new rig may hold it already)
        public bool BackBy(int car, int owner, out TPose original)
        {
            original = default;
            return _movedBy.TryGetValue(car, out int by) && by == owner && Back(car, out original);
        }

        // Every car whose point's mover is no longer hitched to it (hitchedTo(owner, car) false)
        public List<int> Stale(Func<int, int, bool> hitchedTo)
        {
            var stale = new List<int>();
            foreach (var (car, owner) in _movedBy)
                if (!hitchedTo(owner, car))
                    stale.Add(car);
            return stale;
        }

        public bool Original(int car, out TPose pose) => _originals.TryGetValue(car, out pose);

        // A new world: the cars are gone; only points already put back are forgotten
        public void Clear()
        {
            var keep = new Dictionary<int, TPose>();
            foreach (var car in _movedBy.Keys)
                keep[car] = _originals[car];
            _originals.Clear();
            foreach (var (car, pose) in keep)
                _originals[car] = pose;
        }
    }

    // A place to put a trailer back on its wheels (0.0.22, spec 24): where it lay, then 0.5, 1, 1.5 and 2 m to its right,
    // left, back and front – the first where the ground answers from above under every wheel and nothing (bodies, cars,
    // static colliders) is in the way
    internal static class FreePlace
    {
        public static readonly float[] Steps = { 0.5f, 1f, 1.5f, 2f };

        public static List<N3> Tries(N3 right, N3 ahead)
        {
            var tries = new List<N3> { N3.Zero };
            foreach (float d in Steps)
            {
                tries.Add(right * d);
                tries.Add(-right * d);
                tries.Add(-ahead * d);
                tries.Add(ahead * d);
            }
            return tries;
        }

        // The first try that fits, or -1
        public static int First(IReadOnlyList<N3> tries, Func<N3, bool> fits)
        {
            for (int i = 0; i < tries.Count; i++)
                if (fits(tries[i]))
                    return i;
            return -1;
        }
    }

    // When a trailer's Parked.cfg line stays after the trailer ends (0.0.22): only when its world goes (a scene change, the
    // game closing) – it is built again there on loading. A trailer that ends in a whole world (its checks, a failure, no
    // free place to put it back, removed) takes its line with it: never a line for a trailer that is not there.
    internal static class KeptLine
    {
        public enum End
        {
            WorldGone,
            GameClosing,
            Failure,
            NoFreePlace,
            Removed,
        }

        public static bool Keeps(End end) => end == End.WorldGone || end == End.GameClosing;
    }
}

namespace TestTrailer
{
    // Spec 28: the trailer's own winch points (TrailerHooks) and how hard a rope on one pulls the trailer.
    internal static class WinchHookLogic
    {
        // The front point on the drawbar 0.4 m behind the coupling (clear of the car's hitch), the rear one 0.1 m inside
        // the body's back, both at the frame's line; a rope's end within 1 m of one is on it (a guest's drawn copy lags)
        public const float FrontBehindCoupling = 0.4f, RearInsideBack = 0.1f, Match = 1.0f;
        // The handbrake off while a rope pulled within the last half second
        public const double BrakeOffFor = 0.5;

        // The game's winch sees a static anchor and sizes its pull for the winching car alone (up to 32 kN). On the
        // trailer that force is scaled by the pulled mass over the winching car's (at most 1): the trailer then moves
        // as the car would under it, and the step stays as steady as the game's own. Hitched, the pulled mass is the
        // trailer with its towing car. The winching car's own trailer is never pulled by its own rope.
        // 0.0.27: the force on the trailer at most the winch's ceiling (maxTension, 32 kN) × the share
        public static float Capped(float wanted, float ceiling, float share) =>
            ceiling > 0f ? Math.Min(wanted, ceiling * share) : wanted;

        public static float Share(float pulledMass, float winchingCarMass) =>
            winchingCarMass <= 1f ? 1f : Math.Clamp(pulledMass / winchingCarMass, 0f, 1f);
    }
}
