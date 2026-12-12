using System;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // Spec 38: a postfix on the game's GlobalCapsuleMask.Update – after it has set the see-through capsule for the
    // player's car, the capsule is stretched over the player's own hitched trailer (the host's trailer, or a guest's drawn
    // copy), so the trees in front of it dither away as they do in front of the car (Pure/SeeThroughLogic).
    internal static class SeeThroughPatch
    {
        private static readonly int BPos = Shader.PropertyToID("TVE_CapsuleBPos");
        private static readonly int Radius = Shader.PropertyToID("TVE_CapsuleRadius");
        private static bool _told, _broken;
        private static double _nextCar;
        private static Rig _rig;
        private static Func<GlobalCapsuleMask, Transform> _playerPosition;
        private static Func<GlobalCapsuleMask, float> _capsuleRadius;

        public static void Apply(HarmonyLib.Harmony harmony)
        {
            try
            {
                var method = AccessTools.Method(typeof(GlobalCapsuleMask), "Update");
                if (method == null)
                {
                    MelonLogger.Msg("Test Trailer: see-through: GlobalCapsuleMask.Update not found – trees fade for the car only, as in the game");
                    return;
                }
                // 0.0.36: the beta of December 2026 has no playerPos / capsuleRadius (its capsule comes from the car's root
                // and body bounds, SetCar); calling them would throw from inside the game's Update every frame – the
                // patch is put only where the game still has them
                var position = AccessTools.PropertyGetter(typeof(GlobalCapsuleMask), "playerPos");
                var radius = AccessTools.PropertyGetter(typeof(GlobalCapsuleMask), "capsuleRadius");
                if (position == null || radius == null)
                {
                    MelonLogger.Msg("Test Trailer: see-through: this game's GlobalCapsuleMask has no playerPos / capsuleRadius (the December 2026 beta: its capsule from the car's body) – not patched, trees fade for the car only");
                    return;
                }
                _playerPosition = position.CreateDelegate<Func<GlobalCapsuleMask, Transform>>();
                _capsuleRadius = radius.CreateDelegate<Func<GlobalCapsuleMask, float>>();
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(SeeThroughPatch), nameof(Postfix)));
                MelonLogger.Msg("Test Trailer: see-through: GlobalCapsuleMask.Update patched (the trees' see-through capsule stretched over a hitched trailer, spec 38)");
            }
            catch (Exception e)
            {
                MelonLogger.Msg($"Test Trailer: see-through: not patched ({e.GetType().Name}: {e.Message}) – trees fade for the car only");
            }
        }

        // The player's own trailer behind the car, looked for twice a second
        private static Rig Mine()
        {
            double now = Time.unscaledTimeAsDouble;
            if (now < _nextCar && (_rig == null || !_rig.Gone))
                return _rig;
            _nextCar = now + 0.5;
            _rig = null;
            var car = Cars.Mine();
            if (car == null)
                return null;
            foreach (var rig in TrailerHooks.Rigs())
                if (rig.Car != null && rig.Car.Id.pointer == car.Id.pointer && (rig.IsGhost ? !rig.GhostParked : rig.Hitched))
                    return _rig = rig;
            return null;
        }

        private static void Postfix(GlobalCapsuleMask __instance)
        {
            if (_broken)
                return;
            // the work in its own method, so a member this game lacks fails inside this try (when that method is compiled),
            // once, instead of out of the game's Update every frame
            try
            {
                Cover(__instance);
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: see-through: stopped (said once; the game's capsule stays as it is): {e.GetType().Name}: {e.Message}");
            }
        }

        private static void Cover(GlobalCapsuleMask __instance)
        {
            try
            {
                if (!__instance.IsActive || __instance.cameraPos == null)
                    return;
                var player = _playerPosition(__instance);
                if (player == null)
                    return;
                var rig = Mine();
                var root = rig?.Root;
                if (root == null)
                    return;
                var l = rig.Layout;
                var front = Rig.N(root.TransformPoint(Rig.U(l.BodyCentre + new N3(0f, 0f, l.BodySize.Z / 2f))));
                var back = Rig.N(root.TransformPoint(Rig.U(l.BodyCentre - new N3(0f, 0f, l.BodySize.Z / 2f))));
                var camera = Rig.N(__instance.cameraPos.position);
                var car = Rig.N(player.position);
                float radius = _capsuleRadius(__instance);
                var (far, r) = SeeThroughLogic.Cover(camera, car, radius, front, back, l.BodySize.X / 2f);
                Shader.SetGlobalVector(BPos, new Vector4(far.X, far.Y, far.Z, 0f));
                Shader.SetGlobalFloat(Radius, r);
                if (!_told)
                {
                    _told = true;
                    MelonLogger.Msg($"Test Trailer: see-through: the trees' capsule now covers the hitched {rig.Preset.Name} too (the game's radius {radius:0.00} m, now {r:0.00} m; its far end on {(far == car ? "the car" : "the trailer")}; said once)");
                }
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: see-through: stopped (said once; the game's capsule stays as it is): {e.Message}");
            }
        }
    }
}
