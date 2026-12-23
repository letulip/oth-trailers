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
    // One player's one trailer (spec 13), solo or on the host – this player's, and on the host each guest's with the mod
    // (spec 13, 0.0.9: the host's physics only): T puts one behind the car (standing), unhitches and parks a hitched one,
    // or hitches a parked one when the car's hitch is at its coupling; Shift+T the next size, rebuilt in place; Ctrl+T
    // removes it. Hitched, it is a body jointed to the car (Rig); parked, a body of its own. A parked trailer is kept
    // between sessions in the host's own file (Store, under the owner's name for a guest), never in the game's save. A
    // hitched one that goes wrong, or whose car the game moves or takes away, is parked where it stands; only a failure of
    // our own removes it. What it says goes to its player's screen: this player's at once, a guest's through the host's
    // message (Coop).
    internal sealed class Keeper
    {
        // The player: PlayerRef.Raw (-1 alone before a session has one), the name the file keeps a guest's trailer under
        // ("" for this game's own player), and whether this game's own player it is
        public int Owner;
        public readonly string Name;
        public readonly bool Local;
        private readonly Action<string> _notify;

        public Keeper(int owner, string name, bool local, Action<string> notify)
        {
            Owner = owner;
            Name = name ?? "";
            // A guest's real name read: its trailer is kept and loaded under it; unread: for this session only
            CanKeep = local || !string.IsNullOrEmpty(name);
            Local = local;
            _notify = notify;
        }

        public Rig Rig => _rig;
        public Record Kept => _record;
        public int Size => _size;
        public string Who => Local ? "this player" : $"player {Owner} ({(CanKeep ? $"'{Name}'" : "its name unread")})";
        public readonly bool CanKeep;
        private bool _sessionTold;

        // Parked.cfg for this keeper's player: never under a made-up name, never on a guest's game
        private void Put(Record record, string why, bool rotate = true)
        {
            if (!CanKeep)
            {
                if (!_sessionTold)
                {
                    _sessionTold = true;
                    MelonLogger.Msg($"Test Trailer: {Tag}kept for this session only: the player's name could not be read (OverlandSessionPlayers.GetPlayerName), nothing written under a made-up one");
                }
                return;
            }
            Store.Put(_profile, Name, record, why, rotate);
        }

        // Its line taken out of Parked.cfg (its trailer now another player's)
        public void Unkeep(string why) => Put(null, why);

        // Looked at again (this game became the host): the kept trailers load once the car stands
        public void Reload()
        {
            _loaded = false;
            _loadFailTold = false;
            _nextLoadTry = 0.0;
            _standingSince = -1.0;
        }
        private string Tag => Local ? "" : $"[player {Owner}] ";

        private void Notify(string text)
        {
            try
            {
                _notify?.Invoke(text);
            }
            catch (Exception e)
            {
                Once.Warn("notify", $"a line for {Who} not shown: {e.Message}");
            }
        }

        // The car this keeper's player drives: this game's own, or on the host the guest's (its input authority)
        public Car Car() => Local ? Cars.Mine() : Cars.OfPlayer(Owner);

        private static string _profile => Trailer.Profile;
        private static string _map => Trailer.Map;

        private const double StandFor = 2.0, AskAgain = 3.0, SaveEvery = 30.0;
        // in height: Rig.HitchHeightLimit (spec 31)
        public const float HitchSpeed = 1f, HitchYaw = 60f;
        // spec 54: across, this player's own HitchReach (a guest's as it told the host)
        private float HitchAcross => Local ? Mod.HitchReachHere : Coop.ReachOf(Owner);
        private int _size;
        private Rig _rig;
        private Record _record;
        private bool _loaded, _hinted;
        private double _hitchedAt = -10.0;
        private double _standingSince = -1.0, _removeAsked = -10.0, _nextSave, _nextHint;
        private (IntPtr pointer, int instance) _standingCar;
        private bool _loadFailTold;
        private double _nextLoadTry;
        private N3 _savedBase;
        private float _savedYaw;
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private static double Now => Clock.Elapsed.TotalSeconds;

        // --- the keys -----------------------------------------------------------------------------------------------
        public void Toggle()
        {
            // a key press takes over from a trailer still waiting to follow the car
            _followSize = -1;
            _portal = false;
            var car = Car();
            if (car == null)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}T: no car of this player found");
                Notify("No car of yours found");
                return;
            }
            EnsureLoaded(car, true);
            if (_rig != null && _rig.Hitched)
            {
                if (_rig.Car.Id == car.Id)
                    Unhitch(car);
                else
                {
                    MelonLogger.Msg($"Test Trailer: {Tag}T: the trailer is hitched to '{_rig.Car.Name}', not to '{car.Name}'");
                    Notify($"Your trailer is hitched to '{_rig.Car.Name}'");
                }
                return;
            }
            if (_rig != null)
            {
                TryHitch(car);
                return;
            }
            if (_record != null && _record.Parked)
            {
                Far(car);
                return;
            }
            _record = null;
            // Any car may hitch any parked trailer (spec 13): another player's parked one at this car's hitch is handed to
            // this player (one trailer each), and handed back if the hitch is refused
            var near = Trailer.ParkedNear(car, this);
            if (near != null)
            {
                HitchOthers(near, car);
                return;
            }
            TrySpawn(_size, car);
        }

        private void HitchOthers(Keeper from, Car car)
        {
            Take(from.Give());
            MelonLogger.Msg($"Test Trailer: {Tag}co-op: '{car.Name}' backs up to {from.Who}'s parked trailer {_rig.Preset.Name}");
            TryHitch(car);
            if (_rig != null && _rig.Hitched)
            {
                from.Unkeep($"hitched by {Who}");
                MelonLogger.Msg($"Test Trailer: {Tag}co-op: {from.Who}'s trailer hitched by {Who}: it is {Who}'s now (one trailer each)");
                return;
            }
            if (_rig != null)
            {
                from.Take(Give());
                MelonLogger.Msg($"Test Trailer: {Tag}co-op: not hitched: {from.Who}'s trailer stays theirs, parked");
            }
        }

        // Handing a parked trailer between players (the host's keepers)
        public (Rig rig, Record record, int size) Give()
        {
            var given = (_rig, _record, _size);
            _rig = null;
            _record = null;
            _hinted = false;
            return given;
        }

        public void Take((Rig rig, Record record, int size) given)
        {
            _rig = given.rig;
            _record = given.record;
            _size = given.size;
            if (_record != null)
            {
                _record.Owner = Owner;
                _record.OwnerName = Name;
            }
        }

        public void NextSize()
        {
            int next = (_size + 1) % Look.Presets.Length;
            // waiting to follow the car: the follow takes the next size
            if (_followSize >= 0)
            {
                _followSize = (_followSize + 1) % Look.Presets.Length;
                _size = _followSize;
                MelonLogger.Msg($"Test Trailer: {Tag}follows the car: size {Look.Presets[_followSize].Name} chosen for it");
                Notify($"Trailer size {Look.Presets[_followSize].Name}");
                return;
            }
            var car = Car();
            if (car != null)
                EnsureLoaded(car, true);
            if (_rig != null && _rig.Hitched)
            {
                TrySpawn(next, car);
                return;
            }
            if (_rig != null)
            {
                Rebuild(next, car);
                return;
            }
            if (_record != null && _record.Parked)
            {
                Far(car);
                return;
            }
            _record = null;
            _size = next;
            MelonLogger.Msg($"Test Trailer: {Tag}size {Look.Presets[_size].Name} chosen, none built ({Mod.Key.Value} puts it behind the car)");
            Notify($"Trailer size {Look.Presets[_size].Name}");
        }

        // confirmed: a guest's game asked twice already (Ctrl+T within 3 s there)
        public void RemoveKey(bool confirmed = false)
        {
            if (_rig == null && (_record == null || !_record.Parked))
            {
                _record = null;
                if (_followSize >= 0)
                {
                    _followSize = -1;
                    MelonLogger.Msg($"Test Trailer: {Tag}removed: the trailer waiting to follow the car – by Ctrl+T");
                    Notify("Trailer removed");
                    return;
                }
                Notify("No trailer of yours");
                return;
            }
            if (!confirmed && Now - _removeAsked > AskAgain)
            {
                _removeAsked = Now;
                MelonLogger.Msg($"Test Trailer: {Tag}Ctrl+T: asked to remove the trailer, waiting for Ctrl+T again within 3 s");
                Notify("Ctrl+T again within 3 s removes your trailer");
                return;
            }
            _removeAsked = -10.0;
            _followSize = -1;
            _portal = false;
            if (_rig != null)
                End("removed by Ctrl+T", null);
            else
                MelonLogger.Msg($"Test Trailer: {Tag}removed: the trailer kept on '{_record.Map}' – by Ctrl+T");
            _record = null;
            Put(null, "removed by Ctrl+T");
            Notify("Trailer removed");
        }

        // every hitch goes through here: the time it hitched is what spec 57's guard counts from
        private void Hitched(Preset preset)
        {
            _hitchedAt = Now;
            Notify($"Trailer {preset.Name} hitched");
        }

        private void Unhitch(Car car)
        {
            if (UnhitchGuard.Holds(Now, _hitchedAt))
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not unhitched: T {Now - _hitchedAt:0.00} s after it hitched (under {UnhitchGuard.Seconds:0.0} s: the press after the one that hitched it, spec 57) – kept hitched");
                Notify($"Trailer {_rig.Preset.Name} hitched");
                return;
            }
            if (!car.Stands(out float speed, out string how))
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not unhitched: the car is moving ({(float.IsNaN(speed) ? "speed unknown" : $"{speed:0.00} m/s")} from {how})");
                Notify("Stop the car to unhitch");
                return;
            }
            Park("unhitched by the key", ParkedLine, true);
            // just said: again only after the car has been more than 25 m away
            _reminderArmed = false;
        }

        private void TryHitch(Car car)
        {
            var runner = Probe.Runner();
            if (runner == null || (runner.IsClient && !runner.IsServer))
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not hitched: no game session, or this game is a guest (the host hitches)");
                Notify("Towing is the host's here");
                return;
            }
            if (!_rig.Reach(car, out var reach))
            {
                Far(car);
                return;
            }
            // spec 24: never hitched while held still (its ground not confirmed under every wheel)
            if (_rig.Held && reach.Distance <= 4f)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not hitched: the trailer is held still ({_rig.HeldWhy}) until the ground under its wheels answers");
                Notify("The trailer is held still until its wheels find the ground: no hitching yet");
                return;
            }
            if (reach.Distance > 4f)
            {
                Far(car);
                return;
            }
            float speed = car.Speed(out string how);
            if (float.IsNaN(speed) || speed >= HitchSpeed)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not hitched: the car is moving ({(float.IsNaN(speed) ? "speed unknown" : $"{speed:0.00} m/s")} from {how}, under {HitchSpeed} wanted)");
                Notify("Stop the car to hitch");
                return;
            }
            float heightLimit = _rig.HitchHeightLimit;
            if (reach.Across > HitchAcross || reach.Height > heightLimit || Math.Abs(reach.Yaw) > HitchYaw)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not hitched: '{car.Name}''s hitch {reach.Across:0.00} m across and {reach.Height:0.00} m in height from the coupling " +
                                $"(within {HitchAcross:0.00} / {heightLimit:0.00} m wanted: in height the drawbar's {HitchLogic.PitchDegrees:0}° over {Math.Abs(_rig.Layout.AxleZ):0.00} m to the axle), {reach.Yaw:0}° to the trailer (within {HitchYaw:0}°)");
                if (Math.Abs(reach.Yaw) > HitchYaw)
                    Notify("Turn the car in line with the trailer to hitch");
                else
                    Notify($"Back up to the coupling: {reach.Across:0.00} m across, {reach.Height:0.00} m high");
                return;
            }
            Rehitch(car, runner, reach);
        }

        private void Rehitch(Car car, Il2CppFusion.NetworkRunner runner, Rig.Reaching reach)
        {
            var old = _rig;
            var preset = old.Preset;
            var place = old.Here(true);
            _rig = null;
            try
            {
                old.Summary($"hitched again by '{car.Name}'");
            }
            finally
            {
                old.Destroy();
            }
            Rig rig = null;
            string refusal, say;
            try
            {
                rig = Rig.Create(car, runner, preset, place, out refusal, out say);
            }
            catch (Exception e)
            {
                refusal = $"{e.GetType().Name}: {e.Message}";
                say = "Hitching failed (see the log)";
                MelonLogger.Error($"Test Trailer: {Tag}hitching again failed: {e}");
            }
            if (rig != null)
            {
                _rig = rig;
                _size = Array.IndexOf(Look.Presets, preset);
                _record ??= NewRecord(preset);
                _record.Parked = false;
                Put(null, $"hitched again by '{car.Name}'");
                Hitched(preset);
                return;
            }
            // Its own place has no ground (stuck in something): hitched behind the car as a new T puts one (spec 16)
            if (refusal != null && refusal.StartsWith("no ground", StringComparison.Ordinal))
            {
                try
                {
                    var fresh = Rig.Create(car, runner, preset, null, out string freshRefusal, out _);
                    if (fresh != null)
                    {
                        _rig = fresh;
                        _size = Array.IndexOf(Look.Presets, preset);
                        _record ??= NewRecord(preset);
                        _record.Parked = false;
                        Put(null, $"hitched by '{car.Name}' as a new one: its own place had no ground");
                        MelonLogger.Msg($"Test Trailer: {Tag}hitched behind '{car.Name}' as a new T would: its own place had no ground ({refusal})");
                        Hitched(preset);
                        return;
                    }
                    MelonLogger.Msg($"Test Trailer: {Tag}not hitched behind '{car.Name}' as a new one either: {freshRefusal}");
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"Test Trailer: {Tag}hitching as a new one failed: {e.Message}");
                }
            }
            // Back where it stood, parked as before
            MelonLogger.Msg($"Test Trailer: {Tag}not hitched by '{car.Name}': {refusal}; parked again where it stood");
            Notify(say);
            place.Hitch = false;
            place.Search = false;
            try
            {
                _rig = Rig.Create(car, runner, preset, place, out refusal, out _);
                if (_rig == null)
                    MelonLogger.Warning($"Test Trailer: {Tag}the trailer not built again where it stood ({refusal}); it stays kept in Parked.cfg");
            }
            catch (Exception e)
            {
                _rig = null;
                MelonLogger.Error($"Test Trailer: {Tag}the trailer not built again where it stood: {e}");
            }
        }

        // Your trailer is elsewhere: where
        private void Far(Car car)
        {
            string text;
            if (_record != null && _record.Parked && _record.Map != _map)
                text = $"Your trailer is parked on another map ('{_record.Map}'); Ctrl+T removes it";
            else
            {
                N3? at = _rig != null ? _rig.LastCoupling : _record != null && _record.Parked ? _record.Base : null;
                float d = car != null && at != null ? N3.Distance(Rig.N(car.Root.position), at.Value) : float.NaN;
                text = float.IsNaN(d) ? "Your trailer is parked elsewhere (Ctrl+T removes it)" : $"Your trailer is parked {d:0} m away (Ctrl+T removes it)";
            }
            MelonLogger.Msg($"Test Trailer: {Tag}{text}");
            Notify(text);
        }

        // --- every frame ------------------------------------------------------------------------------------------------
        // The world's kept trailer loaded once this player's car stands; the trailer's checks (a hitched one parked when it
        // goes wrong, a parked one removed), its telemetry, the parked one's frame (let go, the car's collisions back,
        // sleep), the «T – hitch» hint, the map icon and the periodic save
        public void Tick()
        {
            if (!_loaded)
                WaitToLoad();
            if (_keepQueue.Has && _keepQueue.Due(Trailer.AreaKnown(), out var queued))
                KeepNow(queued.why + " (written once the area was known)", queued.rig, queued.rotate, queued.measured);
            // a guest's trailer still waiting a minute after the portal: given up
            if (_portal && !Local && _portalArrived > 0.0 && Now - _portalArrived > 60.0)
            {
                _portal = false;
                _followSize = -1;
                MelonLogger.Msg($"Test Trailer: {Tag}portal: {Who}'s trailer given up – their car did not stand in the new area within a minute");
            }
            if (_followSize >= 0 && _rig == null)
                FollowTick();
            if (_rig == null)
                return;
            // Its objects gone with their world (unloaded before the active scene changed): the world went, the trailer is
            // kept as it last stood, never written away for that
            if (_rig.Gone)
            {
                SceneChanged("the trailer's objects went with their world");
                return;
            }
            try
            {
                string why;
                bool park = false;
                try
                {
                    // parked inside the physics step (the car gone or moved by the game): the frame finishes it first
                    if (_rig.ParkRequest != null)
                    {
                        why = _rig.ParkRequest;
                        park = true;
                    }
                    else
                        why = _rig.Hitched ? _rig.Check(out park) : _rig.ParkedCheck();
                }
                catch (Exception e)
                {
                    why = $"its checks failed ({e.GetType().Name}: {e.Message})";
                    park = false;
                }
                if (why != null)
                {
                    if (park && _rig.FollowCar)
                        Follow(why);
                    else if (park)
                        Park(why, "Trailer unhitched and parked: " + why);
                    else
                        EndOnFailure(why);
                    if (_rig == null)
                        return;
                }
            }
            catch (Exception e)
            {
                // Even ending it failed: drop it as it is
                MelonLogger.Error($"Test Trailer: {Tag}the trailer dropped, its end failed: {e}");
                var rig = _rig;
                _rig = null;
                if (rig != null && !rig.WasParked)
                    _record = null;
                try
                {
                    rig?.Destroy();
                }
                catch (Exception)
                {
                    // nothing more to do
                }
                return;
            }
            try
            {
                if (_rig.Hitched)
                {
                    _rig.KeepIgnoring();
                    _rig.Telemetry();
                }
                else
                    _rig.ParkedFrame();
                _rig.Weather(Car());
            }
            catch (Exception e)
            {
                _rig.TelemetryFailed(e);
            }
            if (!_rig.Hitched)
            {
                try
                {
                    if (_awaitSettle && _rig.SettledAt > _awaitSince)
                        Keep("settled after parking", _rig);
                    // the hint is this game's own player's; a guest's game makes its own from the host's list
                    if (Local)
                        Hint();
                    SaveIfMoved();
                }
                catch (Exception e)
                {
                    Once.Warn("hint", $"the hitch hint or the periodic save failed (said once): {e}");
                }
            }
        }

        // The trailer's looks; a failure there ends this trailer only
        public void LateTick()
        {
            // spec 28: the towing car's rear winch point stays on the car (0.0.21–0.0.24 moved it to the trailer's tail);
            // the trailer has its own two points (TrailerHooks)
            if (_rig == null)
                return;
            try
            {
                _rig.Visuals();
            }
            catch (Exception e)
            {
                MelonLogger.Error($"Test Trailer: {Tag}drawing the trailer failed: {e}");
                bool parked = _rig.WasParked;
                try
                {
                    EndOnFailure($"drawing it failed ({e.GetType().Name}: {e.Message})");
                }
                catch (Exception)
                {
                    _rig = null;
                    if (!parked)
                        _record = null;
                }
            }
        }

        // A failure of our own (the step failing or silent, a parked trailer's own checks, drawing): the trailer ends. A
        // parked one's line stays in Parked.cfg (only Ctrl+T removes it: it is built again on loading this world); a
        // hitched one was never kept
        // spec 24 (Pure/WinchLogic.cs, KeptLine): a trailer that ends in a whole world takes its Parked.cfg line with it –
        // never a line for a trailer that is not there (0.0.21 kept one «built again on loading» and said «parked 504 m away»)
        private void EndOnFailure(string why)
        {
            bool parked = _rig.WasParked;
            var end = KeptLine.End.Failure;
            End(why, $"Trailer removed: {why}");
            if (parked && !KeptLine.Keeps(end))
            {
                Put(null, $"the trailer ended here ({why})");
                MelonLogger.Msg($"Test Trailer: {Tag}kept: its line taken out of Parked.cfg with it – a trailer not in this world keeps no line");
            }
            _record = null;
        }

        // A new world or the main menu: a parked trailer is kept (its last pose, kept in memory, so this works also when
        // its objects are already destroyed), a hitched one is not (spec 13: not in this step); the next world loads its
        // own once the car stands
        public void SceneChanged(string why)
        {
            if (_rig != null)
            {
                var rig = _rig;
                if (rig.WasParked)
                    KeepSettled("leaving the world: " + why, rig, true);
                else
                {
                    MelonLogger.Msg($"Test Trailer: {Tag}kept: a hitched trailer is not kept between worlds (park it first); it goes with this one");
                    _record = null;
                }
                _rig = null;
                try
                {
                    rig.Summary(why);
                }
                finally
                {
                    rig.Destroy();
                }
            }
            // a keep still waiting for the old world's area name never crosses into the new world
            if (_keepQueue.Drop(out var dropped))
                MelonLogger.Msg($"Test Trailer: {Tag}kept: the keep waiting for the area's name dropped with its world ({dropped.why}); the file keeps its previous line");
            _record = null;
            _loaded = false;
            _hinted = false;
            _awaitSettle = false;
            _awaitSince = 0.0;
            // a trailer travelling through a portal keeps its follow into the new area (spec 22)
            if (!_portal)
                _followSize = -1;
            else
                _portalArrived = Now;
            _loadFailTold = false;
            _nextLoadTry = 0.0;
            _standingSince = -1.0;
        }

        public void Quit()
        {
            try
            {
                if (_rig != null && _rig.WasParked)
                    KeepSettled("leaving the game", _rig, true);
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: {Tag}kept: not written on leaving ({e.Message})");
            }
        }

        // --- kept between sessions -----------------------------------------------------------------------------------
        private int _frame;

        private void WaitToLoad()
        {
            if (++_frame % 10 != 0)
                return;
            var car = Car();
            if (car == null)
            {
                _standingSince = -1.0;
                return;
            }
            if (car.Id != _standingCar || !car.Stands(out _, out _))
            {
                _standingCar = car.Id;
                _standingSince = -1.0;
                return;
            }
            if (_standingSince < 0.0)
                _standingSince = Now;
            if (Now - _standingSince >= StandFor)
                EnsureLoaded(car, false);
        }

        // This world's kept trailer, built parked at its place, held until the ground under it answers. Looked at until
        // it is built (no session yet: again at the next look); no profile name read: nothing kept or loaded in this world
        private void EnsureLoaded(Car car, bool byKey)
        {
            if (_loaded || Now < _nextLoadTry)
                return;
            // nothing loaded until the area is known (spec 22: its name may lag after a portal)
            if (!Trailer.AreaKnown())
                return;
            Trailer.ReadWorld(byKey);
            if (_profile == null)
            {
                // said once a world by Trailer.ReadWorld
                _loaded = true;
                return;
            }
            if (!CanKeep)
            {
                _loaded = true;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: nothing – the player's name unread, its trailer is for this session only");
                return;
            }
            var guest = Probe.Runner();
            if (guest != null && guest.IsClient && !guest.IsServer)
            {
                // a guest keeps none of its own and loads none: the host keeps the session's
                _loaded = true;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: nothing – this game is a guest in someone's session (the host keeps the session's trailers)");
                return;
            }
            var kept = Store.Of(_profile, Name);
            // a line kept under the loader scene's name (0.0.18 and before, the same in every area): adopted into the first
            // area this player is in after loading, once, so it never turns up in every area
            // ... and only when the ground here confirms its place (else it is left for a later area, said once per area)
            if (kept != null && AreaNames.Adopts(kept.Map, _map))
            {
                if (OldLineFits(kept, out string fit))
                {
                    string was = kept.Map;
                    kept.Map = _map;
                    Store.Put(_profile, Name, kept, $"the line kept under '{was}' adopted into '{_map}'");
                    MelonLogger.Msg($"Test Trailer: {Tag}kept: the trailer kept under '{was}' (0.0.18 and before: one name for every area) adopted into '{_map}' – {fit}");
                }
                else if (_adoptToldIn != _map)
                {
                    _adoptToldIn = _map;
                    MelonLogger.Msg($"Test Trailer: {Tag}kept: the trailer kept under '{kept.Map}' (0.0.18 and before) not adopted into '{_map}': {fit}; left for a later area");
                }
            }
            if (kept == null)
            {
                _loaded = true;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: no parked trailer kept for '{_profile}'{(Local ? "" : $" and {Who}")}");
                return;
            }
            _record = kept;
            _size = kept.SizeIndex;
            if (kept.Map != _map)
            {
                _loaded = true;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: 0 parked here; '{_profile}''s trailer {kept.Size} is parked on '{kept.Map}'");
                return;
            }
            if (_rig != null)
            {
                _loaded = true;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: a trailer is already out; the kept one is not built");
                return;
            }
            var runner = Probe.Runner();
            if (runner == null || (runner.IsClient && !runner.IsServer))
            {
                if (runner != null)
                {
                    // a guest keeps none of its own: the host keeps the session's
                    _loaded = true;
                    MelonLogger.Msg($"Test Trailer: {Tag}loaded: not built – this game is a guest in someone's session (the host keeps the session's trailers)");
                    return;
                }
                LoadFailed("no game session yet (OverlandNetworkRunner.Instance.NetworkRunner)", 0.0);
                return;
            }
            var preset = Look.Presets[kept.SizeIndex];
            var place = new Placement
            {
                Base = kept.Base,
                Rotation = Rig.Q(Quaternion.Euler(kept.Pitch, kept.Yaw, kept.Roll)),
                Hitch = false,
                Search = true,
            };
            try
            {
                _rig = Rig.Create(car, runner, preset, place, out string refusal, out _);
                if (_rig == null)
                {
                    LoadFailed($"the kept trailer {preset.Name} not built – {refusal}; it stays in Parked.cfg (Ctrl+T removes it)", 2.0);
                    return;
                }
                _loaded = true;
                _savedBase = kept.Base;
                _savedYaw = kept.Yaw;
                MelonLogger.Msg($"Test Trailer: {Tag}loaded: 1 parked ({preset.Name}, kept {kept.Time.ToLocalTime():yyyy-MM-dd HH:mm}) at {Measure.F(kept.Base)}, held until the ground answers");
            }
            catch (Exception e)
            {
                _rig = null;
                LoadFailed($"the kept trailer not built: {e}", 2.0);
            }
        }

        // Not built yet: looked at again (said once a world)
        private void LoadFailed(string why, double wait)
        {
            _nextLoadTry = Now + wait;
            if (_loadFailTold)
                return;
            _loadFailTold = true;
            MelonLogger.Msg($"Test Trailer: {Tag}loaded: not yet – {why}; looked at again until it is built");
        }

        private string _adoptToldIn;

        // The area's real name arrived in a world kept under the old shared name: this parked trailer's line moves to it,
        // once, when the ground confirms its place
        public void AreaRenamed()
        {
            if (_rig == null || _rig.Hitched || _record == null || !World.Placeholder(_record.Map))
                return;
            if (OldLineFits(_record, out string fit))
                Keep($"the area's name arrived: moved from '{_record.Map}' to '{_map}' – {fit}", _rig);
            else
                MelonLogger.Msg($"Test Trailer: {Tag}kept: not moved from '{_record.Map}' to '{_map}': {fit}");
        }

        // An old line's place against the ground here, found from above as the wheels take it: the coupling's ground point
        // and the two wheels' (about) within 0.3 m
        private static bool OldLineFits(Record kept, out string how)
        {
            var preset = Look.Presets[kept.SizeIndex];
            var turn = Rig.Q(Quaternion.Euler(kept.Pitch, kept.Yaw, kept.Roll));
            float axleZ = -(preset.Drawbar + preset.Length * 0.55f), side = preset.Width / 2f + 0.15f;
            var points = new[]
            {
                ("its coupling", kept.Base),
                ("its left wheel", kept.Base + N3.Transform(new N3(-side, 0f, axleZ), turn)),
                ("its right wheel", kept.Base + N3.Transform(new N3(side, 0f, axleZ), turn)),
            };
            foreach (var (what, at) in points)
            {
                if (!Rig.FindGround(at, at.Y, null, out float y))
                {
                    how = $"no ground here under {what}";
                    return false;
                }
                if (Math.Abs(y - at.Y) > 0.3f)
                {
                    how = $"the ground here {y - at.Y:+0.00;-0.00} m off under {what}";
                    return false;
                }
            }
            how = "the ground here confirms it within 0.3 m under its coupling and wheels";
            return true;
        }

        private Record NewRecord(Preset preset) => new()
        {
            Owner = Owner,
            OwnerName = Name,
            Profile = _profile,
            Map = _map,
            Size = preset.Name,
        };

        // This trailer's place written to Parked.cfg
        // rotate: the previous file kept as .1 (a park, hitch or remove); a moving trailer's pose alone does not
        // A settled pose kept (Rig.Settled), never one taken while the world goes: when there is none newer than this park,
        // nothing is written now and the next settled pose is (Tick)
        // A park not measured (the car gone or moved, a player gone, the world or the game ending) keeps the settled pose only
        // when it is fresh – settled within 3 s of that moment and within 2 m of where the trailer is – else it waits for
        // the next one (_awaitSettle, on Rig.Now). last: the world is ending and there is no next one: the pose measured now
        // is kept only if the ground found from above confirms it, else nothing is written.
        private const double Fresh = 3.0;
        private const float Near = 2f;
        private bool _awaitSettle;
        private double _awaitSince;

        private void KeepSettled(string why, Rig rig, bool last = false)
        {
            double now = Rig.Now;
            bool waiting = _awaitSettle && rig.SettledAt <= _awaitSince;
            if (!waiting && rig.Settled(out _, out _, out _, out _) && rig.SettledAt >= now - Fresh && rig.SettledOff <= Near)
            {
                Keep(why, rig, true, false);
                return;
            }
            if (last)
            {
                if (rig.GroundConfirms(out string unconfirmed))
                    Keep(why + "; it had not settled, the ground under it confirmed from above", rig, true, true);
                else
                    MelonLogger.Msg($"Test Trailer: {Tag}not kept: it had not settled and the ground under it could not be confirmed ({unconfirmed}) – {why}; the file keeps its previous line");
                _awaitSettle = false;
                return;
            }
            if (!_awaitSettle)
            {
                _awaitSettle = true;
                _awaitSince = now;
            }
            string stale = rig.Settled(out _, out _, out _, out _)
                ? $"its settled pose is {now - rig.SettledAt:0} s old and {rig.SettledOff:0.00} m from where it is"
                : "it never stood settled";
            MelonLogger.Msg($"Test Trailer: {Tag}kept: not written now – {why}: {stale}; the file keeps what it had, written once it stands settled with its wheels on the ground");
        }

        // A keep waits (queued, the latest) while the area is not known yet (spec 22), and is written once it is; a new
        // world drops it (SceneChanged) – Pure/KeepQueue.cs
        private readonly KeepQueue<(string why, Rig rig, bool rotate, bool measured)> _keepQueue = new();

        private void Keep(string why, Rig rig, bool rotate = true, bool measured = false)
        {
            if (!_keepQueue.Ask((why, rig, rotate, measured), Trailer.AreaKnown(), out bool tell))
            {
                if (tell)
                    MelonLogger.Msg($"Test Trailer: {Tag}kept: waiting for the area's name before writing – {why}");
                return;
            }
            KeepNow(why, rig, rotate, measured);
        }

        private void KeepNow(string why, Rig rig, bool rotate, bool measured)
        {
            // a trailer whose objects went with their world: only its settled pose, kept in memory, is written – never one
            // measured from what is gone
            if (rig == null || (rig.Gone && (measured || !rig.Settled(out _, out _, out _, out _))))
            {
                MelonLogger.Msg($"Test Trailer: {Tag}not kept: the trailer's objects are gone and it has no settled pose – {why}; the file keeps its previous line");
                return;
            }
            Trailer.ReadWorld(false);
            if (_profile == null)
                Once.Warn("no profile", "kept: nothing written – the profile's name was not read in this world");
            string source;
            if (!measured && rig.Settled(out var at, out float yaw, out float pitch, out float roll))
            {
                source = $"from the settled pose at {rig.SettledWhen:HH:mm:ss}";
                _record ??= NewRecord(rig.Preset);
                _record.Base = at;
                _record.Yaw = yaw;
                _record.Pitch = pitch;
                _record.Roll = roll;
            }
            else
            {
                source = "measured now";
                _record ??= NewRecord(rig.Preset);
                rig.Pose(out _record.Base, out _record.Yaw, out _record.Pitch, out _record.Roll);
            }
            _awaitSettle = false;
            why += $" ({source})";
            _record ??= NewRecord(rig.Preset);
            _record.Profile = _profile;
            _record.OwnerName = Name;
            _record.Owner = Owner;
            _record.Map = _map;
            _record.Size = rig.Preset.Name;
            _record.Parked = true;
            _record.Time = DateTime.UtcNow;
            _savedBase = _record.Base;
            _savedYaw = _record.Yaw;
            _nextSave = Now + SaveEvery;
            Put(_record, why, rotate);
        }

        // Every 30 s while a parked trailer moves (5 cm or 2°)
        private void SaveIfMoved()
        {
            if (Now < _nextSave)
                return;
            _nextSave = Now + SaveEvery;
            // only a settled pose, and none while a park waits for its first (a trailer in motion, or sinking, is not written)
            if (_awaitSettle && _rig.SettledAt <= _awaitSince)
                return;
            if (!_rig.Settled(out var at, out float yaw, out _, out _))
                return;
            float turn = Math.Abs(((yaw - _savedYaw) % 360f + 540f) % 360f - 180f);
            if (N3.Distance(at, _savedBase) > 0.05f || turn > 2f)
                Keep("the parked trailer moved", _rig, false);
        }

        // «T – hitch» once the car's hitch is in reach of the coupling (once per approach)
        // What a parked trailer is done with (spec 15: the owner never found Ctrl+T)
        public static string ParkedLine => $"Trailer parked: {Mod.Key.Value} – hitch, Ctrl+{Mod.Key.Value} twice – remove";
        private bool _reminderArmed = true;

        private void Hint()
        {
            if (Now < _nextHint)
                return;
            _nextHint = Now + 0.2;
            var car = Car();
            float near = car != null ? N3.Distance(Rig.N(car.Root.position), _rig.LastCoupling) : float.MaxValue;
            // Within 15 m of its own parked trailer: what the keys do, once per approach (again after the car has been
            // more than 25 m away)
            if (near > 25f)
                _reminderArmed = true;
            if (near <= 15f && _reminderArmed && !_hinted)
            {
                _reminderArmed = false;
                MelonLogger.Msg($"Test Trailer: {Tag}'{car.Name}' {near:0.0} m from its parked trailer: «{ParkedLine}»");
                Notify(ParkedLine);
            }
            if (car == null || near > 8f)
            {
                _hinted = false;
                return;
            }
            if (!_rig.Reach(car, out var reach))
                return;
            // spec 24: no «T – hitch» while it is held still – once per approach, why
            if (_rig.Held)
            {
                if (!_hinted)
                {
                    _hinted = true;
                    MelonLogger.Msg($"Test Trailer: {Tag}'{car.Name}' at its parked trailer, which is held still ({_rig.HeldWhy}): no «{Mod.Key.Value} – hitch» until the ground under its wheels answers");
                    Notify("The trailer is held still until its wheels find the ground");
                }
                return;
            }
            float speed = car.Speed(out _);
            bool ready = reach.Across <= HitchAcross && reach.Height <= _rig.HitchHeightLimit && Math.Abs(reach.Yaw) <= HitchYaw && !float.IsNaN(speed) && speed < HitchSpeed;
            if (ready && !_hinted)
            {
                _hinted = true;
                MelonLogger.Msg($"Test Trailer: {Tag}'{car.Name}''s hitch in reach: {reach.Across:0.00} m across, {reach.Height:0.00} m in height, {reach.Yaw:0}° to the trailer, {speed:0.00} m/s – «{Mod.Key.Value} – hitch»");
                Notify($"{Mod.Key.Value} – hitch");
            }
            else if (!ready && (reach.Across > 2f * HitchAcross || reach.Height > 2f * _rig.HitchHeightLimit))
                _hinted = false;
        }

        // --- building, parking, ending ---------------------------------------------------------------------------------
        // measured: unhitched by the key (the car stands, the world is whole) – the pose as it is now; else (the car gone or
        // moved, the towing gone wrong, its player gone) only a settled pose is kept – the last one, or the next one
        private void Park(string why, string say, bool measured = false)
        {
            _rig.Park(why);
            // spec 32: turned over with no free place to stand on its wheels it stays parked, lying (0.0.28 removed it)
            if (measured)
                Keep("parked: " + why, _rig, true, true);
            else
                KeepSettled("parked: " + why, _rig);
            _hinted = false;
            // a new park: the keys' line once more when the car comes near (the key's own unhitch says it at once)
            _reminderArmed = true;
            if (say != null)
                Notify(say);
        }

        public void Remove(string why)
        {
            if (_rig != null)
                End(why, null);
        }

        // --- following the car (spec 16) -----------------------------------------------------------------------------
        // The game moved the car while hitched (a fast travel, a teleport, a recover): the trailer is taken away where it
        // was (and its kept line), and once the car stands at its new place (under 0.5 m/s for 1 s) the same size is put
        // hitched behind it, as T does; with no room there, parked beside or behind it on the ground, «T – hitch» said
        private int _followSize = -1;
        private double _followSince = -1.0;

        private void Follow(string why)
        {
            var rig = _rig;
            int size = Array.IndexOf(Look.Presets, rig.Preset);
            End($"{why}: it follows the car", null);
            _record = null;
            Put(null, "it follows the car");
            _followSize = Math.Max(0, size);
            _followSince = -1.0;
            MelonLogger.Msg($"Test Trailer: {Tag}follows the car: size {Look.Presets[_followSize].Name} taken away where it was ({why}); built behind the car once it stands at its new place");
        }

        // --- through a portal (spec 22) ---------------------------------------------------------------------------------
        // A portal takes the player while hitched: the trailer is taken away (no parked line left in the old area) and,
        // once the new car stands in the new area, the same size is put behind it as the fast travel's follow does. A
        // parked trailer stays in its own area.
        private bool _portal;
        private double _portalArrived;
        public bool PortalPending => _portal && _followSize >= 0;

        public void PortalTravel(string to)
        {
            if (_rig == null)
                return;
            if (!_rig.Hitched)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}portal: the parked trailer stays in '{_map}'");
                return;
            }
            var rig = _rig;
            int size = Math.Max(0, Array.IndexOf(Look.Presets, rig.Preset));
            End($"a portal takes it (to {to}): it travels with the car", null);
            _record = null;
            Put(null, "it travels through the portal");
            _followSize = size;
            _followSince = -1.0;
            _portal = true;
            MelonLogger.Msg($"Test Trailer: {Tag}portal: activated (to {to}), the trailer {Look.Presets[size].Name} hitched – it travels");
        }

        private void FollowTick()
        {
            var car = Car();
            if (car == null || !car.Stands(out _, out _))
            {
                _followSince = -1.0;
                return;
            }
            if (_followSince < 0.0)
                _followSince = Now;
            if (Now - _followSince < 1.0)
                return;
            int size = _followSize;
            _followSize = -1;
            _record = null;
            try
            {
                Spawn(size, car);
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: {Tag}follows the car: not hitched behind it ({e.GetType().Name}: {e.Message})");
            }
            bool portal = _portal;
            _portal = false;
            string area = Trailer.AreaKnown() ? $"'{_map}'" : "the new area (its name not known yet)";
            if (_rig != null)
            {
                MelonLogger.Msg(portal
                    ? $"Test Trailer: {Tag}portal: arrived in {area}, the trailer put behind '{car.Name}'"
                    : $"Test Trailer: {Tag}follows the car: size {Look.Presets[size].Name} hitched behind '{car.Name}' at its new place");
                return;
            }
            if (portal)
                MelonLogger.Msg($"Test Trailer: {Tag}portal: arrived in {area}, no room behind '{car.Name}': parked beside it");
            Beside(size, car);
        }

        // No room to hitch it behind the car: parked behind it or beside it, on the ground there
        private void Beside(int size, Car car)
        {
            var preset = Look.Presets[size];
            var runner = Probe.Runner();
            if (runner == null)
                return;
            var root = car.Root;
            var rotation = Rig.Q(root.rotation);
            var ahead = N3.Transform(new N3(0f, 0f, 1f), rotation);
            ahead.Y = 0f;
            float heading = ahead.LengthSquared() > 1e-6f ? (float)Math.Atan2(ahead.X, ahead.Z) : 0f;
            var level = System.Numerics.Quaternion.CreateFromAxisAngle(new N3(0f, 1f, 0f), heading);
            var back = -N3.Transform(new N3(0f, 0f, 1f), level);
            var right = N3.Transform(new N3(1f, 0f, 0f), level);
            var carAt = Rig.N(root.position);
            var tries = new[]
            {
                ("behind", carAt + back * (preset.Length + preset.Drawbar + 3f)),
                ("to the right", carAt + right * (preset.Width + 3f) + back * 1f),
                ("to the left", carAt - right * (preset.Width + 3f) + back * 1f),
            };
            foreach (var (where, at) in tries)
            {
                // the ground at the spot first, as the wheels take it; a spot without ground is passed by
                if (!Rig.FindGround(at, carAt.Y, root, out float groundY))
                {
                    MelonLogger.Msg($"Test Trailer: {Tag}follows the car: no ground {where} of it");
                    continue;
                }
                var place = new Placement { Base = new N3(at.X, groundY, at.Z), Rotation = level, Hitch = false, Search = true };
                try
                {
                    var rig = Rig.Create(car, runner, preset, place, out string refusal, out _);
                    if (rig == null)
                    {
                        MelonLogger.Msg($"Test Trailer: {Tag}follows the car: not parked {where} of it ({refusal})");
                        continue;
                    }
                    _rig = rig;
                    _size = size;
                    Keep($"followed the car: parked {where} of it", rig, true, true);
                    MelonLogger.Msg($"Test Trailer: {Tag}follows the car: no room to hitch it, size {preset.Name} parked {where} of '{car.Name}' – «{Mod.Key.Value} – hitch»");
                    Notify($"{Mod.Key.Value} – hitch");
                    return;
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"Test Trailer: {Tag}follows the car: parking {where} failed ({e.Message})");
                }
            }
            MelonLogger.Msg($"Test Trailer: {Tag}follows the car: no place for it near '{car.Name}'; {Mod.Key.Value} puts one behind the car when there is room");
        }

        // On the host: the guest chose a size while having no trailer (its message's want)
        public void Want(int size)
        {
            if (size >= 0 && size < Look.Presets.Length)
                _size = size;
        }

        // On the host: the guest left the room – a hitched trailer is parked where it stands (and kept under its name)
        public void PlayerLeft()
        {
            if (_rig != null && _rig.Hitched)
            {
                try
                {
                    Park("its player left the session", null);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"Test Trailer: {Tag}not parked on leaving ({e.Message}); removed");
                    End("its player left, parking failed", null);
                    _record = null;
                }
            }
        }

        private void End(string why, string say)
        {
            var rig = _rig;
            _rig = null;
            if (Local)
                MapMark.Hide();
            try
            {
                rig.Summary(why);
            }
            finally
            {
                rig.Destroy();
            }
            MelonLogger.Msg($"Test Trailer: {Tag}removed: {why}");
            if (say != null)
                Notify(say);
        }

        private void TrySpawn(int size, Car car)
        {
            try
            {
                Spawn(size, car);
            }
            catch (Exception e)
            {
                MelonLogger.Error($"Test Trailer: {Tag}the trailer of size {Look.Presets[size].Name} not hitched: {e}");
                Notify("Trailer failed (see the log)");
            }
        }

        private void Spawn(int size, Car car)
        {
            var preset = Look.Presets[size];
            if (car == null)
            {
                Refuse(preset, "no car of this player found", "No car of yours found");
                return;
            }
            var runner = Probe.Runner();
            if (runner == null)
            {
                Refuse(preset, "no Fusion runner (OverlandNetworkRunner.Instance.NetworkRunner)", "No game session for the trailer");
                return;
            }
            if (runner.IsClient && !runner.IsServer)
            {
                Refuse(preset, "this game is a client in someone's session", "Towing is solo/host only for now");
                return;
            }
            if (!car.Stands(out float speed, out string how))
            {
                Refuse(preset, $"the car is moving ({(float.IsNaN(speed) ? "speed unknown" : $"{speed:0.00} m/s")} from {how})", "Stop the car for the trailer");
                return;
            }
            float tilt = Rig.Tilt(Rig.Q(car.Root.rotation));
            if (tilt > Rig.MaxSpawnTilt)
            {
                Refuse(preset, $"the car leans {tilt:0}° (at most {Rig.MaxSpawnTilt:0}°)", "The car leans too far for the trailer");
                return;
            }
            if (tilt > 20f)
                MelonLogger.Msg($"Test Trailer: a new trailer with the car leaning {tilt:0}° (at most {Rig.MaxSpawnTilt:0}°; 20° until 0.0.23)");
            if (_rig != null)
            {
                End(_rig.Car.Id == car.Id ? $"rebuilt as size {preset.Name}" : "moved to this player's car", null);
                // a hitched trailer ended without parking: no record left behind it
                _record = null;
            }
            var rig = Rig.Create(car, runner, preset, null, out string refusal, out string sayRefusal);
            if (rig == null)
            {
                Refuse(preset, refusal, sayRefusal);
                return;
            }
            _rig = rig;
            _size = size;
            _record ??= NewRecord(preset);
            _record.Size = preset.Name;
            _record.Parked = false;
            Hitched(preset);
        }

        // Shift+T on a parked trailer: the next size built parked where this one stands
        private void Rebuild(int size, Car car)
        {
            var preset = Look.Presets[size];
            var runner = Probe.Runner();
            if (car == null || runner == null || (runner.IsClient && !runner.IsServer))
            {
                Refuse(preset, "no car of this player, or no session of this game's own", "Drive a car of yours to change the size");
                return;
            }
            var place = _rig.Here(false);
            place.Search = true;
            var old = _rig;
            _rig = null;
            try
            {
                old.Summary($"rebuilt parked as size {preset.Name}");
            }
            finally
            {
                old.Destroy();
            }
            Rig rig = null;
            string refusal = null;
            try
            {
                rig = Rig.Create(car, runner, preset, place, out refusal, out _);
            }
            catch (Exception e)
            {
                refusal = $"{e.GetType().Name}: {e.Message}";
            }
            if (rig == null)
            {
                MelonLogger.Msg($"Test Trailer: {Tag}size {preset.Name} not built parked ({refusal}); the size {old.Preset.Name} built again");
                place.Search = false;
                rig = Rig.Create(car, runner, old.Preset, place, out _, out _);
                preset = old.Preset;
            }
            _rig = rig;
            if (rig == null)
                return;
            _size = Array.IndexOf(Look.Presets, preset);
            Keep($"rebuilt parked as size {preset.Name}", rig);
            Notify($"Trailer {preset.Name} parked");
        }

        private void Refuse(Preset preset, string why, string say)
        {
            MelonLogger.Msg($"Test Trailer: {Tag}size {preset.Name} not hitched: {why}");
            Notify(say);
        }
    }

}
