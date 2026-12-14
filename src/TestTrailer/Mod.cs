using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using Il2Cpp;
using Il2CppVehiclePhysics;

[assembly: MelonInfo(typeof(TestTrailer.Mod), "Overland Trailers", "0.0.55", "letulip")]
[assembly: MelonGame]

namespace TestTrailer
{
    // A test bench for trailers (docs/test-trailer.md). 0.0.8 (spec 13): T puts a trailer behind this player's car,
    // unhitches and parks it, hitches it again; tail, brake and reverse lamps following the car's; a parked trailer on the
    // map and kept between sessions in our own file. 0.0.9: co-op, first step – the host simulates every trailer, the
    // guests draw them; data between players only in each player's Photon room property `trailer` (Coop). The game's save
    // is never read or written; the game's save folders are copied as they are at each game start (Backups).
    public class Mod : MelonMod
    {
        private static MelonPreferences_Category _prefs;
        internal static MelonPreferences_Entry<string> Key, ProbeKey;
        internal static MelonPreferences_Entry<bool> LitShader, JointHandbrake;
        internal static MelonPreferences_Entry<float> HitchReach;
        // spec 54: the reach across for T to hitch a parked trailer, kept between 0.1 and 1 m
        internal static float HitchReachHere => TestTrailer.HitchReach.Clamp(HitchReach?.Value ?? TestTrailer.HitchReach.Default);

        public override void OnInitializeMelon()
        {
            // First of all, before any world loads: the game's saves copied (on a thread of their own)
            Backups.Start();
            // spec 23: a rope on a towing car's rear pulls the trailer (skipped, and said, when the game's method is not there)
            WinchPatch.Apply(HarmonyInstance);
            SeeThroughPatch.Apply(HarmonyInstance);
            _prefs = MelonPreferences.CreateCategory("TestTrailer");
            Key = _prefs.CreateEntry("Key", "T",
                description: "The trailer's key while driving: puts a trailer behind the car, unhitches and parks it, hitches a parked one; with Shift the next size (S, M, L); with Ctrl removes it");
            ProbeKey = _prefs.CreateEntry("ProbeKey", "F11",
                description: "The key that writes the probe into the log again while driving");
            LitShader = _prefs.CreateEntry("LitShader", false,
                description: "Draw the box with Unity's plain URP Lit shader instead of a copy of the car body's material");
            JointHandbrake = _prefs.CreateEntry("JointHandbrake", true,
                description: "Parked: the handbrake is a joint of the physics engine (stands within a centimetre or two, slides only past the tyres' grip); false: 0.0.42's soft springs at each wheel");
            HitchReach = _prefs.CreateEntry("HitchReach", TestTrailer.HitchReach.Default,
                description: "How far across, in metres, the car's tow ball may be from a parked trailer's coupling for the key to hitch it (0.1 to 1; 0.3 by default). In co-op each player's own counts");
            // the campfire and the repair kit out of the trailer, on the game's tools screen (spec 49)
            Pantry.Apply(HarmonyInstance, _prefs);
            // spec 58: the settings' comments follow the game's language (every entry made by now)
            Chinese.Use(_prefs);
            // 0.0.7 and before used N: the trailer is T now (spec 13), the old default moved over once
            string moved = "";
            if (string.Equals(Key.Value?.Trim(), "N", StringComparison.OrdinalIgnoreCase))
            {
                Key.Value = "T";
                _prefs.SaveToFile(false);
                moved = " (the preferences' Key was N, the old default: moved to T)";
            }
            LoggerInstance.Msg($"TestTrailer loaded: {Key.Value} puts a trailer behind the car, unhitches and parks it, hitches a parked one (solo or host, standing){moved}; " +
                               $"Shift+{Key.Value} the next size, Ctrl+{Key.Value} removes it; {ProbeKey.Value} the probe again; hitches within {HitchReachHere:0.00} m across (HitchReach); " +
                               $"parked, the handbrake {(JointHandbrake.Value ? "a joint (JointHandbrake true)" : "the wheels' springs (JointHandbrake false)")}; " +
                               "co-op: the host simulates every trailer, the guests draw them (the room property 'trailer')");
        }

        private readonly TrailerLiveries.Finishes finishes = new();

        public override void OnLateInitializeMelon()
        {
            finishes.Initialize();
#if TRAILER_TENT
            TrailerCamp.Initialize();
            Camping.CarRoofBeds.Initialize(HarmonyInstance);
#endif
        }

        public override void OnDeinitializeMelon()
        {
            finishes.Dispose();
#if TRAILER_TENT
            TrailerCamp.Reset();
#endif
        }

        public override void OnUpdate()
        {
            // spec 37: the frame-rate line, and the mod's own time in its Update
            PerfProbe.Frame();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Update();
            Once.Guard("trailer liveries", finishes.Update);
            // spec 58: asked every 5 s, so the settings' comments follow the language even with no line shown
            Chinese.On();

            PerfProbe.AddUpdate(System.Diagnostics.Stopwatch.GetTimestamp() - start);
        }

        private static void Update()
        {
            Once.Guard("tracking the cars", Cars.Tick);
            Once.Guard("the probe", Probe.Tick);
            Once.Guard("the keys", Keys.Tick);
            Once.Guard("the trailer's tools", Pantry.Tick);
            Once.Guard("the winch probe", WinchProbe.Tick);
            Once.Guard("the winch points", WinchRear.Sweep);
            // its first step: whether the active scene changed (a new world, the main menu), before any check of the trailer
            Once.Guard("the trailer", Trailer.Tick);
        }

        public override void OnLateUpdate()
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Once.Guard("the trailer's wheels", Trailer.LateTick);
#if TRAILER_TENT
            Once.Guard("trailer tent", TrailerCamp.Tick);
#endif
            Once.Guard("the winch points after drawing", WinchRear.Sweep);
            Once.Guard("the trailer's winch points", TrailerHooks.Frame);
            PerfProbe.AddUpdate(System.Diagnostics.Stopwatch.GetTimestamp() - start);
        }

        public override void OnApplicationQuit()
        {
            Once.Guard("keeping the trailer on leaving", Trailer.Quit);
        }
    }

    // Every car the game spawns is noted (Cars); this player's is found among them by its input authority
    [HarmonyPatch(typeof(VehicleBase), nameof(VehicleBase.Spawned))]
    internal static class VehicleSpawnedPatch
    {
        private static bool IsWreck(VehicleBase vehicle, Transform root) =>
            root.name.StartsWith("Broken_Car_", StringComparison.Ordinal) || vehicle.GetComponent<BrokenCarBehaviour>() != null;

        private static void Prefix(VehicleBase __instance)
        {
            // An exception escaping into the game's spawn path could break the car, so swallow everything
            try
            {
                var root = __instance.transform;
                // A wreck in the world (the game's broken-car prefab) is nobody's car and gets no trailer
                if (IsWreck(__instance, root))
                    return;
                Cars.Track(__instance);
            }
            catch (Exception e)
            {
                MelonLogger.Error($"Test Trailer: tracking a car failed: {e}");
            }
        }
    }

    // A per-frame step that throws is skipped for 5 s, and after 5 failures stopped for the session, each pause and the
    // stop logged once, so the log never fills with the same error and a broken step never runs every frame
    internal static class Once
    {
        private const double PauseSeconds = 5.0;
        private const int MaxFailures = 5;

        private sealed class State
        {
            public int Failures;
            public double Until;
            public bool Stopped;
        }

        private static readonly Dictionary<string, State> Steps = new();
        private static readonly HashSet<string> Told = new();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        public static void Guard(string what, Action step)
        {
            if (!Steps.TryGetValue(what, out var state))
                Steps[what] = state = new State();
            if (state.Stopped || Clock.Elapsed.TotalSeconds < state.Until)
                return;
            try
            {
                step();
            }
            catch (Exception e)
            {
                state.Failures++;
                if (state.Failures >= MaxFailures)
                {
                    state.Stopped = true;
                    MelonLogger.Error($"Test Trailer: {what} failed {state.Failures} times, stopped for this session: {e.Message}");
                }
                else
                {
                    state.Until = Clock.Elapsed.TotalSeconds + PauseSeconds;
                    MelonLogger.Error($"Test Trailer: {what} failed ({state.Failures} of {MaxFailures}), paused for {PauseSeconds:0} s: " +
                                      (state.Failures == 1 ? e.ToString() : e.Message));
                }
            }
        }

        public static void Warn(string what, string text)
        {
            if (Told.Add(what))
                MelonLogger.Warning($"Test Trailer: {text}");
        }
    }
}
