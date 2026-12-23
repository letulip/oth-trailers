using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // Every trailer this game runs (spec 13). Alone (or as the host) this player's own (Keeper, as in 0.0.8); on the host
    // also one keeper per guest with the mod, acting on that guest's presses with the host's copy of the guest's car (Coop
    // brings them); on a guest no physics at all – the host's list drawn (Ghosts). The world's identity (profile, map) is
    // read here once a world; the active scene is looked at first thing every frame.
    internal static class Trailer
    {
        private static Keeper _mine;
        private static readonly Dictionary<int, Keeper> Guests = new();
        // Players who left with a trailer out: by name only, their number gone (a newcomer given it never inherits them)
        private static readonly List<Keeper> Departed = new();

        private static List<Keeper> Others()
        {
            var all = new List<Keeper>(Guests.Values);
            all.AddRange(Departed);
            return all;
        }
        private static bool _sceneKnown, _worldRead;
        private static int _sceneHandle;

        // The profile's name; null when unread – then nothing is kept or loaded (never under a made-up name)
        public static string Profile { get; private set; }
        public static string Map { get; private set; } = "?";

        internal static Rig OwnRig => Coop.Seat == Seat.Guest ? Ghosts.Own : _mine?.Rig;

#if TRAILER_TENT
        internal static IEnumerable<(Rig rig,int owner)> CampRigs()
        {
            if (Coop.Seat == Seat.Guest)
            {
                foreach(var pair in Ghosts.CampRigs()) yield return pair;
                yield break;
            }
            if(_mine?.Rig != null) yield return (_mine.Rig,_mine.Owner);
            foreach(var keeper in Guests.Values)
                if(keeper.Rig != null) yield return (keeper.Rig,keeper.Owner);
        }
#endif

        public static Keeper Mine => _mine ??= new Keeper(Cars.Local, "", true, Look.Say);

        // --- the keys -------------------------------------------------------------------------------------------------
        public static void Toggle()
        {
            if (Coop.Seat == Seat.Guest)
                Ghosts.PressT();
            else
                Mine.Toggle();
        }

        public static void NextSize()
        {
            if (Coop.Seat == Seat.Guest)
                Coop.Press("ST");
            else
                Mine.NextSize();
        }

        private static double _removeAsked = -10.0;

        public static void RemoveKey()
        {
            if (Coop.Seat != Seat.Guest)
            {
                Mine.RemoveKey();
                return;
            }
            // A guest asks twice here; the host acts on the second
            double now = Time.unscaledTimeAsDouble;
            if (now - _removeAsked > 3.0)
            {
                _removeAsked = now;
                Look.Say("Ctrl+T again within 3 s removes your trailer");
                return;
            }
            _removeAsked = -10.0;
            Coop.Press("CT");
        }

        // --- every frame ------------------------------------------------------------------------------------------------
        public static void Tick()
        {
            // A new world or the main menu, looked at first of all, before any check can take a trailer's destroyed
            // objects for a failure
            PortalWatch();
            if (WatchScene())
                return;
            AreaLater();
            Coop.Tick();
            var mine = Mine;
            if (mine.Owner != Cars.Local && Cars.Local >= 0)
                mine.Owner = Cars.Local;
            mine.Tick();
            foreach (var keeper in Others())
                Guarded(keeper, "its frame", k => k.Tick());
            Departed.RemoveAll(k => k.Rig == null);
            if (Coop.Seat == Seat.Guest)
                Ghosts.Tick();
            else
                Ghosts.Clear("this game is not a guest");
            MapIcon();
        }

        public static void LateTick()
        {
            Mine.LateTick();
            foreach (var keeper in Others())
                Guarded(keeper, "its drawing", k => k.LateTick());
            Ghosts.LateTick();
        }

        private static void Guarded(Keeper keeper, string what, Action<Keeper> step)
        {
            try
            {
                step(keeper);
            }
            catch (Exception e)
            {
                Once.Warn("guest keeper " + what, $"{keeper.Who}'s trailer: {what} failed (said once): {e}");
            }
        }

        // The map's icons (spec 20): every parked trailer this game knows – its own, and in co-op the other players'
        // (on the host from its keepers, on a guest from the host's list) – labelled with their owners' names
        private static void MapIcon()
        {
            var marks = new List<MapMark.Mark>();
            if (Coop.Seat == Seat.Guest)
            {
                foreach (var (id, rig, owner) in Ghosts.ParkedAll())
                {
                    bool mine = owner == Coop.Me;
                    string name = mine ? null : owner >= 0 ? Coop.PlayerName(owner) : null;
                    marks.Add(new MapMark.Mark
                    {
                        Id = id, At = rig.LastCoupling, Owner = owner,
                        Label = mine ? $"Trailer {rig.Preset.Name}" : $"Trailer {rig.Preset.Name} – {name ?? (owner >= 0 ? $"player {owner}" : "a player who left")}",
                    });
                }
            }
            else
            {
                var own = Mine.Rig;
                if (own != null && !own.Hitched && !own.IsGhost && !own.Gone)
                    marks.Add(new MapMark.Mark { Id = "mine", At = own.LastCoupling, Label = $"Trailer {own.Preset.Name}", Owner = Cars.Local });
                foreach (var keeper in Others())
                {
                    var rig = keeper.Rig;
                    if (rig == null || rig.Hitched || rig.IsGhost || rig.Gone)
                        continue;
                    string name = keeper.CanKeep ? keeper.Name : keeper.Owner >= 0 ? Coop.PlayerName(keeper.Owner) : null;
                    marks.Add(new MapMark.Mark
                    {
                        Id = keeper.Kept?.Id ?? $"keeper-{keeper.GetHashCode()}", At = rig.LastCoupling, Owner = keeper.Owner,
                        Label = $"Trailer {rig.Preset.Name} – {name ?? "a player who left"}",
                    });
                }
            }
            MapMark.Tick(marks, Cars.Mine());
        }

        // A portal (spec 22): the game's PortalNetworkManager.IsPortalTransitionPending, polled each frame – no hook on the
        // network path; as it turns on, every hitched trailer this game runs travels (its own and, on the host, the guests')
        private static bool _portalPending;

        private static void PortalWatch()
        {
            if (Coop.Seat == Seat.Guest)
                return;
            bool pending;
            try
            {
                pending = PortalNetworkManager.IsPortalTransitionPending;
            }
            catch (Exception)
            {
                return;
            }
            if (pending == _portalPending)
                return;
            if (!pending)
            {
                _portalPending = false;
                return;
            }
            _portalPendingSeen = true;
            string to = "a portal";
            try
            {
                uint id = PortalNetworkManager.pendingPortalId;
                var manager = PortalNetworkManager.Instance;
                var portal = manager != null ? manager.GetPortalPOI(id) : null;
                to = portal != null ? $"the portal '{portal.name}' (id {id})" : $"the portal id {id}";
            }
            catch (Exception)
            {
                // the portal unread
            }
            Guarded(Mine, "a portal", k => k.PortalTravel(to));
            foreach (var keeper in Others())
                Guarded(keeper, "a portal", k => k.PortalTravel(to));
            // noted once every trailer was handled
            _portalPending = true;
        }

        private static bool _portalPendingSeen;

        private static bool WatchScene()
        {
            int handle;
            try
            {
                handle = SceneManager.GetActiveScene().handle;
            }
            catch (Exception)
            {
                return false;
            }
            bool changed = _sceneKnown && handle != _sceneHandle;
            _sceneHandle = handle;
            _sceneKnown = true;
            if (changed)
                SceneChanged("the active scene changed");
            return changed;
        }

        // A new world or the main menu: every keeper keeps its parked trailer (its last pose), the drawn copies go, the
        // world's identity is read again in the next one
        public static void SceneChanged(string why)
        {
            Leave(why);
            try
            {
                WinchRear.SceneChanged("leaving the world: " + why);
            }
            catch (Exception e)
            {
                Once.Warn("winch scene", $"winch: the rear points not put back on leaving the world (said once): {e.Message}");
            }
            MapMark.Hide();
            _worldRead = false;
            Profile = null;
            // the area read again in the next world, never latched to this one's
            if (_areaKnown)
                _previousArea = Map;
            _areaKnown = false;
            _areaWaitTold = false;
            _legacyArea = false;
            _carSince = -1.0;
            _worldSince = -1.0;
            _nextAreaLook = 0.0;
            _portalWorld = _portalPendingSeen;
            _portalPendingSeen = false;
            Map = "?";
        }

        // Every trailer of this game kept (parked) or dropped, the drawn copies taken away
        private static void Leave(string why)
        {
            Mine.SceneChanged(why);
            foreach (var keeper in Others())
                Guarded(keeper, "leaving the world", k => k.SceneChanged(why));
            // the guests whose hitched trailers travel through a portal stay, to put them behind their new cars
            var travelling = new List<KeyValuePair<int, Keeper>>();
            foreach (var entry in Guests)
                if (entry.Value.PortalPending)
                    travelling.Add(entry);
            Guests.Clear();
            foreach (var entry in travelling)
                Guests[entry.Key] = entry.Value;
            Departed.Clear();
            Ghosts.Clear(why);
        }

        // The host changed (a host migration): a new host loads its kept trailers, a new guest gives up its physics
        public static void SeatChanged(Seat seat)
        {
            if (seat == Seat.Host)
            {
                Ghosts.Clear("this game is the host now");
                Mine.Reload();
                MelonLogger.Msg("Test Trailer: co-op: this game is the host now: its kept trailers load once its car stands, the guests' as they are seen");
            }
            else
            {
                Leave("this game is a guest now");
                MapMark.Hide();
            }
        }

        public static void Quit()
        {
            try
            {
                WinchRear.BackAll("leaving the game");
            }
            catch (Exception)
            {
                // the game is closing
            }
            Mine.Quit();
            foreach (var keeper in Others())
                Guarded(keeper, "leaving the game", k => k.Quit());
        }

        // The profile and the map, once a world (the first keeper to load asks)
        // The profile, once a world
        public static void ReadWorld(bool byKey)
        {
            if (_worldRead)
                return;
            _worldRead = true;
            Profile = World.Profile();
            if (Profile == null)
                MelonLogger.Warning("Test Trailer: kept: the profile's name could not be read (OverlandSaver.CurrentProfileSave: Profile.Name, LegacyName, Header.Name): " +
                                    "no trailer is kept or loaded in this world, so none goes under another profile's name");
        }

        // The area (spec 22): the game's own area name may lag after a portal (it is set by an event), so a name is latched
        // only when it is no placeholder and – after a scene change – differs from the previous world's; it is read again at
        // most once a second, from 2 s after the world began and with this player's car there. The same name as before is
        // taken after 15 s only when no portal happened (a reload into the same area); after a portal it keeps waiting.
        // Until then every keep waits (Keeper) and nothing is loaded.
        private static bool _areaKnown, _portalWorld, _areaWaitTold, _legacyArea;
        private static string _previousArea;
        private static double _worldSince = -1.0, _nextAreaLook, _carSince = -1.0;

        // In a world kept under the old shared name: a real name arriving later takes over, and this world's parked
        // trailers move to it (each once, if the ground confirms its place)
        private static void AreaLater()
        {
            if (!_legacyArea)
                return;
            double now = Time.unscaledTimeAsDouble;
            if (now < _nextAreaLook)
                return;
            _nextAreaLook = now + 1.0;
            string area = World.Map(out string how);
            if (!AreaNames.TakesOver(area, _previousArea, _portalWorld))
                return;
            _legacyArea = false;
            Map = area;
            MelonLogger.Msg($"Test Trailer: world: the area's name arrived: '{area}' – later keeps under it, this world's parked trailers moved from '{World.LoaderScene}' ({how})");
            Guarded(Mine, "the area's name", k => k.AreaRenamed());
            foreach (var keeper in Others())
                Guarded(keeper, "the area's name", k => k.AreaRenamed());
        }

        public static bool AreaKnown()
        {
            if (_areaKnown)
                return true;
            double now = Time.unscaledTimeAsDouble;
            if (_worldSince < 0.0)
                _worldSince = now;
            if (now < _nextAreaLook || now - _worldSince < 2.0 || Cars.Mine() == null)
                return false;
            if (_carSince < 0.0)
                _carSince = now;
            _nextAreaLook = now + 1.0;
            string area = World.Map(out string how);
            bool placeholder = World.Placeholder(area);
            bool same = _previousArea != null && area == _previousArea;
            double waited = now - _worldSince;
            var verdict = AreaNames.Decide(area, _previousArea, waited, now - _carSince, _portalWorld);
            if (verdict == AreaNames.Verdict.Known)
            {
                _areaKnown = true;
                Map = area;
                ReadWorld(false);
                MelonLogger.Msg($"Test Trailer: world: profile {(Profile != null ? $"'{Profile}'" : "unread")}, area '{Map}' (the previous world's '{_previousArea ?? "none"}'" +
                                $"{(same ? ", the same after 15 s with no portal: a reload into it" : "")}; {how})");
                return true;
            }
            // no real name 15 s after this player's car came: the old shared key, as 0.0.18 kept (a name arriving later takes over)
            if (verdict == AreaNames.Verdict.Legacy)
            {
                _areaKnown = true;
                _legacyArea = true;
                Map = World.LoaderScene;
                ReadWorld(false);
                MelonLogger.Msg($"Test Trailer: world: area unknown: keeping under the old shared name '{World.LoaderScene}' (read '{area}', the previous world's '{_previousArea ?? "none"}'; {how})");
                return true;
            }
            if (!_areaWaitTold && (placeholder || waited >= 15.0))
            {
                _areaWaitTold = true;
                MelonLogger.Msg($"Test Trailer: world: the area not known yet – read '{area}', the previous world's '{_previousArea ?? "none"}'" +
                                $"{(placeholder ? " (a placeholder)" : _portalWorld ? " (the same after a portal: waiting for the new name)" : "")}; nothing kept or loaded until it is ({how})");
            }
            return false;
        }

        // --- the host's side of co-op (Coop) --------------------------------------------------------------------------
        private static Keeper Guest(int raw, string name)
        {
            if (Guests.TryGetValue(raw, out var keeper))
                return keeper;
            // The same player back (left and joined again): matched by its real name only, never by a number
            if (name != null)
                foreach (var known in Departed)
                    if (known.CanKeep && known.Name == name)
                    {
                        Departed.Remove(known);
                        known.Owner = raw;
                        Guests[raw] = known;
                        MelonLogger.Msg($"Test Trailer: co-op: '{name}' is back as player {raw}: its trailer is its own again");
                        return known;
                    }
            Keeper made = null;
            made = new Keeper(raw, name, false, text => Coop.SayTo(made.Owner, text));
            Guests[raw] = made;
            return made;
        }

        // A guest pressed a key (each press once): the host acts with its copy of that guest's car, as alone
        public static void GuestPressed(int raw, string name, string kind, int want)
        {
            var keeper = Guest(raw, name);
            if (kind == "T" && keeper.Rig == null)
                keeper.Want(want);
            string key = kind == "ST" ? "Shift+T" : kind == "CT" ? "Ctrl+T" : "T";
            var car = keeper.Car();
            MelonLogger.Msg($"Test Trailer: co-op: {keeper.Who} pressed {key}, wants {(want >= 0 ? Look.Presets[want].Name : "none")} – " +
                            (car != null ? $"the host's copy of its car '{car.Name}'" : "no car of that player found on the host"));
            switch (kind)
            {
                case "ST":
                    keeper.NextSize();
                    break;
                case "CT":
                    keeper.RemoveKey(true);
                    break;
                default:
                    keeper.Toggle();
                    break;
            }
        }

        // Every look at a guest with the mod: its keeper there (so its kept trailer loads once its car stands), the size it
        // wants while it has none
        public static void GuestSeen(int raw, string name, int want)
        {
            var keeper = Guest(raw, name);
            if (want >= 0 && keeper.Rig == null)
                keeper.Want(want);
        }

        // A guest left the room: its hitched trailer is parked on the host; a keeper with nothing out goes
        public static void GuestLeft(int raw)
        {
            if (!Guests.TryGetValue(raw, out var keeper))
                return;
            keeper.PlayerLeft();
            Guests.Remove(raw);
            if (keeper.Rig != null)
            {
                // kept by name only: its number may go to a newcomer
                keeper.Owner = -1;
                Departed.Add(keeper);
                MelonLogger.Msg($"Test Trailer: co-op: {(keeper.CanKeep ? $"'{keeper.Name}'" : "a player whose name was unread")}'s trailer stays parked here after they left" +
                                (keeper.CanKeep ? " (theirs again if they come back)" : " (for this session)"));
            }
        }

        // What the host lists for the guests: every trailer it runs, its own and the guests'
        public static List<Coop.Listed> Listing()
        {
            var list = new List<Coop.Listed>();
            Add(list, Mine);
            foreach (var keeper in Others())
                Add(list, keeper);
            return list;
        }

        private static void Add(List<Coop.Listed> list, Keeper keeper)
        {
            var rig = keeper.Rig;
            if (rig == null || rig.IsGhost || rig.Gone)
                return;
            var item = new Coop.Listed
            {
                Id = keeper.Kept?.Id ?? $"p{keeper.Owner}",
                Size = rig.Preset.Name,
                Owner = keeper.Owner,
                Parked = !rig.Hitched,
            };
            if (item.Parked)
                rig.Pose(out item.Base, out item.Yaw, out item.Pitch, out item.Roll);
            else
            {
                item.Car = rig.Car.NetId;
                if (item.Car == 0u)
                {
                    // hitched, but its car's network id unread: left out this round, never listed as parked
                    Once.Warn("netid 0", $"a hitched trailer's car '{rig.Car.Name}' has no network id readable: left out of the host's list until it has (said once)");
                    return;
                }
            }
            list.Add(item);
        }

        public static int GuestKeepers => Guests.Count;

        // Another player's parked trailer within 4 m of this car's hitch (the host's keepers), or null
        public static Keeper ParkedNear(Car car, Keeper except)
        {
            if (car == null)
                return null;
            var all = new List<Keeper> { Mine };
            all.AddRange(Others());
            foreach (var keeper in all)
            {
                var rig = keeper.Rig;
                if (keeper == except || rig == null || rig.IsGhost || rig.Gone || rig.Hitched)
                    continue;
                if (rig.Reach(car, out var reach) && reach.Distance <= 4f)
                    return keeper;
            }
            return null;
        }
    }
}
