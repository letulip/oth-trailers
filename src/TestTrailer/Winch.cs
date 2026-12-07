using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // spec 23 and 24: the towing car's Winch/WinchAttachPoints/Rear at the trailer's tail while hitched – only while the car's
    // own winch is not in use and another car's winch is in reach (WinchModes) – and put back exactly at every end of
    // hitching: Rig.Park and Rig.Destroy call Back directly, and Sweep (every Update and LateUpdate) puts back any point
    // whose mover is no longer hitched to that car. One registry for every trailer (Pure/WinchLogic.cs: RearRegistry).
    internal static class WinchRear
    {
        private sealed class Moved
        {
            public Rig Rig;
            public Transform Rear;
            public string Car;
            public int BodyId;
        }

        private static readonly RearRegistry<(Vector3 position, Quaternion rotation)> Registry = new();
        private static readonly Dictionary<int, Moved> ByCar = new();
        private static readonly HashSet<int> NoRearTold = new();
        private static readonly Dictionary<int, WinchModes.Mode> ModeTold = new();
        private static readonly Dictionary<int, VehicleWinchSystem> Winches = new();
        private static readonly Dictionary<int, (double at, bool own, bool other)> Uses = new();

        // The moved points now, by the towing car body's instance id (WinchPatch looks the rope's pulled body up here)
        public sealed class Entry
        {
            public Rig Rig;
            public Transform Rear;
            public N3 RearWorld;
            public Vector3 OriginalLocal;
            public string Car;
        }

        public static readonly Dictionary<int, Entry> Active = new();
        // Every towing car's body (by instance id) and its rig, whatever the point's mode (the own-winch probe)
        public static readonly Dictionary<int, Rig> Towing = new();
        // The moved Rear transforms' original local positions: Measure.HitchOf reads the car's own point, never the moved one
        private static readonly Dictionary<int, Vector3> OriginalByRear = new();

        public static bool OriginalOf(Transform rear, out Vector3 local)
        {
            local = default;
            try
            {
                return rear != null && OriginalByRear.Count > 0 && OriginalByRear.TryGetValue(rear.GetInstanceID(), out local);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // A car's winch, found once
        public static VehicleWinchSystem WinchOf(Car car)
        {
            int id = car.Id.instance;
            if (Winches.TryGetValue(id, out var winch))
                return winch;
            try
            {
                winch = car.Root.GetComponentInChildren<VehicleWinchSystem>(true);
            }
            catch (Exception)
            {
                winch = null;
            }
            Winches[id] = winch;
            return winch;
        }

        // Whether the towing car's own winch is in use (attached, or a point being chosen) and whether another car's winch
        // could reach it – read at most 4 times a second
        private static (bool own, bool other) Use(Car car)
        {
            double now = Time.unscaledTimeAsDouble;
            int id = car.Id.instance;
            if (Uses.TryGetValue(id, out var use) && now - use.at < 0.25)
                return (use.own, use.other);
            bool own = false, other = false;
            try
            {
                var winch = WinchOf(car);
                own = winch != null && (winch.WinchState != VehicleWinchSystem.WinchStates.Disabled ||
                                        winch.ManualPointSelectionState != VehicleWinchSystem.WinchManualPointSelectionStates.None);
            }
            catch (Exception)
            {
                own = false;
            }
            var at = car.Root.position;
            foreach (var c in Cars.Every)
            {
                if (!c.Alive || c.Id.instance == id)
                    continue;
                try
                {
                    var winch = WinchOf(c);
                    if (winch != null && Vector3.Distance(c.Root.position, at) <= winch.MaxWinchRange + 5f)
                    {
                        other = true;
                        break;
                    }
                }
                catch (Exception)
                {
                    // a car on its way out
                }
            }
            Uses[id] = (now, own, other);
            return (own, other);
        }

        // Every drawn frame of a hitched trailer (Keeper.LateTick)
        public static void Hold(Rig rig, string tag)
        {
            if (rig == null || !rig.Hitched)
                return;
            var car = rig.Car;
            // 0.0.24: the car destroyed under a hitched trailer (a scene change) – its Park puts the point back
            if (car == null || !car.Alive || rig.CarBody == null)
                return;
            int carId = rig.CarId;
            try
            {
                if (rig.CarBody != null)
                    Towing[rig.CarBody.GetInstanceID()] = rig;
            }
            catch (Exception)
            {
                // the car on its way out
            }
            var (own, other) = Use(car);
            var mode = WinchModes.Decide(true, own, other);
            if (!ModeTold.TryGetValue(carId, out var told) || told != mode)
            {
                ModeTold[carId] = mode;
                MelonLogger.Msg($"Test Trailer: {tag}winch: '{car.Name}''s rear point {(mode == WinchModes.Mode.AtTrailer ? "at the trailer's tail" : "at the car's own rear")} – {WinchModes.Why(true, own, other)}");
            }
            if (mode == WinchModes.Mode.AtBumper || !rig.RearInCar(out var local))
            {
                Back(carId, tag, mode == WinchModes.Mode.AtBumper ? WinchModes.Why(true, own, other) : "not hitched");
                return;
            }
            var root = car.Root;
            var rear = root.Find(Measure.RearPath);
            if (rear == null)
            {
                if (NoRearTold.Add(carId))
                    MelonLogger.Msg($"Test Trailer: {tag}winch: '{car.Name}' has no {Measure.RearPath}: a winch on it pulls the car, as in the game");
                return;
            }
            var body = rig.CarBody;
            bool first = Registry.Move(carId, rig.Id, () => (rear.localPosition, rear.localRotation));
            Registry.Original(carId, out var original);
            rear.position = body.transform.TransformPoint(Rig.U(local));
            int bodyId = body.GetInstanceID();
            ByCar[carId] = new Moved { Rig = rig, Rear = rear, Car = car.Name, BodyId = bodyId };
            OriginalByRear[rear.GetInstanceID()] = original.position;
            if (!Active.TryGetValue(bodyId, out var entry))
                Active[bodyId] = entry = new Entry();
            entry.Rig = rig;
            entry.Rear = rear;
            entry.RearWorld = Rig.N(rear.position);
            entry.OriginalLocal = original.position;
            entry.Car = car.Name;
            if (first)
                MelonLogger.Msg($"Test Trailer: {tag}winch: '{car.Name}''s {Measure.RearPath} moved to the trailer's rear (local {Measure.F(Rig.N(original.position))} → " +
                                $"{Measure.F(Rig.N(rear.localPosition))}, {Rig.WinchRearOut:0.00} m behind its body at the frame's height): a winch hooked to the car's rear pulls the trailer");
        }

        // A rig's end of hitching (Rig.Park, Rig.Destroy): its car's point back now
        public static void Back(Rig rig, string why)
        {
            if (rig != null && Registry.BackBy(rig.CarId, rig.Id, out var pose))
                Restore(rig.CarId, pose, "", why);
        }

        private static void Back(int carId, string tag, string why)
        {
            if (Registry.Back(carId, out var pose))
                Restore(carId, pose, tag, why);
        }

        private static void Restore(int carId, (Vector3 position, Quaternion rotation) pose, string tag, string why)
        {
            ByCar.TryGetValue(carId, out var moved);
            ByCar.Remove(carId);
            bool back = false;
            string name = moved?.Car ?? "the car";
            try
            {
                if (moved != null)
                    Active.Remove(moved.BodyId);
                if (moved?.Rear != null)
                {
                    OriginalByRear.Remove(moved.Rear.GetInstanceID());
                    moved.Rear.localPosition = pose.position;
                    moved.Rear.localRotation = pose.rotation;
                    back = true;
                }
            }
            catch (Exception)
            {
                // the car went with its world
            }
            MelonLogger.Msg(back
                ? $"Test Trailer: {tag}winch: '{name}''s {Measure.RearPath} back at {Measure.F(Rig.N(pose.position))} – {why}"
                : $"Test Trailer: {tag}winch: '{name}' gone with its point – {why}");
        }

        // Every Update and LateUpdate: any point whose mover is no longer hitched to that car goes back (a net under Back)
        public static void Sweep()
        {
            if (Towing.Count > 0)
            {
                var gone = new List<int>();
                foreach (var (body, rig) in Towing)
                    if (!rig.Hitched || rig.Gone)
                        gone.Add(body);
                foreach (int body in gone)
                    Towing.Remove(body);
            }
            if (Registry.Count == 0)
                return;
            foreach (int car in Registry.Stale((owner, c) => ByCar.TryGetValue(c, out var m) && m.Rig != null && m.Rig.Id == owner && m.Rig.Hitched && !m.Rig.Gone))
                Back(car, "", "by the sweep: its trailer is no longer hitched to it");
        }

        public static void BackAll(string why)
        {
            foreach (int car in new List<int>(Registry.MovedCars))
                Back(car, "", why);
        }

        // A new world: every point back (or gone with its car), then the cars forgotten
        public static void SceneChanged(string why)
        {
            BackAll(why);
            Registry.Clear();
            OriginalByRear.Clear();
            Active.Clear();
            Towing.Clear();
            ByCar.Clear();
            Winches.Clear();
            Uses.Clear();
            ModeTold.Clear();
        }
    }

    // The game's rope force (VehicleWinchSystem.ApplyAlongRope(towardsB, pA, pB, bodyB, bIsDynamic, mode), private, called
    // from its FixedUpdateNetwork on the winch's state authority): when bodyB is a car towing a trailer here and pB is
    // within 0.5 m of its moved Rear point, the call goes on with bodyB the trailer's body (bIsDynamic true) – the game's
    // own rope force, computed from the trailer's motion at pB, on the trailer, its reaction on the winching car as before.
    // Host or alone only (where the trailer has physics). Once a second while any rope pulls on a towing car: the args.
    internal static class WinchPatch
    {
        private static int _calls, _pulls;
        private static double _next, _physicsAt = -1.0;
        private static bool _physics;
        private static readonly HashSet<IntPtr> OwnTold = new();

        public static void Apply(HarmonyLib.Harmony harmony)
        {
            try
            {
                var method = AccessTools.Method(typeof(VehicleWinchSystem), "ApplyAlongRope");
                if (method == null)
                {
                    MelonLogger.Msg("Test Trailer: winch: VehicleWinchSystem.ApplyAlongRope not found: a rope on the trailer's points holds the winching car only");
                    return;
                }
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(WinchPatch), nameof(Prefix)));
                // spec 35: the rope-end body kept apart from every trailer the moment it is put at a static point
                var prepare = AccessTools.Method(typeof(VehicleWinchSystem), "PrepareAttachToStaticAnchorPoint");
                if (prepare != null)
                {
                    harmony.Patch(prepare, postfix: new HarmonyMethod(typeof(WinchPatch), nameof(Prepared)));
                    MelonLogger.Msg("Test Trailer: winch: VehicleWinchSystem.PrepareAttachToStaticAnchorPoint patched (the rope-end body kept apart from the trailers at once, spec 35)");
                }
                MelonLogger.Msg("Test Trailer: winch: VehicleWinchSystem.ApplyAlongRope patched (a rope on the trailer's own winch points pulls the trailer, spec 28)");
            }
            catch (Exception e)
            {
                MelonLogger.Msg($"Test Trailer: winch: VehicleWinchSystem.ApplyAlongRope not patched ({e.GetType().Name}: {e.Message}): a rope on the trailer's points holds the winching car only");
            }
        }

        private static void Prepared(VehicleWinchSystem __instance)
        {
            try
            {
                TrailerHooks.KeepAllApart(__instance);
            }
            catch (Exception e)
            {
                Once.Warn("winch apart", $"winch: the rope-end body not kept apart at once (said once; the quarter-second scan still does): {e.Message}");
            }
        }

        // The host's (or solo) physics, read at most once a second
        public static bool Physics => HasPhysics(Time.unscaledTimeAsDouble);

        private static bool HasPhysics(double now)
        {
            if (now - _physicsAt < 1.0)
                return _physics;
            _physicsAt = now;
            try
            {
                var runner = Probe.Runner();
                _physics = runner != null && (runner.IsServer || runner.IsSinglePlayer);
            }
            catch (Exception)
            {
                _physics = false;
            }
            return _physics;
        }

        // Spec 28: a static anchor (no body) on one of the trailer's points – the game pulls the winching car toward it;
        // here the trailer gets the opposite force, scaled to its mass (WinchHookLogic.Share), at its point, and the
        // rope's anchor is moved to where the point is now. The game's own force on the car is left as it is. The towing
        // car's own rope on its own hitched trailer: the trailer gets all of it back (one body pulling on the other).
        private static void Prefix(VehicleWinchSystem __instance, Vector3 towardsB, Vector3 pA, Vector3 pB, Rigidbody bodyB, bool bIsDynamic, ForceMode mode)
        {
            if (bodyB != null)
                return;
            try
            {
                double now = Time.unscaledTimeAsDouble;
                if (!HasPhysics(now))
                    return;
                var hook = TrailerHooks.Near(pB);
                if (hook == null)
                    return;
                var rig = hook.Rig;
                var root = rig.Root;
                if (root == null || rig.Body == null)
                    return;
                var at = root.TransformPoint(Rig.U(hook.Local));
                __instance.WinchAnchorPoint = at;
                var carBody = __instance.carRigidbody;
                string car = "?";
                try
                {
                    car = __instance.transform.root.name;
                }
                catch (Exception)
                {
                    // unread
                }
                bool first = TrailerHooks.Hold(__instance, hook);
                bool own = carBody != null && rig.Hitched && rig.CarBody != null && carBody.Pointer == rig.CarBody.Pointer;
                if (first)
                    MelonLogger.Msg($"Test Trailer: winch: '{car}''s rope on the trailer's {hook.Name} point ({(rig.WasParked ? "parked" : "hitched")}, its car '{rig.Car?.Name}'){(own ? " – the towing car's own rope on its own trailer: the trailer gets the same force back, so the two only pull on each other" : "")}");
                float pulled = rig.Body.mass + (rig.Hitched && rig.CarBody != null ? rig.CarBody.mass : 0f);
                float carMass = carBody != null ? carBody.mass : 0f;
                float share = own ? 1f : WinchHookLogic.Share(pulled, carMass);
                // spec 36: stuck on a tense rope, the share rises to the winch's whole force
                float baseShare = share;
                float level = own ? 0f : rig.Boost.Step(Time.fixedDeltaTime, towardsB.magnitude, rig.Body.linearVelocity.magnitude);
                share = WinchBoost.Share(share, level);
                if (level > 0f && !rig.BoostTold)
                {
                    rig.BoostTold = true;
                    MelonLogger.Msg($"Test Trailer: winch: the trailer stuck on a tense rope for {WinchBoost.StuckFor:0} s: pull-through – its share of the winch rising from {baseShare:0.00} to 1 over {WinchBoost.RampFor:0} s (at most the winch's {__instance.maxTension:0} N)");
                }
                else if (level <= 0f && rig.BoostTold)
                {
                    rig.BoostTold = false;
                    MelonLogger.Msg($"Test Trailer: winch: pull-through off – the trailer goes (or the rope slackened), its share back to {baseShare:0.00}");
                }
                // 0.0.27: at most the winch's own ceiling × the share – the game goes past it (to 115 kN) to keep the rope
                // from stretching while the car pulls away, and 0.0.26 passed a fifth of that to a 400 kg trailer
                float ceiling = __instance.maxTension;
                float wanted = towardsB.magnitude * share;
                float capped = WinchHookLogic.Capped(wanted, ceiling, share);
                var force = wanted > 1e-3f ? -towardsB * (share * capped / wanted) : Vector3.zero;
                _calls++;
                if (rig.WinchPull(force, at, mode, $"'{car}''s rope on its {hook.Name} point"))
                    _pulls++;
                if (now >= _next)
                {
                    _next = now + 1.0;
                    MelonLogger.Msg($"Test Trailer: winch: '{car}''s rope on the trailer's {hook.Name} point: the game's pull {towardsB.magnitude:0} N on the car " +
                                    $"({carMass:0} kg), on the trailer × {share:0.00}{(level > 0f ? $" (pull-through {level:0.00} over its share {baseShare:0.00})" : "")} (it {pulled:0} kg{(rig.Hitched ? " with its car" : "")}) = {force.magnitude:0} N" +
                                    $"{(capped < wanted - 1f ? $" (capped at the winch's {ceiling:0} N × {share:0.00})" : "")}, mode {mode}; " +
                                    $"{_pulls} of {_calls} calls this second pulled it{(rig.Held ? " (held still: not pulled)" : "")}");
                    _calls = _pulls = 0;
                }
            }
            catch (Exception e)
            {
                Once.Warn("winch prefix", $"winch: a rope on the trailer's point not applied (said once; the game's force on the car goes on): {e.Message}");
            }
        }
    }

    // Once a second: every car's winch, its attach said once (which winch, the anchor's kind, the target car, its attach
    // point's name and local position) and its release
    internal static class WinchProbe
    {
        private static double _next;
        private static readonly Dictionary<int, bool> Attached = new();

        public static void Tick()
        {
            double now = Time.unscaledTimeAsDouble;
            if (now < _next)
                return;
            _next = now + 1.0;
            foreach (var car in Cars.Every)
            {
                if (!car.Alive)
                    continue;
                int id = car.Id.instance;
                var winch = WinchRear.WinchOf(car);
                if (winch == null)
                    continue;
                bool attached;
                try
                {
                    attached = winch.WinchIsAttached;
                }
                catch (Exception)
                {
                    continue;
                }
                Attached.TryGetValue(id, out bool was);
                Attached[id] = attached;
                if (attached && !was)
                    Said(car, winch);
                else if (!attached && was)
                    MelonLogger.Msg($"Test Trailer: winch: '{car.Name}''s winch released");
            }
        }

        private static void Said(Car car, VehicleWinchSystem winch)
        {
            string kind = "?", target = "", point = "";
            try
            {
                Vector3 own = winch.WinchAttachPointInCar;
                Vector3 anchor = winch.WinchAnchorPoint;
                var player = winch.WinchedCarPlayerRef;
                var movable = winch.WinchedMovableObjectRigidbody;
                if (winch.IsStaticAnchor)
                {
                    var hook = TrailerHooks.NearAny(anchor);
                    kind = $"a static world point {Measure.F(Rig.N(anchor))}" + (hook != null ? $" – the trailer's {hook.Name} winch point ({(hook.Rig.IsGhost ? "a drawn copy here" : "the host's trailer")})" : "");
                }
                else if (movable != null)
                    kind = $"a movable object '{movable.name}' at {Measure.F(Rig.N(anchor))} in its space";
                else if (!player.IsNone)
                {
                    var other = Cars.OfPlayer(player.Raw);
                    kind = $"player {player.Raw}'s car";
                    target = other != null ? $" '{other.Name}'" : " (not found here)";
                    if (other != null)
                        point = $", at {Measure.F(Rig.N(anchor))} in its space – {Nearest(other.Root, anchor)}";
                }
                point = $" from its point {Measure.F(Rig.N(own))}" + point;
            }
            catch (Exception e)
            {
                kind = $"unread ({e.GetType().Name}: {e.Message})";
            }
            MelonLogger.Msg($"Test Trailer: winch: '{car.Name}''s winch attached to {kind}{target}{point}");
        }

        // The target car's attach point nearest that local position (as the game's GetClosestAttachPoint would choose)
        private static string Nearest(Transform root, Vector3 local)
        {
            var points = root.Find("Winch/WinchAttachPoints");
            if (points == null)
                return "the car has no Winch/WinchAttachPoints";
            string best = null;
            float bestD = float.MaxValue;
            Vector3 bestAt = default;
            for (int i = 0; i < points.childCount; i++)
            {
                var child = points.GetChild(i);
                var at = root.InverseTransformPoint(child.position);
                float d = Vector3.Distance(at, local);
                if (d < bestD)
                {
                    bestD = d;
                    best = child.name;
                    bestAt = at;
                }
            }
            bool moved = best == "Rear" && WinchRear.OriginalOf(points.Find("Rear"), out _);
            return best == null ? "no attach point" : $"its point '{best}'{(moved ? " (moved to the trailer's rear)" : "")} at {Measure.F(Rig.N(bestAt))}, {bestD:0.00} m away";
        }
    }
}
