using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // Spec 28: the trailer's own winch points, as a wreck has its own – one on the drawbar behind the coupling, one at the
    // middle of the frame's back. The game's winch looks for anchors with Physics.OverlapCapsuleNonAlloc on layer 11
    // (AttachableObjects, mask 0x800, triggers as the global setting says) and takes an anchor's position from its
    // collider's parent; one with no rigid body is a static world point (RPC_AttachWinchToStaticObject). So each point is a
    // parent object at the point with a small sphere collider under it, on that layer, with no body, outside the trailer's
    // own hierarchy (a static collider, moved every frame after the trailer). Every rig has them – the host's trailers and
    // a guest's drawn copies – so a guest can pick them as well. On the host (or solo) a rope on one of them pulls the
    // trailer (WinchPatch) and its anchor follows the point (Follow).
    internal static class TrailerHooks
    {
        public const int Layer = 11;
        public const float Radius = 0.25f;
        public const string FrontName = "front (drawbar)", RearName = "rear (frame)";

        public sealed class Hook
        {
            public Rig Rig;
            public string Name;
            public N3 Local;
            public GameObject Parent;
            public N3 World;
        }

        private static readonly List<Hook> All = new();
        // A winch whose static anchor is one of our points: the winch (its pointer), the point
        private static readonly Dictionary<IntPtr, (VehicleWinchSystem winch, Hook hook)> Ropes = new();
        private static bool _toldSetup, _broken;
        private static readonly HashSet<IntPtr> DrawnTold = new();
        // 0.0.27: the rope-end bodies kept apart from the trailer they sit in (the winch's pointer: its dummy's colliders,
        // the trailer's box); undone when the rope is off. 0.0.26 moved the dummy – a collider reaching 1.8 m up – into
        // the trailer's body at the rear point, and the trailer was thrown over 14 times in 24 s.
        private static readonly Dictionary<IntPtr, (Collider[] dummy, Collider box)> Apart = new();

        // The two points in the trailer's space (its origin the coupling, +z toward the car)
        public static (N3 front, N3 rear) Points(Layout l) =>
            (new N3(0f, l.LineY, -WinchHookLogic.FrontBehindCoupling),
             new N3(0f, l.LineY, l.Back + WinchHookLogic.RearInsideBack));

        public static Hook[] Make(Rig rig, Transform root, Layout l, string tag)
        {
            if (_broken || root == null)
                return null;
            try
            {
                var (front, rear) = Points(l);
                bool trigger = Physics.queriesHitTriggers;
                var hooks = new[] { Build(rig, root, front, FrontName, trigger), Build(rig, root, rear, RearName, trigger) };
                if (!_toldSetup)
                {
                    _toldSetup = true;
                    MelonLogger.Msg($"Test Trailer: {tag}winch points: two on every trailer, {FrontName} at {Measure.F(front)} and {RearName} at {Measure.F(rear)} trailer space – " +
                                    $"a {Radius:0.00} m sphere each on layer {Layer} '{LayerMask.LayerToName(Layer)}' (the layer the game's winch looks on), no body (a static anchor), " +
                                    $"{(trigger ? "a trigger (Physics.queriesHitTriggers is on: the winch's overlap finds triggers)" : "solid (Physics.queriesHitTriggers is off), its collisions with the trailer ignored")}; " +
                                    "a rope on one pulls the trailer on the host, its anchor moved with the trailer");
                }
                return hooks;
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: {tag}winch points not made (said once; the trailer has none this session): {e.Message}");
                return null;
            }
        }

        private static Hook Build(Rig rig, Transform root, N3 local, string name, bool trigger)
        {
            var parent = new GameObject($"TestTrailer winch point {name}");
            SceneManager.MoveGameObjectToScene(parent, root.gameObject.scene);
            parent.layer = Layer;
            var child = new GameObject("collider");
            child.transform.SetParent(parent.transform, false);
            child.layer = Layer;
            try
            {
                child.tag = "WinchPoint";
            }
            catch (Exception)
            {
                // the tag unknown: the winch does not ask for it
            }
            var sphere = child.AddComponent<SphereCollider>();
            sphere.radius = Radius;
            sphere.isTrigger = trigger;
            if (!trigger && rig.Body != null)
                foreach (var c in rig.Body.GetComponentsInChildren<Collider>(true))
                    Physics.IgnoreCollision(sphere, c, true);
            var hook = new Hook { Rig = rig, Name = name, Local = local, Parent = parent };
            Place(hook, root);
            All.Add(hook);
            return hook;
        }

        // One of our points' colliders (never ground for a trailer's rays when solid)
        public static bool IsHook(Collider collider)
        {
            try
            {
                var parent = collider.transform.parent;
                return collider.gameObject.layer == Layer && parent != null && parent.name.StartsWith("TestTrailer winch point", StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void Remove(Hook[] hooks)
        {
            if (hooks == null)
                return;
            foreach (var hook in hooks)
            {
                if (hook == null)
                    continue;
                All.Remove(hook);
                foreach (var key in new List<IntPtr>(Ropes.Keys))
                    if (Ropes[key].hook == hook)
                    {
                        Ropes.Remove(key);
                        Together(key);
                        DrawnTold.Remove(key);
                    }
                try
                {
                    if (hook.Parent != null)
                        Object.Destroy(hook.Parent);
                }
                catch (Exception)
                {
                    // gone with its world
                }
            }
        }

        private static void Place(Hook hook, Transform root)
        {
            var at = root.TransformPoint(Rig.U(hook.Local));
            hook.Parent.transform.SetPositionAndRotation(at, root.rotation);
            hook.World = Rig.N(at);
        }

        // Every frame: the points after their trailers, and on the host every rope on one of them follows it
        public static void Frame()
        {
            if (All.Count == 0)
                return;
            foreach (var hook in All)
            {
                try
                {
                    var root = hook.Rig?.Root;
                    if (root == null || hook.Parent == null)
                        continue;
                    Place(hook, root);
                }
                catch (Exception)
                {
                    // the trailer on its way out
                }
            }
            Scan();
            if (Ropes.Count > 0)
                Follow();
        }

        // 0.0.26: four times a second every car's winch on a static anchor at one of our points is found, on every
        // machine (a guest's game draws its rope too), not only the host's ropes the patch saw
        private static double _nextScan;

        private static void Scan()
        {
            double now = Time.unscaledTimeAsDouble;
            if (now < _nextScan)
                return;
            _nextScan = now + 0.25;
            foreach (var car in Cars.Every)
            {
                try
                {
                    if (!car.Alive)
                        continue;
                    var winch = WinchRear.WinchOf(car);
                    if (winch == null || Ropes.ContainsKey(winch.Pointer) || !winch.WinchIsAttached || !winch.IsStaticAnchor)
                        continue;
                    Vector3 anchor = winch.WinchAnchorPoint;
                    var hook = NearAny(anchor);
                    if (hook != null)
                        Hold(winch, hook);
                }
                catch (Exception)
                {
                    // that car on its way out
                }
            }
        }

        // The host's trailer point (not a drawn copy) nearest a rope's end, within WinchHookLogic.Match
        public static Hook Near(Vector3 point)
        {
            Hook best = null;
            float bestD = WinchHookLogic.Match;
            var p = Rig.N(point);
            foreach (var hook in All)
            {
                if (hook.Rig == null || hook.Rig.IsGhost || hook.Rig.Gone)
                    continue;
                float d = N3.Distance(p, hook.World);
                if (d <= bestD)
                {
                    bestD = d;
                    best = hook;
                }
            }
            return best;
        }

        // Every trailer here (each once)
        public static System.Collections.Generic.IEnumerable<Rig> Rigs()
        {
            var seen = new HashSet<Rig>();
            foreach (var hook in All)
                if (hook.Rig != null && !hook.Rig.Gone && seen.Add(hook.Rig))
                    yield return hook.Rig;
        }

        // Spec 37: the trailers here – the host's hitched and parked, and drawn copies (a guest's) – for the frame-rate line
        public static (int hitched, int parked, int drawn) Count()
        {
            int hitched = 0, parked = 0, drawn = 0;
            var seen = new HashSet<Rig>();
            foreach (var hook in All)
            {
                var rig = hook.Rig;
                if (rig == null || rig.Gone || !seen.Add(rig))
                    continue;
                if (rig.IsGhost)
                    drawn++;
                else if (rig.Hitched)
                    hitched++;
                else
                    parked++;
            }
            return (hitched, parked, drawn);
        }

        // Any point, drawn copies too (the probe's line on a guest)
        public static Hook NearAny(Vector3 point)
        {
            Hook best = null;
            float bestD = WinchHookLogic.Match;
            var p = Rig.N(point);
            foreach (var hook in All)
            {
                float d = N3.Distance(p, hook.World);
                if (d <= bestD)
                {
                    bestD = d;
                    best = hook;
                }
            }
            return best;
        }

        // Spec 35: the moment a winch hooks a static point (the game's PrepareAttachToStaticAnchorPoint has just put its
        // rope-end body there and woken it), that body and every trailer of ours stop colliding – before the first physics
        // step, not when Scan finds the rope a quarter-second later (16:05:21 on 3 December: the body put inside the S's
        // drawbar, the trailer 5183 m below 55 ms later). The ignore lasts until the body is put away (Unity resets it then).
        public static void KeepAllApart(VehicleWinchSystem winch)
        {
            var dummy = winch.dummyRigidbodyAnchor;
            if (dummy == null)
                return;
            var cols = dummy.GetComponentsInChildren<Collider>(true);
            int pairs = 0;
            var seen = new HashSet<IntPtr>();
            foreach (var hook in All)
            {
                var box = hook.Rig?.Box;
                if (box == null || !seen.Add(box.Pointer))
                    continue;
                foreach (var c in cols)
                {
                    Physics.IgnoreCollision(c, box, true);
                    pairs++;
                }
            }
            if (!_apartTold && pairs > 0)
            {
                _apartTold = true;
                MelonLogger.Msg($"Test Trailer: winch: a rope hooked to a static point: its rope-end body's {cols.Length} collider(s) kept apart from {seen.Count} trailer(s) at once (said once)");
            }
        }

        private static bool _apartTold;

        // A collider of the game's rope-end body (a winch's dummy anchor): never ground nor in the way for a trailer
        public static bool IsRopeDummy(Collider collider)
        {
            try
            {
                var body = collider.attachedRigidbody;
                var name = body != null ? body.name : collider.name;
                return name.StartsWith("WinchDummyRigidbodyAnchor", StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void KeepApart(IntPtr key, Rigidbody dummy, Hook hook)
        {
            if (Apart.ContainsKey(key))
                return;
            var box = hook.Rig?.Box;
            var cols = dummy.GetComponentsInChildren<Collider>(true);
            if (box != null)
                foreach (var c in cols)
                    Physics.IgnoreCollision(c, box, true);
            Apart[key] = (cols, box);
            MelonLogger.Msg($"Test Trailer: winch: the rope-end body's {cols.Length} collider{(cols.Length == 1 ? "" : "s")} kept apart from the trailer while the rope is on its {hook.Name} point{(box == null ? " (a drawn copy: no collider of its own)" : "")}");
        }

        private static void Together(IntPtr key)
        {
            if (!Apart.TryGetValue(key, out var pair))
                return;
            Apart.Remove(key);
            try
            {
                if (pair.box != null)
                    foreach (var c in pair.dummy)
                        if (c != null)
                            Physics.IgnoreCollision(c, pair.box, false);
            }
            catch (Exception)
            {
                // gone with its world
            }
        }

        // Whether a rope is on one of this rig's points
        public static bool HasRope(Rig rig)
        {
            foreach (var (_, hook) in Ropes.Values)
                if (hook.Rig == rig)
                    return true;
            return false;
        }

        // A rope found on one of our points (WinchPatch): from now on its anchor follows the point
        public static bool Hold(VehicleWinchSystem winch, Hook hook)
        {
            var key = winch.Pointer;
            bool first = !Ropes.TryGetValue(key, out var was) || was.hook != hook;
            Ropes[key] = (winch, hook);
            return first;
        }

        private static void Follow()
        {
            foreach (var key in new List<IntPtr>(Ropes.Keys))
            {
                var (winch, hook) = Ropes[key];
                try
                {
                    if (winch == null || hook.Parent == null || !winch.WinchIsAttached || !winch.IsStaticAnchor)
                    {
                        Ropes.Remove(key);
                        string car = "?";
                        try
                        {
                            car = winch != null ? winch.transform.root.name : "?";
                        }
                        catch (Exception)
                        {
                            // gone
                        }
                        DrawnTold.Remove(key);
                        Together(key);
                        MelonLogger.Msg($"Test Trailer: winch: '{car}''s rope off the trailer's {hook.Name} point");
                        continue;
                    }
                    var at = Rig.U(hook.World);
                    // the host's physics: the rope's networked anchor (the force's end)
                    if (WinchPatch.Physics)
                        winch.WinchAnchorPoint = at;
                    // every machine: the game's dummy body the drawn rope hangs on, set once where the anchor was at
                    // the attach (PrepareAttachToStaticAnchorPoint), moved to the point
                    var dummy = winch.dummyRigidbodyAnchor;
                    if (dummy != null)
                    {
                        KeepApart(key, dummy, hook);
                        dummy.transform.position = at;
                        if (dummy.isKinematic)
                            dummy.position = at;
                        if (DrawnTold.Add(key))
                            MelonLogger.Msg($"Test Trailer: winch: the drawn rope's end follows the trailer's {hook.Name} point (the game's dummyRigidbodyAnchor '{dummy.name}', {(dummy.isKinematic ? "kinematic" : "a body")}, moved every frame)");
                    }
                }
                catch (Exception e)
                {
                    Ropes.Remove(key);
                    Together(key);
                    Once.Warn("winch follow", $"winch: a rope's anchor no longer follows the trailer's point (said once): {e.Message}");
                }
            }
        }

        public static void Clear()
        {
            Ropes.Clear();
            All.Clear();
        }
    }
}
