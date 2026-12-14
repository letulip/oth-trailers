using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Il2Cpp;
using Il2CppFusion;
using Il2CppFusion.Addons.Physics;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppVehiclePhysics;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // Where a trailer is built when not behind the car as at first (spec 13): the ground point under its coupling in its
    // own frame and its rotation; hitched (to the car's hitch, the gap closed over 0.5 s) or parked (held until the ground
    // answers); Search: moved up to 2 m up and aside if something stands in its place
    internal sealed class Placement
    {
        public N3 Base;
        public NQ Rotation = NQ.Identity;
        public bool Hitch, Search;
        // On a guest (spec 13, 0.0.9): a drawn copy of a trailer the host lists, no physics; GhostHitched: drawn behind the
        // car it is built from
        public bool Ghost, GhostHitched;
        // The corner stands' slides as they were (hitched again: they go up from there)
        public float[] StandSlides;
        public string StandPreset;
    }

    // One towed trailer: a GameObject of its own in the car's scene (not the car's child), a Rigidbody with one box
    // collider for the body, passive raycast wheels of the car's own size and grip (Wheel) stepped in Fusion's physics
    // step (the add-on's OnBeforeSimulate), a ConfigurableJoint ball hitch on the car's Rigidbody. Its space: the
    // coupling at the origin. What is seen is a separate object (Visuals): drawn from the drawn car, not the raw step.
    // Parked (spec 13), it is the same body without the joint: no car checks, drawn from its own physics pose, its wheels
    // braked, a jockey wheel under the coupling, asleep when still, held still (kinematic) while no ground answers under it.
    internal sealed class Rig
    {
        // --- parked (spec 13) ---------------------------------------------------------------------------------------
        private const float RightFrom = 45f, SleepSpeed = 0.03f, SleepSpin = 0.03f, SleepAfter = 1f;
        // spec 31: the re-hitching gap closes over 0.5 s for every 0.25 m of it (HitchLogic.CloseSeconds)
        private float _closeSeconds = HitchLogic.CloseFor;
        private readonly Placement _place;
        private volatile bool _parked;
        private bool _held, _carIgnorePending, _sleepBroken, _asleep, _asleepTold, _closing, _closedTold;
        private float _still, _gap0, _closeTime, _lastGroundY;
        private double _nextGroundLook, _nextSleepLog;
        private Jockey _jockey;
        private GameObject _jockeyLook;
        private Transform _jockeyWheel, _jockeyPost;
        private TrailerLamps _lamps;
        private CarLamps _carLamps;
        private string _lampsHow = "none";
        private readonly List<Collider> _ignoredColliders = new();
        // Set inside the physics step when the car is gone or moved by the game: the frame parks the trailer
        public volatile string ParkRequest;
        // The car was moved by the game while hitched: the trailer follows it (set in the step with ParkRequest)
        public volatile bool FollowCar;
        public float FollowJump;
        public bool Hitched => !_parked && _joint != null;

        // spec 23: the towing car's body, and the trailer's rear centre at the frame's height (just out of the body) in that
        // body's space, from both bodies' physics poses – where the car's Winch/WinchAttachPoints/Rear goes while hitched
        public Rigidbody CarBody => _carBody;
        public const float WinchRearOut = 0.05f;
        // spec 24: who moved a car's Rear point (WinchRear's registry), and that car's id, read once (the car may go first)
        private static int _ids;
        public readonly int Id = System.Threading.Interlocked.Increment(ref _ids);
        public int CarId { get; private set; }
        // Held still (kinematic) until the ground under its wheels answers: no «T – hitch» and no hitch meanwhile
        public bool Held => _held;
        // Spec 33: each axle's anti-roll link from its two wheels' compressions a step ago (the wheels go left, right per axle)
        private void AntiRoll()
        {
            for (int i = 0; i + 1 < _wheels.Length; i += 2)
            {
                var left = _wheels[i];
                var right = _wheels[i + 1];
                float rate = left.AntiRollRate;
                if (rate <= 0f)
                {
                    left.AntiRollForce = right.AntiRollForce = 0f;
                    continue;
                }
                float lc = left.Grounded ? left.Compression : 0f, rc = right.Grounded ? right.Compression : 0f;
                left.AntiRollForce = rate * (lc - rc);
                right.AntiRollForce = rate * (rc - lc);
            }
        }

        // spec 33: the jockey wheel's leg set level to the horizon after a rope or a push
        private bool _ropeWas;
        private string _levelWhy;
        private N3 _jockeyArmedAt;
        private double _parkedAt = double.NegativeInfinity;
        // spec 35: the parked trailer's position a frame ago, for the jump guard
        private N3 _guardPos;
        private bool _guardSet;
        // spec 32: when a turned-over trailer is tried on its wheels again
        private readonly UprightTries _uprightTries = new();
        public string HeldWhy => _heldWhy;

        // Spec 28: the trailer's own winch points, and a rope pulling it (the handbrake off meanwhile)
        public Transform Root => _go != null ? _go.transform : null;
        // Where it stands as drawn. A guest's copy of a hitched trailer moves by its look alone: its Root stays where it was
        // hitched
        public Vector3 Place => _ghost && _look != null ? _look.transform.position : _go != null ? _go.transform.position : default;
        public Collider Box => _box;
        // spec 31: how far in height a car's ball may be from the coupling to hitch it
        public float HitchHeightLimit => HitchLogic.HeightLimit(Layout.AxleZ);
        private TrailerHooks.Hook[] _hooks;
        // spec 36: the rope's pull-through for a stuck trailer
        public readonly WinchBoost Boost = new();
        public bool BoostTold;
        private double _winchPulledAt = double.NegativeInfinity;
        private bool _winchToldPull;
        public bool WinchPulled => Time.timeAsDouble - _winchPulledAt < WinchHookLogic.BrakeOffFor;
        // 0.0.26: a rope on one of its points (the handbrake off, the stands up, the jockey wheel rolling – as the game's
        // wreck lets go of its handbrake when a winch is attached), or pulled within the last half second
        public bool OnRope => WinchPulled || TrailerHooks.HasRope(this);

        // A rope on one of the trailer's points (WinchPatch, the host's physics): the force at the point, woken, its
        // handbrake off for half a second after the last pull. Nothing while held still (kinematic) or gone.
        public bool WinchPull(Vector3 force, Vector3 at, ForceMode mode, string why)
        {
            if (Gone || _held || Body == null || Body.isKinematic)
                return false;
            Body.AddForceAtPosition(force, at, mode);
            bool first = !WinchPulled;
            _winchPulledAt = Time.timeAsDouble;
            if (first && !_winchToldPull)
            {
                _winchToldPull = true;
                MelonLogger.Msg($"Test Trailer: winch: the trailer pulled by a rope: {why}{(_parked ? "; its handbrake off while the rope pulls" : "")}");
            }
            else if (first)
                _winchToldPull = false;
            return true;
        }

        public bool RearInCar(out N3 local)
        {
            local = default;
            if (Gone || !Hitched || _carBody == null)
                return false;
            var at = N(Body.position) + N3.Transform(new N3(0f, Layout.LineY, Layout.Back - WinchRearOut), Q(Body.rotation));
            local = N3.Transform(at - N(_carBody.position), NQ.Inverse(Q(_carBody.rotation)));
            return true;
        }
        // Managed: true once parked, readable after the world took its objects
        public bool WasParked => _parked;
        // Its objects gone with their world (a scene unloaded under it)
        public bool Gone => _go == null || Body == null;
        // Where it was last drawn: the coupling and the rotation (kept for the file when the world is already gone)
        public N3 LastCoupling;
        public NQ LastRotation = NQ.Identity;

        // spec 26: the car may lean up to 40° (it turns over near 46°, the trailers near 47–49°), the trailer roll up to the roll stop's 25° to it
        public const float MaxSpawnTilt = 40f;
        private const float MaxPitchFix = 25f, MaxRollFix = 25f, SpawnReach = 0.3f;
        private const float PitchLimit = 45f, YawSoftFrom = 85f, LimitHz = 2f, LimitDamping = 0.8f;
        // The roll stop (spec 10): free to ±25° against the car, then a spring and damper on both bodies, never more
        // than RollStopTimes × the trailer's weight × its half track nor half the car's righting moment
        private const float RollFree = 25f, RollStopTimes = 2f;
        private float _rollSpring, _rollDamper, _rollMaxTorque, _rollTorqueMax;
        private int _rollStopSteps;
        private const float OverloadTimes = 8f, OverloadSeconds = 0.5f, Jackknife = 110f, MaxTilt = 60f, MaxDrop = 2f, NoGroundSeconds = 2f;
        private const double IgnoreEvery = 2.0;
        private const int DrawSample = 150;
        private static readonly string[] GroundLayers =
        {
            "Default", "Terrain", "Rock", "CampableRock", "Objects", "Lobby", "DefaultNotOccludingCamera", "DefaultAllowingPlacedTools",
        };
        private static readonly string[] RoomLayers = { "Default", "Car", "BrokenCar", "Tree", "Rock", "CampableRock", "Objects" };

        public readonly Car Car;
        public readonly Preset Preset;
        public readonly Layout Layout;
        public Rigidbody Body;
        public PhysicsScene Scene;
        public readonly Il2CppStructArray<RaycastHit> Hits = new(16);
        public int GroundMask;
        // The car's tyre (its rear left wheel's, as it drives now): lateral peak and limit friction, adherent speed
        public float TirePeak = 1f, TireSlide = 0.9f, AdherentSpeed = 0.3f;

        private readonly Transform _carRoot;
        private readonly VehicleBase _vehicle;
        private readonly NetworkRunner _runner;
        private readonly Measure.CarWheels _carWheels;
        private readonly Dictionary<int, bool> _ground = new();
        private readonly Dictionary<int, string> _groundNames = new();
        private readonly Dictionary<int, Collider> _colliders = new();
        private readonly HashSet<IntPtr> _carColliders = new();
        private Rigidbody _carBody;
        private float _carMass, _gravity;
        private N3 _hitchCar;
        private GameObject _go, _look;
        private Collider _box;
        private ConfigurableJoint _joint;
        private Wheel[] _wheels = Array.Empty<Wheel>();
        private readonly List<Object> _assets = new();
        private RunnerSimulatePhysicsBase _addOn;
        private Action _step, _after;
        private Il2CppSystem.Action _hook, _afterHook;
        private bool _subscribed, _afterSubscribed;
        private string _afterHow = "not recorded";
        private GroundMaterialManagerBase _manager;
        private bool _surfaceBroken;
        private float _fallbackGrip = 1f;
        private string _fallbackSurface = "?";

        // The step's own record, read in the frame
        private volatile string _stepFailure;
        private float _overload, _noGround;
        private int _steps, _stepsTotal;
        // spec 39: the first-step watchdog counts from the end of the build; each build's steps timed
        private double _builtAt;
        private int _builtFrame;
        private static readonly BuildClock BuildTimes = new();
        private static bool _firstBuildTold;

        private static void Lap(string name) => BuildTimes.Lap(name);
        private long _stepTicks, _stepMaxTicks;
        private double _forceSum, _forceSq, _forceJump, _forcePrev = -1.0;
        private int _forceN;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _nextTelemetry = 1.0, _nextIgnore = IgnoreEvery, _telemetryWritten = double.NegativeInfinity;
        private bool _telemetryQuiet;
        private int _airAt, _stopAt, _rollStopAt;
        private long _stepsTotalAt;
        private readonly Max _max = new();

        // How far Fusion draws the car from its physics pose (sampled for the first frames)
        private int _drawFrames;
        private double _drawSum, _drawMax, _drawAngleSum;

        // How the trailer is drawn, chosen after the first 150 frames (Visuals)
        private enum Draw { Measuring, DrawnCar, OwnInterpolation, Raw }
        private Draw _draw = Draw.Measuring;
        private const float SamePose = 0.001f, MovesBetweenSteps = 0.2f;
        // The car as drawn: its root, or the child Fusion's NetworkRigidbody3D interpolates (InterpolationTarget) with
        // its pose relative to the root at hitching (the car standing: no interpolation offset)
        private Transform _carTarget;
        private N3 _targetRestPos;
        private NQ _targetRestRot = NQ.Identity;
        private string _carDrawnHow = "the car's root transform";
        // The bodies' poses after the last two physics steps (recorded at the start of each OnBeforeSimulate: the pose
        // the previous step left), and when the last one came
        private N3 _trailerPrevPos, _trailerCurPos, _carPrevPos, _carCurPos;
        private NQ _trailerPrevRot = NQ.Identity, _trailerCurRot = NQ.Identity, _carPrevRot = NQ.Identity, _carCurRot = NQ.Identity;
        private int _posesRecorded;
        private long _lastStepTicks;
        private float _lastDt = 0.02f;
        // Frames without a physics step since the last one, and how many of them still moved the drawn car
        private int _framesSteps = -1, _noStepFrames, _noStepMoves;
        private N3 _lastDrawnPos;
        private bool _alphaFailed;
        private string _alphaHow = "the runner's LocalAlpha";

        private sealed class Max
        {
            public float CarSpeed, TrailerSpeed, Yaw, TrailerRoll, CarRoll, CarPitch, HitchKn, StepMs, Spread;
            public int MinSteps = int.MaxValue;
        }

        private Rig(Car car, NetworkRunner runner, Preset preset, float ground, WheelSpec wheels, Measure.CarWheels carWheels, Placement place)
        {
            _place = place;
            Car = car;
            _carRoot = car.Root;
            CarId = car.Root.GetInstanceID();
            _vehicle = car.Vehicle;
            _runner = runner;
            _carWheels = carWheels;
            Preset = preset;
            Layout = new Layout(preset, ground, wheels);
        }

        public static N3 N(Vector3 v) => new(v.x, v.y, v.z);
        public static Vector3 U(N3 v) => new(v.X, v.Y, v.Z);
        public static NQ Q(Quaternion q) => new(q.x, q.y, q.z, q.w);
        public static Quaternion U(NQ q) => new(q.X, q.Y, q.Z, q.W);
        internal static readonly N3 Up = new(0f, 1f, 0f), Forward = new(0f, 0f, 1f), Right = new(1f, 0f, 0f);

        // How far a rotation's up is off the world's up, degrees
        public static float Tilt(NQ q) => Degrees(Math.Acos(Math.Clamp(N3.Transform(Up, q).Y, -1f, 1f)));

        private static float Degrees(double radians) => (float)(radians * 180.0 / Math.PI);

        // The car's own limit on a side slope, standing, for the log: its centre of mass over the ground under the coupling
        // (along the car's up) against half its track
        private string CarTipHow(N3 hitchWorld, Layout l)
        {
            try
            {
                var carUp = N3.Transform(Up, Q(_carBody.rotation));
                float height = N3.Dot(N(_carBody.worldCenterOfMass) - hitchWorld, carUp) - l.Ground;
                float half = _carWheels.Track / 2f;
                return height > 0.05f && half > 0.05f
                    ? $"{Degrees(Math.Atan2(half, height)):0.0}°, its centre of mass {height:0.00} m up, half its track {half:0.00} m"
                    : $"unread (centre of mass {height:0.00} m, half track {half:0.00} m)";
            }
            catch (Exception e)
            {
                return $"unread ({e.Message})";
            }
        }

        // --- making it ---------------------------------------------------------------------------------------------
        // place null: hitched behind the car as at first; else hitched again or parked at that place (spec 13)
        public static Rig Create(Car car, NetworkRunner runner, Preset preset, Placement place, out string refusal, out string say)
        {
            BuildTimes.Start();
            var root = car.Root;
            var hitch = Measure.HitchOf(root);
            var ground = Measure.GroundOf(root);
            var carWheels = Measure.RearWheels(root);
            Lap("measuring the car");
            // One wheel set on every car (spec 12): radius 0.40 m, travel 0.35 m; the car's rear wheel drawn scaled to it
            var spec = WheelSpec.For(carWheels.Radius, carWheels.Width, carWheels.Track);
            var rig = new Rig(car, runner, preset, ground.Y - hitch.Point.Y, spec, carWheels, place) { _hitchCar = hitch.Point };
            try
            {
                if (!rig.Build(hitch, ground, out refusal, out say))
                {
                    rig.Destroy();
                    BuildTimes.Stop();
                    return null;
                }
                rig.Built();
                return rig;
            }
            catch
            {
                rig.Destroy();
                throw;
            }
        }

        // Spec 39: the watchdog's clock starts now; the build's time said for the first of the run and for a slow one
        private void Built()
        {
            _builtAt = _clock.Elapsed.TotalSeconds;
            _builtFrame = Time.frameCount;
            Lap("the build's log lines");
            BuildTimes.Stop();
            double total = BuildTimes.TotalMs;
            bool first = !_firstBuildTold;
            if (!BuildClock.Tell(total, first))
                return;
            _firstBuildTold = true;
            string kind = _ghost ? "a drawn copy" : _parked ? "parked" : "hitched";
            MelonLogger.Msg($"Test Trailer: build: size {Preset.Name} {kind}{(first ? ", the first of this run" : "")}, {BuildTimes.Report(total)} " +
                            $"(the first-step watchdog counts from here: {FirstStep.Seconds} s and {FirstStep.Frames} frames)");
        }

        private bool Build(Measure.Hitch hitch, Measure.Ground ground, out string refusal, out string say)
        {
            refusal = say = null;
            _carBody = _carRoot.GetComponent<Rigidbody>();
            if (_carBody == null)
            {
                refusal = "the car has no Rigidbody on its root";
                say = "This car cannot tow";
                return false;
            }
            _carMass = _carBody.mass;
            _gravity = Math.Abs(Physics.gravity.y);
            bool ghost = _place != null && _place.Ghost;
            _ghost = ghost;
            _addOn = Probe.AddOn(_runner, out string addOnWhere);
            Lap("the physics add-on");
            if (_addOn == null && !ghost)
            {
                refusal = "Fusion's physics add-on (RunnerSimulatePhysics3D) not found: the wheels could not step with the game's physics";
                say = "Test trailer: no physics step found";
                return false;
            }
            foreach (var name in GroundLayers)
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0)
                    GroundMask |= 1 << layer;
            }
            foreach (var collider in _carRoot.GetComponentsInChildren<Collider>(true))
                if (collider != null)
                    _carColliders.Add(collider.Pointer);
            // The Z drawbar's step from its line to the hitch: at most 0.6 m either way (a parked trailer is not on it)
            bool jointed = (_place == null || _place.Hitch) && !ghost;
            if (jointed && !Layout.StepFits)
            {
                float over = Math.Abs(Layout.Step) - Layout.MaxStep;
                refusal = $"the hitch is {Math.Abs(Layout.Step):0.00} m {(Layout.Step > 0f ? "over" : "under")} the drawbar's line, {over:0.00} m more than the Z's {Layout.MaxStep} m";
                say = Layout.Step > 0f ? $"The hitch is {over:0.00} m too high for this trailer" : $"The hitch is {over:0.00} m too low for this trailer";
                return false;
            }
            string tireHow = Tire();
            Lap("the tyre");
            string surfaceHow = Surfaces();
            Lap("the surfaces");

            var l = Layout;
            var w = l.Wheels;
            var com = l.Com;
            float tonguePercent = l.TonguePercent;
            int n = l.Axles.Length * 2;
            float wheelLoad = Preset.Mass * (1f - tonguePercent / 100f) / n;
            var wheels = new List<Wheel>();
            foreach (float z in l.Axles)
                foreach (float side in new[] { -1f, 1f })
                    wheels.Add(new Wheel($"{(l.Axles.Length > 1 ? (z > l.AxleZ ? "front " : "rear ") : "")}{(side < 0f ? "left" : "right")}",
                        new N3(side * l.WheelX, l.HubY, z), w.Radius, w.Width, w.Travel, wheelLoad, _gravity));
            _wheels = wheels.ToArray();

            // The trailer's own object in the car's scene, the coupling on the hitch, the car's yaw (and lean, at first)
            _go = new GameObject("TestTrailer");
            SceneManager.MoveGameObjectToScene(_go, _carRoot.gameObject.scene);
            _go.layer = _carRoot.gameObject.layer;
            Scene = _go.scene.GetPhysicsScene();
            var carRotation = Q(_carRoot.rotation);
            var hitchWorld = N(_carRoot.TransformPoint(U(hitch.Point)));
            _go.transform.position = U(hitchWorld);
            _go.transform.rotation = U(carRotation);

            float pitch = 0f, roll = 0f, lift = 0f;
            NQ placed;
            var origin = hitchWorld;
            var lines = new StringBuilder();
            string placeHow = null;
            if (_place != null && _place.GhostHitched)
            {
                // A guest's drawn copy behind the car: at its hitch, as the car stands; drawn every frame (DrawGhost)
                placed = carRotation;
            }
            else if (_place != null)
            {
                // Hitched again or parked at a place of its own (spec 13): its pose as it stands, no placement round the car
                if (!PlaceAt(hitchWorld, out placed, out origin, lines, out placeHow, out refusal, out say))
                    return false;
            }
            else
            {
                // Placement: pitched and rolled round the coupling until the wheels stand at their static compression on the
                // ground their rays find (twice, as the turn round the coupling moves them a little along too)
                for (int pass = 0; pass < 2; pass++)
                {
                    var rotation = Rotation(carRotation, pitch, roll);
                    var up = N3.Transform(Up, rotation);
                    float sum = 0f, sumZ = 0f, left = 0f, right = 0f;
                    foreach (var wheel in _wheels)
                    {
                        var mount = hitchWorld + N3.Transform(wheel.Mount, rotation);
                        if (!Below(mount + up * 1.5f, -up, 4f, out float distance))
                        {
                            Dump(wheel, mount + up * 1.5f, -up, 4f);
                            refusal = $"no ground found under the {wheel.Name} wheel within 2.5 m of where it would stand";
                            say = "No ground behind the car for the trailer";
                            return false;
                        }
                        // How far the hub must rise to stand at its static compression on that ground
                        float rise = wheel.Radius + (wheel.Travel - wheel.StaticCompression) + 1.5f - distance;
                        sum += rise;
                        sumZ += wheel.Mount.Z;
                        if (wheel.Mount.X < 0f)
                            left += rise;
                        else
                            right += rise;
                    }
                    float meanRise = sum / _wheels.Length, meanZ = sumZ / _wheels.Length;
                    pitch += Degrees(Math.Asin(Math.Clamp(meanRise / -meanZ, -1f, 1f)));
                    roll += Degrees(Math.Asin(Math.Clamp((right - left) / (_wheels.Length / 2f) / (2f * l.WheelX), -1f, 1f)));
                }
                if (Math.Abs(pitch) > MaxPitchFix || Math.Abs(roll) > MaxRollFix)
                {
                    refusal = $"the ground behind the car is too uneven: the trailer would stand pitched {pitch:0}° and rolled {roll:0}° to the car";
                    say = "The ground behind the car is too uneven";
                    return false;
                }
                placed = Rotation(carRotation, pitch, roll);

                // Each wheel's own rays from where it will stand, reaching 0.3 m further than its travel (a slope): every one
                // must find ground. No wheel may start inside its bump stop's ramp: if one would (uneven ground under a
                // tandem), the trailer is pitched up round the coupling until the highest wheel is at most 0.03 m over its
                // static height (the others hang lower), or it is not made.
                Wheel highest = null;
                float highestRise = 0f;
                for (int attempt = 0; ; attempt++)
                {
                    var up = N3.Transform(Up, placed);
                    var forward = N3.Transform(Forward, placed);
                    highest = null;
                    highestRise = float.MinValue;
                    foreach (var wheel in _wheels)
                    {
                        var mount = hitchWorld + N3.Transform(wheel.Mount, placed);
                        if (!wheel.Find(this, mount, up, forward, SpawnReach))
                        {
                            Dump(wheel, mount + up * Wheel.Padding, -up, 4f);
                            refusal = $"the {wheel.Name} wheel's rays found no ground where the trailer would stand (looking {SpawnReach} m past its travel)";
                            say = "No ground under the trailer's wheels";
                            return false;
                        }
                        float rise = wheel.Compression - wheel.StaticCompression;
                        if (rise > highestRise)
                        {
                            highestRise = rise;
                            highest = wheel;
                        }
                    }
                    if (highestRise <= Wheel.StartRoom)
                        break;
                    if (attempt >= 3)
                    {
                        refusal = $"the ground behind the car is too uneven: the {highest.Name} wheel would start {highestRise * 100f:0.0} cm over its static height, inside its bump stop (from {highest.BumpFrom * 100f:0} cm)";
                        say = "The ground behind the car is too uneven";
                        return false;
                    }
                    float step = Degrees(Math.Asin(Math.Clamp(highestRise / Math.Max(0.5f, -highest.Mount.Z), -1f, 1f)));
                    pitch += step;
                    lift += step;
                    placed = Rotation(carRotation, pitch, roll);
                }
                if (Math.Abs(pitch) > MaxPitchFix)
                {
                    refusal = $"the ground behind the car is too uneven: the trailer would stand pitched {pitch:0}° to the car";
                    say = "The ground behind the car is too uneven";
                    return false;
                }
                foreach (float z in l.Axles)
                {
                    lines.Append($"; axle at z {z:0.000}:");
                    foreach (var wheel in _wheels)
                    {
                        if (Math.Abs(wheel.Mount.Z - z) > 1e-3f)
                            continue;
                        wheel.Refresh(this);
                        lines.Append($" {(wheel.Mount.X < 0f ? "left" : "right")} '{GroundName(wheel.GroundId)}' hit {wheel.HitDistance:0.000} m, " +
                                     $"compression {wheel.Compression * 100f:0.0} cm (static {wheel.StaticCompression * 100f:0.0}), {wheel.Surface} grip {wheel.Grip:0.00}, " +
                                     $"friction {wheel.PeakMu:0.00}/{wheel.SlideMu:0.00}{(wheel.Mount.X < 0f ? ";" : "")}");
                    }
                }
                if (lift != 0f)
                    lines.Append($"; pitched up {lift:0.0}° more so no wheel starts in its bump stop");

                // Room: nothing in the body's volume from a little over the ground to its top, wheels included
                if (!Room(placed, hitchWorld, out string blocker))
                {
                    refusal = $"no room behind the car: {blocker} in the way";
                    say = $"No room for the trailer: {blocker}";
                    return false;
                }
            }
            _go.transform.position = U(origin);

            // Looks, on their own object (Visuals places it every frame from the drawn car)
            Lap("the body's layout and place");
            string looksHow = Looks();
            CarDrawnSource();
            Lap("the car's drawn source");

            // The joint takes its zero angles from the bodies' relative rotation when it is connected: the trailer is made
            // at the car's own rotation (the coupling on the hitch), connected, and only then turned round the coupling
            // to its placed pose on the ground
            _go.transform.rotation = U(carRotation);

            // The body: one collider for the body only (its bottom the floor, on the frame over the axle), the car's layer:
            // on M and L a convex mesh of the chamfered body, so its ends do not catch where the chamfers are drawn
            // (spec 10); on S a box
            string colliderHow;
            if (Preset.Model != null)
            {
                // The author's body: a convex mesh of its body, roof and front box where the model stands (spec 11)
                var hull = Look.ModelHull(Preset.Model, new N3(0f, l.FloorY, l.Front));
                _assets.Add(hull);
                var meshCollider = _go.AddComponent<MeshCollider>();
                meshCollider.convex = true;
                meshCollider.sharedMesh = hull;
                _box = meshCollider;
                colliderHow = $"convex mesh of the model's body ({hull.vertexCount} vertices)";
            }
            else if (l.Chamfered)
            {
                var hull = Look.Hull(l);
                _assets.Add(hull);
                var meshCollider = _go.AddComponent<MeshCollider>();
                meshCollider.convex = true;
                meshCollider.sharedMesh = hull;
                _box = meshCollider;
                colliderHow = $"convex mesh of the chamfered body ({hull.vertexCount} vertices, chamfers {l.ChamferSize:0.00} m)";
            }
            else
            {
                var box = _go.AddComponent<BoxCollider>();
                box.center = U(l.BodyCentre);
                box.size = U(l.BodySize);
                _box = box;
                colliderHow = $"box {Measure.F(l.BodySize)} at {Measure.F(l.BodyCentre)}";
            }
            Body = _go.AddComponent<Rigidbody>();
            Body.mass = Preset.Mass;
            Body.centerOfMass = U(com);
            Body.inertiaTensorRotation = new Quaternion(0f, 0f, 0f, 1f);
            var inertia = Inertia(com);
            string bumpHow = Bumps(com, inertia);
            Body.inertiaTensor = U(inertia);
            // As the car: in Script mode Unity's interpolation is likely ignored (the drawn trailer is Visuals' job)
            Body.interpolation = RigidbodyInterpolation.None;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
            Body.maxDepenetrationVelocity = 1f;
            Body.maxAngularVelocity = 7f;
            Body.linearDamping = 0.04f;
            Body.angularDamping = 0.12f;

            // A drawn copy touches nothing: its collider off, its body kinematic and out of the collisions
            if (ghost)
            {
                _box.enabled = false;
                Body.isKinematic = true;
                Body.detectCollisions = false;
            }
            // Never touching the towing car (set again every 2 s for parts fitted later), nor the ground's terrain
            // colliders (all found at hitching; later ones when a wheel stands on them): trees, rocks, cars and objects still meet it
            Lap("the rigid body");
            string ignoreLine = ghost ? "a drawn copy: no collisions" : IgnoreCar(true);
            Lap("apart from the car's colliders");
            string terrainLine = ghost ? "" : jointed ? IgnoreTerrain(true) : MeetTerrain();
            Lap("terrain");
            // Built parked near a car (loaded, or a new size): the car's collisions come back once nothing overlaps
            _carIgnorePending = !jointed && !ghost;

            // The jockey wheel (spec 13), for when it is parked: preloaded with the tow-ball load, damped on the effective
            // vertical mass at its clamp
            var jr = Jockey.Mount - com;
            float jockeyMass = 1f / (1f / Preset.Mass + jr.Z * jr.Z / Math.Max(1f, inertia.X) + jr.X * jr.X / Math.Max(1f, inertia.Z));
            _jockey = new Jockey(Preset.Mass * _gravity * tonguePercent / 100f, jockeyMass);
            string stickHow = Sticks(com, inertia);
            Lap("stick points");

            // The hitch: a ball, its anchors set by hand and meeting at once. Twist axis = up, so the joint's X is the
            // yaw: free to ±85°, a soft stop past it (its own spring from the yaw inertia round the hitch). Secondary
            // axis = right, so its Y is the pitch, ±30° soft. Its Z (up × right, along the trailer) is the roll: free.
            float pitchInertia = inertia.X + Preset.Mass * (com.Y * com.Y + com.Z * com.Z);
            float yawInertia = inertia.Y + Preset.Mass * (com.X * com.X + com.Z * com.Z);
            float wn = 2f * (float)Math.PI * LimitHz;
            float pitchSpring = pitchInertia * wn * wn, pitchDamper = 2f * LimitDamping * (float)Math.Sqrt(pitchSpring * pitchInertia);
            float yawSpring = yawInertia * wn * wn, yawDamper = 2f * LimitDamping * (float)Math.Sqrt(yawSpring * yawInertia);
            // The roll stop's spring from the roll inertia round the drawbar's line (forward through the coupling)
            float rollInertia = inertia.Z + Preset.Mass * (com.X * com.X + com.Y * com.Y);
            _rollSpring = rollInertia * wn * wn;
            _rollDamper = 2f * LimitDamping * (float)Math.Sqrt(_rollSpring * rollInertia);
            // capped by the trailer's own (twice its weight × its half track) and by half the car's righting moment (its
            // weight × half its track), so the trailer can never throw the car over
            float carRighting = _carMass * _gravity * Math.Max(0.3f, _carWheels.Track / 2f);
            _rollMaxTorque = Math.Min(RollStopTimes * Preset.Mass * _gravity * l.WheelX, 0.5f * carRighting);
            string jointNotes = "";
            // Hitched again: the coupling a little off the hitch, the joint's linear limit the gap and shrinking to none
            // over 0.5 s (Step), then locked
            var gap = hitchWorld - origin;
            _gap0 = _place != null && _place.Hitch ? gap.Length() : 0f;
            _closeSeconds = HitchLogic.CloseSeconds(_gap0);
            _closing = _gap0 > 0.002f;
            if (jointed)
            {
                _joint = _go.AddComponent<ConfigurableJoint>();
                _joint.autoConfigureConnectedAnchor = false;
                _joint.anchor = new Vector3(0f, 0f, 0f);
                _joint.axis = new Vector3(0f, 1f, 0f);
                _joint.secondaryAxis = new Vector3(1f, 0f, 0f);
                _joint.connectedBody = _carBody;
                _joint.connectedAnchor = U(_hitchCar);
                var linear = _closing ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
                if (_closing)
                    _joint.linearLimit = new SoftJointLimit { m_Limit = _gap0 + 0.005f };
                _joint.xMotion = linear;
                _joint.yMotion = linear;
                _joint.zMotion = linear;
                _joint.angularXMotion = ConfigurableJointMotion.Limited;    // twist round up: yaw, a soft stop at ±85°
                _joint.angularYMotion = ConfigurableJointMotion.Limited;    // round right: pitch, ±30° soft
                _joint.angularZMotion = ConfigurableJointMotion.Free;       // round up × right (along the trailer): roll
                _joint.lowAngularXLimit = new SoftJointLimit { m_Limit = -YawSoftFrom };
                _joint.highAngularXLimit = new SoftJointLimit { m_Limit = YawSoftFrom };
                _joint.angularXLimitSpring = new SoftJointLimitSpring { m_Spring = yawSpring, m_Damper = yawDamper };
                _joint.angularYLimit = new SoftJointLimit { m_Limit = PitchLimit };
                _joint.angularYZLimitSpring = new SoftJointLimitSpring { m_Spring = pitchSpring, m_Damper = pitchDamper };
                _joint.enableCollision = false;
                try
                {
                    _joint.enablePreprocessing = true;
                }
                catch (Exception e)
                {
                    jointNotes += $"; enablePreprocessing not set ({e.Message})";
                }
                _joint.projectionMode = JointProjectionMode.PositionAndRotation;
                _joint.projectionDistance = 0.05f;
                _joint.projectionAngle = 5f;
            }

            // Now to the placed pose, round the coupling (the root's origin): the joint's zero stays the car's pose
            _go.transform.rotation = U(placed);
            Body.rotation = U(placed);
            Body.position = U(origin);
            Lap("the joint and the place");
            _hooks = TrailerHooks.Make(this, _go.transform, Layout, ghost ? "guest: " : "");
            Lap("winch points");

            if (jointed)
            {
                // At rest with the car: the car's velocity at the coupling, its spin
                var spin = _carBody.angularVelocity;
                Body.angularVelocity = spin;
                var atHitch = N(_carBody.GetPointVelocity(U(origin)));
                var worldCom = origin + N3.Transform(com, placed);
                Body.linearVelocity = U(atHitch - N3.Cross(N(spin), origin - worldCom));
                _carLamps = CarLamps.Of(_carRoot);
                Lap("the car's lamps");
                _dirt = Dirt.Of(_carRoot, out _dirtHow);
                Lap("the dirt probe");
                try
                {
                    _status = _carRoot.GetComponentInChildren<NetworkedVehicleStatus>(true);
                    if (_status != null)
                        _gearHow = $"the car's NetworkedVehicleStatus.GearboxGear under 0 (now {_status.GearboxGear})";
                }
                catch (Exception e)
                {
                    _status = null;
                    _gearHow = $"the car's motion only (its gear unread: {e.Message})";
                }
            }
            else
            {
                // Parked: held still until the ground under all its wheels answers (ParkedFrame); a drawn copy behind a car
                // is not parked
                _parked = !(ghost && _place.GhostHitched);
                _held = true;
                Body.isKinematic = true;
                if (_jockeyLook != null)
                    _jockeyLook.SetActive(_parked);
                if (ghost && !_parked)
                {
                    _carLamps = CarLamps.Of(_carRoot);
                    Lap("the car's lamps");
                    _dirt = Dirt.Of(_carRoot, out _dirtHow);
                    Lap("the dirt probe");
                }
            }
            LastCoupling = origin;
            LastRotation = placed;
            if (ghost)
            {
                // Nothing of the physics step: drawn by DrawGhost from the host's list and this game's drawn car
                _ghostFrom = _ghostTo = _ghostAt = origin;
                _ghostFromRot = _ghostToRot = _ghostRot = placed;
                _ghostEase = 1f;
                if (_parked)
                    _jockey?.Find(this, origin, placed);
                MelonLogger.Msg($"Test Trailer: guest: a drawn copy of size {Preset.Name} {(_parked ? $"parked at {Measure.F(origin)}" : $"behind '{Car.Name}'")} " +
                                $"(no physics: its collider off, its body kinematic; looks: {looksHow}; the Z from '{Car.Name}''s hitch, step {l.Step:+0.000;-0.000;0.000} m)");
                MelonLogger.Msg($"Test Trailer: guest: lamps: {_lampsHow}; {(_carLamps != null ? $"following '{Car.Name}' as this game shows it" : "off (parked)")}");
                return true;
            }

            // The step's dt: the add-on's own (DeltaTime × DeltaTimeMultiplier) if readable, else the runner's DeltaTime
            string dtHow;
            try
            {
                float own = _addOn.PhysicsSimulationDeltaTime;
                _dtFromAddOn = own > 0f && own < 1f;
                dtHow = _dtFromAddOn ? $"the add-on's PhysicsSimulationDeltaTime ({own:0.0000} s)" : $"the runner's DeltaTime (the add-on's reads {own})";
            }
            catch (Exception e)
            {
                _dtFromAddOn = false;
                dtHow = $"the runner's DeltaTime (the add-on's PhysicsSimulationDeltaTime unread: {e.Message})";
            }

            // In step with Fusion: the wheels once per physics step, from the add-on's OnBeforeSimulate
            try
            {
                _step = Step;
                _hook = _step;
                _addOn.add_OnBeforeSimulate(_hook);
                _subscribed = true;
                // The poses after each finished step, for the trailer's own interpolation (Visuals)
                try
                {
                    _after = After;
                    _afterHook = _after;
                    _addOn.add_OnAfterSimulate(_afterHook);
                    _afterSubscribed = true;
                    _afterHow = "recorded in the add-on's OnAfterSimulate";
                }
                catch (Exception e)
                {
                    _afterHow = $"recorded at the start of OnBeforeSimulate (OnAfterSimulate not joined: {e.Message})";
                }
            }
            catch (Exception e)
            {
                refusal = $"could not join Fusion's physics step (RunnerSimulatePhysicsBase.add_OnBeforeSimulate): {e.Message}";
                say = "Test trailer: could not join the physics step";
                return false;
            }
            Lap("joining Fusion's step");
            Visuals();
            Lap("the first drawing (lamps, halos)");

            MelonLogger.Msg($"Test Trailer: size {Preset.Name} {(jointed ? $"hitched to '{Car.Name}' ({_carMass:0} kg)" : $"built parked, the looks and the Z from '{Car.Name}'")}: {Preset.Mass:0} kg, body {Preset.Length} x {Preset.Width} x {Preset.Height} m " +
                            $"{(l.Chamfered ? $"(lower edges chamfered {l.ChamferSize:0.00} m, the collider too; the rails as long as the flat bottom, square ends)" : "")}" +
                            $"{(Preset.Model != null ? $"(the author's model '{Preset.Model.Name}', drawbar {Preset.Drawbar:0.000} m to its front)" : Preset.ModelWhy != null ? $"(the box: the model was not read – {Preset.ModelWhy})" : "")}; " +
                            $"floor {l.FloorY - l.Ground:0.000} m over the ground on its axle{(l.Axles.Length > 1 ? "s" : "")} (axle centre {l.AxleY - l.Ground:0.000} m + springs {Layout.Springs}{(l.Lift > 0f ? $" + lift {l.Lift:0.00}" : "")} + frame {Layout.Frame}), " +
                            $"{(l.Lift > 0f ? $"lift 4\": the step would be {l.UnliftedStep:0.00} m, over {Layout.LiftAt}" : $"no lift (the step under {Layout.LiftAt} m)")}; " +
                            $"drawbar line {l.LineY - l.Ground:0.000} m, step {l.Step:+0.000;-0.000;0.000} m over {Math.Abs(l.Step):0.000} m (Z, 45°), the hitch {-l.Ground:0.000} m over the ground; " +
                            $"coupling at {Measure.F(_hitchCar)} car space – {hitch.Source}; ground ({ground.How})");
            MelonLogger.Msg($"Test Trailer: wheels: one set, radius {w.Radius:0.000} m, from {w.From} (the car's rear wheel r {w.CarRadius:0.000} m, width {w.CarWidth:0.000} m, scaled by {w.Scale:0.000}), " +
                            $"width {w.Width:0.000} m, travel {w.Travel:0.00} m (the car's {_carWheels.Travel:0.00}), " +
                            $"{_wheels.Length} of them at ±{l.WheelX:0.000} m (the car's track {w.Track:0.000}), axle{(l.Axles.Length > 1 ? "s" : "")} at z {string.Join(", ", Array.ConvertAll(l.Axles, z => z.ToString("0.000")))}{(l.Axles.Length > 1 ? $" ({l.Spacing:0.00} m apart{(Preset.Model != null ? ", the model's" : $": the wheel's diameter + {Layout.TandemGap} m, at least {Layout.TandemSpacing}")})" : "")}; " +
                            $"springs {_wheels[0].SpringOmega / (2f * Math.PI):0.00} Hz on the load (ω {_wheels[0].SpringOmega:0.00} rad/s, sag {_wheels[0].StaticCompression:0.000} m, travel {_wheels[0].Travel:0.000} m{(_wheels[0].SpringOmega < Wheel.Omega - 1e-3f ? $", softer for its light load {_wheels[0].Load:0} kg a wheel (spec 25: {Gains.LightHz} Hz at {Gains.LightLoad:0} kg and under, {Gains.HeavyHz} at {Gains.HeavyLoad:0} and over), the bump stop's ramp from +{_wheels[0].BumpFrom:0.00} m" : "")}{(_wheels[0].AntiRollRate > 0f ? $", an anti-roll link across the axle {_wheels[0].AntiRollRate:0} N/m (spec 33)" : "")}); looks: {looksHow}");
            MelonLogger.Msg($"Test Trailer: wheels: side from the car's wheel ({_carWheels.SideHow}), base rotation identity (left) / 180° about up (right); " +
                            $"{(_wheelNotes.Count > 0 ? string.Join("; ", _wheelNotes) : "no copies")}; scale the source's absolute × {w.Scale:0.000}; spin about the axle each drawn frame from the ground speed; " +
                            $"bump stop at +{Wheel.BumpRise:0.00} m over static ({bumpHow}), fenders {Layout.FenderGap} m over the static wheel top; stick points {stickHow}");
            MelonLogger.Msg($"Test Trailer: grip: tyre {tireHow}; surfaces {surfaceHow}; friction used = the tyre's lateral peak (sticking) or limit (sliding) friction × the surface's grip");
            MelonLogger.Msg($"Test Trailer: mass: CoM {Measure.F(com)} trailer space, {com.Y - l.FloorY:0.000} m over the floor ({(com.Y - l.FloorY) / Preset.Height:0.00} of the body's height; " +
                            $"chassis {Layout.ChassisShare:P0}, shell {Layout.ShellShare:P0}, load {Layout.LoadShare:P0} packed {l.LoadHeight:0.00} m high{(Math.Abs(l.LoadZ) > 0.005f ? $", its middle {l.LoadZ:+0.00;-0.00} m along the body" : "")}), {com.Y - l.Ground:0.000} m over the ground; " +
                            $"turns over on a side slope at {Degrees(Math.Atan2(l.WheelX, com.Y - l.Ground)):0.0}° standing (the car: {CarTipHow(hitchWorld, l)}), " +
                            $"static tow-ball load {tonguePercent:0.0} % ({Preset.Mass * tonguePercent / 100f:0} kg), {wheelLoad:0} kg a wheel; inertia {Measure.F(inertia)} (boxes); " +
                            $"interpolation None, ContinuousSpeculative, solver 12/4, maxDepenetrationVelocity 1, maxAngularVelocity 7; " +
                            $"collider: {colliderHow}; {ignoreLine}; {terrainLine}");
            if (jointed)
                SayCarCheck(hitch, ground, tireHow);
            if (jointed)
            MelonLogger.Msg($"Test Trailer: hitch: ball joint, axis up (joint X = yaw: free to ±{YawSoftFrom:0}°, then a soft stop, spring {yawSpring:0} damper {yawDamper:0} from {yawInertia:0} kg·m²; " +
                            $"detached past {Jackknife:0}°), secondary axis right (joint Y = pitch ±{PitchLimit:0}° soft, spring {pitchSpring:0} damper {pitchDamper:0} from {pitchInertia:0} kg·m²; " +
                            $"{LimitHz} Hz, ζ {LimitDamping}), Z = roll free in the joint; roll stop: free to ±{RollFree:0}° against the car, then {_rollSpring:0} N·m/rad, " +
                            $"{_rollDamper:0} N·m·s/rad from {rollInertia:0} kg·m² round the drawbar's line, the spring at most {_rollMaxTorque:0} N·m, with the damper {1.5f * _rollMaxTorque:0} (the car's righting moment {carRighting:0}), on the trailer and back on the car; projection position+rotation 0.05 m / 5°; connectedMassScale 1{jointNotes}; " +
                            $"the joint's zero at the car's pose, the trailer then placed pitched {pitch:0.0}° and rolled {roll:0.0}° to the car" +
                            (placeHow != null ? $"; {placeHow}" : ""));
            MelonLogger.Msg($"Test Trailer: wheels at {(jointed ? "hitching" : "building")}{lines}");
            if (_place != null && _place.Hitch)
                MelonLogger.Msg($"Test Trailer: hitched again by '{Car.Name}' (gap {_gap0:0.000} m: {Math.Sqrt(gap.X * gap.X + gap.Z * gap.Z):0.000} across, {gap.Y:+0.000;-0.000;0.000} in height, " +
                                $"closed over {_closeSeconds:0.0} s by the joint's linear limit, then locked; the joint centred on the car: made at the car's pose and turned back to the trailer's, " +
                                $"{Yaw(carRotation, placed):+0.0;-0.0;0.0}° to it; the Z rebuilt for this car's hitch: step {l.Step:+0.000;-0.000;0.000} m{(l.Lift > 0f ? ", lifted 0.10" : "")})");
            if (!jointed)
                MelonLogger.Msg($"Test Trailer: parked build: {placeHow}; held still (kinematic) until the ground under all its wheels answers; jockey wheel {_jockey.Describe()}");
            if (jointed)
                MelonLogger.Msg($"Test Trailer: brake: {BrakeHow()}");
            MelonLogger.Msg($"Test Trailer: dirt: {_dirtHow}; our material copies hold {_damageHow}");
            MelonLogger.Msg($"Test Trailer: tracks: {_tracksHow}");
            if (!_carUnitsTold)
            {
                _carUnitsTold = true;
                MelonLogger.Msg($"Test Trailer: car units: the trailer's meshes drawn ×100 from an origin at ground + {Look.CarOriginOverGround} m (as the car's body: its mesh 0.01-unit, " +
                                $"its node scale 100), for the car shader's dirt by height: the body and frame from {Measure.F(_carOrigin)} in the trailer's space, " +
                                $"{_carUnitMeshes.Count} meshes in all (the moving parts from their own pivots); colliders in metres on their own object");
            }
            MelonLogger.Msg($"Test Trailer: stands: {_standsHow}");
            MelonLogger.Msg($"Test Trailer: lamps: {_lampsHow}; {(_carLamps != null ? $"tail/brake from {_carLamps.Tail.How}/{_carLamps.Brake.How}, reverse from {_carLamps.Reverse.How} ({_carLamps.How})" : "off (parked)")}");
            MelonLogger.Msg($"Test Trailer: steps with Fusion: {_addOn.GetIl2CppType().Name}.OnBeforeSimulate ({addOnWhere}), dt {dtHow}; the poses for drawing {_afterHow}; " +
                            $"ground layers 0x{GroundMask:X}");
            return true;
        }

        // Hitched again or parked at a place of its own (spec 13): the coupling where the place's ground point puts it for
        // this car's Z, the rotation as it stood; with Search, moved up to 2 m aside (and up or down with the ground there)
        // to the first place where nothing stands; each wheel's ground for the log (a hitched one must have some)
        private bool PlaceAt(N3 hitchWorld, out NQ placed, out N3 origin, StringBuilder lines, out string how, out string refusal, out string say)
        {
            refusal = say = null;
            placed = NQ.Normalize(_place.Rotation);
            origin = _place.Base - N3.Transform(new N3(0f, Layout.Ground, 0f), placed);
            var euler = U(placed).eulerAngles;
            how = $"at {Measure.F(_place.Base)} (the ground under its coupling), yaw {euler.y:0.0}°, pitch {Signed(euler.x):+0.0;-0.0;0.0}°, roll {Signed(euler.z):+0.0;-0.0;0.0}°";
            // Loaded (or rebuilt) from a kept pose: the ground found from above, and the trailer put on it when the kept
            // height is under it (0.0.11 kept a pose taken while the world was going, 2 m under the ground)
            if (_place.Search && !_place.Ghost)
            {
                if (FromAbove(origin, placed, out var above, out var aboveRot, out string aboveHow, lift: true))
                {
                    origin = above;
                    placed = aboveRot;
                    how += "; " + aboveHow;
                    MelonLogger.Msg($"Test Trailer: loaded: {aboveHow}");
                }
                else if (aboveHow != null)
                    MelonLogger.Msg($"Test Trailer: loaded: {aboveHow}; built where it was kept, held until its own rays find ground");
            }
            if (_place.Search)
            {
                if (!FreeSpot(ref origin, placed, out string moved))
                {
                    refusal = $"no free place within 2 m of where it was ({moved} in the way)";
                    say = "No room for your trailer where it was";
                    return false;
                }
                how += moved;
            }
            var up = N3.Transform(Up, placed);
            var forward = N3.Transform(Forward, placed);
            int grounded = 0;
            foreach (var wheel in _wheels)
            {
                var mount = origin + N3.Transform(wheel.Mount, placed);
                if (wheel.Find(this, mount, up, forward, SpawnReach))
                {
                    grounded++;
                    wheel.Refresh(this);
                    lines.Append($"; {wheel.Name} '{GroundName(wheel.GroundId)}' compression {wheel.Compression * 100f:0.0} cm (static {wheel.StaticCompression * 100f:0.0}), {wheel.Surface} grip {wheel.Grip:0.00}");
                }
                else
                    lines.Append($"; {wheel.Name} no ground within {SpawnReach} m past its travel");
            }
            if (_place.Hitch && grounded == 0)
            {
                refusal = "no ground under the trailer's wheels where it stands";
                say = "No ground under the trailer";
                return false;
            }
            return true;
        }

        private static float Signed(float degrees) => degrees > 180f ? degrees - 360f : degrees;

        private bool FreeSpot(ref N3 origin, NQ placed, out string moved)
        {
            var right = N3.Transform(Right, placed);
            var ahead = N3.Transform(Forward, placed);
            right.Y = 0f;
            ahead.Y = 0f;
            right = right.LengthSquared() > 1e-6f ? N3.Normalize(right) : Right;
            ahead = ahead.LengthSquared() > 1e-6f ? N3.Normalize(ahead) : Forward;
            var tries = new List<N3> { N3.Zero };
            foreach (float d in new[] { 0.5f, 1f, 1.5f, 2f })
            {
                tries.Add(right * d);
                tries.Add(-right * d);
                tries.Add(-ahead * d);
                tries.Add(ahead * d);
            }
            var basePoint = origin + N3.Transform(new N3(0f, Layout.Ground, 0f), placed);
            string first = null;
            foreach (var t in tries)
            {
                var at = origin + t;
                if (t != N3.Zero)
                {
                    // the ground there: the place follows it, at most 2 m up or down
                    var p = basePoint + t;
                    if (!Below(p + new N3(0f, 3f, 0f), new N3(0f, -1f, 0f), 6f, out float distance))
                        continue;
                    float rise = 3f - distance;
                    if (Math.Abs(rise) > 2f)
                        continue;
                    at.Y += rise;
                }
                if (Room(placed, at, out string blocker))
                {
                    moved = t == N3.Zero ? "" : $", moved {t.Length():0.0} m aside and {at.Y - origin.Y:+0.00;-0.00;0.00} m up to a free place (was {first} in the way)";
                    origin = at;
                    return true;
                }
                first ??= blocker;
            }
            moved = first ?? "something";
            return false;
        }

        // Each wheel's bump stop from its effective vertical mass – the body free: 1 / (1/M + z²/Ix + x²/Iz) for the wheel's
        // place round the centre of mass – and the physics step's dt
        // The stick points' springs (spec 15) on the effective mass the body offers at each contact, across and along:
        // 1 / (1/M + Σ (r × n)ᵢ² / Iᵢ) for the contact r round the centre of mass, the inertia's principal axes being the
        // trailer's; shared by the contacts that push the same way: hitched ÷ the wheels, parked ÷ the wheels and the jockey
        // wheel (their braked stick points and the jockey's all hold the body at once), so the parked system too stays
        // within ω·dt ≤ 0.5 and c·dt/m ≤ 0.5
        private string Sticks(N3 com, N3 inertia)
        {
            float dt = StepDt();
            // Hitched each wheel's effective mass ÷ the wheels; parked every in-plane stick point holds the one body at once:
            // the braked wheels (across and along), the jockey wheel and the stands (one gain for both ways each), each
            // contact's effective mass ÷ D, D the count of all those in-plane directions, then ÷ more if the sum over them on
            // the smallest of those masses would still pass ω·dt 0.5 or c·dt/m 0.5 (Pure/Gains.cs, Gains.Shared)
            var contacts = Array.ConvertAll(_wheels, w => w.RestContact);
            var jockeyAt = Jockey.Mount - new N3(0f, -Layout.Ground, 0f);
            var feet = _stands.ConvertAll(st => st.FootBottom(0f));
            var shared = Gains.Shared(Preset.Mass, com, inertia, contacts, jockeyAt, feet, dt);
            float least = float.MaxValue, leastAlong = float.MaxValue, load = 0f;
            for (int i = 0; i < _wheels.Length; i++)
            {
                _wheels[i].SetStick(shared.Across[i], shared.Along[i], dt);
                least = Math.Min(least, shared.Across[i]);
                leastAlong = Math.Min(leastAlong, shared.Along[i]);
                load = _wheels[i].Load;
            }
            var share = shared.Parked;
            float directions = share.Directions, smallest = share.Smallest, divisor = share.Divisor;
            for (int i = 0; i < _wheels.Length; i++)
                _wheels[i].SetParkedStick(shared.ParkedAcross[i], shared.ParkedAlong[i], dt);
            float jockey = shared.Jockey;
            _jockey?.SetStick(jockey, dt);
            int vertical = shared.Vertical;
            for (int i = 0; i < _stands.Count; i++)
                _stands[i].SetGains(shared.StandVertical[i], shared.StandPlane[i], dt);
            float leastParked = smallest / divisor;
            string parkedHow = $"parked: {directions:0} in-plane directions share the body (÷ {divisor:0.0}): the whole system's worst ω·dt " +
                               $"{share.WorstOmegaDt:0.00}, c·dt/m {share.WorstDamp:0.00} on the smallest {smallest:0} kg; a contact's smallest {leastParked:0} kg, " +
                               $"the jockey wheel's {jockey:0} kg{(_stands.Count > 0 ? $", the stands' vertical ÷ {vertical}" : "")}";
            var (k, c, omega, zeta) = Wheel.StickGains(least, dt);
            return $"on the effective mass at each contact, hitched the smallest {least:0} kg across and {leastAlong:0} kg along a wheel (its load {load:0} kg; " +
                   $"÷ {shared.HitchedAcross.Divisor:0.00} across, ÷ {shared.HitchedAlong.Divisor:0.00} along: the wheels' sum at worst ω·dt {Math.Max(shared.HitchedAcross.WorstOmegaDt, shared.HitchedAlong.WorstOmegaDt):0.00}, " +
                   $"c·dt/m {Math.Max(shared.HitchedAcross.WorstDamp, shared.HitchedAlong.WorstDamp):0.00}): " +
                   $"{omega / (2f * Math.PI):0.00} Hz, ζ {zeta:0.00}, across {k:0} N/m and {c:0} N·s/m (ω·dt {omega * dt:0.00}, c·dt/m {c * dt / Math.Max(1f, least):0.00} at dt {dt:0.000} s); " +
                   parkedHow;
        }

        // The step's dt as the step itself will take it (Dt): the add-on's PhysicsSimulationDeltaTime, else the runner's
        // DeltaTime, else the game's 50 Hz
        private float StepDt()
        {
            try
            {
                float own = _addOn != null ? _addOn.PhysicsSimulationDeltaTime : 0f;
                if (own > 0f && own < 1f)
                    return own;
            }
            catch (Exception)
            {
                // the runner's then
            }
            try
            {
                float read = _runner.DeltaTime;
                if (read > 0f && read < 1f)
                    return read;
            }
            catch (Exception)
            {
                // 50 Hz, the game's
            }
            return 0.02f;
        }

        private string Bumps(N3 com, N3 inertia)
        {
            // the same dt the step will use (the add-on's), as the stick points'
            float dt = StepDt();
            float least = float.MaxValue;
            Wheel weakest = null;
            foreach (var wheel in _wheels)
            {
                float mass = Gains.Vertical(Preset.Mass, com, inertia, wheel.Mount);
                wheel.SetBump(mass, dt);
                if (mass < least)
                {
                    least = mass;
                    weakest = wheel;
                }
            }
            return weakest == null ? "no wheels"
                : $"a linear ramp from +{weakest.BumpFrom:0.00} m, stiffness {weakest.BumpStiffness:0} N/m and damper {weakest.BumpDamper:0} N·s/m (ζ {Wheel.BumpZeta}) " +
                  $"from the smallest effective wheel mass {least:0} kg ({weakest.Name}), ω·dt {weakest.BumpOmegaDtActual:0.00} at dt {dt:0.000} s; " +
                  $"all of a wheel's force at most {Wheel.MaxTimes} × its weight; absorbing: on rebound only {Wheel.BumpRebound} of its spring pushes back; " +
                  $"shocks (spec 20) rebound {Wheel.ReboundTimes} × compression within c·dt/m {Wheel.DampDt}: {weakest.Shock(dt)}";
        }

        private static NQ Rotation(NQ car, float pitch, float roll) =>
            car * NQ.CreateFromAxisAngle(Right, pitch * (float)Math.PI / 180f) * NQ.CreateFromAxisAngle(Forward, roll * (float)Math.PI / 180f);

        // The boxes' inertia round the centre of mass (Trailer Lab's BoxInertia), as the mass is split (spec 10): the
        // chassis with its axles and wheels (20 %) at the rails' middle, the shell (15 %) as the body's box, the load
        // (65 %) packed on the floor
        private N3 Inertia(N3 com) => Gains.Inertia(Layout, com);

        // --- grip ----------------------------------------------------------------------------------------------------
        // The car's tyre: its rear left wheel's friction as the car drives now (VehicleBase.GetWheelTireFriction, a
        // TireFrictionStandard; TireShop may have changed it), else its tyre data asset. VPP's own slip-to-force model
        // (GetTireForce with the wheel's ContactPatch) is native and wants the car's per-wheel state, so the trailer uses
        // the same coefficients in a stick-slip model instead: lateral peak friction while sticking, limit friction while
        // sliding, sticking again under the max adherent velocity.
        private string Tire()
        {
            string how = "defaults (peak 1.0, limit 0.9, adherent 0.3 m/s): the car's tyre unread";
            int index = -1;
            Il2CppReferenceArray<VehicleBase.WheelState> states = null;
            try
            {
                states = _vehicle != null ? _vehicle.m_wheelState : null;
                var rearLeft = _carWheels.Left;
                for (int i = 0; states != null && rearLeft != null && i < states.Length; i++)
                {
                    var state = states[i];
                    if (state != null && state.wheelCol != null && state.wheelCol.Pointer == rearLeft.Pointer)
                        index = i;
                }
                TireFrictionStandard.Settings settings = null;
                string from = null;
                if (index >= 0)
                {
                    var friction = _vehicle.GetWheelTireFriction(index);
                    var standard = friction != null ? friction.TryCast<TireFrictionStandard>() : null;
                    settings = standard != null ? standard.settings : null;
                    from = settings != null ? $"the car's wheel {index} (rear left) as it drives now"
                        : $"the car's wheel {index} has {(friction != null ? friction.GetIl2CppType().Name : "no friction")}";
                }
                if (settings == null)
                {
                    var controller = _carRoot.GetComponent<VPVehicleController>();
                    var data = controller != null ? controller.tireData : null;
                    settings = data != null ? data.tireSettings : null;
                    from = (from != null ? from + "; " : "") + (settings != null ? "the car's tyre data asset" : "no tyre data asset");
                }
                if (settings != null && settings.lateralPeakFriction > 0.05f && settings.lateralPeakFriction < 3f)
                {
                    TirePeak = settings.lateralPeakFriction;
                    TireSlide = settings.lateralLimitFriction > 0.05f ? Math.Min(settings.lateralLimitFriction, TirePeak) : TirePeak * 0.9f;
                    AdherentSpeed = Math.Clamp(settings.maxAdherentVelocity, 0.05f, 1f);
                    how = $"{from}: lateral peak {settings.lateralPeakFriction:0.000} at {settings.lateralPeakSlip:0.0}°, limit {settings.lateralLimitFriction:0.000} at {settings.lateralLimitSlip:0.0}°, " +
                          $"max adherent velocity {settings.maxAdherentVelocity:0.00} m/s, nominal load {settings.nominalLoad:0} N";
                }
                else
                    how = $"{from}: {how}";
            }
            catch (Exception e)
            {
                how += $" ({e.GetType().Name}: {e.Message})";
            }
            // The car's own grip on its own ground now, to compare with what the trailer's wheels read
            try
            {
                if (index >= 0)
                {
                    var state = states[index];
                    var grip = state.dynamicGrip;
                    var config = grip != null ? grip.GroundMaterial : null;
                    _fallbackGrip = grip != null && grip.Grip > 0f ? grip.Grip : 1f;
                    _fallbackSurface = $"the car's own: {(config != null ? config.name : "?")}";
                    how += $"; the car's rear left now: tireForceMult {state.tireForceMult:0.000}, grip {(grip != null ? grip.Grip : 0f):0.000} " +
                           $"(target {(grip != null ? grip.TargetGrip : 0f):0.000}, tyre tier +{(grip != null ? grip.TierAdditionalGrip : 0f):0.000}) on '{(config != null ? config.name : "?")}' " +
                           $"(its Grip {(config != null ? config.Grip : 0f):0.000})";
                }
            }
            catch (Exception e)
            {
                how += $"; the car's own grip unread ({e.Message})";
            }
            return how;
        }

        private string Surfaces()
        {
            try
            {
                _manager = _vehicle != null ? _vehicle.groundMaterialManager : null;
                return _manager != null ? $"from the car's ground material manager ({_manager.GetIl2CppType().Name}.GetGroundMaterial at each wheel's contact)"
                    : "unread: the car has no ground material manager, every wheel takes the car's own grip";
            }
            catch (Exception e)
            {
                _manager = null;
                return $"unread ({e.Message}): every wheel takes the car's own grip";
            }
        }

        // The surface under a wheel: the game's own ground material for its collider and point, its Grip (a failure once
        // and every wheel takes the car's own grip from then on). GetGroundMaterial hands back a GroundMaterial the car's
        // wheels share and sets its current terrain layer and physic material (its native code is not readable), so the
        // writable fields of every material the car can be reading – its wheels' own, the manager's fallback, any the
        // trailer was handed before – are saved before the call and put back right after it.
        private GroundMaterialHit _hit;
        private readonly Dictionary<IntPtr, GroundMaterial> _materials = new();
        private readonly List<(GroundMaterial material, TerrainLayer layer, PhysicsMaterial physic, Il2CppSystem.Object custom)> _saved = new();

        public void Surface(Wheel wheel)
        {
            if (_surfaceBroken || _manager == null || _vehicle == null)
            {
                wheel.Grip = _fallbackGrip;
                wheel.Surface = _fallbackSurface;
                return;
            }
            try
            {
                if (!_colliders.TryGetValue(wheel.GroundId, out var collider) || collider == null)
                {
                    wheel.Grip = _fallbackGrip;
                    wheel.Surface = "?";
                    return;
                }
                _hit ??= new GroundMaterialHit();
                _hit.collider = collider;
                _hit.physicMaterial = collider.sharedMaterial;
                _hit.hitPoint = U(wheel.Contact);
                Save();
                GroundMaterial material;
                try
                {
                    material = _manager.GetGroundMaterial(_vehicle, _hit);
                    var config = material != null ? material.Config : null;
                    if (config == null)
                    {
                        wheel.Grip = _fallbackGrip;
                        wheel.Surface = "no ground material";
                    }
                    else
                    {
                        wheel.Grip = config.Grip > 0f ? config.Grip : _fallbackGrip;
                        var layer = material.CurrentTerrainLayer;
                        wheel.Surface = config.name + (layer != null ? "/" + layer.name : "");
                    }
                }
                finally
                {
                    Restore();
                }
                if (material != null && !_materials.ContainsKey(material.Pointer))
                    _materials[material.Pointer] = material;
            }
            catch (Exception e)
            {
                _surfaceBroken = true;
                wheel.Grip = _fallbackGrip;
                wheel.Surface = _fallbackSurface;
                MelonLogger.Warning($"Test Trailer: the ground material unread ({e.GetType().Name}: {e.Message}); every wheel takes the car's own grip ({_fallbackGrip:0.00}) from now");
            }
        }

        private void Save()
        {
            _saved.Clear();
            var seen = new HashSet<IntPtr>();
            void Add(GroundMaterial m)
            {
                if (m == null || !seen.Add(m.Pointer))
                    return;
                _saved.Add((m, m.CurrentTerrainLayer, m.CurrentPhysicMaterial, m.customData));
            }
            var states = _vehicle.m_wheelState;
            for (int i = 0; states != null && i < states.Length; i++)
                if (states[i] != null)
                    Add(states[i].groundMaterial);
            Add(_manager.fallback);
            foreach (var m in _materials.Values)
                Add(m);
        }

        private void Restore()
        {
            foreach (var (material, layer, physic, custom) in _saved)
            {
                material.CurrentTerrainLayer = layer;
                material.CurrentPhysicMaterial = physic;
                material.customData = custom;
            }
            _saved.Clear();
        }

        // --- looks ----------------------------------------------------------------------------------------------------
        // The body and drawbar mesh, and the car's own wheels as it wears them now (its rear left and right drawn wheels
        // copied, colliders taken off), on an object of their own
        private readonly List<Transform> _axleLooks = new();
        private readonly List<(int axle, float side, float end, Transform look)> _leaves = new();
        // What the copies dropped of their sources, for the log
        private readonly List<string> _wheelNotes = new();

        // Spec 45: what was taken from the car, gathered as it is built
        private readonly CarCheck _check = new();

        private string Looks()
        {
            _look = new GameObject("TestTrailerLook");
            SceneManager.MoveGameObjectToScene(_look, _carRoot.gameObject.scene);
            _look.layer = _carRoot.gameObject.layer;
            _look.transform.position = _go.transform.position;
            _look.transform.rotation = _go.transform.rotation;
            var material = Look.MakeMaterial(_carRoot, out string materialHow);
            Lap("the material");
            _assets.Add(material);
            _damageHow = Look.DamageTextures(material);
            Lap("the damage textures");
            _carOrigin = new N3(0f, Layout.Ground + Look.CarOriginOverGround, Layout.BodyCentre.Z);
            var bodyMesh = CarMesh(Look.ToMesh(Look.Body(Layout), "TestTrailer"), _carOrigin);
            _assets.Add(bodyMesh);
            var bodyPart = Part("Body", bodyMesh, material, _look.transform);
            bodyPart.transform.localPosition = U(_carOrigin);
            _bodyRenderer = bodyPart.GetComponent<MeshRenderer>();
            Lap("the body's mesh");
            string modelHow = "";
            if (Preset.Model != null)
                modelHow = ModelLook(material) + "; ";
            Lap("the model (masks)");
            Mesh fallback = null;
            int copied = 0;
            foreach (var wheel in _wheels)
            {
                var holder = new GameObject("Wheel " + wheel.Name);
                holder.layer = _look.layer;
                holder.transform.SetParent(_look.transform, false);
                wheel.Visual = holder.transform;
                bool left = wheel.Mount.X < 0f;
                var source = left ? _carWheels.LeftLook : _carWheels.RightLook;
                if (CopyWheel(source, left ? _carWheels.LeftUpdater : _carWheels.RightUpdater, left, holder.transform))
                {
                    copied++;
                    continue;
                }
                if (fallback == null)
                {
                    fallback = CarMesh(Look.ToMesh(Look.Wheel(wheel.Radius, wheel.Width), "TestTrailerWheel"), N3.Zero);
                    _assets.Add(fallback);
                }
                Part("Tyre", fallback, material, holder.transform);
            }
            Lap("the car's wheels copied");
            _check.Wheels = _wheels.Length;
            _check.WheelsCopied = copied;
            _check.DrawnRadius = copied > 0 ? DrawnRadius(_wheels[0].Visual) : 0f;
            string spareHow = Spares(material, ref fallback);
            Lap("spares");
            // the car's mud flaps (spec 47)
            _flaps = Flaps.Make(_look.transform, Layout);
            _flaps?.Follow(_carRoot, _clock.Elapsed.TotalSeconds);
            Lap("the mud flaps");
            // the wheels' tracks in mud and snow (spec 21): copies of the car's own wheel trax object
            _tracks = Tracks.Make(_carRoot, _carWheels, _wheels, _look.transform, Layout.Wheels.Scale, out _tracksHow);
            Lap("tracks (probe)");
            // The axles with their leaf springs, drawn with the wheels: they follow the compression
            var axleMesh = CarMesh(Look.ToMesh(Look.Axle(Layout), "TestTrailerAxle"), N3.Zero);
            _assets.Add(axleMesh);
            _axleLooks.Clear();
            for (int i = 0; i < Layout.Axles.Length; i++)
                _axleLooks.Add(Part($"Axle {i + 1}", axleMesh, material, _look.transform).transform);
            var unit = CarMesh(Look.ToMesh(Look.Unit(), "TestTrailerLeaf"), N3.Zero);
            _assets.Add(unit);
            _leaves.Clear();
            for (int i = 0; i < Layout.Axles.Length; i++)
                foreach (float side in new[] { -1f, 1f })
                    foreach (float end in new[] { -1f, 1f })
                        _leaves.Add((i, side, end, Part($"Leaf {i + 1} {(side < 0f ? "left" : "right")} {(end < 0f ? "back" : "front")}", unit, material, _look.transform).transform));
            Lap("axles and leaves");
            try
            {
                _lampsHow = Lamps(material);
            }
            catch (Exception e)
            {
                _lampsHow = $"none: they could not be made ({e.GetType().Name}: {e.Message})";
                _lamps = null;
            }
            Lap("the trailer's lamps");
            JockeyLook(material, unit);
            Lap("the jockey wheel");
            _standsHow = StandsLook(material, unit);
            Lap("the stands");
            return $"{copied} of {_wheels.Length} wheels the car's own drawn wheels ({_stripped} other components taken off the copies, {_blocks.Count} renderers' property blocks copied)" +
                   $"{(copied < _wheels.Length ? $", {_wheels.Length - copied} plain" : "")}; {spareHow}{modelHow}material {materialHow}";
        }

        // The model's spare wheels: the car's left rear wheel as the trailer wears it, its outer face to the back, its inner
        // face against the body where the author's spare hung
        private string Spares(Material material, ref Mesh fallback)
        {
            if (Preset.Model == null || Preset.Model.Spares.Length == 0)
                return "";
            int copied = 0;
            var w = Layout.Wheels;
            string spareHow = null;
            var spareSource = Measure.RearSpare(_carRoot);
            foreach (var spare in Preset.Model.Spares)
            {
                var holder = new GameObject("Spare wheel");
                holder.layer = _look.layer;
                holder.transform.SetParent(_look.transform, false);
                holder.transform.localPosition = U(new N3(0f, Layout.FloorY, Layout.Front) + spare - new N3(0f, 0f, w.Width / 2f + 0.01f));
                holder.transform.localRotation = U(SparePose.Turn);
                // the car's own rear spare first (spec 20: it gets dirty as a spare, not as a road wheel)
                if (spareSource != null && CopySpare(spareSource, holder.transform, out string spareNote))
                {
                    copied++;
                    _check.OwnSpare = true;
                    spareHow ??= spareNote;
                    continue;
                }
                if (CopyWheel(_carWheels.LeftLook, _carWheels.LeftUpdater, true, holder.transform))
                {
                    copied++;
                    spareHow ??= "the car's left rear road wheel (no spare of its own found)";
                    continue;
                }
                if (fallback == null)
                {
                    fallback = CarMesh(Look.ToMesh(Look.Wheel(w.Radius, w.Width), "TestTrailerWheel"), N3.Zero);
                    _assets.Add(fallback);
                }
                Part("Tyre", fallback, material, holder.transform);
            }
            _check.HasSpares = true;
            _check.Spares = Preset.Model.Spares.Length;
            _check.SparesCopied = copied;
            return $"{copied} of {Preset.Model.Spares.Length} spares: {spareHow ?? "plain"}; ";
        }

        // The radius a copied wheel is drawn with: its tyre's mesh (named tyre/tire), else its largest, the two larger
        // extents at its scale as it stands under the trailer; 0 unread
        private static float DrawnRadius(Transform wheel)
        {
            try
            {
                float radius = 0f, tyre = 0f;
                foreach (var filter in wheel.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null)
                        continue;
                    var e = mesh.bounds.extents;
                    var s = filter.transform.lossyScale;
                    float x = Math.Abs(e.x * s.x), y = Math.Abs(e.y * s.y), z = Math.Abs(e.z * s.z);
                    float r = (x + y + z - Math.Min(x, Math.Min(y, z))) / 2f;
                    radius = Math.Max(radius, r);
                    string lower = filter.name.ToLowerInvariant() + " " + mesh.name.ToLowerInvariant();
                    if (lower.Contains("tyre") || lower.Contains("tire"))
                        tyre = Math.Max(tyre, r);
                }
                return tyre > 0.1f ? tyre : radius;
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        // Spec 45: one line a hitching – what the trailer took from this car, and what of it looks odd
        private void SayCarCheck(Measure.Hitch hitch, Measure.Ground ground, string tireHow)
        {
            try
            {
                var c = _check;
                c.HasRear = hitch.HasRear;
                c.TowBarIgnored = hitch.TowBarIgnored != null;
                c.HitchHeight = -Layout.Ground;
                c.Step = Layout.Step;
                c.CarWheels = ground.Wheels.Count;
                c.WheelRadius = Layout.Wheels.Radius;
                c.CarMass = _carMass;
                c.TrailerMass = Preset.Mass;
                c.TyreRead = tireHow.IndexOf("defaults (", StringComparison.Ordinal) < 0;
                c.Tracks = _tracks != null;
                c.Tail = _carLamps?.Tail.Count ?? 0;
                c.Brake = _carLamps?.Brake.Count ?? 0;
                c.Reverse = _carLamps?.Reverse.Count ?? 0;
                var body = Look.BodyRenderer(_carRoot);
                var cosmetics = Measure.CosmeticParts(_carRoot);
                c.Body = body != null ? body.name : null;
                c.BodyIsCosmetic = body != null && cosmetics != null && body.transform.IsChildOf(cosmetics);
                var material = body != null ? body.sharedMaterial : null;
                c.Shader = material != null && material.shader != null ? material.shader.name : null;
                var odd = c.Odd();
                MelonLogger.Msg($"Test Trailer: car check: {(odd.Count == 0 ? "all as it should be" : $"{odd.Count} odd – {string.Join("; ", odd)}")} | " +
                                $"'{Car.Name}' {c.CarMass:0} kg, body '{c.Body}', size {Preset.Name}; hitch {c.HitchHeight:0.00} m up ({hitch.Source}), step {c.Step:+0.00;-0.00;0.00} m; " +
                                $"wheels {c.WheelsCopied}/{c.Wheels} drawn {c.DrawnRadius:0.000} m; spares {c.SparesCopied}/{c.Spares}{(c.HasSpares ? c.OwnSpare ? " (the car's spare)" : " (a road wheel)" : "")}; " +
                                $"lamps tail {c.Tail}, brake {c.Brake}, reverse {c.Reverse}; tracks {(c.Tracks ? "yes" : "no")}");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: car check: not made ({e.GetType().Name}: {e.Message})");
            }
        }

        // The author's model as the body (spec 11): one renderer, a copy of the trailer's material per colour, the model
        // standing with its bottom on the floor and its front at the body's front
        private string ModelLook(Material material)
        {
            var model = Preset.Model;
            var mesh = Look.ModelMesh(model);
            _assets.Add(mesh);
            var materials = new Material[model.Parts.Count];
            var masks = new List<string>();
            string aoHow = "white (no map)";
            for (int i = 0; i < materials.Length; i++)
            {
                var part = model.Parts[i];
                materials[i] = Look.Tinted(material, part.r, part.g, part.b, part.material);
                Look.SetSnowScale(materials[i], SnowScale.For(model.Name, part.material, model.Apart.Contains(i)));
                // the car shader's mask per part (spec 16): glass for the window colours, paint for the rest
                var kind = Look.PartMask(part.material, part.r, part.g, part.b);
                Look.SetMask(materials[i], kind);
                // glass keeps its colour in _Color (the paint's is in its textures, its _Color white: Look.Tinted)
                if (kind == Look.MaskKind.Glass)
                    Look.SetColour(materials[i], new Color(part.r, part.g, part.b, 1f));
                // the author's later parts (spec 53) lie on no atlas: no shadow map, no livery
                if (part.material.StartsWith(TrailerModel.Plain, StringComparison.Ordinal))
                    Look.SetNoAo(materials[i]);
                else
                    aoHow = Look.SetAo(materials[i], model);
                masks.Add($"{part.material} {kind.ToString().ToLowerInvariant()}");
                _assets.Add(materials[i]);
            }
            MelonLogger.Msg($"Test Trailer: masks: the model's parts on the car shader's mask (R lights, G glass, B paint): {string.Join(", ", masks)}; " +
                            "the frame and drawbar paint; each part's main and livery textures a plain texture of its own colour (the frame's grey), " +
                            "_Color white on paint (the shader multiplies them: the colour once), glass its colour in _Color; " +
                            $"the lamps' lenses their own unlit material; AO {aoHow}");
            // in the car's units from the car-like origin: the model's own space sits at (0, FloorY, Front)
            CarMesh(mesh, _carOrigin - new N3(0f, Layout.FloorY, Layout.Front));
            var go = Part("Model " + model.Name, mesh, material, _look.transform);
            go.transform.localPosition = U(_carOrigin);
            _modelRenderer = go.GetComponent<MeshRenderer>();
            _modelRenderer.sharedMaterials = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(materials);
            return $"the body is {model.Describe()}, at y {Layout.FloorY:0.000} z {Layout.Front:0.000}, {materials.Length} tinted copies of the material";
        }

        private Flaps _flaps;
        private MeshRenderer _modelRenderer, _bodyRenderer;
        internal MeshRenderer ModelRenderer => _modelRenderer;

        // A part of the model that moves (spec 46), its mesh in the model's space: drawn in the car's units as the model is;
        // it and its mesh go with the rig
        internal GameObject MovingPart(string name, Mesh mesh, Material[] materials)
        {
            _assets.Add(mesh);
            CarMesh(mesh, _carOrigin - new N3(0f, Layout.FloorY, Layout.Front));
            var go = Part(name, mesh, materials[0], _look.transform);
            go.transform.localPosition = U(_carOrigin);
            return go;
        }

        // Where it is: scaled about a point of the model's space, then shifted
        internal void PlaceMoving(Transform part, N3 scale, N3 pivot, N3 shift)
        {
            var about = pivot + new N3(0f, Layout.FloorY, Layout.Front);
            part.localPosition = U(about + (_carOrigin - about) * scale + shift);
            part.localScale = new Vector3(scale.X, scale.Y, scale.Z) * Look.CarScale;
        }

        internal void Own(Object asset) => _assets.Add(asset);
        private Dirt _dirt;
        private Tracks _tracks;
        private string _tracksHow = "none";
        private string _damageHow = "unread";
        private string _dirtHow = "none (parked: as clean or dirty as it was)";
        private double _nextDirt;

        // The trailer's own renderers that wear the car's dirt (the model, the frame and drawbar)
        private IEnumerable<Renderer> DirtTargets()
        {
            if (_modelRenderer != null)
                yield return _modelRenderer;
            if (_bodyRenderer != null)
                yield return _bodyRenderer;
        }

        private void CopyDirt(double now)
        {
            if (_dirt == null || now < _nextDirt)
                return;
            _nextDirt = now + 2.0;
            _dirt.Copy(DirtTargets(), now);
        }

        // Parked (0.0.50): the snow and the rain its owner's car has, while that car is near; hitched, all of the car's
        private ParkedWeather _weather;

        public void Weather(Car car)
        {
            if (!_parked)
            {
                _weather = null;
                return;
            }
            (_weather ??= new ParkedWeather()).Tick(car, U(LastCoupling), _modelRenderer != null ? _modelRenderer : _bodyRenderer, WeatherTargets(), _clock.Elapsed.TotalSeconds);
        }

        private IEnumerable<Renderer> WeatherTargets()
        {
            foreach (var target in DirtTargets())
                yield return target;
            foreach (var (_, copy) in _blocks)
                yield return copy;
            foreach (var spare in _spares)
                foreach (var copy in spare.Copies ?? Array.Empty<MeshRenderer>())
                    yield return copy;
        }

        // The tail, brake and reverse lamps (spec 13): a model's own lenses (LAMP_TAIL, LAMP_REVERSE) given our lens materials;
        // what it has none of as boxes of ours on the frame rails' square rear ends, the red outside, the white beside
        // them; a red point light at every tail lamp and a white spot back at every reverse lamp
        private string Lamps(Material material)
        {
            var l = Layout;
            _lamps = new TrailerLamps();
            _lamps.Make(material, out var red, out var white);
            _assets.Add(red);
            _assets.Add(white);
            float railY = l.RailBottom + Layout.Frame / 2f;
            var redBox = new N3(0.06f, 0.045f, 0.03f);
            var whiteBox = new N3(0.045f, 0.035f, 0.03f);
            float inner = Math.Max(0.1f, l.RailX - 0.13f);
            string redHow = Lens(TrailerLamps.RedLens, red, "tail", l.RailX, railY, redBox, out var reds);
            string whiteHow = Lens(TrailerLamps.WhiteLens, white, "reverse", inner, railY, whiteBox, out var whites);
            var behind = new N3(0f, 0f, -0.12f);
            // no red lights any more (spec 16): at each tail lens the car's own halo instead
            foreach (var at in reds)
                _lamps.AddFlarePlace(_look.transform, at + new N3(0f, 0f, -0.02f));
            foreach (var at in whites)
                _lamps.AddLight(_look.transform, at + behind, true, new Color(1f, 0.97f, 0.9f), 5f);
            return $"lenses: tail/brake {redHow}, reverse {whiteHow}; material {_lamps.How}, glow tail 1.6, braking + 1.2, reverse 2.5; " +
                   $"{reds.Count} halos (the car's rear lens flare, copied when towing), {whites.Count} white spots back at 0.4 of the car's reverse light (5 m)";
        }

        // One kind of lamp: the model's lens of that name, else our boxes at ±x on the frame ends; its places
        private string Lens(string name, Material lens, string what, float x, float y, N3 box, out List<N3> places)
        {
            var l = Layout;
            if (Preset.Model != null && _modelRenderer != null)
            {
                places = TrailerLamps.ModelLens(Preset.Model, name, out int part);
                if (places.Count > 0)
                {
                    TrailerLamps.Swap(_modelRenderer, part, lens);
                    for (int i = 0; i < places.Count; i++)
                        places[i] += new N3(0f, l.FloorY, l.Front);
                    return $"the model's '{name}' (part {part}, at {string.Join(" / ", places.ConvertAll(p => Measure.F(p)))})";
                }
            }
            places = new List<N3> { new(-x, y, l.RailBack - box.Z), new(x, y, l.RailBack - box.Z) };
            var shape = new Shape();
            foreach (var at in places)
                shape.Box(at, box);
            var mesh = Look.ToMesh(shape, "TestTrailer lamps " + what);
            _assets.Add(mesh);
            Part("Lamps " + what, mesh, lens, _look.transform).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return $"our boxes on the frame ends at ±{x:0.00} m{(Preset.Model != null ? $" (the model has no '{name}')" : "")}";
        }

        // The jockey wheel as drawn (spec 13): a clamp beside the coupling head, a post down, a small wheel; shown parked
        private void JockeyLook(Material material, Mesh unit)
        {
            _jockeyLook = new GameObject("Jockey");
            _jockeyLook.layer = _look.layer;
            _jockeyLook.transform.SetParent(_look.transform, false);
            var clamp = new Shape();
            clamp.Box(Jockey.Mount, new N3(0.045f, 0.06f, 0.05f));
            var clampMesh = CarMesh(Look.ToMesh(clamp, "TestTrailer jockey clamp"), _carOrigin);
            _assets.Add(clampMesh);
            Part("Clamp", clampMesh, material, _jockeyLook.transform).transform.localPosition = U(_carOrigin);
            _jockeyPost = Part("Post", unit, material, _jockeyLook.transform).transform;
            // The wheel (spec 15): a grey hub a little wider than the tyre, so its face shows, in a black tyre with chamfered
            // edges
            _jockeyWheel = new GameObject("Wheel").transform;
            _jockeyWheel.gameObject.layer = _look.layer;
            _jockeyWheel.SetParent(_jockeyLook.transform, false);
            var hubShape = new Shape();
            hubShape.Wheel(new N3(0f, 0f, 0f), Jockey.HubRadius, Jockey.Width / 2f + 0.005f, 16);
            var hubMesh = CarMesh(Look.ToMesh(hubShape, "TestTrailer jockey hub"), N3.Zero);
            _assets.Add(hubMesh);
            Part("Hub", hubMesh, material, _jockeyWheel);
            var tyreShape = new Shape();
            tyreShape.Tyre(Jockey.HubRadius, Jockey.Radius, Jockey.Width / 2f, 0.012f, 16);
            var tyreMesh = CarMesh(Look.ToMesh(tyreShape, "TestTrailer jockey tyre"), N3.Zero);
            _assets.Add(tyreMesh);
            var black = Look.Tinted(material, 0.05f, 0.05f, 0.05f, "jockey tyre");
            _assets.Add(black);
            Part("Tyre", tyreMesh, black, _jockeyWheel);
            _jockeyLook.SetActive(false);
        }

        // --- the corner stands (spec 15) ----------------------------------------------------------------------------------
        private readonly List<CornerStand> _stands = new();
        private string _standsHow = "none (the box has none)";
        private bool _standsTold, _standsUpTold = true;
        private N3 _standsAt;
        private NQ _standsRot = NQ.Identity;
        private double _nextStandLook;

        private string StandsLook(Material material, Mesh unit)
        {
            var model = Preset.Model;
            if (model == null || model.Stands.Count == 0)
                return model == null ? "none (the box has none)" : "none in the model";
            int alu = model.Parts.FindIndex(p => p.material.IndexOf("alu", StringComparison.OrdinalIgnoreCase) >= 0);
            var colour = alu >= 0 ? (model.Parts[alu].r, model.Parts[alu].g, model.Parts[alu].b) : (0.75f, 0.75f, 0.75f);
            var aluMaterial = Look.Tinted(material, colour.Item1, colour.Item2, colour.Item3, "stands");
            _assets.Add(aluMaterial);
            var at = new N3(0f, Layout.FloorY, Layout.Front);
            float railY = Layout.RailBottom + Layout.Frame / 2f;
            float maxForce = 0.5f * Preset.Mass * Math.Abs(Physics.gravity.y);
            // the slides carried over only into the same size (Shift+T to another starts raised)
            var slides = _place != null && _place.StandPreset == Preset.Name ? _place.StandSlides : null;
            foreach (var baked in model.Stands)
            {
                var stand = new CornerStand(baked, at, maxForce);
                if (slides != null && _stands.Count < slides.Length)
                    stand.Slide = Math.Clamp(slides[_stands.Count], 0f, stand.MaxSlide);
                var post = Part($"Stand {stand.Name} post", unit, aluMaterial, _look.transform).transform;
                post.localScale = Sized(2f * baked.PostHalf, baked.PostTop - baked.PostBottom, 2f * baked.PostHalf);
                stand.Post = post;
                var inner = Part($"Stand {stand.Name} inner tube", unit, aluMaterial, _look.transform).transform;
                inner.gameObject.SetActive(false);
                stand.Inner = inner;
                var foot = Part($"Stand {stand.Name} foot", unit, aluMaterial, _look.transform).transform;
                foot.localScale = Sized(2f * baked.FootHalfX, baked.FootThick, 2f * baked.FootHalfZ);
                stand.Foot = foot;
                // the collar where the post passes the rear bar (S's mirrored stand hangs on it)
                var collar = Part($"Stand {stand.Name} collar", unit, aluMaterial, _look.transform).transform;
                float collarY = Math.Clamp(railY, at.Y + baked.PostBottom + 0.03f, at.Y + baked.PostTop - 0.03f);
                collar.localPosition = U(new N3(at.X + baked.PostX, collarY, at.Z + baked.PostZ));
                collar.localScale = Sized(Math.Max(0.06f, 2f * baked.PostHalf + 0.02f), 0.06f, Math.Max(0.06f, 2f * baked.PostHalf + 0.02f));
                stand.Draw();
                _stands.Add(stand);
            }
            _standsUpTold = _stands.TrueForAll(st => st.Slide <= 0f);
            return $"{_stands.Count} corner stands from the model ({(alu >= 0 ? $"'{model.Parts[alu].material}' colour" : "grey")}): " +
                   string.Join(", ", _stands.ConvertAll(st => $"{st.Name} at x {st.Baked.PostX:+0.00;-0.00} z {st.Baked.PostZ:0.00}, slides up to {st.MaxSlide:0.00} m (the post {st.PostTravel:0.00}, then its inner tube)"));
        }

        // Every frame: parked and still a second (or asleep), the stands go down to the ground; hitched, up
        private void StandsFrame(bool parked)
        {
            if (_stands.Count == 0)
                return;
            float frame = Time.deltaTime;
            if (!parked)
            {
                bool up = true;
                foreach (var stand in _stands)
                    up &= stand.Raise(frame);
                if (up && !_standsUpTold)
                {
                    _standsUpTold = true;
                    _standsTold = false;
                    MelonLogger.Msg("Test Trailer: stands: up");
                }
                return;
            }
            if (_held || Body == null)
                return;
            var position = N(Body.position);
            var rotation = Q(Body.rotation);
            // Moved more than 5 cm or 2° since its feet went down (pushed, woken): they go down again once it is still
            if (_standsTold && _stands.Exists(st => st.Down) &&
                (N3.Distance(position, _standsAt) > 0.05f || Degrees(2.0 * Math.Acos(Math.Min(1.0, Math.Abs(NQ.Dot(rotation, _standsRot))))) > 2f))
            {
                foreach (var stand in _stands)
                    stand.Lift();
                _standsTold = false;
                MelonLogger.Msg($"Test Trailer: stands: the trailer moved {N3.Distance(position, _standsAt) * 100f:0} cm on its feet: lowered again once it is still");
            }
            // A foot that found no ground goes back up and looks again every 2 s
            double clock = _clock.Elapsed.TotalSeconds;
            bool look = clock >= _nextStandLook;
            if (look)
                _nextStandLook = clock + 2.0;
            foreach (var stand in _stands)
            {
                if (!stand.NoGround)
                    continue;
                stand.Retract(frame);
                if (look && stand.Reaches(this, position, rotation))
                {
                    stand.NoGround = false;
                    _standsTold = false;
                }
            }
            if (!(_asleep || _stillFor >= 1f))
                return;
            bool done = true;
            foreach (var stand in _stands)
            {
                stand.Lower(this, position, rotation, frame);
                done &= stand.Down || stand.NoGround;
            }
            if (done && !_standsTold)
            {
                _standsTold = true;
                _standsUpTold = false;
                _standsAt = position;
                _standsRot = rotation;
                int down = _stands.FindAll(st => st.Down).Count;
                MelonLogger.Msg($"Test Trailer: stands: {down} lowered to the ground ({string.Join(", ", _stands.ConvertAll(st => $"{st.Name} {st.Slide:0.00} m{(st.NoGround ? ", no ground in reach: back up, looking again every 2 s" : "")}"))}), " +
                                $"steadying with up to {_stands[0].MaxForce:0} N each ({_stands[0].Gains})");
            }
        }

        private void StandsVisuals()
        {
            foreach (var stand in _stands)
                stand.Draw();
        }

        private void JockeyVisuals()
        {
            if (_jockeyLook == null || _jockey == null)
                return;
            if (_jockeyLook.activeSelf != _parked)
                _jockeyLook.SetActive(_parked);
            if (!_parked)
                return;
            var hub = _jockey.Hub;
            var top = Jockey.Mount + new N3(0f, 0.06f, 0f);
            _jockeyWheel.localPosition = U(hub);
            _jockeyPost.localPosition = U((top + hub) / 2f);
            _jockeyPost.localScale = Sized(0.05f, Math.Max(0.02f, top.Y - hub.Y), 0.05f);
        }

        // The copy is made under an inactive holder (so nothing in it wakes), stripped of every component but Transform,
        // LODGroup, MeshFilter and MeshRenderer, then shown; the source renderers' property blocks (the livery, the dirt
        // the game sets on the car's renderers) are copied over now and every 2 s
        private static readonly HashSet<string> Kept = new() { "Transform", "LODGroup", "MeshFilter", "MeshRenderer" };
        private readonly List<(MeshRenderer source, MeshRenderer copy)> _blocks = new();
        private MaterialPropertyBlock _block;
        private int _stripped;

        // The copy's base turn: a left wheel's drawn node as on the car (identity), a right one's turned 180° about up,
        // as every car's prefab has its right LODGroup node; nothing of the live wheel's camber, toe or spin
        private const float SpinInAir = 0.5f;

        private static readonly NQ RightTurn = NQ.CreateFromAxisAngle(new N3(0f, 1f, 0f), (float)Math.PI);

        private bool CopyWheel(Transform source, WheelTransformUpdater updater, bool left, Transform holder)
        {
            if (source == null)
                return false;
            GameObject shell = null;
            try
            {
                shell = new GameObject("Copy");
                shell.layer = holder.gameObject.layer;
                shell.SetActive(false);
                shell.transform.SetParent(holder, false);
                var made = Object.Instantiate(source.gameObject, shell.transform, false);
                var copy = made != null ? made.TryCast<GameObject>() : null;
                if (copy == null)
                {
                    Object.Destroy(shell);
                    return false;
                }
                copy.name = source.gameObject.name;
                var t = copy.transform;
                t.localPosition = new Vector3(0f, 0f, 0f);
                // Its turn: the side's base, nothing of the live wheel's (the axle stays along x, so the spin about x
                // does not wobble); its size the absolute of the source's (a mirroring negative scale dropped)
                var baseTurn = left ? NQ.Identity : RightTurn;
                t.localRotation = U(baseTurn);
                // ... and scaled as a whole to the trailer's wheel (spec 12): 0.40 m / the car's wheel's radius
                var scale = source.lossyScale;
                float k = Layout.Wheels.Scale;
                t.localScale = new Vector3(Math.Abs(scale.x) * k, Math.Abs(scale.y) * k, Math.Abs(scale.z) * k);
                _wheelNotes.Add(Dropped(source, updater, copy.transform, baseTurn, left));
                foreach (var component in copy.GetComponentsInChildren<Component>(true))
                {
                    if (component == null || Kept.Contains(component.GetIl2CppType().Name))
                        continue;
                    try
                    {
                        Object.DestroyImmediate(component);
                        _stripped++;
                    }
                    catch (Exception e)
                    {
                        MelonLogger.Warning($"Test Trailer: a '{component.GetIl2CppType().Name}' left on the copied wheel: {e.Message}");
                    }
                }
                var sources = source.GetComponentsInChildren<MeshRenderer>(true);
                var copies = copy.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < sources.Length && i < copies.Length; i++)
                    if (sources[i] != null && copies[i] != null)
                        _blocks.Add((sources[i], copies[i]));
                shell.SetActive(true);
                CopyBlocks();
                return true;
            }
            catch (Exception e)
            {
                if (shell != null)
                    Object.Destroy(shell);
                MelonLogger.Warning($"Test Trailer: the car's wheel '{source.name}' not copied: {e.Message}");
                return false;
            }
        }

        // The car's own rear spare (Parts/<Car>_CosmeticParts/Visual/Rear/SpareWheel/spare_wheel_rear, inactive when the
        // player has not fitted it) copied for a spare of ours: stripped as a wheel copy, upright with its outer face to the
        // back (SparePose on the holder), scaled from its own radius to 0.40 m, its middle on the holder – its turn and size
        // on the car not read: a mod may have laid it down or resized it there (spec 44); its renderers'
        // blocks copied every 2 s – from the car's road wheel instead when the spare is not fitted and its blocks are empty
        private bool CopySpare(Transform source, Transform holder, out string note)
        {
            note = null;
            GameObject shell = null;
            try
            {
                // its own radius: the tyre's mesh (named tyre/tire), else the largest, its two larger extents at the scale of
                // its nodes under the spare's (not the spare's own on the car, spec 44)
                float radius = 0f, tyre = 0f;
                foreach (var filter in source.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null)
                        continue;
                    var e = mesh.bounds.extents;
                    var ls = new N3(1f, 1f, 1f);
                    for (var node = filter.transform; node != null && node != source; node = node.parent)
                        ls *= N(node.localScale);
                    float x = Math.Abs(e.x * ls.X), y = Math.Abs(e.y * ls.Y), z = Math.Abs(e.z * ls.Z);
                    float r = (x + y + z - Math.Min(x, Math.Min(y, z))) / 2f;
                    radius = Math.Max(radius, r);
                    string lower = filter.name.ToLowerInvariant() + " " + mesh.name.ToLowerInvariant();
                    if (lower.Contains("tyre") || lower.Contains("tire"))
                        tyre = Math.Max(tyre, r);
                }
                if (tyre > 0.1f)
                    radius = tyre;
                if (radius < 0.1f)
                    return false;
                shell = new GameObject("Spare copy");
                shell.layer = holder.gameObject.layer;
                shell.SetActive(false);
                shell.transform.SetParent(holder, false);
                var made = Object.Instantiate(source.gameObject, shell.transform, false);
                var copy = made != null ? made.TryCast<GameObject>() : null;
                if (copy == null)
                {
                    Object.Destroy(shell);
                    return false;
                }
                copy.name = source.gameObject.name;
                copy.SetActive(true);
                foreach (var component in copy.GetComponentsInChildren<Component>(true))
                {
                    if (component == null || Kept.Contains(component.GetIl2CppType().Name))
                        continue;
                    try
                    {
                        Object.DestroyImmediate(component);
                        _stripped++;
                    }
                    catch (Exception)
                    {
                        // left on it
                    }
                }
                var t = copy.transform;
                float k = WheelSpec.Standard / radius;
                t.localScale = new Vector3(k, k, k);
                t.localRotation = U(NQ.Identity);
                t.localPosition = new Vector3(0f, 0f, 0f);
                shell.SetActive(true);
                // its middle on the holder: the middle of all its renderers' bounds together
                var renderers = copy.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length > 0)
                {
                    // by hand (centre and extents only, as elsewhere here: the interop may lack Bounds' helpers)
                    var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                    foreach (var r in renderers)
                    {
                        if (r == null)
                            continue;
                        var b = r.bounds;
                        Vector3 c = b.center, e = b.extents;
                        lo = new Vector3(Math.Min(lo.x, c.x - e.x), Math.Min(lo.y, c.y - e.y), Math.Min(lo.z, c.z - e.z));
                        hi = new Vector3(Math.Max(hi.x, c.x + e.x), Math.Max(hi.y, c.y + e.y), Math.Max(hi.z, c.z + e.z));
                    }
                    var centre = new Vector3((lo.x + hi.x) / 2f, (lo.y + hi.y) / 2f, (lo.z + hi.z) / 2f);
                    var middle = shell.transform.InverseTransformPoint(centre);
                    t.localPosition = new Vector3(-middle.x, -middle.y, -middle.z);
                }
                var spare = new SpareCopy { Source = source, Sources = source.GetComponentsInChildren<MeshRenderer>(true), Copies = renderers };
                _spares.Add(spare);
                SpareBlocks(spare);
                note = $"the car's own rear spare '{source.name}'{(source.gameObject.activeInHierarchy ? "" : " (not fitted)")}, own radius {radius:0.000} m " +
                       $"({(tyre > 0.1f ? "its tyre's" : "its largest mesh's")}) scaled by {k:0.000}, {(spare.Road ? "the road wheel's block on it (not fitted, its own empty)" : "its own blocks")}, looked at every 2 s; upright on the trailer, its pose on the car not read";
                return true;
            }
            catch (Exception e)
            {
                if (shell != null)
                    Object.Destroy(shell);
                MelonLogger.Warning($"Test Trailer: the car's spare '{source.name}' not copied: {e.Message}");
                return false;
            }
        }

        // A spare copy's blocks every 2 s: the car's spare's own when it is fitted or its blocks hold anything, else the
        // road wheel's first renderer's block on every renderer of it; a switch is said
        private sealed class SpareCopy
        {
            public Transform Source;
            public MeshRenderer[] Sources, Copies;
            public bool Road, Told;
        }

        private readonly List<SpareCopy> _spares = new();

        private void SpareBlocks(SpareCopy spare)
        {
            if (spare.Source == null || spare.Copies == null)
                return;
            _block ??= new MaterialPropertyBlock();
            bool fitted = spare.Source.gameObject.activeInHierarchy, empty = true;
            foreach (var r in spare.Sources)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(_block);
                if (!_block.isEmpty)
                    empty = false;
            }
            bool road = !fitted && empty;
            MeshRenderer roadRenderer = null;
            if (road && _carWheels.LeftLook != null)
            {
                var roads = _carWheels.LeftLook.GetComponentsInChildren<MeshRenderer>(true);
                roadRenderer = roads.Length > 0 ? roads[0] : null;
            }
            if (road && roadRenderer == null)
                road = false;
            if (spare.Told && road != spare.Road)
                MelonLogger.Msg($"Test Trailer: spares: now {(road ? "the road wheel's block (the car's spare not fitted, its blocks empty)" : "the car's own spare's blocks (it is fitted now)")}");
            spare.Road = road;
            spare.Told = true;
            if (road)
            {
                roadRenderer.GetPropertyBlock(_block);
                foreach (var copy in spare.Copies)
                    if (copy != null)
                        copy.SetPropertyBlock(_block);
                return;
            }
            for (int i = 0; i < spare.Sources.Length && i < spare.Copies.Length; i++)
                if (spare.Sources[i] != null && spare.Copies[i] != null)
                {
                    spare.Sources[i].GetPropertyBlock(_block);
                    spare.Copies[i].SetPropertyBlock(_block);
                }
        }

        // What the live source carried that the copy drops: its camber and toe (its axle's tilt from the car's x, the
        // side's base taken off), and the turn of the node the game's WheelTransformUpdater moves (wheelTransform) and
        // of every node between it and the copied LODGroup, reset to none in the copy where they are part of it
        private string Dropped(Transform source, WheelTransformUpdater updater, Transform copy, NQ baseTurn, bool left)
        {
            var relative = NQ.Conjugate(Q(_carRoot.rotation)) * Q(source.rotation) * NQ.Conjugate(baseTurn);
            var axle = N3.Transform(new N3(1f, 0f, 0f), relative);
            float camber = Degrees(Math.Asin(Math.Clamp(axle.Y, -1f, 1f)));
            float toe = Degrees(Math.Atan2(axle.Z, axle.X));
            string reset = "no wheelTransform";
            try
            {
                var moved = updater != null ? updater.wheelTransform : null;
                if (moved != null)
                {
                    if (moved.Pointer == source.Pointer || moved.IsChildOf(source))
                    {
                        // inside the copy: the same path there, each node from it up to (not including) the copy's root
                        var path = new List<string>();
                        for (var n = moved; n != null && n.Pointer != source.Pointer; n = n.parent)
                            path.Insert(0, n.name);
                        var node = path.Count > 0 ? copy.Find(string.Join("/", path)) : null;
                        int count = 0;
                        for (; node != null && node.Pointer != copy.Pointer; node = node.parent)
                        {
                            node.localRotation = new Quaternion(0f, 0f, 0f, 1f);
                            count++;
                        }
                        reset = $"wheelTransform '{moved.name}' inside the copy, {count} node{(count == 1 ? "" : "s")} reset";
                    }
                    else
                        reset = $"wheelTransform '{moved.name}' above the copied node (not copied)";
                }
            }
            catch (Exception e)
            {
                reset = $"wheelTransform unread ({e.Message})";
            }
            return $"{(left ? "left" : "right")} from '{source.parent?.name}': camber {camber:+0.0;-0.0;0.0}° and toe {toe:+0.0;-0.0;0.0}° of the source dropped, {reset}";
        }

        private void CopyBlocks()
        {
            _block ??= new MaterialPropertyBlock();
            foreach (var (source, copy) in _blocks)
            {
                if (source == null || copy == null)
                    continue;
                source.GetPropertyBlock(_block);
                copy.SetPropertyBlock(_block);
            }
        }

        // --- the car's units (spec 19) ---------------------------------------------------------------------------------
        // Every mesh that wears the car material is in the car's 0.01-units, its renderer scaled 100. The body's and the
        // model's (and the jockey clamp's, fixed on the trailer) from an origin like the car's – at ground + 0.12 m under
        // the body's middle – so the shader's object-space height reads as a car's; the moving parts (axles, springs,
        // stands, the jockey's post and wheel, plain wheels) from their own pivots, low on the trailer as a car's running gear
        private readonly HashSet<IntPtr> _carUnitMeshes = new();
        private N3 _carOrigin;
        private bool _carUnitsTold;

        private Mesh CarMesh(Mesh mesh, N3 origin)
        {
            Look.InCarUnits(mesh, origin);
            _carUnitMeshes.Add(mesh.Pointer);
            return mesh;
        }

        // A unit box part's size in metres, in the car's units (the part scaled ×100)
        private static Vector3 Sized(float x, float y, float z) => new(x * Look.CarScale, y * Look.CarScale, z * Look.CarScale);

        private GameObject Part(string name, Mesh mesh, Material material, Transform parent)
        {
            var part = new GameObject(name);
            part.layer = parent.gameObject.layer;
            part.transform.SetParent(parent, false);
            if (mesh != null && _carUnitMeshes.Contains(mesh.Pointer))
                part.transform.localScale = new Vector3(Look.CarScale, Look.CarScale, Look.CarScale);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            return part;
        }

        // --- ground and room ---------------------------------------------------------------------------------------------
        // A ray down for the placement: the nearest ground hit
        private bool Below(N3 origin, N3 direction, float length, out float distance)
        {
            distance = float.MaxValue;
            int count = Scene.Raycast(U(origin), U(direction), Hits, length, GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && i < Hits.Length; i++)
            {
                var hit = Hits[i];
                if (hit.m_Distance < distance && hit.m_Normal.y >= 0.45f && IsGround(hit))
                    distance = hit.m_Distance;
            }
            return distance < float.MaxValue;
        }

        // Every hit of a ray on every layer, for a wheel that found no ground: what the ray meets
        private void Dump(Wheel wheel, N3 origin, N3 direction, float length)
        {
            var text = new StringBuilder();
            try
            {
                foreach (var hit in Physics.RaycastAll(U(origin), U(direction), length, ~0, QueryTriggerInteraction.Collide))
                {
                    var c = hit.collider;
                    if (c == null)
                        continue;
                    var body = c.attachedRigidbody;
                    text.Append($"; '{c.name}' layer {c.gameObject.layer} {LayerMask.LayerToName(c.gameObject.layer)} at {hit.distance:0.000} m" +
                                $"{(c.isTrigger ? " (trigger)" : "")}{(_carRoot != null && c.transform.IsChildOf(_carRoot) ? " (the towing car)" : "")}" +
                                $"{(body != null ? $", body '{body.name}'{(body.isKinematic ? " kinematic" : " dynamic")}" : ", no body")}");
                }
            }
            catch (Exception e)
            {
                text.Append($"; the ray failed: {e.Message}");
            }
            MelonLogger.Msg($"Test Trailer: the {wheel.Name} wheel found no ground; every hit from {Measure.F(origin)} down {length} m on all layers" +
                            (text.Length > 0 ? text.ToString() : ": none"));
        }

        // Whether a hit is ground the wheels may stand on: not the trailer, not the towing car, no loose body (cached by
        // the collider's instance id, with the collider for the ground material)
        public bool IsGround(RaycastHit hit)
        {
            int id = hit.m_Collider;
            if (_ground.TryGetValue(id, out bool ok))
                return ok;
            var collider = hit.collider;
            ok = false;
            if (collider != null && (_box == null || collider.Pointer != _box.Pointer) && !_carColliders.Contains(collider.Pointer)
                && !(_carRoot != null && collider.transform.IsChildOf(_carRoot)) && !TrailerHooks.IsHook(collider) && !TrailerHooks.IsRopeDummy(collider))
            {
                var body = collider.attachedRigidbody;
                ok = body == null || (body.isKinematic && (Body == null || body.Pointer != Body.Pointer) && (_carBody == null || body.Pointer != _carBody.Pointer));
            }
            _ground[id] = ok;
            if (collider != null && collider.TryCast<TerrainCollider>() != null && !_terrain.Contains(collider.GetInstanceID()))
                _pendingTerrain.Add(collider);
            if (collider != null)
            {
                _colliders[id] = collider;
                _groundNames[id] = $"{collider.name}/{LayerMask.LayerToName(collider.gameObject.layer)}";
            }
            return ok;
        }

        private string GroundName(int id) => _groundNames.TryGetValue(id, out var name) ? name : "?";

        // Room: nothing in the trailer's volume. Two bands: low (from 0.15 m over the ground under the trailer) without
        // Default, as bumpy ground meshes are on it; from 0.35 m up all the room layers (Default, Car, BrokenCar, Tree,
        // Rock, CampableRock, Objects). The towing car and any test trailer (one going this very frame) do not count.
        private const float LowBand = 0.15f, DefaultFrom = 0.35f;

        private bool Room(NQ rotation, N3 hitchWorld, out string blocker, bool carCounts = false)
        {
            var l = Layout;
            int all = 0;
            foreach (var name in RoomLayers)
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0)
                    all |= 1 << layer;
            }
            int noDefault = all & ~(1 << Math.Max(0, LayerMask.NameToLayer("Default")));
            float top = l.FloorY + Preset.Height;
            return Clear(rotation, hitchWorld, l.Ground + LowBand, l.Ground + DefaultFrom, noDefault, out blocker, carCounts)
                   && Clear(rotation, hitchWorld, l.Ground + DefaultFrom, top, all, out blocker, carCounts);
        }

        // carCounts (spec 24, a put-back): the car it was hitched to is in the way as anything else
        private bool Clear(NQ rotation, N3 hitchWorld, float bottom, float top, int mask, out string blocker, bool carCounts = false)
        {
            blocker = null;
            var l = Layout;
            var centre = new N3(0f, (bottom + top) / 2f, l.BodyCentre.Z);
            var half = new N3(l.WheelX + l.Wheels.Width / 2f - 0.05f, Math.Max(0.01f, (top - bottom) / 2f - 0.02f), Preset.Length / 2f - 0.05f);
            var hits = new Il2CppReferenceArray<Collider>(32);
            int n = Physics.OverlapBoxNonAlloc(U(hitchWorld + N3.Transform(centre, rotation)), U(half), hits, U(rotation), mask, QueryTriggerInteraction.Ignore);
            float groundY = (hitchWorld + N3.Transform(new N3(0f, l.Ground, l.BodyCentre.Z), rotation)).Y;
            for (int i = 0; i < n; i++)
            {
                var hit = hits[i];
                // 0.0.27: nor the game's rope-end body (a winch's dummy anchor) we keep at one of its points
                if (hit == null || hit.transform.root.name == "TestTrailer" || TrailerHooks.IsRopeDummy(hit) ||
                    (!carCounts && (_carColliders.Contains(hit.Pointer) || (_carRoot != null && hit.transform.IsChildOf(_carRoot)))))
                    continue;
                float over = hit.bounds.max.y - groundY;
                blocker = $"'{hit.name}' ({LayerMask.LayerToName(hit.gameObject.layer)}, its top {over:0.00} m over the ground under the trailer)";
                return false;
            }
            return true;
        }

        // --- what the box does not touch -----------------------------------------------------------------------------------
        // Physics.IgnoreCollision between the box and every collider of the car not yet ignored (by instance id); it and
        // Physics.GetIgnoreCollision are calls the game itself never makes (restored by the interop), so a failure is
        // said and the trailer goes on, the box then able to touch the car in a jackknife
        private readonly HashSet<int> _ignored = new();
        private bool _ignoreFailed;

        private string IgnoreCar(bool first)
        {
            if (_ignoreFailed || _box == null)
                return "collisions with the car not ignored";
            if (_carRoot == null)
                return null;
            int added = 0;
            Collider sample = null;
            foreach (var collider in _carRoot.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null)
                    continue;
                _carColliders.Add(collider.Pointer);
                if (!_ignored.Add(collider.GetInstanceID()))
                    continue;
                try
                {
                    Physics.IgnoreCollision(_box, collider, true);
                    _ignoredColliders.Add(collider);
                    added++;
                    sample ??= collider;
                }
                catch (Exception e)
                {
                    _ignoreFailed = true;
                    string text = $"Physics.IgnoreCollision failed ({e.Message}): the box can touch the car";
                    if (!first)
                        MelonLogger.Warning($"Test Trailer: {text}");
                    return text;
                }
            }
            if (!first)
            {
                if (added > 0)
                    MelonLogger.Msg($"Test Trailer: collisions with {added} more of the car's colliders ignored (parts fitted since)");
                return null;
            }
            string check;
            try
            {
                check = sample == null ? "no pair to check"
                    : $"Physics.GetIgnoreCollision(box, '{sample.name}') {Physics.GetIgnoreCollision(_box, sample)}";
            }
            catch (Exception e)
            {
                check = $"Physics.GetIgnoreCollision unread ({e.Message})";
            }
            return $"collisions with {added} of the car's colliders ignored ({check})";
        }

        // The ground's terrain colliders: the box never meets the ground (its wheels carry it), so a long box does not
        // catch a bump with its edges. Found by type (Object.FindObjectsOfType(TerrainCollider)) once at hitching; after
        // that only a terrain collider a wheel stands on (KeepIgnoring); cached by instance id.
        private readonly HashSet<int> _terrain = new();
        private readonly List<Collider> _pendingTerrain = new();
        private bool _terrainFailed;

        private string IgnoreTerrain(bool first)
        {
            if (_ignoreFailed || _terrainFailed || _box == null)
                return "the terrain not ignored";
            int added = 0, found = 0;
            try
            {
                var all = Object.FindObjectsOfType(Il2CppType.Of<TerrainCollider>());
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    var collider = all[i] != null ? all[i].TryCast<Collider>() : null;
                    if (collider == null)
                        continue;
                    found++;
                    if (!_terrain.Add(collider.GetInstanceID()))
                        continue;
                    Physics.IgnoreCollision(_box, collider, true);
                    added++;
                }
            }
            catch (Exception e)
            {
                string text = $"the terrain not ignored ({e.GetType().Name}: {e.Message}): the box can meet the ground";
                _terrainFailed = true;
                if (!first)
                    MelonLogger.Warning($"Test Trailer: {text}");
                return text;
            }
            if (!first)
            {
                if (added > 0)
                    MelonLogger.Msg($"Test Trailer: collisions with {added} more terrain colliders ignored (terrain loaded since)");
                return null;
            }
            return $"collisions with {added} terrain colliders ignored ({found} found)";
        }

        // spec 48: parked, the body meets the ground again (0.0.47: only its wheels and stands held it up, so one tipped
        // over its axle found nothing under its rear edge, went over and sank through the terrain). A trailer overlapping
        // the ground comes out of it at 1 m/s (maxDepenetrationVelocity). A new rig is built at each hitching, so there is
        // no way back to ignoring here.
        private bool _meetsTerrain;

        private string MeetTerrain()
        {
            if (_meetsTerrain || _ghost)
                return "";
            _meetsTerrain = true;
            _pendingTerrain.Clear();
            if (_terrain.Count == 0)
                return "its body meets the terrain (parked)";
            int back = 0;
            try
            {
                var all = Object.FindObjectsOfType(Il2CppType.Of<TerrainCollider>());
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    var collider = all[i] != null ? all[i].TryCast<Collider>() : null;
                    if (collider == null || _box == null || !_terrain.Contains(collider.GetInstanceID()))
                        continue;
                    Physics.IgnoreCollision(_box, collider, false);
                    back++;
                }
                _terrain.Clear();
                return $"its body meets the terrain again ({back} terrain colliders)";
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: the parked body does not meet the terrain ({e.GetType().Name}: {e.Message})");
                return "the terrain still ignored";
            }
        }

        // Every 2 s: the ignore for colliders the car got since, the wheels' property blocks copied again; every frame:
        // a terrain collider a wheel stands on that is not ignored yet (no search of the scene after hitching)
        public void KeepIgnoring()
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (now >= _nextIgnore)
            {
                _nextIgnore = now + IgnoreEvery;
                IgnoreCar(false);
                CopyBlocks();
                foreach (var spare in _spares)
                    SpareBlocks(spare);
            }
            CopyDirt(now);
            if (_meetsTerrain)
                _pendingTerrain.Clear();
            if (_pendingTerrain.Count == 0 || _terrainFailed || _ignoreFailed || _box == null)
                return;
            int added = 0;
            try
            {
                foreach (var collider in _pendingTerrain)
                {
                    if (collider == null || !_terrain.Add(collider.GetInstanceID()))
                        continue;
                    Physics.IgnoreCollision(_box, collider, true);
                    added++;
                }
            }
            catch (Exception e)
            {
                _terrainFailed = true;
                MelonLogger.Warning($"Test Trailer: a terrain collider not ignored ({e.Message}): the box can meet the ground");
            }
            _pendingTerrain.Clear();
            if (added > 0)
                MelonLogger.Msg($"Test Trailer: collisions with {added} more terrain collider{(added > 1 ? "s" : "")} ignored (a wheel's ground)");
        }

        private bool _dtFromAddOn, _dtTold;

        // The step's dt: the add-on's own if it was readable at hitching (falling back for good if it fails later)
        private float Dt()
        {
            if (_dtFromAddOn)
            {
                try
                {
                    return _addOn.PhysicsSimulationDeltaTime;
                }
                catch (Exception e)
                {
                    _dtFromAddOn = false;
                    if (!_dtTold)
                    {
                        _dtTold = true;
                        MelonLogger.Warning($"Test Trailer: the add-on's PhysicsSimulationDeltaTime failed ({e.Message}); the runner's DeltaTime from now");
                    }
                }
            }
            return _runner.DeltaTime;
        }

        // --- the physics step ----------------------------------------------------------------------------------------
        // Called by Fusion's physics add-on right before it steps the scene: the wheels' forces for this step. Nothing
        // may escape from here into the game's step: a failure is noted and the frame detaches the trailer.
        // spec 37: every physics step's time for the frame-rate line
        private void Step()
        {
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                StepInner();
            }
            finally
            {
                PerfProbe.AddStep(Stopwatch.GetTimestamp() - t0);
            }
        }

        private void StepInner()
        {
            if (!_subscribed || _stepFailure != null)
                return;
            long start = Stopwatch.GetTimestamp();
            try
            {
                if (Body == null || _go == null)
                    return;
                if (_parked)
                {
                    ParkedStep();
                    return;
                }
                // The car gone in mid-frame: the joint would read its car-space anchor as a world position from now on.
                // The joint lets go at once and the trailer is parked where it stands (spec 13); the frame finishes it
                if (_carBody == null)
                {
                    ParkNow("the car is gone");
                    return;
                }
                // The car moved by the game between two steps (recovered, reset, a portal): the joint lets go before it
                // can yank either of them across the jump, and the trailer is parked where it stands
                var carPos = N(_carBody.position);
                var carRot = Q(_carBody.rotation);
                if (_carSeen)
                {
                    float jump = N3.Distance(carPos, _carLastPos);
                    float turn = Degrees(2.0 * Math.Acos(Math.Min(1.0, Math.Abs(NQ.Dot(carRot, _carLastRot)))));
                    if (jump > TeleportDistance || turn > TeleportAngle)
                    {
                        // spec 16: a fast travel, a teleport or a recover – the trailer goes with the car (Keeper.Follow):
                        // the joint lets go now, the frame takes it away and builds it behind the car at its new place
                        FollowCar = true;
                        FollowJump = jump;
                        ParkNow($"the car was moved by the game ({jump:0.0} m, {turn:0}° in one step)");
                        return;
                    }
                }
                _carSeen = true;
                _carLastPos = carPos;
                _carLastRot = carRot;
                float dt = Dt();
                var position = N(Body.position);
                var rotation = Q(Body.rotation);
                _lastDt = dt;
                if (!_afterSubscribed)
                    Record(position, rotation, carPos, carRot);
                if (_closing)
                    Close(dt);
                JointAngles(carRot, rotation);
                RollStop(carRot, rotation);
                var up = N3.Transform(Up, rotation);
                var forward = N3.Transform(Forward, rotation);
                Overrun(carRot, forward, dt);
                bool any = false;
                float braking = 0f;
                AntiRoll();
                foreach (var wheel in _wheels)
                {
                    wheel.Step(this, position, rotation, up, forward, dt);
                    any |= wheel.Grounded;
                    braking += wheel.Braking;
                    _standWheelSteps++;
                    if (wheel.Grounded && wheel.Sliding)
                        _standSlides++;
                }
                _brakeSum += braking;
                if (braking > 1f)
                    _brakeSteps++;
                _brakeAllSteps++;
                _noGround = any ? 0f : _noGround + dt;
                if (Force(out var f))
                {
                    double force = Math.Sqrt(f.x * f.x + f.y * f.y + f.z * f.z);
                    _overload = force > OverloadTimes * Preset.Mass * _gravity ? _overload + dt : 0f;
                    _forceSum += force;
                    _forceSq += force * force;
                    _forceN++;
                    if (_forcePrev >= 0.0)
                        _forceJump = Math.Max(_forceJump, Math.Abs(force - _forcePrev));
                    _forcePrev = force;
                }
                _steps++;
                _stepsTotal++;
            }
            catch (Exception e)
            {
                _stepFailure = $"the physics step failed: {e.GetType().Name}: {e.Message}";
                MelonLogger.Error($"Test Trailer: {_stepFailure}\n{e}");
            }
            long ticks = Stopwatch.GetTimestamp() - start;
            _stepTicks += ticks;
            _stepMaxTicks = Math.Max(_stepMaxTicks, ticks);
        }

        // --- the overrun brake (spec 17) ---------------------------------------------------------------------------------
        // The push: the joint's force on the trailer along its drawbar toward the trailer's back (the car pushing back on
        // it), from the last step (currentForce, a step old), low-passed over 0.1 s. On over 0.08 of the trailer's weight,
        // off under 0.04, so every size behaves alike and a light one is not braked by bumps. While on, up to 60 % of the
        // push (the car still feels the trailer), faded in and out over 0.2 s, shared over the rolling wheels as a force
        // against their rolling, each capped at its grip and none under 0.3 m/s (Wheel). Never in reverse: the car's
        // networked gear (NetworkedVehicleStatus.GearboxGear) under 0, or the car moving backward along its own forward.
        // spec 20: only a sustained push (0.0.16 braked on bump spikes in 178 of 417 driving seconds) – a 0.4 s filter, over
        // the on line for 0.3 s before it engages, and none in a step with a wheel off the ground or at its bump stop
        // (its state Unity-free: Pure/OverrunBrake.cs)
        public const float BrakeOn = OverrunBrake.BrakeOn, BrakeOff = OverrunBrake.BrakeOff, BrakeShare = OverrunBrake.BrakeShare,
            BrakeFade = OverrunBrake.BrakeFade, PushFilter = OverrunBrake.PushFilter, BrakeHold = OverrunBrake.BrakeHold;
        private readonly OverrunBrake _brake = new();
        private int _airSteps, _airAllSteps, _stopSteps;
        public const float AirHold = OverrunBrake.AirHold;
        private bool _reverseLatch, _reverseTold;
        private double _brakeSum;
        private int _brakeSteps, _brakeAllSteps;
        private NetworkedVehicleStatus _status;
        private bool _gearBroken;
        private string _gearHow = "the car's motion only (no NetworkedVehicleStatus)";

        private void Overrun(NQ carRot, N3 forward, float dt)
        {
            float weight = Preset.Mass * _gravity;
            // the push, a step old; unread (the joint's force failed) or re-hitching (the gap closing): no push, no brake
            bool read = false;
            float push = 0f;
            if (!_closing && Force(out var f))
            {
                read = true;
                push = -(f.x * forward.X + f.y * forward.Y + f.z * forward.Z);
            }
            // a wheel off the ground for 0.1 s: the brake fades out (a wheel on its stop, as the outer one in a downhill
            // turn, still brakes)
            bool inAir = false, atStop = false;
            foreach (var wheel in _wheels)
            {
                inAir |= !wheel.Grounded;
                atStop |= wheel.AtBumpStop;
            }
            _airAllSteps++;
            if (inAir)
                _airSteps++;
            if (atStop)
                _stopSteps++;
            // the reverse latch
            bool reverse = false;
            if (_status != null && !_gearBroken)
            {
                try
                {
                    reverse = _status.GearboxGear < 0;
                }
                catch (Exception)
                {
                    _gearBroken = true;
                }
            }
            var carForward = N3.Transform(Forward, carRot);
            var v = _carBody.linearVelocity;
            if (v.x * carForward.X + v.y * carForward.Y + v.z * carForward.Z < -0.3f)
                reverse = true;
            float total = _brake.Step(read, push, weight, inAir, reverse, dt);
            if (reverse != _reverseLatch)
            {
                _reverseLatch = reverse;
                _reverseTold = false;
            }
            if (reverse && _brake.On && !_reverseTold)
            {
                _reverseTold = true;
                _reverseBlocked = true;
            }
            // shared over every wheel: a lifted or slow wheel's share is lost, not put on the others
            float each = _wheels.Length > 0 ? total / _wheels.Length : 0f;
            foreach (var wheel in _wheels)
                wheel.BrakeAsk = each;
        }

        // said from the frame (the step only notes it)
        private volatile bool _reverseBlocked;

        private string BrakeHow()
        {
            float weight = Preset.Mass * _gravity;
            return $"overrun, on over {BrakeOn * weight / 1000f:0.00} kN ({BrakeOn} of the trailer's weight) held {BrakeHold} s, off under {BrakeOff * weight / 1000f:0.00} kN, " +
                   $"the push low-passed over {PushFilter} s; fading out once a wheel has been off the ground 0.1 s; up to {BrakeShare:P0} of the push, faded in and out over {BrakeFade} s, shared over all the wheels " +
                   $"against their rolling (a lifted wheel's share lost), each at most its grip beside its sideways force, scaled down below {Wheel.BrakeFullSpeed} m/s; none while re-hitching; off in reverse ({_gearHow}, " +
                   "or the car moving backward along its own forward)";
        }

        // Hitched again: the joint's linear limit shrinks from the gap to none over 0.5 s, then the coupling is locked
        private void Close(float dt)
        {
            if (_joint == null)
            {
                _closing = false;
                return;
            }
            _closeTime += dt;
            if (_closeTime >= _closeSeconds)
            {
                _joint.xMotion = ConfigurableJointMotion.Locked;
                _joint.yMotion = ConfigurableJointMotion.Locked;
                _joint.zMotion = ConfigurableJointMotion.Locked;
                _closing = false;
                return;
            }
            _joint.linearLimit = new SoftJointLimit { m_Limit = _gap0 * (1f - _closeTime / _closeSeconds) + 0.002f };
        }

        // Inside the physics step: the joint lets go at once (every motion free) and the trailer is parked; the frame
        // takes the joint away and says so (Park)
        private void ParkNow(string why)
        {
            FreeJoint();
            _parked = true;
            _closing = false;
            ParkRequest ??= why;
        }

        private void FreeJoint()
        {
            if (_joint == null)
                return;
            try
            {
                _joint.xMotion = ConfigurableJointMotion.Free;
                _joint.yMotion = ConfigurableJointMotion.Free;
                _joint.zMotion = ConfigurableJointMotion.Free;
                _joint.angularXMotion = ConfigurableJointMotion.Free;
                _joint.angularYMotion = ConfigurableJointMotion.Free;
                _joint.angularZMotion = ConfigurableJointMotion.Free;
            }
            catch (Exception)
            {
                // the car's side already gone: the joint goes with the frame's Park
            }
        }

        // A parked trailer's step: nothing while held or asleep; else its wheels braked, the jockey wheel, and asleep
        // after a second still. With no ground under any wheel while it is slow, it is held (the world not there).
        private void ParkedStep()
        {
            _steps++;
            _stepsTotal++;
            if (_held)
            {
                DropHold("held still");
                return;
            }
            bool wasAsleep = _asleep;
            if (!_sleepBroken)
            {
                try
                {
                    if (Body.IsSleeping())
                    {
                        _asleep = true;
                        _settle.Asleep(_clock.Elapsed.TotalSeconds);
                        return;
                    }
                }
                catch (Exception)
                {
                    _sleepBroken = true;
                }
            }
            _asleep = false;
            if (wasAsleep)
                SettleStart(_clock.Elapsed.TotalSeconds, "woke", SettleTrace.AfterWake);
            float dt = Dt();
            _lastDt = dt;
            var position = N(Body.position);
            var rotation = Q(Body.rotation);
            var up = N3.Transform(Up, rotation);
            var forward = N3.Transform(Forward, rotation);
            bool any = false;
            HoldStep(up);
            bool loadOnly = _hold != null;
            AntiRoll();
            foreach (var wheel in _wheels)
            {
                wheel.Step(this, position, rotation, up, forward, dt, !OnRope, loadOnly);
                any |= wheel.Grounded;
                _standWheelSteps++;
                if (wheel.Grounded && wheel.Sliding)
                    _standSlides++;
            }
            if (_jockey != null)
            {
                // 0.0.26: on a rope the jockey wheel rolls (no stick point in the ground's plane)
                bool onRope = OnRope;
                _jockey.Rolling = onRope || loadOnly;
                // spec 33/34: once the rope is off, or it was pushed more than 2 m from where its leg was set (not in the first
                // 5 s after parking), the leg is set to its stance when it is slow
                if (_ropeWas && !onRope)
                    _levelWhy = "the rope is off";
                else if (!onRope && _jockey.Armed && _levelWhy == null && N3.Distance(position, _jockeyArmedAt) > JockeyLogic.MovedFar &&
                         _clock.Elapsed.TotalSeconds - _parkedAt >= JockeyLogic.SettleAfterKey)
                    _levelWhy = $"moved {N3.Distance(position, _jockeyArmedAt):0.0} m";
                _ropeWas = onRope;
                if (_levelWhy != null && !onRope && Body.linearVelocity.magnitude < 0.3f)
                {
                    float before = _jockey.Armed ? _jockey.Rest : float.NaN;
                    if (_jockey.Stance(this, position, rotation, Layout.Ground))
                    {
                        _jockeyArmedAt = position;
                        MelonLogger.Msg($"Test Trailer: jockey wheel: its leg set to its stance, the coupling at the ball's height over the ground ({_levelWhy}): {(float.IsNaN(before) ? "" : $"{before:0.00} → ")}{_jockey.Rest:0.00} m under its clamp on '{GroundName(_jockey.GroundId)}'");
                    }
                    _levelWhy = null;
                }
                _jockey.Step(this, position, rotation);
            }
            foreach (var stand in _stands)
                stand.Step(this, position, rotation);
            CalmStep();
            SettleStep(dt, up, forward);
            float speed = Body.linearVelocity.magnitude;
            if (!any)
            {
                // Out of reach only when nothing is loaded under it at all (a long ray from its centre of mass); ground
                // far below (a ledge) lets it fall, and the fall is measured from that ground
                var centre = N(Body.worldCenterOfMass);
                if (LongGround(centre, out float groundY))
                    _lastGroundY = Math.Min(_lastGroundY, groundY - Layout.Ground);
                else if (speed < 0.5f)
                {
                    Body.isKinematic = true;
                    _held = true;
                    _heldWhy = $"nothing loaded under it (no ground within {LongRay:0} m)";
                    return;
                }
            }
            _noGround = any ? 0f : _noGround + dt;
            if (any)
                _lastGroundY = position.Y;
            if (speed < SleepSpeed && Body.angularVelocity.magnitude < SleepSpin)
            {
                _still += dt;
                if (_still >= SleepAfter && !_sleepBroken)
                {
                    _still = 0f;
                    try
                    {
                        Body.Sleep();
                    }
                    catch (Exception)
                    {
                        _sleepBroken = true;
                    }
                }
            }
            else
                _still = 0f;
        }

        private string _heldWhy;

        // --- settling (spec 41) ---------------------------------------------------------------------------------------
        // 60 s after parking and 30 s after each wake or the player's mark (the probe key): every 2 s how it moved and
        // which contacts slid – the log's proof of a trailer that shakes or slides in place instead of settling
        private readonly SettleTrace _settle = new();
        private N3 _settleAt;
        private NQ _settleRot = NQ.Identity;
        // the time (Time.unscaledTimeAsDouble) of the player's last mark (Keys: the probe key), read by every parked trailer
        // here; a trailer made after it does not take it
        public static double MarkAt = double.NegativeInfinity;
        private double _markSeen = MarkAt;

        private void SettleStart(double now, string why, double seconds, bool parked = false)
        {
            if (Body == null)
                return;
            var rotation = Q(Body.rotation);
            if (!_settle.Active(now))
            {
                _settleAt = N(Body.position);
                _settleRot = rotation;
            }
            var v = N(Body.linearVelocity);
            _settle.Start(now, why, seconds, N3.Dot(v, N3.Transform(Forward, rotation)), N3.Dot(v, N3.Transform(Right, rotation)));
            if (parked)
                _calmFrom = now;
        }

        // --- the joint handbrake (spec 43) --------------------------------------------------------------------------------
        private ConfigurableJoint _hold;
        private float _holdK, _holdMax, _holdOffset, _holdFull, _holdC, _holdYawK, _holdYawC, _holdFor = float.MaxValue, _holdShare;
        private bool _holdSliding;
        private int _holdFollows;
        private string _holdTold;
        private NQ _holdRot = NQ.Identity;
        private float _holdYawReach;

        // Every awake parked step, before the wheels: the joint made when it is wanted, taken away when not (off in the
        // preferences, a rope on the trailer, held still, a guest's copy); past the grip its target dragged along
        private void HoldStep(N3 up)
        {
            string not = !Mod.JointHandbrake.Value ? "off in the preferences (JointHandbrake false): the wheels' springs"
                       : _ghost ? "a guest's copy"
                       : OnRope ? "a rope pulls it: the wheels roll"
                       : Body.isKinematic ? "held still"
                       : N3.Transform(Up, Q(Body.rotation)).Y < ParkHold.UprightCos ? "it lies on its side"
                       : _noGround > ParkHold.OffGround ? "no wheel on the ground" : null;
            if (not != null)
            {
                DropHold(not);
                return;
            }
            if (_hold == null && !MakeHold())
                return;
            // spec 48: made while it still rolled (a rope just off it), it takes hold over a second and a half
            if (_holdShare < 1f)
            {
                _holdFor += _lastDt;
                HoldDrives(ParkHold.Share(_holdFor));
            }
            var anchor = N(_go.transform.TransformPoint(_hold.anchor));
            var target = N(_hold.connectedAnchor);
            var offset = anchor - target;
            offset -= up * N3.Dot(offset, up);
            _holdOffset = offset.Length();
            float reach = ParkHold.Reach(_holdK, _holdMax);
            var move = ParkHold.Follow(offset, reach);
            _holdSliding = move != N3.Zero;
            if (_holdSliding)
            {
                _hold.connectedAnchor = U(target + move);
                _holdFollows++;
            }
            // turned past its yaw grip (a car pushed it round): made again where it stands, not turned back
            // (or leaning otherwise than when it was made: its pull along and across would point into the ground or out of it)
            float yaw = Math.Abs(Yaw(_holdRot, Q(Body.rotation)));
            if (yaw > ParkHold.FollowPast * _holdYawReach || N3.Dot(N3.Transform(Up, _holdRot), N3.Transform(Up, Q(Body.rotation))) < ParkHold.LeanCos)
            {
                int follows = _holdFollows + 1;
                RemoveHold();
                if (MakeHold(quiet: true))
                    _holdFollows = follows;
            }
        }

        private bool MakeHold(bool quiet = false)
        {
            try
            {
                float mass = Body.mass;
                var com = Body.centerOfMass;
                float grip = 0f;
                int grounded = 0;
                foreach (var wheel in _wheels)
                    if (wheel.Grounded && wheel.PeakMu > 0f)
                    {
                        grip += wheel.PeakMu;
                        grounded++;
                    }
                grip = grounded > 0 ? grip / grounded : ParkHold.Grip;
                (_holdK, _holdC) = ParkHold.Gains(mass);
                float c = _holdC;
                _holdFull = _holdMax = ParkHold.MaxForce(mass, _gravity, grip);
                float yawInertia = Math.Max(1f, Body.inertiaTensor.y);
                var (ka, ca) = ParkHold.Gains(yawInertia);
                (_holdYawK, _holdYawC) = (ka, ca);
                float maxTorque = _holdMax * Layout.WheelX;
                if (!quiet)
                    _holdFor = Body.linearVelocity.magnitude > ParkHold.SoftFrom ? 0f : float.MaxValue;
                _hold = _go.AddComponent<ConfigurableJoint>();
                _hold.autoConfigureConnectedAnchor = false;
                // at the ground under the centre of mass, where the tyres' grip acts
                _hold.anchor = new Vector3(com.x, Layout.Ground, com.z);
                _hold.axis = new Vector3(0f, 1f, 0f);             // joint X: up (yaw)
                _hold.secondaryAxis = new Vector3(0f, 0f, 1f);    // joint Y: along; joint Z: across
                _hold.connectedAnchor = _go.transform.TransformPoint(_hold.anchor);
                _hold.xMotion = _hold.yMotion = _hold.zMotion = ConfigurableJointMotion.Free;
                _hold.angularXMotion = _hold.angularYMotion = _hold.angularZMotion = ConfigurableJointMotion.Free;
                _hold.rotationDriveMode = RotationDriveMode.XYAndZ;
                HoldDrives(ParkHold.Share(_holdFor));
                _hold.enableCollision = false;
                _holdFollows = 0;
                _holdRot = Q(Body.rotation);
                _holdYawReach = Degrees(ParkHold.Reach(ka, maxTorque));
                if (!quiet)
                    Tell($"a joint holds it: along and across {_holdK:0} N/m and {c:0} N·s/m on {mass:0} kg (3 Hz, critically damped), " +
                     $"each way at most {_holdMax:0} N (the tyres' peak grip {grip:0.00} on its weight; past it the trailer slides, " +
                     $"the joint's point dragged along), yaw {ka:0} N·m/rad up to {maxTorque:0} N·m{(_holdShare < 1f ? $"; it still rolls at {Body.linearVelocity.magnitude:0.0} m/s: taking hold over {ParkHold.SoftSeconds} s" : "")}; the wheels and the jockey wheel give only their load");
                return true;
            }
            catch (Exception e)
            {
                _hold = null;
                Once.Warn("joint handbrake", $"handbrake: the joint could not be made ({e.Message}): the wheels' springs");
                return false;
            }
        }

        // The drives at a share of their most
        private void HoldDrives(float share)
        {
            _holdShare = share;
            _holdMax = _holdFull * share;
            var drive = new JointDrive { positionSpring = _holdK, positionDamper = _holdC, maximumForce = _holdMax };
            _hold.yDrive = drive;
            _hold.zDrive = drive;
            _hold.angularXDrive = new JointDrive { positionSpring = _holdYawK, positionDamper = _holdYawC, maximumForce = _holdMax * Layout.WheelX };
        }

        private void DropHold(string why)
        {
            if (_hold == null)
                return;
            RemoveHold();
            Tell($"the joint let go: {why}{(_holdFollows > 0 ? $" (it slid in {_holdFollows} steps while held)" : "")}");
        }

        private void RemoveHold()
        {
            try
            {
                // its drives off at once: Destroy takes it away only at the frame's end
                var none = new JointDrive { positionSpring = 0f, positionDamper = 0f, maximumForce = 0f };
                _hold.yDrive = none;
                _hold.zDrive = none;
                _hold.angularXDrive = none;
                Object.Destroy(_hold);
            }
            catch (Exception)
            {
                // gone with the trailer
            }
            _hold = null;
            _holdOffset = 0f;
            _holdSliding = false;
        }

        private void Tell(string what)
        {
            if (what == _holdTold)
                return;
            _holdTold = what;
            MelonLogger.Msg($"Test Trailer: handbrake: {what}");
        }

        // Spec 42: the first 3 s parked, a drag against its motion and turning (Calm), fading out; none on a rope
        private double _calmFrom = double.NegativeInfinity;
        private float _calmRate;

        private void CalmStep()
        {
            _calmRate = 0f;
            if (OnRope)
                return;
            var v = Body.linearVelocity;
            float rate = Calm.Rate(_clock.Elapsed.TotalSeconds - _calmFrom, v.magnitude);
            // nothing to calm: no force, so it can fall asleep
            if (rate <= 0f || v.magnitude < 0.005f && Body.angularVelocity.magnitude < 0.005f)
                return;
            _calmRate = rate;
            Body.AddForce(v * -rate, ForceMode.Acceleration);
            Body.AddTorque(Body.angularVelocity * -rate, ForceMode.Acceleration);
        }

        private void SettleStep(float dt, N3 up, N3 forward)
        {
            if (!_settle.Active(_clock.Elapsed.TotalSeconds))
                return;
            var v = N(Body.linearVelocity);
            var right = N3.Cross(up, forward);
            float yawRate = Degrees(N3.Dot(N(Body.angularVelocity), up));
            var rotation = Q(Body.rotation);
            _settle.Step(dt, N3.Dot(v, forward), N3.Dot(v, right), yawRate, Pitch(rotation), Roll(rotation));
            foreach (var wheel in _wheels)
                _settle.Touch(wheel.Name, wheel.Grounded, wheel.Grounded && wheel.Sliding, wheel.PlaneForce,
                              (float)Math.Sqrt(wheel.Offset * wheel.Offset + wheel.Along * wheel.Along), wheel.Force);
            if (_jockey != null)
                _settle.Touch("jockey", _jockey.Grounded, _jockey.Grounded && _jockey.Sliding, _jockey.PlaneForce, _jockey.Offset, _jockey.Force);
            foreach (var stand in _stands)
                if (stand.Down)
                    _settle.Touch($"stand {stand.Name}", stand.Force > 0f, stand.Sliding, stand.PlaneForce, stand.Held, stand.Force);
            if (_hold != null)
                _settle.Touch("joint", true, _holdSliding, Math.Min(_holdK * _holdOffset, _holdMax), _holdOffset);
        }

        private void SettleFrame(double now)
        {
            if (Body == null)
                return;
            bool marked = MarkAt > _markSeen;
            if (marked)
            {
                _markSeen = MarkAt;
                SettleStart(now, "the player's mark", SettleTrace.AfterWake);
            }
            if (!_settle.Started)
                return;
            var position = N(Body.position);
            var rotation = Q(Body.rotation);
            var forward = N3.Transform(Forward, rotation);
            var right = N3.Transform(Right, rotation);
            var moved = position - _settleAt;
            string line = _settle.Line(now, N3.Dot(moved, forward), N3.Dot(moved, right), Yaw(_settleRot, rotation),
                                       (_held ? "held" : _asleep ? "asleep" : "awake") + (_calmRate > 0f ? $", calmed {_calmRate:0.0}/s" : ""), marked);
            if (line == null)
                return;
            _settleAt = position;
            _settleRot = rotation;
            foreach (var one in line.Split('\n'))
                if (one.Length > 0)
                    MelonLogger.Msg(one);
        }

        // --- standing (spec 15) ---------------------------------------------------------------------------------------
        // A hitched trailer whose car stands (under 0.1 m/s), and a parked one: once a minute (and when a parked one wakes)
        // how far it drifted in that minute and how many of its wheels' steps slid – the log's proof that it stands still
        private const float StandingSpeed = 0.1f;
        private double _standSince = -1.0, _standEpisode = -1.0;
        private N3 _standBase, _standRight;
        private int _standSlides, _standWheelSteps, _standJockeySlides;
        private bool _standAsleep;

        private void Standing(bool standing)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (!standing || _ghost)
            {
                _standSince = -1.0;
                return;
            }
            var basePoint = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation);
            if (_jockey != null && _jockey.Sliding)
                _standJockeySlides++;
            if (_standSince < 0.0)
            {
                // a new standing: parked, or hitched and the car stopped
                _standEpisode = now;
                Restart(now, basePoint);
                return;
            }
            bool woke = _parked && _standAsleep && !_asleep;
            _standAsleep = _asleep;
            if (now - _standSince < 60.0 && !woke)
                return;
            var drift = basePoint - _standBase;
            float sideways = Math.Abs(N3.Dot(drift, _standRight));
            // said for the first 5 minutes of a standing (or after waking), later only when it drifted or slid
            bool early = now - _standEpisode <= 300.0;
            if (woke)
                _standEpisode = now;
            if (!early && !woke && drift.Length() <= 0.005f && _standSlides == 0 && _standJockeySlides == 0)
            {
                Restart(now, basePoint);
                return;
            }
            MelonLogger.Msg($"Test Trailer: standing: drifted {drift.Length() * 100f:0.0} cm in the last {(now - _standSince < 59.0 ? $"{now - _standSince:0} s" : "minute")} " +
                            $"({sideways * 100f:0.0} cm sideways), wheels sliding {_standSlides} of {_standWheelSteps} steps – {Preset.Name} " +
                            (_parked ? $"parked{(_held ? ", held" : _asleep ? ", asleep" : "")}, the jockey wheel sliding in {_standJockeySlides} frames" : $"hitched, '{Car.Name}' standing") +
                            (_stands.Count > 0 ? $"; stands {string.Join(", ", _stands.ConvertAll(st => st.Down ? $"{st.Name} {st.Force:0} N (at most {st.Largest:0})" : $"{st.Name} {(st.Slide > 0f ? "not on the ground" : "up")}"))}" : "") +
                            (woke ? "; it woke" : ""));
            Restart(now, basePoint);
        }

        private void Restart(double now, N3 basePoint)
        {
            _standSince = now;
            _standBase = basePoint;
            _standRight = N3.Transform(Right, LastRotation);
            _standSlides = _standWheelSteps = _standJockeySlides = 0;
            _standAsleep = _asleep;
        }
        private const float LongRay = 50f;

        // The ground anywhere below a point (within 50 m): whether the world under it is loaded, and its height
        private bool LongGround(N3 from, out float groundY)
        {
            groundY = float.MinValue;
            float best = float.MaxValue;
            int count = Scene.Raycast(U(from + new N3(0f, 0.5f, 0f)), U(new N3(0f, -1f, 0f)), Hits, LongRay, GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && i < Hits.Length; i++)
            {
                var hit = Hits[i];
                if (hit.m_Distance < best && IsGround(hit))
                {
                    best = hit.m_Distance;
                    groundY = hit.m_Point.y;
                }
            }
            return best < float.MaxValue;
        }

        // The trailer's turn against the car each step, as the joint sees it (its zero is the car's pose): yaw round the
        // car's up, pitch (the trailer's front up, +), roll (its right side up, +); the second's largest pitch and roll.
        // Whether Unity's PhysX joint measures the swing in the car's frame or the trailer's is not in the game's code
        // (native), so the off-camber run shows from these whether the pitch limit catches the roll at large turns.
        private float _jointYaw, _jointPitch, _jointRoll, _jointPitchMax, _jointRollMax;

        private void JointAngles(NQ car, NQ trailer)
        {
            var relative = NQ.Conjugate(car) * trailer;
            var forward = N3.Transform(Forward, relative);
            var right = N3.Transform(Right, relative);
            var up = N3.Transform(Up, relative);
            _jointYaw = Degrees(Math.Atan2(forward.X, forward.Z));
            _jointPitch = Degrees(Math.Asin(Math.Clamp(forward.Y, -1f, 1f)));
            _jointRoll = Degrees(Math.Atan2(right.Y, up.Y));
            _jointPitchMax = Math.Max(_jointPitchMax, Math.Abs(_jointPitch));
            _jointRollMax = Math.Max(_jointRollMax, Math.Abs(_jointRoll));
        }

        // The roll stop: θ the trailer's turn round its forward axis that would bring its up onto the car's (the car's up
        // seen across that axis); past ±25° a torque along that axis turns the trailer back toward the car and the same
        // the other way turns the car toward the trailer, damped on their relative roll rate, capped
        private void RollStop(NQ carRot, NQ rotation)
        {
            var forward = N3.Transform(Forward, rotation);
            var up = N3.Transform(Up, rotation);
            var carUp = N3.Transform(Up, carRot);
            carUp -= forward * N3.Dot(carUp, forward);
            if (carUp.LengthSquared() < 1e-6f)
                return;
            carUp = N3.Normalize(carUp);
            float theta = (float)Math.Atan2(N3.Dot(N3.Cross(up, carUp), forward), N3.Dot(up, carUp));
            float free = RollFree * (float)Math.PI / 180f;
            float excess = Math.Abs(theta) - free;
            if (excess <= 0f)
                return;
            float rate = N3.Dot(N(Body.angularVelocity) - N(_carBody.angularVelocity), forward);
            // the spring capped on its own, so the damper still works when it is; the total at most 1.5 × the cap, and
            // never pulling the trailer outward on its way back in
            float spring = Math.Clamp(_rollSpring * Math.Sign(theta) * excess, -_rollMaxTorque, _rollMaxTorque);
            float torque = Math.Clamp(spring - _rollDamper * rate, -1.5f * _rollMaxTorque, 1.5f * _rollMaxTorque);
            if (Math.Sign(torque) != Math.Sign(theta))
                torque = 0f;
            Body.AddTorque(U(forward * torque));
            _carBody.AddTorque(U(forward * -torque));
            _rollTorqueMax = Math.Max(_rollTorqueMax, Math.Abs(torque));
            _rollStopSteps++;
        }

        private const float TeleportDistance = 2f, TeleportAngle = 30f;
        private bool _carSeen;
        private N3 _carLastPos;
        private NQ _carLastRot = NQ.Identity;

        // Called by the add-on right after it stepped the scene: the poses that step left
        private void After()
        {
            if (!_subscribed || _stepFailure != null)
                return;
            try
            {
                if (_parked || Body == null || _go == null || _carBody == null)
                    return;
                Record(N(Body.position), Q(Body.rotation), N(_carBody.position), Q(_carBody.rotation));
            }
            catch (Exception e)
            {
                _stepFailure = $"recording the poses after the step failed: {e.GetType().Name}: {e.Message}";
            }
        }

        private void Record(N3 trailerPos, NQ trailerRot, N3 carPos, NQ carRot)
        {
            _trailerPrevPos = _trailerCurPos;
            _trailerPrevRot = _trailerCurRot;
            _carPrevPos = _carCurPos;
            _carPrevRot = _carCurRot;
            _trailerCurPos = trailerPos;
            _trailerCurRot = trailerRot;
            _carCurPos = carPos;
            _carCurRot = carRot;
            _posesRecorded++;
            _lastStepTicks = Stopwatch.GetTimestamp();
        }

        // The joint's force (Joint.currentForce: a call the game never makes, restored by the interop). If it fails once,
        // it is not read again: the overload check and the hitch numbers then go without it, and the log says so.
        private bool _forceFailed;

        private bool Force(out Vector3 force)
        {
            force = new Vector3(0f, 0f, 0f);
            if (_forceFailed || _joint == null)
                return false;
            try
            {
                force = _joint.currentForce;
                return true;
            }
            catch (Exception e)
            {
                _forceFailed = true;
                MelonLogger.Warning($"Test Trailer: the hitch force unread (Joint.currentForce: {e.Message}); no overload check and no hitch numbers from now");
                return false;
            }
        }

        // --- every frame ------------------------------------------------------------------------------------------------
        // Why a hitched trailer must come off the car now, or null: park true – it is parked where it stands (spec 13:
        // the car gone or moved, or the towing gone wrong); false – a failure of our own, it is removed
        public string Check(out bool park)
        {
            park = false;
            if (_go == null || Body == null)
                return "the trailer was destroyed";
            if (_stepFailure != null)
                return _stepFailure;
            if (FirstStep.Silent(_stepsTotal, _clock.Elapsed.TotalSeconds - _builtAt, Time.frameCount - _builtFrame))
                return $"Fusion's physics step never called the wheels in {FirstStep.Seconds} s and {FirstStep.Frames} frames after its build (OnBeforeSimulate silent)";
            park = true;
            if (!Car.Alive || _carBody == null)
                return "the car is gone";
            if (_overload >= OverloadSeconds)
                return $"the hitch force stayed over {OverloadTimes} times the trailer's weight ({OverloadTimes * Preset.Mass * _gravity / 1000f:0.0} kN) for {OverloadSeconds} s";
            // spec 32: only falling – sitting on its belly on a rock it stays on the car; spec 59: and with no ground under it
            // at all (off a cliff with the car it falls onto the ground below, on the ball)
            if (Stranded.Falling(_noGround, Body.linearVelocity.y) && !LongGround(N(Body.worldCenterOfMass), out _))
                return $"no wheel on the ground for {NoGroundSeconds} s, falling ({-Body.linearVelocity.y:0.0} m/s down)";
            var car = Q(_carRoot.rotation);
            var trailer = Q(_go.transform.rotation);
            if (TurnOver.Yaw(car, trailer, out float yaw) && yaw > Jackknife)
                return $"jackknifed ({yaw:0}° between car and trailer, past the soft stop at {YawSoftFrom:0}°)";
            // spec 54: on its side or its roof, not pitched however steeply (0.0.54: any 60° off upright)
            if (TurnOver.Over(trailer, out string trailerHow))
                return $"the trailer turned over ({trailerHow})";
            if (TurnOver.Over(car, out string carHow))
                return $"the car turned over ({carHow})";
            float drop = _carRoot.TransformPoint(U(_hitchCar)).y - _go.transform.position.y;
            if (drop > MaxDrop)
                return $"the trailer's coupling fell {drop:0.0} m below the car's hitch";
            park = false;
            return null;
        }

        // Why a parked trailer must go now, or null (its own checks: turned over, fallen through, no ground while moving)
        public string ParkedCheck()
        {
            if (_go == null || Body == null)
                return "the trailer was destroyed";
            if (_stepFailure != null)
                return _stepFailure;
            if (FirstStep.Silent(_stepsTotal, _clock.Elapsed.TotalSeconds - _builtAt, Time.frameCount - _builtFrame))
                return $"Fusion's physics step never called the wheels in {FirstStep.Seconds} s and {FirstStep.Frames} frames after its build (OnBeforeSimulate silent)";
            if (_held)
            {
                _guardSet = false;
                return null;
            }
            // spec 35: a jump of more than 50 m from one frame to the next is a physics fault, not a fall (16:05:21 on
            // 3 December: 5183 m in 55 ms as a winch hooked it) – back where it last stood settled, held until the ground
            // answers; never taken away for it
            var now3 = N(Body.position);
            if (_guardSet && JumpGuard.Jumped(N3.Distance(now3, _guardPos)) && SettledAt > double.NegativeInfinity)
            {
                var v = Body.linearVelocity;
                var back = _settledBase - N3.Transform(new N3(0f, Layout.Ground, 0f), _settledRot);
                DropHold("put back after a jump");
                MelonLogger.Warning($"Test Trailer: the parked trailer jumped {N3.Distance(now3, _guardPos):0.0} m in one frame (from {Measure.F(_guardPos)} to {Measure.F(now3)}, " +
                                    $"{v.magnitude:0} m/s, spin {Body.angularVelocity.magnitude:0.0} rad/s{(OnRope ? ", a rope on it" : "")}): a physics fault – put back where it stood settled " +
                                    $"{Now - SettledAt:0} s ago at {Measure.F(back)}, held until the ground answers");
                PutBack(back, _settledRot, "put back after a jump");
                return null;
            }
            _guardPos = now3;
            _guardSet = true;
            float tilt = Tilt(Q(Body.rotation));
            if (UnderGround(out string under) && Rescue(under))
                return null;
            if (tilt < MaxTilt && _noGround <= 0f && !_asleep && OpenSky(now3 + N3.Transform(new N3(0f, Layout.Ground, 0f), Q(Body.rotation))))
            {
                _groundedAt = now3;
                _groundedRot = Q(Body.rotation);
                _groundedSet = true;
            }
            if (tilt > MaxTilt)
            {
                // spec 24 and 32: put back on its wheels on a free place; none – it stays lying, tried again later
                if (!_uprightTries.Due(_clock.Elapsed.TotalSeconds))
                    return null;
                string righted = Upright(tilt);
                _lastGroundY = Body.position.y;
                MelonLogger.Msg($"Test Trailer: the parked trailer turned over{righted}");
                return null;
            }
            float y = Body.position.y;
            // spec 59: falling is rescued only with no ground under it at all; off a cliff onto the ground below it lands
            // there (0.0.55 before put it back on top: 4 times in Latest (109).log, 13.6 m and the like over the ground below)
            bool falling = Stranded.Falling(_noGround, Body.linearVelocity.y) && !LongGround(N(Body.worldCenterOfMass), out _);
            if (y < _lastGroundY - MaxDrop && Rescue($"fell through the ground ({_lastGroundY - y:0.0} m below where it last stood)"))
                return null;
            if (falling && Rescue($"is falling with no ground under it ({-Body.linearVelocity.y:0.0} m/s down)"))
                return null;
            if (y < _lastGroundY - MaxDrop)
                return $"the parked trailer fell through the ground ({_lastGroundY - y:0.0} m below where it last stood)";
            if (falling)
                return $"no wheel of the parked trailer on the ground for {NoGroundSeconds} s, falling ({-Body.linearVelocity.y:0.0} m/s down)";
            return null;
        }

        // The frame's part of parking: the joint taken away, a trailer on its side or roof put back on its wheels where it
        // is (held until the ground answers), the jockey wheel set at the coupling's height, the car's collisions back once
        // nothing overlaps
        public void Park(string why)
        {
            // spec 24: the towing car's Rear point back on the car at once
            WinchRear.Back(this, "parked: " + why);
            if (!_parked)
            {
                FreeJoint();
                _parked = true;
            }
            string meets = MeetTerrain();
            ParkRequest = null;
            _closing = false;
            if (_joint != null)
            {
                Object.Destroy(_joint);
                _joint = null;
            }
            string righted = "";
            var rotation = Q(Body.rotation);
            float tilt = Tilt(rotation);
            if (tilt > RightFrom)
                righted = Upright(tilt);
            try
            {
                if (!_held)
                    Body.WakeUp();
            }
            catch (Exception)
            {
                // it wakes on its own with the first force
            }
            _carIgnorePending = _ignoredColliders.Count > 0;
            _parkedAt = _clock.Elapsed.TotalSeconds;
            SettleStart(_parkedAt, why.Length > 40 ? why.Substring(0, 40) : why, SettleTrace.Window, true);
            _noGround = 0f;
            _still = 0f;
            _lastGroundY = Body.position.y;
            var position = N(Body.position);
            rotation = Q(Body.rotation);
            bool armed = !_held && _jockey != null && _jockey.Arm(this, position, rotation);
            if (armed)
                _jockeyArmedAt = position;
            LastCoupling = position;
            LastRotation = rotation;
            JockeyVisuals();
            MelonLogger.Msg($"Test Trailer: parked at {Measure.F(position)}, " +
                            (armed ? $"jockey wheel on '{GroundName(_jockey.GroundId)}' ({_jockey.Rest:0.00} m under its clamp, the coupling held at that height; {_jockey.Describe()})"
                                : "the jockey wheel set once the ground answers") +
                            $"; handbrake on (each wheel's stick point held along as well as across); {meets}; asleep when still – {why}{righted}");
        }

        // Moved to a place, held still until the ground answers. The joint handbrake goes first (spec 48: 0.0.47's put-back
        // was held and let go in one frame, no step between, so the joint stayed tied to the old place and tore at it).
        private void PutBack(N3 at, NQ rotation, string why)
        {
            DropHold(why);
            Body.isKinematic = true;
            _held = true;
            _heldWhy = why;
            Body.position = U(at);
            Body.rotation = U(rotation);
            _go.transform.SetPositionAndRotation(U(at), U(rotation));
            _lastGroundY = at.Y;
            _noGround = 0f;
            if (_jockey != null)
                _jockey.Armed = false;
            _guardSet = false;
        }

        // spec 48: a trailer under the ground (never taken away for it) goes back where it last stood settled, or where its
        // wheels last stood on the ground; three times a minute at most. False: no such place, or the fourth time.
        private readonly Rescues _rescues = new();
        private N3 _groundedAt;
        private NQ _groundedRot = NQ.Identity;
        private bool _groundedSet;
        private double _nextUnderLook;

        private bool Rescue(string why)
        {
            bool settled = SettledAt > double.NegativeInfinity;
            if (!_rescues.Take(_clock.Elapsed.TotalSeconds))
                return false;
            var was = N(Body.position);
            // spec 55: no place to go back to, or that place itself under the world (a pose kept before 0.0.55) – out onto
            // the ground on top, where it is
            if (!settled && !_groundedSet)
                return LiftOut(why, "no place where it stood before");
            var rot = settled ? _settledRot : _groundedRot;
            var at = settled ? _settledBase - N3.Transform(new N3(0f, Layout.Ground, 0f), rot) : _groundedAt;
            if (BuriedAt(at + N3.Transform(new N3(0f, Layout.Ground, 0f), rot), out _, out string backHow))
                return LiftOut(why, $"where it stood before is {backHow}");
            // spec 59: not into a car standing there now (Latest (109).log, 07:28:44: put back into the car that had pushed it off)
            if (!Room(rot, at, out string taken, true))
                return LiftOut(why, $"where it stood before is taken ({taken} in the way)");
            MelonLogger.Msg($"Test Trailer: the parked trailer {why} at {Measure.F(was)}: put back where it last stood " +
                            $"{(settled ? $"settled {Now - SettledAt:0} s ago" : "on its wheels")}, {Measure.F(at)} ({N3.Distance(was, at):0.0} m away), held until the ground answers");
            PutBack(at, rot, "put back on the ground");
            return true;
        }

        // spec 55: upright, its heading kept, onto the ground on top of where it is; false when there is none
        private bool LiftOut(string why, string because)
        {
            var was = N(Body.position);
            var ahead = N3.Transform(Forward, Q(Body.rotation));
            ahead.Y = 0f;
            float heading = ahead.LengthSquared() > 1e-6f ? (float)Math.Atan2(ahead.X, ahead.Z) : 0f;
            var upright = NQ.CreateFromAxisAngle(Up, heading);
            // spec 59: on a free place – where it is, then 0.5 … 2 m aside (Pure/FreePlace), nothing in the way, cars counted
            var tries = FreePlace.Tries(N3.Transform(Right, upright), N3.Transform(Forward, upright));
            N3 at = was;
            NQ turned = upright;
            string how = null, aboveWhy = null, blocker = null;
            bool Fits(N3 t)
            {
                if (!FromAbove(was + t, upright, out var a, out var r, out string h, true, true))
                {
                    aboveWhy ??= h;
                    return false;
                }
                if (!Room(r, a, out string b, true))
                {
                    blocker ??= b;
                    return false;
                }
                at = a;
                turned = r;
                how = h;
                return true;
            }
            int found = FreePlace.First(tries, Fits);
            if (found < 0)
            {
                MelonLogger.Msg($"Test Trailer: the parked trailer {why} at {Measure.F(was)}; {because}, and no free ground on top to put it on " +
                                $"({(blocker != null ? $"{blocker} in the way" : "")}{(blocker != null && aboveWhy != null ? "; " : "")}{aboveWhy ?? ""})");
                return false;
            }
            string aside = tries[found] == N3.Zero ? "" : $", {tries[found].Length():0.0} m aside to a free place";
            MelonLogger.Msg($"Test Trailer: the parked trailer {why} at {Measure.F(was)}; {because}: put on the ground on top of it, {how}{aside}; held until the ground answers");
            PutBack(at, turned, "put back on the ground");
            return true;
        }

        // Under the ground: no wheel on it for a second, and the terrain over its centre of mass or nothing at all under it
        // spec 55: also standing on its wheels under the terrain or inside a rock (on rocks inside a hill, Latest (107).log),
        // and the terrain looked for up to 120 m over it (it was 40 m: the hill's top 40–42 m over a trailer was missed)
        private bool UnderGround(out string how)
        {
            how = null;
            double now = _clock.Elapsed.TotalSeconds;
            if (now < _nextUnderLook)
                return false;
            _nextUnderLook = now + 0.5;
            if (_noGround < 1f)
            {
                if (_noGround > 0f || OpenSky(N(Body.position) + N3.Transform(new N3(0f, Layout.Ground, 0f), Q(Body.rotation))))
                    return false;
                how = $"stands {_skyHow}";
                return true;
            }
            var centre = N(Body.worldCenterOfMass);
            const float over = SkyFrom;
            int count = Scene.Raycast(U(centre + new N3(0f, over, 0f)), U(new N3(0f, -1f, 0f)), _aboveHits, over, GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && i < _aboveHits.Length; i++)
            {
                var collider = _aboveHits[i].collider;
                if (collider == null || collider.TryCast<TerrainCollider>() == null)
                    continue;
                how = $"went under the ground ({over - _aboveHits[i].m_Distance:0.0} m of it over its middle)";
                return true;
            }
            if (!LongGround(centre, out _))
                how = "went under the ground (none under it)";
            return how != null;
        }

        // Turned over: upright where it is, its heading kept, its wheels on the ground under it, held until that answers
        private string Upright(float tilt)
        {
            var rotation = Q(Body.rotation);
            var ahead = N3.Transform(Forward, rotation);
            ahead.Y = 0f;
            float heading = ahead.LengthSquared() > 1e-6f ? (float)Math.Atan2(ahead.X, ahead.Z) : 0f;
            var upright = NQ.CreateFromAxisAngle(Up, heading);
            var position = N(Body.position);
            // spec 16 and 24: a free place near where it lay – where it lay, then 0.5 … 2 m to its right, left, back and front
            // (Pure/FreePlace), the first where the ground from above answers under every wheel and nothing (bodies, cars –
            // the towing one too – static colliders) is in the way; none: it stays lying, tried again later (spec 32).
            // 0.0.21 put it back at its own height with no ground loaded under a wheel, beside a car, and it turned over again.
            var flatRight = N3.Transform(Right, upright);
            var flatAhead = N3.Transform(Forward, upright);
            var tries = FreePlace.Tries(flatRight, flatAhead);
            N3 at = position;
            NQ turned = upright;
            string aboveWhy = null, blocker = null;
            bool lift = false;
            bool Fits(N3 t)
            {
                if (!FromAbove(position + t, upright, out var a, out var r, out string how, true, lift))
                {
                    aboveWhy ??= how;
                    return false;
                }
                if (!Room(r, a, out string b, true))
                {
                    blocker ??= b;
                    return false;
                }
                at = a;
                turned = r;
                return true;
            }
            // spec 55: first where it lay, on its own level; only then out of a hill or a rock onto the ground on top
            int found = FreePlace.First(tries, Fits);
            if (found < 0)
            {
                lift = true;
                found = FreePlace.First(tries, Fits);
            }
            double clock = _clock.Elapsed.TotalSeconds;
            if (found < 0)
            {
                // spec 32: it stays lying (0.0.28 took it away with its line), tried again in 5 s, after three in a row in 60 s
                _uprightTries.NoPlace(clock);
                string place = $"no free place within 2 m to put it back on its wheels ({(blocker != null ? $"{blocker} in the way" : "")}{(blocker != null && aboveWhy != null ? "; " : "")}{(aboveWhy != null ? $"the ground: {aboveWhy}" : "")})";
                return $"; it lay {tilt:0}° off upright: {place} – left lying, tried again in {_uprightTries.Next - clock:0} s (a winch on its points pulls it, Ctrl+T removes it)";
            }
            _uprightTries.PutBack(clock);
            var shift = tries[found];
            string placedHow = shift == N3.Zero ? "on the ground found from above under every wheel"
                : $"on the ground found from above under every wheel, {shift.Length():0.0} m aside to a free place{(blocker != null ? $" ({blocker} in the way where it lay)" : "")}";
            PutBack(at, turned, "put back on its wheels");
            return $"; it lay {tilt:0}° off upright: put back on its wheels, its heading kept, {placedHow}; held until the ground answers";
        }

        // Every frame while parked: let go once the ground under all its wheels answers (twice a second), the car's
        // collisions back once nothing of the car overlaps it, asleep/awake said (at most every 5 s)
        public void ParkedFrame()
        {
            double now = _clock.Elapsed.TotalSeconds;
            Standing(true);
            Settle();
            // 0.0.26: on a rope the stands stay up (they held it by 3.9 kN each and went down again at every pause)
            StandsFrame(!OnRope);
            SettleFrame(now);
            if (_held && now >= _nextGroundLook)
            {
                _nextGroundLook = now + 0.5;
                if (GroundAnswers(out string missing, out float lowest))
                {
                    _held = false;
                    Body.isKinematic = false;
                    Body.linearVelocity = Body.angularVelocity = Vector3.zero;
                    try
                    {
                        Body.WakeUp();
                    }
                    catch (Exception)
                    {
                        // it wakes with the first force
                    }
                    var position = N(Body.position);
                    // the fall, if the ground is lower than its wheels, measured from that ground
                    _lastGroundY = Math.Min(position.Y, lowest - Layout.Ground);
                    // spec 34: put back on its wheels – the leg set to its stance (the coupling at the ball's height)
                    bool level = _heldWhy == "put back on its wheels" || _heldWhy is "put back after a jump" or "put back on the ground";
                    bool armed = _jockey != null && (level ? _jockey.Stance(this, position, Q(Body.rotation), Layout.Ground) : _jockey.Arm(this, position, Q(Body.rotation)));
                    if (armed)
                        _jockeyArmedAt = position;
                    MelonLogger.Msg($"Test Trailer: let go: the ground under all its wheels answers ({_heldWhy ?? "held"}; the lowest {position.Y + Layout.Ground - lowest:0.00} m under the ground at its coupling); " +
                                    (armed ? $"jockey wheel on '{GroundName(_jockey.GroundId)}', {_jockey.Rest:0.00} m under its clamp" : "the jockey wheel finds no ground: the coupling rests on the drawbar"));
                    _heldWhy = null;
                }
                else
                {
                    if (_heldWhy != _heldTold)
                    {
                        _heldTold = _heldWhy;
                        MelonLogger.Msg($"Test Trailer: held still (kinematic): {_heldWhy ?? "built"}; {missing}");
                    }
                    // its own rays may start under the ground (a trailer sunk): the ground looked for from above, at most
                    // every 2 s, and the trailer put on it
                    if (now >= _nextAbove)
                    {
                        _nextAbove = now + 2.0;
                        // none of its own long rays finds ground (it may stand in a rock): forced onto the ground from above,
                        // then out of anything it would stand in; some do: only when the kept height is more than 0.3 m off
                        bool none = NoWheelAnswers();
                        bool placedAbove = FromAbove(N(Body.position), Q(Body.rotation), out var at, out var turn, out string how, none, lift: true);
                        if (placedAbove && !FreeSpot(ref at, turn, out string blocked))
                            how += $"; no free place within 2 m ({blocked} in the way)";
                        if (!placedAbove && how != null && how != _aboveTold)
                        {
                            _aboveTold = how;
                            MelonLogger.Msg($"Test Trailer: held: {how}; still held");
                        }
                        if (placedAbove)
                        {
                            Body.position = U(at);
                            Body.rotation = U(turn);
                            _go.transform.SetPositionAndRotation(U(at), U(turn));
                            LastCoupling = at;
                            LastRotation = turn;
                            _nextGroundLook = 0.0;
                            if (how != _aboveTold)
                            {
                                _aboveTold = how;
                                MelonLogger.Msg($"Test Trailer: held: {how}{(none ? " (none of its wheels' own rays found ground)" : "")}");
                            }
                        }
                    }
                }
            }
            if (_carIgnorePending)
                CarCollisionsBack();
            if (_asleep != _asleepTold && now >= _nextSleepLog)
            {
                _asleepTold = _asleep;
                _nextSleepLog = now + 5.0;
                MelonLogger.Msg($"Test Trailer: parked trailer {(_asleep ? "asleep (no wheel forces until something wakes it)" : "awake")}");
            }
        }

        private string _heldTold;
        private double _nextAbove;
        private string _aboveTold;

        // --- the ground from above (0.0.12) -----------------------------------------------------------------------------
        // Rays from 30 m above the coupling's and each wheel's place down 60 m, every hit along them looked at: only ground
        // the wheels would stand on (IsGround: no loose or kinematic body, not ours, not the car; its normal at least 0.5
        // up), at most 3 m above the height the pose has there (so no roof, bridge, overhang or tree over it); of those the
        // one nearest that height, the terrain instead only when it lies above it and the nearest is more than 0.3 m off (a
        // trailer sunk under it; one kept on a bridge or a deck stays there). When the ground under the coupling is more than
        // 0.3 m off where the pose has it, the trailer goes on the found ground: its heading kept, its coupling at its own
        // height over that ground, pitched and rolled until the wheels stand at their static compression (two passes, at most
        // 25° and 20°); a wheel may then stand at most 0.03 m over its static height and hang at most its travel, else the
        // whole trailer is lifted until the highest wheel just touches and settles. Otherwise false, nothing moved, and why.
        private const float AboveFrom = 30f, AboveReach = 60f, AboveOff = 0.3f, AboveWindow = 3f;
        private readonly Il2CppStructArray<RaycastHit> _aboveHits = new(64);

        // lift (spec 55): a spot under the terrain or inside a rock goes onto the ground on top; without it, no ground
        private bool Ground(N3 at, out float y, out string why, bool lift = false)
        {
            y = 0f;
            why = null;
            // Every hit along the ray: when the buffer comes back full (a canopy, a pile), cast again from just under the
            // lowest hit so far, so the ground is never dropped
            var heights = new List<(float height, bool terrain)>();
            float top = at.Y + AboveFrom, reach = AboveReach;
            int hits = 0, above = 0;
            for (int round = 0; round < 6 && reach > 0.01f; round++)
            {
                int count = Scene.Raycast(U(new N3(at.X, top, at.Z)), U(new N3(0f, -1f, 0f)), _aboveHits, reach, GroundMask, QueryTriggerInteraction.Ignore);
                float lowest = 0f;
                for (int i = 0; i < count && i < _aboveHits.Length; i++)
                {
                    var hit = _aboveHits[i];
                    hits++;
                    lowest = Math.Max(lowest, hit.m_Distance);
                    if (hit.m_Normal.y < 0.5f || !IsGround(hit))
                        continue;
                    float height = top - hit.m_Distance;
                    if (height > at.Y + AboveWindow)
                    {
                        above++;
                        continue;
                    }
                    heights.Add((height, hit.collider != null && hit.collider.TryCast<TerrainCollider>() != null));
                }
                if (count < _aboveHits.Length)
                    break;
                top -= lowest + 0.01f;
                reach -= lowest + 0.01f;
            }
            if (heights.Count == 0)
            {
                // spec 55: nothing near a trailer inside a hill – the ground on top of it
                if (lift && BuriedAt(at, out float surface, out string buriedHow) && !float.IsNaN(surface) && surface > at.Y)
                {
                    _lifted ??= $"{buriedHow}: lifted {surface - at.Y:0.0} m onto the ground on top";
                    y = surface;
                    return true;
                }
                why = hits == 0 ? "no hit at all from above" : $"{hits} hits from above, none ground within {AboveWindow} m over the kept height ({above} higher)";
                return false;
            }
            // The qualified hit nearest the kept height, above or below it; the terrain instead only when it lies above the
            // kept height and that nearest one is more than 0.3 m off (a trailer sunk under it) – a trailer kept on a bridge,
            // a pier or a deck stays on it
            float nearest = heights[0].height, terrainAbove = float.NaN;
            foreach (var (height, terrain) in heights)
            {
                if (Math.Abs(height - at.Y) < Math.Abs(nearest - at.Y))
                    nearest = height;
                if (terrain && height > at.Y && (float.IsNaN(terrainAbove) || height < terrainAbove))
                    terrainAbove = height;
            }
            y = Math.Abs(nearest - at.Y) <= AboveOff || float.IsNaN(terrainAbove) ? nearest : terrainAbove;
            // spec 55: the ground chosen under the terrain or inside a rock – onto the ground on top, or none
            if (BuriedAt(new N3(at.X, y, at.Z), out float onTop, out string buried))
            {
                if (!lift || float.IsNaN(onTop) || onTop <= y)
                {
                    why = $"the ground found is {buried}";
                    return false;
                }
                _lifted ??= $"{buried}: lifted {onTop - y:0.0} m onto the ground on top";
                y = onTop;
            }
            return true;
        }

        // --- under the world (spec 55, Pure/Buried) ---------------------------------------------------------------------
        // One ray from 120 m over a spot down to it, the terrain and the rocks it meets; for a rock over the spot, a ray
        // from the spot straight up tells an overhang (met from below) from the inside of the rock (not met)
        private const float SkyFrom = 120f;
        private readonly Il2CppStructArray<RaycastHit> _skyHits = new(64);
        private readonly Il2CppStructArray<RaycastHit> _upHits = new(32);
        private readonly List<Buried.Hit> _buriedHits = new();
        private readonly List<int> _buriedIds = new();
        private readonly HashSet<int> _seenFromBelow = new();
        private int _rockMask = -1;
        private string _lifted;

        private bool BuriedAt(N3 spot, out float top, out string how)
        {
            top = float.NaN;
            how = null;
            if (_rockMask < 0)
            {
                _rockMask = 0;
                foreach (var name in new[] { "Rock", "CampableRock" })
                {
                    int layer = LayerMask.NameToLayer(name);
                    if (layer >= 0)
                        _rockMask |= 1 << layer;
                }
            }
            _buriedHits.Clear();
            _buriedIds.Clear();
            float from = spot.Y + SkyFrom;
            int count = Scene.Raycast(U(new N3(spot.X, from, spot.Z)), U(new N3(0f, -1f, 0f)), _skyHits, SkyFrom, GroundMask, QueryTriggerInteraction.Ignore);
            float rockHighest = float.NaN;
            for (int i = 0; i < count && i < _skyHits.Length; i++)
            {
                var hit = _skyHits[i];
                var collider = hit.collider;
                if (collider == null)
                    continue;
                bool terrain = collider.TryCast<TerrainCollider>() != null;
                bool rock = !terrain && (_rockMask & (1 << collider.gameObject.layer)) != 0;
                if (!terrain && !rock)
                    continue;
                float height = from - hit.m_Distance;
                _buriedHits.Add(new Buried.Hit
                {
                    Height = height,
                    Kind = terrain ? Buried.Kind.Terrain : Buried.Kind.Rock,
                    Ground = hit.m_Normal.y >= 0.5f && IsGround(hit),
                });
                _buriedIds.Add(hit.m_Collider);
                if (rock && height > spot.Y + Buried.Over)
                    rockHighest = float.IsNaN(rockHighest) ? height : Math.Max(rockHighest, height);
            }
            if (!float.IsNaN(rockHighest))
            {
                _seenFromBelow.Clear();
                float up = rockHighest - spot.Y;
                int above = Scene.Raycast(U(spot + new N3(0f, 0.3f, 0f)), U(new N3(0f, 1f, 0f)), _upHits, up, _rockMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < above && i < _upHits.Length; i++)
                    _seenFromBelow.Add(_upHits[i].m_Collider);
                for (int i = 0; i < _buriedHits.Count; i++)
                {
                    var hit = _buriedHits[i];
                    hit.FromBelow = _seenFromBelow.Contains(_buriedIds[i]);
                    _buriedHits[i] = hit;
                }
            }
            return Buried.At(spot.Y, _buriedHits, out top, out how);
        }

        // Whether a spot is under the open sky, for the poses a rescue goes back to (the settled one, the last on its
        // wheels): asked again only once it has moved 0.25 m; the first refusal of each kind said
        private N3 _skyAt;
        private bool _skySet, _skyOk = true;
        private string _skyHow, _skyTold;

        private bool OpenSky(N3 spot)
        {
            if (_skySet && N3.DistanceSquared(spot, _skyAt) < 0.0625f)
                return _skyOk;
            _skySet = true;
            _skyAt = spot;
            _skyOk = !BuriedAt(spot, out _, out _skyHow);
            if (!_skyOk && _skyHow != _skyTold)
            {
                _skyTold = _skyHow;
                MelonLogger.Msg($"Test Trailer: where it stands now, {Measure.F(spot)}, is {_skyHow}: not kept as a place to go back to");
            }
            return _skyOk;
        }

        // force: placed on the found ground even when it is within 0.3 m (righting, a trailer stuck in something)
        // lift (spec 55): out of the terrain or a rock onto the ground on top (see Ground)
        private bool FromAbove(N3 origin, NQ rotation, out N3 placedAt, out NQ placedRot, out string how, bool force = false, bool lift = false)
        {
            placedAt = origin;
            placedRot = rotation;
            _lifted = null;
            var basePoint = origin + N3.Transform(new N3(0f, Layout.Ground, 0f), rotation);
            if (!Ground(basePoint, out float groundY, out how, lift))
            {
                how = $"no ground from above under the coupling: {how}";
                return false;
            }
            float off = groundY - basePoint.Y;
            // within 0.3 m of where it was kept: not moved at all
            if (!force && Math.Abs(off) <= AboveOff)
            {
                how = null;
                return false;
            }
            var ahead = N3.Transform(Forward, rotation);
            ahead.Y = 0f;
            float heading = ahead.LengthSquared() > 1e-6f ? (float)Math.Atan2(ahead.X, ahead.Z) : 0f;
            var level = NQ.CreateFromAxisAngle(Up, heading);
            var ground = new N3(basePoint.X, groundY, basePoint.Z);
            float pitch = 0f, roll = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                var turn = Rotation(level, pitch, roll);
                var o = ground - N3.Transform(new N3(0f, Layout.Ground, 0f), turn);
                float sum = 0f, sumZ = 0f, left = 0f, right = 0f;
                foreach (var wheel in _wheels)
                {
                    var contact = o + N3.Transform(wheel.RestContact, turn);
                    float rise = Ground(contact, out float y, out _, lift) ? y - contact.Y : 0f;
                    sum += rise;
                    sumZ += wheel.RestContact.Z;
                    if (wheel.Mount.X < 0f)
                        left += rise;
                    else
                        right += rise;
                }
                // as at building (PlaceAt): the wheels behind the coupling, a rise pitches the trailer up round it
                float meanRise = sum / _wheels.Length, meanZ = sumZ / _wheels.Length;
                pitch += Degrees(Math.Asin(Math.Clamp(meanRise / Math.Max(0.5f, -meanZ), -1f, 1f)));
                roll += Degrees(Math.Asin(Math.Clamp((right - left) / (_wheels.Length / 2f) / (2f * Layout.WheelX), -1f, 1f)));
                pitch = Math.Clamp(pitch, -MaxPitchFix, MaxPitchFix);
                roll = Math.Clamp(roll, -MaxRollFix, MaxRollFix);
            }
            var finalRot = Rotation(level, pitch, roll);
            var finalAt = ground - N3.Transform(new N3(0f, Layout.Ground, 0f), finalRot);
            // Every wheel: at most 0.03 m over its static height (its ground at most that above its contact at rest) and
            // hanging at most its travel; else the whole trailer lifted until the highest wheel just touches, to settle
            float worst = float.MinValue;
            string misfit = null;
            var wheelGround = new float[_wheels.Length];
            for (int w = 0; w < _wheels.Length; w++)
            {
                var wheel = _wheels[w];
                var contact = finalAt + N3.Transform(wheel.RestContact, finalRot);
                if (!Ground(contact, out float y, out string missing, lift))
                {
                    how = $"not placed from above: the {wheel.Name} wheel's ground not found ({missing})";
                    return false;
                }
                wheelGround[w] = y;
                float rise = y - contact.Y;
                worst = Math.Max(worst, rise);
                if (rise > Wheel.StartRoom || rise < -wheel.Travel)
                    misfit ??= $"the {wheel.Name} wheel {rise:+0.00;-0.00} m off its ground";
            }
            string fit;
            if (misfit == null)
                fit = $"every wheel within its static height + {Wheel.StartRoom} m and its travel";
            else
            {
                finalAt += new N3(0f, Math.Max(0f, worst), 0f);
                fit = $"{misfit}: lifted {Math.Max(0f, worst):0.00} m so the highest wheel just touches, to settle";
            }
            // spec 55: each wheel's own long ray – the one that lets a held trailer go – must find that ground too, not one
            // far lower (Latest (107).log: put back on an edge with the lowest 7–24 m under the coupling's ground, it fell)
            for (int w = 0; w < _wheels.Length; w++)
            {
                var wheel = _wheels[w];
                bool found = LongGround(finalAt + N3.Transform(wheel.Mount, finalRot), out float own);
                if (!Buried.WheelAgrees(wheelGround[w], found, own))
                {
                    how = $"not placed from above: the {wheel.Name} wheel's own ray finds {(found ? $"ground {wheelGround[w] - own:0.0} m lower than the ground found from above" : "no ground")} (an edge or a hole)";
                    return false;
                }
            }
            placedAt = finalAt;
            placedRot = finalRot;
            how = $"the kept height was {Math.Abs(off):0.00} m {(off > 0f ? "under" : "over")} the ground found from above; placed on it " +
                  $"(the ground under the coupling at {groundY:0.00}, {fit}, pitch {pitch:+0.0;-0.0;0.0}°, roll {roll:+0.0;-0.0;0.0}°)" +
                  (_lifted != null ? $"; {_lifted}" : "");
            return true;
        }

        // A pose measured now confirmed by the ground from above: the ground under its coupling and every wheel within
        // 0.3 m of where the pose has it (the last resort when a trailer leaves the world unsettled)
        public bool GroundConfirms(out string why)
        {
            why = null;
            try
            {
                if (Gone)
                {
                    why = "its objects already gone";
                    return false;
                }
                var basePoint = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation);
                if (!Ground(basePoint, out float y, out why) || Math.Abs(y - basePoint.Y) > AboveOff)
                {
                    why ??= $"the ground under the coupling {y - basePoint.Y:+0.00;-0.00} m off";
                    return false;
                }
                foreach (var wheel in _wheels)
                {
                    var contact = LastCoupling + N3.Transform(wheel.RestContact, LastRotation);
                    if (!Ground(contact, out y, out why) || Math.Abs(y - contact.Y) > AboveOff)
                    {
                        why ??= $"the {wheel.Name} wheel's ground {y - contact.Y:+0.00;-0.00} m off";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                why = $"the rays failed ({e.Message})";
                return false;
            }
        }

        // --- the settled pose (0.0.12) ----------------------------------------------------------------------------------
        // The last pose taken while the trailer stood settled – asleep, or still (under 0.05 m/s, 0.01 m/s up or down and
        // 0.05 rad/s) for a second with every wheel on the ground and, parked, the coupling within 0.1 m of the height its
        // jockey wheel holds; hitched or parked. What is kept when the world goes or the car vanishes: a pose
        // taken then can be one the trailer has already sunk in.
        private float _stillFor;
        private N3 _settledBase;
        private NQ _settledRot = NQ.Identity;
        // On one monotonic clock for every rig and keeper (Rig.Now); the wall time only for the log
        private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
        public static double Now => Monotonic.Elapsed.TotalSeconds;
        public double SettledAt { get; private set; } = double.NegativeInfinity;
        public DateTime SettledWhen { get; private set; }

        private void Settle()
        {
            if (_ghost || _held || Gone)
            {
                _stillFor = 0f;
                return;
            }
            bool grounded = _wheels.Length > 0;
            foreach (var wheel in _wheels)
                grounded &= wheel.Grounded;
            var velocity = Body.linearVelocity;
            bool still = _asleep || (velocity.magnitude < 0.05f && Math.Abs(velocity.y) < 0.01f && Body.angularVelocity.magnitude < 0.05f);
            // parked: the coupling still at the height its jockey wheel holds (0.0.11's sinking trailer went from 0.70 to
            // 0.17 m under its clamp, slowly enough to look still)
            if (_parked && _jockey != null && _jockey.Armed && _jockey.Grounded && Math.Abs(_jockey.Distance - _jockey.Rest) > 0.1f)
                still = false;
            if (!grounded || !still)
            {
                _stillFor = 0f;
                return;
            }
            _stillFor += Time.deltaTime;
            if (!_asleep && _stillFor < 1f)
                return;
            var settledBase = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation);
            // spec 55: standing inside a hill or a rock is no place to go back to
            if (!OpenSky(settledBase))
                return;
            _settledBase = settledBase;
            _settledRot = LastRotation;
            SettledAt = Now;
            SettledWhen = DateTime.Now;
        }

        // The settled pose for the file, or false when it never settled
        public bool Settled(out N3 at, out float yaw, out float pitch, out float roll)
        {
            at = _settledBase;
            var euler = U(_settledRot).eulerAngles;
            yaw = euler.y;
            pitch = euler.x;
            roll = euler.z;
            return !double.IsNegativeInfinity(SettledAt);
        }

        // How far the settled pose is from the pose now (its ground point under the coupling)
        public float SettledOff => N3.Distance(_settledBase, LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation));

        // Whether not one wheel's long ray finds ground (the trailer in something, or the world not there)
        private bool NoWheelAnswers()
        {
            var position = N(Body.position);
            var rotation = Q(Body.rotation);
            foreach (var wheel in _wheels)
                if (LongGround(position + N3.Transform(wheel.Mount, rotation), out _))
                    return false;
            return true;
        }

        // The ground at a spot before any rig is there (Keeper.Beside): rays from 10 m over the car's height down 30 m,
        // qualified as the wheels take it (a normal at least 0.5 up, no trigger, no loose or kinematic body, not the car,
        // no trailer), the hit nearest the car's height
        public static bool FindGround(N3 at, float carY, Transform car, out float y)
        {
            y = 0f;
            int mask = 0;
            foreach (var name in GroundLayers)
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0)
                    mask |= 1 << layer;
            }
            float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(new Vector3(at.X, carY + 10f, at.Z), new Vector3(0f, -1f, 0f), 30f, mask, QueryTriggerInteraction.Ignore))
            {
                var collider = hit.collider;
                if (collider == null || hit.normal.y < 0.5f || (car != null && collider.transform.IsChildOf(car)) || collider.transform.root.name == "TestTrailer")
                    continue;
                var body = collider.attachedRigidbody;
                if (body != null && !body.isKinematic)
                    continue;
                float height = hit.point.y;
                if (Math.Abs(height - carY) < Math.Abs(best - carY))
                    best = height;
            }
            if (best == float.MaxValue)
                return false;
            y = best;
            return true;
        }

        // Long rays (50 m) under every wheel: all find ground – the world under it is loaded, near or far below
        private bool GroundAnswers(out string missing, out float lowest)
        {
            missing = null;
            lowest = float.MaxValue;
            var position = N(Body.position);
            var rotation = Q(Body.rotation);
            foreach (var wheel in _wheels)
            {
                if (!LongGround(position + N3.Transform(wheel.Mount, rotation), out float y))
                {
                    missing = $"no ground loaded yet within {LongRay:0} m under the {wheel.Name} wheel";
                    return false;
                }
                lowest = Math.Min(lowest, y);
            }
            return true;
        }

        // The car's colliders were ignored while hitched: the collisions come back once none of them overlaps the trailer's
        // (their bounds, checked each frame), so the car does not jump out of it
        private void CarCollisionsBack()
        {
            if (_box == null)
                return;
            var bounds = _box.bounds;
            var centre = bounds.center;
            var extents = bounds.extents;
            foreach (var collider in _ignoredColliders)
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;
                var other = collider.bounds;
                var c = other.center;
                var e = other.extents;
                if (Math.Abs(c.x - centre.x) <= e.x + extents.x + 0.05f && Math.Abs(c.y - centre.y) <= e.y + extents.y + 0.05f &&
                    Math.Abs(c.z - centre.z) <= e.z + extents.z + 0.05f)
                    return;
            }
            int back = 0;
            foreach (var collider in _ignoredColliders)
            {
                if (collider == null)
                    continue;
                try
                {
                    Physics.IgnoreCollision(_box, collider, false);
                    back++;
                }
                catch (Exception)
                {
                    // gone with its car
                }
            }
            _ignoredColliders.Clear();
            _ignored.Clear();
            _carIgnorePending = false;
            MelonLogger.Msg($"Test Trailer: collisions with the car back ({back} of its colliders): nothing of it overlaps the trailer now");
        }

        // The parked pose for the file: the ground point under the coupling and Unity's Euler angles
        public void Pose(out N3 at, out float yaw, out float pitch, out float roll)
        {
            at = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation);
            var euler = U(LastRotation).eulerAngles;
            yaw = euler.y;
            pitch = euler.x;
            roll = euler.z;
        }

        public Placement Here(bool hitch) => new()
        {
            Base = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), LastRotation),
            Rotation = LastRotation,
            Hitch = hitch,
            StandSlides = _stands.ConvertAll(st => st.Slide).ToArray(),
            StandPreset = Preset.Name,
        };

        // How a car's hitch stands to this parked trailer's coupling as that car's Z would put it: across the ground, in
        // height, the car's heading to the trailer's, and the plain distance
        public struct Reaching
        {
            public float Across, Height, Yaw, Distance;
        }

        private static readonly Dictionary<(IntPtr, int), (double at, N3 hitch, float ground)> CarHitches = new();

        public bool Reach(Car car, out Reaching reach)
        {
            reach = default;
            if (car == null || !car.Alive || Body == null)
                return false;
            double now = _clock.Elapsed.TotalSeconds;
            if (!CarHitches.TryGetValue(car.Id, out var known) || now - known.at > 2.0 || now < known.at)
            {
                var hitch = Measure.HitchOf(car.Root);
                var ground = Measure.GroundOf(car.Root);
                known = (now, hitch.Point, ground.Y - hitch.Point.Y);
                CarHitches[car.Id] = known;
            }
            var hitchWorld = N(car.Root.TransformPoint(U(known.hitch)));
            var rotation = LastRotation;
            var basePoint = LastCoupling + N3.Transform(new N3(0f, Layout.Ground, 0f), rotation);
            var coupling = basePoint - N3.Transform(new N3(0f, known.ground, 0f), rotation);
            var gap = hitchWorld - coupling;
            reach.Across = (float)Math.Sqrt(gap.X * gap.X + gap.Z * gap.Z);
            reach.Height = Math.Abs(gap.Y);
            reach.Yaw = Yaw(Q(car.Root.rotation), rotation);
            reach.Distance = N3.Distance(hitchWorld, LastCoupling);
            return true;
        }

        private static float Yaw(NQ car, NQ trailer)
        {
            var a = N3.Transform(Forward, car);
            var b = N3.Transform(Forward, trailer);
            return Degrees(Math.Atan2(a.X * b.Z - a.Z * b.X, a.X * b.X + a.Z * b.Z));
        }

        private static float Roll(NQ q) => Degrees(Math.Asin(Math.Clamp(N3.Transform(Right, q).Y, -1f, 1f)));

        private static float Pitch(NQ q) => Degrees(Math.Asin(Math.Clamp(N3.Transform(Forward, q).Y, -1f, 1f)));

        // Once a second: the line of numbers, and the run's largest for the summary
        public void Telemetry()
        {
            double now = _clock.Elapsed.TotalSeconds;
            Standing(_carBody != null && _carBody.linearVelocity.magnitude < StandingSpeed);
            Settle();
            StandsFrame(false);
            if (!_closing && _gap0 > 0.002f && !_closedTold)
            {
                _closedTold = true;
                MelonLogger.Msg($"Test Trailer: hitched again: the gap of {_gap0:0.000} m closed, the coupling locked on the hitch " +
                                $"(the joint's yaw {_jointYaw:+0.0;-0.0;0.0}°, pitch {_jointPitch:+0.0;-0.0;0.0}° to the car)");
            }
            if (_reverseBlocked)
            {
                _reverseBlocked = false;
                MelonLogger.Msg($"Test Trailer: brake: the reverse latch holds it off (the trailer pushes {_brake.Push / 1000f:0.00} kN, the car in reverse: {_gearHow})");
            }
            if (now < _nextTelemetry)
                return;
            _nextTelemetry = now + 1.0;
            // spec 26 and 27: a line every 5 s while anything moves, every 30 s standing still; the counts and the largest
            // values cover the whole time since the last line, the session's «Largest» still every second
            int airSecond = _airSteps - _airAt, stopSecond = _stopSteps - _stopAt, rollSecond = _rollStopSteps - _rollStopAt;
            int secondSteps = (int)(_stepsTotal - _stepsTotalAt);
            _airAt = _airSteps;
            _stopAt = _stopSteps;
            _rollStopAt = _rollStopSteps;
            _stepsTotalAt = _stepsTotal;
            bool quiet = TelemetryGate.Quiet(_carBody.linearVelocity.magnitude, Body.linearVelocity.magnitude, airSecond, stopSecond, rollSecond);
            double covered = double.IsInfinity(_telemetryWritten) ? 1.0 : now - _telemetryWritten;
            bool write = TelemetryGate.Write(quiet, _telemetryQuiet, covered);
            string standing = quiet && !_telemetryQuiet ? $"; standing still: the next lines every {TelemetryGate.StillEvery:0} s until it moves" : "";
            _telemetryQuiet = quiet;
            var car = Q(_carRoot.rotation);
            var trailer = Q(_go.transform.rotation);
            float carSpeed = _carBody.linearVelocity.magnitude, trailerSpeed = Body.linearVelocity.magnitude;
            float yaw = Yaw(car, trailer), trailerRoll = Roll(trailer), carRoll = Roll(car), carPitch = Pitch(car);
            bool read = Force(out var force);
            float kn = (float)Math.Sqrt(force.x * force.x + force.y * force.y + force.z * force.z) / 1000f, verticalKg = force.y / _gravity;
            // The hitch force's spread over the steps since the last line, and its largest jump from one step to the next
            double mean = _forceN > 0 ? _forceSum / _forceN : 0.0;
            float spread = _forceN > 1 ? (float)Math.Sqrt(Math.Max(0.0, _forceSq / _forceN - mean * mean)) / 1000f : 0f;
            float jump = (float)_forceJump / 1000f;
            int steps = _steps;
            double stepMs = steps > 0 ? _stepTicks * 1000.0 / Stopwatch.Frequency / steps : 0.0;
            double maxMs = _stepMaxTicks * 1000.0 / Stopwatch.Frequency;
            _max.CarSpeed = Math.Max(_max.CarSpeed, carSpeed);
            _max.TrailerSpeed = Math.Max(_max.TrailerSpeed, trailerSpeed);
            _max.Yaw = Math.Max(_max.Yaw, Math.Abs(yaw));
            _max.TrailerRoll = Math.Max(_max.TrailerRoll, Math.Abs(trailerRoll));
            _max.CarRoll = Math.Max(_max.CarRoll, Math.Abs(carRoll));
            _max.CarPitch = Math.Max(_max.CarPitch, Math.Abs(carPitch));
            _max.HitchKn = Math.Max(_max.HitchKn, kn);
            _max.Spread = Math.Max(_max.Spread, spread);
            _max.StepMs = Math.Max(_max.StepMs, (float)maxMs);
            if (now > 1.5)
                _max.MinSteps = Math.Min(_max.MinSteps, secondSteps);
            if (!write)
                return;
            _telemetryWritten = now;
            string brakeLine = $"; brake: push {Math.Max(0f, _brake.Push) / 1000f:0.00} kN (the largest since the last line {Math.Max(0f, _brake.PushMax) / 1000f:0.00}), " +
                               $"braking {(_brakeAllSteps > 0 ? _brakeSum / _brakeAllSteps : 0.0) / 1000.0:0.00} kN ({_brakeSteps} of {_brakeAllSteps} steps)" +
                               (_reverseLatch ? ", reverse latch" : "") +
                               $"; wheels in the air {_airSteps} of {_airAllSteps} steps, at the bump stop {_stopSteps}" +
                               (_tracks != null ? $"; tracks: {_tracks.Pressing} wheels pressing" : "");
            var wheels = new StringBuilder();
            foreach (var wheel in _wheels)
                wheels.Append($"; {wheel.Name} ").Append(wheel.Grounded
                    ? $"{GroundName(wheel.GroundId)} {wheel.Compression * 100f:0.0} cm{(wheel.AtBumpStop ? " AT BUMP STOP" : "")} {wheel.Force:0} N, {wheel.Surface} grip {wheel.Grip:0.00} μ {(wheel.Sliding ? wheel.SlideMu : wheel.PeakMu):0.00} " +
                      $"{(wheel.Sliding ? "sliding" : "sticking")} {wheel.Offset * 100f:+0.0;-0.0;0.0} cm, slip {wheel.LateralSlip:+0.00;-0.00;0.00} m/s"
                    : "air");
            MelonLogger.Msg($"Test Trailer telemetry: {Preset.Name}, car {carSpeed * 3.6f:0.0} km/h, trailer {trailerSpeed * 3.6f:0.0} km/h, angle {yaw:+0.0;-0.0;0.0}°, " +
                            $"trailer roll {trailerRoll:+0.0;-0.0;0.0}°, car roll {carRoll:+0.0;-0.0;0.0}° pitch {carPitch:+0.0;-0.0;0.0}°, " +
                            $"hitch {(read ? $"{kn:0.00} kN (vertical {verticalKg:0} kg), spread {spread:0.00} kN, largest step-to-step {jump:0.00} kN" : "unread")}" +
                            $"; joint yaw {_jointYaw:+0.0;-0.0;0.0}° pitch {_jointPitch:+0.0;-0.0;0.0}° roll {_jointRoll:+0.0;-0.0;0.0}° to the car " +
                            $"(the largest since the last line pitch {_jointPitchMax:0.0}°, roll {_jointRollMax:0.0}°; pitch limit ±{PitchLimit:0}°)" +
                            $"{(_rollStopSteps > 0 ? $"; roll stop {_rollTorqueMax:0} N·m at most, {_rollStopSteps} steps" : "")}" +
                            $"{wheels}; {steps} steps, {stepMs:0.000} ms a step (at most {maxMs:0.000})" +
                            (_carLamps != null ? $"; {_carLamps.Levels()}" : "") + brakeLine + standing +
                            $"; this line covers {covered:0} s");
            _airSteps = _airAllSteps = _stopSteps = 0;
            _airAt = _stopAt = _rollStopAt = 0;
            _brakeSum = 0.0;
            _brakeSteps = _brakeAllSteps = 0;
            _brake.PushMax = 0f;
            _forceSum = _forceSq = _forceJump = 0.0;
            _forceN = 0;
            _steps = 0;
            _stepTicks = 0;
            _stepMaxTicks = 0;
            _jointPitchMax = 0f;
            _jointRollMax = 0f;
            _rollTorqueMax = 0f;
            _rollStopSteps = 0;
        }

        private bool _telemetryTold;

        public void TelemetryFailed(Exception e)
        {
            if (_telemetryTold)
                return;
            _telemetryTold = true;
            MelonLogger.Warning($"Test Trailer: the telemetry or the ignores failed (said once; the checks go on): {e}");
        }

        public void Summary(string why)
        {
            MelonLogger.Msg($"Test Trailer: size {Preset.Name} {(_parked ? "parked (last car" : "on")} '{Car.Name}'{(_parked ? ")" : "")} ended after {_clock.Elapsed.TotalSeconds:0} s – {why}. Largest: car {_max.CarSpeed * 3.6f:0.0} km/h, " +
                            $"trailer {_max.TrailerSpeed * 3.6f:0.0} km/h, angle {_max.Yaw:0.0}°, trailer roll {_max.TrailerRoll:0.0}°, car roll {_max.CarRoll:0.0}° " +
                            $"pitch {_max.CarPitch:0.0}°, hitch {_max.HitchKn:0.00} kN (spread {_max.Spread:0.00}), step {_max.StepMs:0.000} ms; fewest steps in a second " +
                            $"{(_max.MinSteps == int.MaxValue ? "-" : _max.MinSteps.ToString())}; {_stepsTotal} steps in all");
        }

        // Where Fusion draws the car: its NetworkRigidbody3D's InterpolationTarget when it has one other than the root
        // (Fusion then moves that child, the root staying at the body's pose), else the root
        private void CarDrawnSource()
        {
            try
            {
                var rigidbody = _carRoot.GetComponent<NetworkRigidbody3D>();
                if (rigidbody == null)
                {
                    _carDrawnHow = "the car's root transform (no NetworkRigidbody3D on it)";
                    return;
                }
                var target = rigidbody.InterpolationTarget;
                string interpolate;
                try
                {
                    interpolate = rigidbody._doNotInterpolate ? ", its _doNotInterpolate set" : "";
                }
                catch (Exception)
                {
                    interpolate = "";
                }
                if (target == null || target.Pointer == _carRoot.Pointer)
                {
                    _carDrawnHow = $"the car's root transform (its NetworkRigidbody3D has no interpolation target of its own{interpolate})";
                    return;
                }
                _carTarget = target;
                var rootRot = Q(_carRoot.rotation);
                _targetRestRot = NQ.Conjugate(rootRot) * Q(target.rotation);
                _targetRestPos = N3.Transform(N(target.position) - N(_carRoot.position), NQ.Conjugate(rootRot));
                _carDrawnHow = $"the car's NetworkRigidbody3D interpolation target '{target.name}' (at {Measure.F(_targetRestPos)} from the root at hitching{interpolate})";
            }
            catch (Exception e)
            {
                _carTarget = null;
                _carDrawnHow = $"the car's root transform (its NetworkRigidbody3D unread: {e.Message})";
            }
        }

        // The car's drawn pose, as its root would stand
        private void CarDrawn(out N3 pos, out NQ rot)
        {
            if (_carTarget != null)
            {
                var targetRot = Q(_carTarget.rotation);
                rot = NQ.Normalize(targetRot * NQ.Conjugate(_targetRestRot));
                pos = N(_carTarget.position) - N3.Transform(_targetRestPos, rot);
                return;
            }
            pos = N(_carRoot.position);
            rot = Q(_carRoot.rotation);
        }

        // How far between the last two physics steps the frame is drawn: the runner's LocalAlpha, else the time since the
        // last step over its dt
        private float Alpha()
        {
            if (!_alphaFailed)
            {
                try
                {
                    float alpha = _runner.LocalAlpha;
                    if (alpha >= 0f && alpha <= 1.0001f)
                        return Math.Min(alpha, 1f);
                    _alphaFailed = true;
                    _alphaHow = $"the time since the last step over its dt (LocalAlpha read {alpha})";
                    if (_draw == Draw.OwnInterpolation)
                        MelonLogger.Msg($"Test Trailer: drawing: alpha from {_alphaHow}");
                }
                catch (Exception e)
                {
                    _alphaFailed = true;
                    _alphaHow = $"the time since the last step over its dt (LocalAlpha unread: {e.Message})";
                    if (_draw == Draw.OwnInterpolation)
                        MelonLogger.Msg($"Test Trailer: drawing: alpha from {_alphaHow}");
                }
            }
            double since = (Stopwatch.GetTimestamp() - _lastStepTicks) / (double)Stopwatch.Frequency;
            return (float)Math.Clamp(since / Math.Max(1e-3f, _lastDt), 0.0, 1.0);
        }

        // What is seen, every LateUpdate. By the mode chosen after the first 150 frames:
        // - drawn car: carDrawn × inverse(carPhysics) × trailerPhysics – Fusion draws the car away from its body's pose
        //   (interpolated), the trailer follows it, the ball on the drawn tow bar;
        // - own interpolation: the car's drawn pose reads as its body's, but it moves between physics steps (the body's
        //   pose itself reads interpolated): both bodies' last two step poses interpolated by the frame's alpha, and
        //   carDrawn × inverse(carInterpolated) × trailerInterpolated;
        // - raw: the car is drawn at its body's step pose, not interpolated: the trailer the same (the same formula),
        //   interpolating the trailer alone would pull the ball off the car.
        // The wheels at their hubs as the suspension has them, turned as far as they have rolled.
        public void Visuals()
        {
            if (_look == null || Body == null)
                return;
            var trailerPos = N(Body.position);
            var trailerRot = Q(Body.rotation);
            LastCoupling = trailerPos;
            LastRotation = trailerRot;
            if (_parked || _carBody == null)
            {
                // Parked: drawn from its own physics pose, the lamps off
                _look.transform.SetPositionAndRotation(U(trailerPos), U(trailerRot));
                _lamps?.Apply(null);
            }
            else
            {
                CarDrawn(out var carDrawnPos, out var carDrawnRot);
                var carPhysPos = N(_carBody.position);
                var carPhysRot = Q(_carBody.rotation);
                if (_draw == Draw.OwnInterpolation && _posesRecorded >= 2)
                {
                    float alpha = Alpha();
                    carPhysPos = N3.Lerp(_carPrevPos, _carCurPos, alpha);
                    carPhysRot = NQ.Slerp(_carPrevRot, _carCurRot, alpha);
                    trailerPos = N3.Lerp(_trailerPrevPos, _trailerCurPos, alpha);
                    trailerRot = NQ.Slerp(_trailerPrevRot, _trailerCurRot, alpha);
                }
                var offset = carDrawnRot * NQ.Conjugate(carPhysRot);
                var pos = carDrawnPos + N3.Transform(trailerPos - carPhysPos, offset);
                var rot = NQ.Normalize(offset * trailerRot);
                _look.transform.SetPositionAndRotation(U(pos), U(rot));
                if (_draw == Draw.Measuring)
                    Sample(carDrawnPos, carDrawnRot, N(_carBody.position), Q(_carBody.rotation), _carBody.linearVelocity.magnitude > MeasureSpeed);
                // The lamps: the towing car's own, read this frame
                if (_carLamps != null && _lamps != null)
                {
                    _carLamps.Read();
                    _lamps.Apply(_carLamps);
                }
            }
            JockeyVisuals();
            StandsVisuals();
            DrawParts(trailerPos, trailerRot, null);
            // the tracks: each wheel's trax copy at its contact while it presses (hitched, rolling, the car's delay passed)
            if (_tracks != null)
            {
                if (_parked)
                    _tracks.Off();
                else
                    _tracks.Place(_look.transform, w => w.Grounded, Body.linearVelocity.magnitude, _tracks.Delayed(_clock.Elapsed.TotalSeconds));
            }
        }

        // The wheels, leaf springs and axles as the suspension has them; groundSpeed: a drawn copy's speed along itself
        // (no body to ask)
        private void DrawParts(N3 trailerPos, NQ trailerRot, float? groundSpeed)
        {
            // The wheels: each turned on by this frame's ground speed at it (smooth at any frame rate), about the axle
            float frame = Time.deltaTime;
            _flaps?.Follow(_carRoot, _clock.Elapsed.TotalSeconds);
            _flaps?.Move(trailerPos, trailerRot, frame);
            var forward = N3.Transform(Forward, trailerRot);
            foreach (var wheel in _wheels)
            {
                if (wheel.Visual == null)
                    continue;
                var hub = wheel.Hub;
                // On the ground (and for half a second after leaving it) it turns at the ground speed; then it slows
                wheel.AirTime = wheel.Grounded || groundSpeed.HasValue ? 0f : wheel.AirTime + frame;
                if (groundSpeed.HasValue)
                    wheel.SpinSpeed = groundSpeed.Value / wheel.Radius * (180f / (float)Math.PI);
                else if (wheel.AirTime <= SpinInAir)
                {
                    var v = Body.GetPointVelocity(U(trailerPos + N3.Transform(hub, trailerRot)));
                    float speed = v.x * forward.X + v.y * forward.Y + v.z * forward.Z;
                    wheel.SpinSpeed = speed / wheel.Radius * (180f / (float)Math.PI);
                }
                else
                    wheel.SpinSpeed *= (float)Math.Exp(-frame / SpinInAir);
                wheel.Spin = (wheel.Spin + wheel.SpinSpeed * frame) % 360f;
                wheel.Visual.localPosition = U(hub);
                float half = wheel.Spin * (float)Math.PI / 360f;
                wheel.Visual.localRotation = new Quaternion((float)Math.Sin(half), 0f, 0f, (float)Math.Cos(half));
            }
            // The leaf springs: their ends under the hangers, their middles on the axle under each rail, never higher
            // than just under the rails
            var l = Layout;
            float endY = l.AxleY + AxleLook.SpringTop - AxleLook.Leaf / 2f, topY = l.RailBottom - AxleLook.Leaf / 2f - 0.005f;
            foreach (var (index, side, end, leaf) in _leaves)
            {
                if (leaf == null || 2 * index + 1 >= _wheels.Length)
                    continue;
                var a = _wheels[2 * index].Hub;
                var b = _wheels[2 * index + 1].Hub;
                float x = side * l.RailX, t = Math.Abs(b.X - a.X) > 1e-3f ? (x - a.X) / (b.X - a.X) : 0.5f;
                float axleY = a.Y + (b.Y - a.Y) * t, z = l.Axles[index];
                var middle = new N3(x, Math.Min(axleY + AxleLook.SpringTop - AxleLook.Leaf / 2f, topY), z);
                var tip = new N3(x, endY, z + end * AxleLook.SpringHalf);
                var d = middle - tip;
                float length = d.Length();
                float angle = (float)Math.Atan2(-d.Y, d.Z * -end) * -end;
                leaf.localPosition = U((middle + tip) / 2f);
                leaf.localRotation = new Quaternion((float)Math.Sin(angle / 2f), 0f, 0f, (float)Math.Cos(angle / 2f));
                leaf.localScale = Sized(AxleLook.LeafWidth, AxleLook.Leaf, Math.Max(0.01f, length + 0.02f));
            }
            // The axles between their wheels' hubs, rolled with them
            for (int i = 0; i < _axleLooks.Count && 2 * i + 1 < _wheels.Length; i++)
            {
                var a = _wheels[2 * i].Hub;
                var b = _wheels[2 * i + 1].Hub;
                var axle = _axleLooks[i];
                axle.localPosition = U((a + b) / 2f);
                float roll = (float)Math.Atan2(b.Y - a.Y, b.X - a.X);
                axle.localRotation = new Quaternion(0f, 0f, (float)Math.Sin(roll / 2f), (float)Math.Cos(roll / 2f));
            }
        }

        // --- a guest's drawn copy (spec 13, 0.0.9) -----------------------------------------------------------------------
        private bool _ghost, _ghostStarted;
        private N3 _ghostFrom, _ghostTo, _ghostAt, _ghostAxle;
        private NQ _ghostFromRot = NQ.Identity, _ghostToRot = NQ.Identity, _ghostRot = NQ.Identity;
        private readonly CopyRide _ride = new();
        private float _ghostEase = 1f, _groundLeft = float.NaN, _groundRight = float.NaN;
        private const float EaseSeconds = 0.2f;

        public bool IsGhost => _ghost;
        public bool GhostParked => _ghost && _parked;

        // A parked copy's new pose from the host: the ground point under its coupling and its rotation, eased to over 0.2 s
        public void GhostPark(N3 basePoint, NQ rotation)
        {
            var origin = basePoint - N3.Transform(new N3(0f, Layout.Ground, 0f), rotation);
            if (N3.Distance(origin, _ghostTo) < 0.005f && Math.Abs(NQ.Dot(rotation, _ghostToRot)) > 0.99999f)
                return;
            _ghostFrom = _ghostAt;
            _ghostFromRot = _ghostRot;
            _ghostTo = origin;
            _ghostToRot = rotation;
            _ghostEase = 0f;
            _jockey?.Find(this, origin, rotation);
        }

        // Every drawn frame on a guest. Parked: eased to the host's pose. Behind a car: the coupling on the drawn car's hitch,
        // the axle following the coupling's path as on a trailing arm (it moves only along the trailer's own length), its
        // height and the roll from rays to the ground under its wheels, carried on their springs (CopyRide), the pitch from
        // coupling and axle; the wheels on the ground, turning at the axle's speed; the lamps following that car as this game shows it
        public void DrawGhost()
        {
            if (_look == null)
                return;
            float frame = Math.Max(1e-4f, Time.deltaTime);
            N3 pos;
            NQ rot;
            float? speed = null;
            bool known = false;
            if (_parked)
            {
                _ghostEase = Math.Min(1f, _ghostEase + frame / EaseSeconds);
                pos = N3.Lerp(_ghostFrom, _ghostTo, _ghostEase);
                rot = NQ.Slerp(_ghostFromRot, _ghostToRot, _ghostEase);
                _lamps?.Apply(null);
            }
            else
            {
                if (_carRoot == null)
                    return;
                CarDrawn(out var carPos, out var carRot);
                var coupling = carPos + N3.Transform(_hitchCar, carRot);
                float arm = Math.Max(0.5f, -Layout.AxleZ);
                if (!_ghostStarted)
                    _ghostAxle = coupling - N3.Transform(Forward, carRot) * arm;
                var back = _ghostAxle - coupling;
                back.Y = 0f;
                if (back.LengthSquared() < 1e-6f)
                {
                    back = -N3.Transform(Forward, carRot);
                    back.Y = 0f;
                }
                back = N3.Normalize(back);
                var axle = coupling + back * arm;
                var ahead = -back;
                var right = N3.Cross(Up, ahead);
                // the ground under each side's wheels, and the springs' ride over it (spec 52)
                float sumLeft = 0f, sumRight = 0f;
                int onLeft = 0, onRight = 0;
                foreach (var wheel in _wheels)
                {
                    var above = coupling + ahead * wheel.Mount.Z + right * wheel.Mount.X + new N3(0f, 2.5f, 0f);
                    if (!Below(above, new N3(0f, -1f, 0f), 6f, out float down))
                        continue;
                    if (wheel.Mount.X < 0f) { sumLeft += above.Y - down; onLeft++; }
                    else { sumRight += above.Y - down; onRight++; }
                }
                known = onLeft + onRight > 0;
                var spring = _wheels[0];
                (_groundLeft, _groundRight) = _ride.Step(onLeft > 0 ? sumLeft / onLeft : float.NaN, onRight > 0 ? sumRight / onRight : float.NaN,
                    frame, spring.SpringOmega, Wheel.BumpRise, spring.StaticCompression);
                float left = float.IsNaN(_groundLeft) ? coupling.Y + Layout.Ground : _groundLeft;
                float rightY = float.IsNaN(_groundRight) ? left : _groundRight;
                axle.Y = (left + rightY) / 2f + (Layout.AxleY - Layout.Ground);
                var w = axle - coupling;
                float elevation = (float)Math.Atan2(w.Y, Math.Sqrt(w.X * w.X + w.Z * w.Z));
                float rest = (float)Math.Atan2(Layout.AxleY, -Layout.AxleZ);
                float pitchUp = rest - elevation;
                float roll = (float)Math.Asin(Math.Clamp((rightY - left) / (2f * Layout.WheelX), -0.7f, 0.7f));
                float heading = (float)Math.Atan2(ahead.X, ahead.Z);
                rot = NQ.Normalize(NQ.CreateFromAxisAngle(Up, heading) * NQ.CreateFromAxisAngle(Right, -pitchUp) * NQ.CreateFromAxisAngle(Forward, roll));
                if (_ghostStarted)
                    speed = N3.Dot(axle - _ghostAxle, ahead) / frame;
                _ghostAxle = axle;
                pos = coupling;
                if (_carLamps != null && _lamps != null)
                {
                    _carLamps.Read();
                    _lamps.Apply(_carLamps);
                }
                CopyDirt(_clock.Elapsed.TotalSeconds);
                // its wheels and spare as that car's (0.0.50; the host's own in KeepIgnoring)
                if (_clock.Elapsed.TotalSeconds >= _nextIgnore)
                {
                    _nextIgnore = _clock.Elapsed.TotalSeconds + IgnoreEvery;
                    CopyBlocks();
                    foreach (var spare in _spares)
                        SpareBlocks(spare);
                }
            }
            _ghostStarted = true;
            _ghostAt = pos;
            _ghostRot = rot;
            LastCoupling = pos;
            LastRotation = rot;
            _look.transform.SetPositionAndRotation(U(pos), U(rot));
            JockeyVisuals();
            // a parked copy's stands go down once it has eased to the host's pose (looks only); behind a car, up
            if (_parked && _ghostEase >= 1f)
            {
                foreach (var stand in _stands)
                    stand.Lower(this, pos, rot, frame);
            }
            else if (!_parked)
                foreach (var stand in _stands)
                    stand.Raise(frame);
            StandsVisuals();
            foreach (var wheel in _wheels)
                wheel.Ride(this, pos, rot, known);
            DrawParts(pos, rot, speed ?? 0f);
            // a drawn copy's tracks from rays under its wheels
            if (_tracks != null)
            {
                if (_parked)
                    _tracks.Off();
                else
                {
                    var up = N3.Transform(Up, rot);
                    _tracks.Place(_look.transform, w =>
                    {
                        var hub = pos + N3.Transform(w.Hub, rot);
                        return Below(hub + up * 0.5f, -up, w.Radius + 1f, out _);
                    }, Math.Abs(speed ?? 0f), _tracks.Delayed(_clock.Elapsed.TotalSeconds));
                }
            }
        }

        // The first 150 frames: how far the drawn car is from its body, and whether it moves in frames without a step
        // Only frames with the car moving faster than 1 m/s count (a standing car is drawn at its body's pose whatever
        // Fusion does), as many as it takes, with no time limit while towing; the drawn-car formula until then
        private const float MeasureSpeed = 1f;

        private void Sample(N3 drawnPos, NQ drawnRot, N3 physPos, NQ physRot, bool carMoving)
        {
            bool noStep = _framesSteps >= 0 && _stepsTotal == _framesSteps;
            bool moved = N3.Distance(drawnPos, _lastDrawnPos) > SamePose;
            _framesSteps = _stepsTotal;
            _lastDrawnPos = drawnPos;
            if (!carMoving)
                return;
            double distance = N3.Distance(drawnPos, physPos);
            double angle = 2.0 * Math.Acos(Math.Min(1.0, Math.Abs(NQ.Dot(NQ.Normalize(drawnRot), NQ.Normalize(physRot))))) * 180.0 / Math.PI;
            _drawSum += distance;
            _drawMax = Math.Max(_drawMax, distance);
            _drawAngleSum += angle;
            if (noStep)
            {
                _noStepFrames++;
                if (moved)
                    _noStepMoves++;
            }
            if (++_drawFrames < DrawSample)
                return;
            double mean = _drawSum / DrawSample;
            float moving = _noStepFrames > 0 ? (float)_noStepMoves / _noStepFrames : 0f;
            string why;
            if (mean >= SamePose)
            {
                _draw = Draw.DrawnCar;
                why = "Fusion draws the car away from its body's pose, so the trailer is drawn from the drawn car";
            }
            else if (_noStepFrames > 0 && moving >= MovesBetweenSteps)
            {
                _draw = Draw.OwnInterpolation;
                Alpha();
                why = $"the drawn car is at its body's pose but moves between physics steps ({_noStepMoves} of {_noStepFrames} frames without a step): " +
                      $"the trailer interpolates its own and the car's last two step poses by {_alphaHow}";
            }
            else
            {
                _draw = Draw.Raw;
                why = _noStepFrames == 0
                    ? "the drawn car is at its body's pose and every frame had a physics step: nothing to interpolate, the trailer drawn at its step pose with the car"
                    : $"the drawn car is at its body's pose and does not move between physics steps ({_noStepMoves} of {_noStepFrames} frames without a step): " +
                      "the car itself is not interpolated, so interpolation cannot help – the trailer drawn at its step pose with the car";
            }
            string sync;
            try
            {
                sync = Physics.autoSyncTransforms.ToString();
            }
            catch (Exception e)
            {
                sync = $"unread ({e.Message})";
            }
            MelonLogger.Msg($"Test Trailer: drawing: the car drawn from {_carDrawnHow}, {mean * 100.0:0.00} cm (at most {_drawMax * 100.0:0.00}) and " +
                            $"{_drawAngleSum / DrawSample:0.00}° from its rigid body's pose on average over {DrawSample} frames with the car faster than {MeasureSpeed} m/s " +
                            $"(after {_clock.Elapsed.TotalSeconds:0} s towing); mode {_draw} – {why}; the poses {_afterHow}; " +
                            $"Physics.autoSyncTransforms {sync}");
        }

        public void Destroy()
        {
#if TRAILER_TENT
            try { TrailerCamp.Remove(this); }
            catch (Exception e) { Once.Warn("tent removal", e.Message); }
#endif
            TrailerHooks.Remove(_hooks);
            _hooks = null;
            try
            {
                WinchRear.Back(this, "the trailer taken away");
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: winch: the car's rear point not put back ({e.Message})");
            }
            // First of all out of the physics, the body and the joint together (Object.Destroy waits for the end of the
            // frame; a Fusion tick before it must not see a kinematic body still on the car's hitch, nor a size switch
            // this frame find this box in its way)
            try
            {
                if (_go != null)
                    _go.SetActive(false);
                if (_look != null)
                    _look.SetActive(false);
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: the trailer not taken out of the physics at once: {e.Message}");
            }
            if (_subscribed || _afterSubscribed)
            {
                try
                {
                    if (_subscribed && _addOn != null && _hook != null)
                        _addOn.remove_OnBeforeSimulate(_hook);
                    if (_afterSubscribed && _addOn != null && _afterHook != null)
                        _addOn.remove_OnAfterSimulate(_afterHook);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"Test Trailer: leaving Fusion's physics step failed: {e.Message}");
                }
                _subscribed = false;
                _afterSubscribed = false;
            }
            try
            {
                if (_go != null)
                    Object.Destroy(_go);
                if (_look != null)
                    Object.Destroy(_look);
                foreach (var asset in _assets)
                    if (asset != null)
                        Object.Destroy(asset);
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: the trailer not fully cleaned up: {e.Message}");
            }
            _assets.Clear();
            _lamps?.Destroy();
            _lamps = null;
            _go = null;
            _look = null;
            Body = null;
            _joint = null;
            _box = null;
        }
    }
}
