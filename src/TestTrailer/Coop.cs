using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppPhoton.Realtime;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    internal enum Seat
    {
        Single,
        Host,
        Guest,
    }

    // Co-op, first step (spec 13, 0.0.9): the host's physics only. Data between players goes only through each player's
    // custom properties in the Photon room Fusion plays in (as CosmeticMix's Peers and TireShop's Coop): every player with
    // the mod writes one, `trailer`, read by the others four times a second from CurrentRoom.Players. Nothing goes through
    // Fusion's reliable data, RPCs or a hook on its network path.
    //
    //   every player: v=1;p=<PlayerRef.Raw>;want=<S|M|L>;act=<T>,<ST>,<CT>   – the size it wants and a counter of its
    //                 presses of each key (T, Shift+T, Ctrl+T), so the host acts on each press once, none merged
    //                 [roof=<0|1>: its trailer unfolded;] [paint=<size>:<livery>,…: the liveries it chose (PaintNames)]
    //                 [reach=<metres>: how far across it hitches, its HitchReach (spec 54); not told: the default, 0.3]
    //   the host adds: host=1;t=<id>:<size>:<owner raw>:<car network id>|<id>:<size>:<owner raw>:0:<x>,<y>,<z>,<yaw>,<pitch>,<roll>|…
    //                 (hitched: the car's NetworkId.Raw; parked: the ground point under the coupling and Unity's Euler
    //                 angles) and say=<raw>:<n>:<text>|… – what the host's checks say to that player (a refusal, «Trailer M
    //                 hitched», …), shown on its screen once per n
    //
    // A guest without the host's flag within 5 s of joining tows nothing: T says the host has no trailer mod. The flag is
    // trusted only from the room's master client (the host's game in Fusion's host mode); a second message claiming a
    // player number already claimed by another actor is dropped. The parked poses change in the host's message at most
    // twice a second; everything else at once (at most five times a second). Players go by the names the game shows
    // (OverlandSessionPlayers.GetPlayerName: this game leaves the Photon nickname empty); a guest whose name cannot be read
    // gets a trailer for the session only.
    internal static class Coop
    {
#if TRAILER_TENT
        internal static readonly HashSet<int> TentUp = new(), TentPeers = new();
#endif
        // The liveries the other players chose, by player and size (0.0.52)
        private static readonly Dictionary<int, Dictionary<string, string>> Paints = new();
        // How far across each player hitches (spec 54), as it told the room; not told: the default, 0.3 m
        private static readonly Dictionary<int, float> Reaches = new();

        public static float ReachOf(int raw) => Reaches.TryGetValue(raw, out float metres) ? metres : HitchReach.Default;

        // What livery another player's trailer of that size wears, or null: not told
        public static string PaintOf(int raw, string size) =>
            Paints.TryGetValue(raw, out var chosen) && chosen.TryGetValue(size, out var id) ? id : null;

        private const string Key = "trailer";
        private const float LookEvery = 0.25f, HostGrace = 5f, PoseEvery = 0.5f, UrgentEvery = 0.2f;

        public sealed class Listed
        {
            public string Id, Size;
            public int Owner;
            public uint Car;
            public bool Parked;
            public N3 Base;
            public float Yaw, Pitch, Roll;
        }

        private sealed class Peer
        {
            public int Raw;
            public int[] Last = new int[3];
            public string Name;
        }

        private static readonly string[] Kinds = { "T", "ST", "CT" };

        public static Seat Seat { get; private set; } = Seat.Single;
        public static int Me { get; private set; } = -1;
        // On a guest: the host's list, and whether the host has the mod (1), has not (-1) or is not known yet (0)
        public static readonly List<Listed> HostList = new();
        public static int HostState { get; private set; }
        public static int ListVersion { get; private set; }

        private static bool _inRoom;
        private static float _next, _roomSince, _lastPublish;
        private static string _told, _toldShape, _hostText;
        private static int _lastSay = -1, _hostRaw = -1;
        private static readonly int[] Presses = new int[3];
        private static int _want = 1;
        private static readonly Dictionary<int, Peer> Peers = new();
        private static readonly Dictionary<int, (int n, string text)> Says = new();
        // Which actor first claimed a player number (a second claim is dropped)
        private static readonly Dictionary<int, int> Claims = new();
        private static readonly HashSet<string> Unread = new(), Failures = new();

        // --- this game's presses (a guest's) ---------------------------------------------------------------------------
        // T, Shift+T (ST) or Ctrl+T (CT) on a guest: told to the host, which acts on it with its copy of this car
        public static void Press(string kind)
        {
            if (Seat != Seat.Guest)
                return;
            if (Me < 0)
            {
                MelonLogger.Msg($"Test Trailer: co-op: {kind} not told: this player's number in the session is not known yet");
                Look.Say("Not in the session yet: press again in a moment");
                return;
            }
            if (HostState != 1)
            {
                bool known = HostState < 0 || Time.unscaledTime - _roomSince >= HostGrace;
                string text = known ? "The host has no trailer mod: towing is off here" : "Waiting for the host's trailer mod…";
                MelonLogger.Msg($"Test Trailer: co-op: {kind} not told: {text}");
                Look.Say(text);
                return;
            }
            if (kind == "ST" && !Ghosts.HasOwn)
            {
                // No trailer of this player's yet: the size wanted changes here (the message's want), the host builds it on T
                _want = (_want + 1) % Look.Presets.Length;
                _next = 0f;
                MelonLogger.Msg($"Test Trailer: co-op: size {Look.Presets[_want].Name} wanted (told the host in the message's want)");
                Look.Say($"Trailer size {Look.Presets[_want].Name}");
                return;
            }
            int index = Array.IndexOf(Kinds, kind);
            if (index < 0)
                return;
            Presses[index]++;
            _next = 0f;
            MelonLogger.Msg($"Test Trailer: co-op: {(kind == "ST" ? "Shift+T" : kind == "CT" ? "Ctrl+T" : "T")} told the host (press {Presses[index]} of that key, wants {Look.Presets[_want].Name})");
        }

        // On the host: whether a player with the mod is in the room now
        public static bool Present(int raw) => Peers.ContainsKey(raw);

        // On the host: a line for a guest's screen
        public static void SayTo(int raw, string text)
        {
            // a player who left has no screen here
            if (string.IsNullOrEmpty(text) || raw < 0)
                return;
            int n = Says.TryGetValue(raw, out var was) ? was.n + 1 : 1;
            Says[raw] = (n, text);
            _next = 0f;
            MelonLogger.Msg($"Test Trailer: co-op: to player {raw}: «{text}»");
        }

        // --- every frame (four times a second) ---------------------------------------------------------------------------
        public static void Tick()
        {
            float now = Time.unscaledTime;
            if (now < _next)
                return;
            _next = now + LookEvery;
            try
            {
                var runner = Probe.Runner();
                var client = runner != null && runner.IsRunning ? runner._cloudServices?._communicator?.Client : null;
                bool inRoom = client != null && client.InRoom && client.LocalPlayer != null && client.CurrentRoom != null;
                if (!inRoom)
                {
                    if (_inRoom)
                    {
                        _inRoom = false;
                        Forget();
                        MelonLogger.Msg("Test Trailer: co-op: out of the room: towing alone, as in 0.0.8");
                    }
                    Seat = Seat.Single;
                    return;
                }
                var seat = runner.IsServer ? Seat.Host : Seat.Guest;
                Me = Cars.Local;
                if (!_inRoom || seat != Seat)
                {
                    bool migrated = _inRoom && seat != Seat;
                    _inRoom = true;
                    _roomSince = now;
                    Forget();
                    Seat = seat;
                    if (migrated)
                    {
                        MelonLogger.Msg($"Test Trailer: co-op: this game is now {(seat == Seat.Host ? "the host" : "a guest")} (the host changed)");
                        Trailer.SeatChanged(seat);
                    }
                    MelonLogger.Msg(seat == Seat.Host
                        ? $"Test Trailer: co-op: in a room as the host (player {Me}): every trailer is simulated here, the guests' too; the room hears the list"
                        : $"Test Trailer: co-op: in a room as a guest (player {Me}): no trailer physics here – the host's list is drawn, T is told to the host");
                }
                Publish(client, now);
                Read(client, now);
            }
            catch (Exception e)
            {
                // Not for the whole run: this game's message taken out of the room, a few seconds' pause, then again
                string kind = $"{e.GetType().Name}: {e.Message}";
                if (Failures.Count < 32 && Failures.Add(kind))
                    MelonLogger.Error($"Test Trailer: co-op: a look round failed (said once for this kind); the message taken out of the room, again in 5 s: {e}");
                Withdraw();
                Forget();
                _next = now + 5f;
            }
        }

        private static void Withdraw()
        {
            try
            {
                var runner = Probe.Runner();
                var client = runner != null && runner.IsRunning ? runner._cloudServices?._communicator?.Client : null;
                if (client == null || !client.InRoom || client.LocalPlayer == null)
                    return;
                var changed = new Il2CppPhoton.Client.PhotonHashtable();
                changed[Native(Key)] = null; // a property set to nothing leaves the room
                client.LocalPlayer.SetCustomProperties(changed, null);
            }
            catch (Exception)
            {
                // the room itself gone
            }
        }

        private static void Forget()
        {
            Peers.Clear();
            Says.Clear();
            HostList.Clear();
            ListVersion++;
            HostState = 0;
            _hostRaw = -1;
            _hostText = null;
            _lastSay = -1;
            _told = _toldShape = null;
            Claims.Clear();
            Paints.Clear();
            Reaches.Clear();
#if TRAILER_TENT
            TentUp.Clear();
            TentPeers.Clear();
#endif
        }

        // --- writing ---------------------------------------------------------------------------------------------------
        private static string Message(out string shape)
        {
            var text = new StringBuilder($"v=1;p={Me};want={Look.Presets[_want].Name};act={Presses[0]},{Presses[1]},{Presses[2]}");
#if TRAILER_TENT
            text.Append(TrailerCamp.LocalUp ? ";roof=1" : ";roof=0");
#endif
            text.Append(";reach=").Append(HitchReach.Write(Mod.HitchReachHere));
            string paint = TrailerLiveries.Finishes.Chosen;
            if (paint.Length > 0)
                text.Append(";paint=").Append(paint);
            var shapeText = new StringBuilder(text.ToString());
            if (Seat == Seat.Host)
            {
                text.Append(";host=1;t=");
                shapeText.Append(";host=1;t=");
                bool first = true;
                foreach (var item in Trailer.Listing())
                {
                    // a hitched trailer whose car's network id is unread is left out this round (never as a parked one)
                    if (!item.Parked && item.Car == 0u)
                        continue;
                    string head = $"{Clean(item.Id)}:{item.Size}:{item.Owner}:{(item.Parked ? 0u : item.Car)}";
                    text.Append(first ? "" : "|").Append(head);
                    shapeText.Append(first ? "" : "|").Append(head);
                    if (item.Parked)
                        text.Append(':').Append(string.Join(",", F2(item.Base.X), F2(item.Base.Y), F2(item.Base.Z), F1(item.Yaw), F1(item.Pitch), F1(item.Roll)));
                    first = false;
                }
                if (Says.Count > 0)
                {
                    var says = new List<string>();
                    foreach (var (raw, say) in Says)
                        says.Add($"{raw}:{say.n}:{Clean(say.text)}");
                    string joined = ";say=" + string.Join("|", says);
                    text.Append(joined);
                    shapeText.Append(joined);
                }
            }
            shape = shapeText.ToString();
            return text.ToString();
        }

        // Into the room when it changed: what changes the list's shape, a press or a line at once (at most five times a
        // second), a parked trailer's pose alone at most twice a second
        private static void Publish(RealtimeClient client, float now)
        {
            if (Me < 0)
                return;
            string text = Message(out string shape);
            if (text == _told)
                return;
            bool urgent = shape != _toldShape;
            if (now - _lastPublish < (urgent ? UrgentEvery : PoseEvery))
                return;
            var changed = new Il2CppPhoton.Client.PhotonHashtable();
            changed[Native(Key)] = Native(text);
            client.LocalPlayer.SetCustomProperties(changed, null);
            _told = text;
            _lastPublish = now;
            if (urgent)
            {
                _toldShape = shape;
                MelonLogger.Msg($"Test Trailer: co-op: told the room {text}");
            }
        }

        // --- reading ---------------------------------------------------------------------------------------------------
        private static void Read(RealtimeClient client, float now)
        {
            var key = Native(Key);
            int master = -1;
            try
            {
                master = client.CurrentRoom.MasterClientId;
            }
            catch (Exception)
            {
                // unread: no host flag trusted this round
            }
            var heard = new List<(int raw, int actor, string name, Dictionary<string, string> fields)>();
            var actors = new HashSet<int>();
            foreach (var entry in client.CurrentRoom.Players)
            {
                var player = entry.Value;
                actors.Add(entry.Key);
                var properties = player != null && !player.IsLocal ? player.CustomProperties : null;
                if (properties == null || !properties.ContainsKey(key))
                    continue;
                string text = properties[key]?.ToString() ?? "";
                var fields = Fields(text);
                if (!fields.TryGetValue("v", out var v) || v != "1" || !fields.TryGetValue("p", out var p) || !int.TryParse(p, out int raw))
                {
                    TellUnread($"actor {entry.Key} v={(fields.TryGetValue("v", out var vv) ? vv : "?")}",
                        $"the room's actor {entry.Key} tells a message this version does not read (version '{vv ?? "none"}'), ignored");
                    continue;
                }
                if (raw == Me)
                    continue;
                // One actor per player number: the first that claimed it keeps it
                if (Claims.TryGetValue(raw, out int claimant) && claimant != entry.Key && actors.Contains(claimant) && claimant != -1)
                {
                    TellUnread($"claim {raw} {entry.Key}", $"actor {entry.Key} also claims player {raw} (actor {claimant} did first): its message dropped");
                    continue;
                }
                Claims[raw] = entry.Key;
                heard.Add((raw, entry.Key, GameName(raw), fields));
            }
#if TRAILER_TENT
            TentUp.Clear();
            TentPeers.Clear();
            foreach (var (player, _, _, fields) in heard)
                if (fields.TryGetValue("roof", out var roof) && (roof == "0" || roof == "1"))
                {
                    TentPeers.Add(player);
                    if (roof == "1") TentUp.Add(player);
                }
#endif
            // a player who left keeps the livery heard last: its trailer may still stand here
            foreach (var (player, _, _, fields) in heard)
                Paints[player] = PaintNames.Read(fields.TryGetValue("paint", out var paint) ? paint : null);
            foreach (var (player, _, _, fields) in heard)
                Reaches[player] = fields.TryGetValue("reach", out var reach) ? HitchReach.Read(reach) : HitchReach.Default;
            foreach (var raw in new List<int>(Claims.Keys))
                if (!actors.Contains(Claims[raw]))
                    Claims.Remove(raw);
            if (Seat != Seat.Host)
            {
                Dictionary<string, string> host = null;
                int hostRaw = -1;
                foreach (var (raw, actor, _, fields) in heard)
                {
                    if (!fields.TryGetValue("host", out var flag) || flag != "1")
                        continue;
                    if (actor != master)
                    {
                        TellUnread($"host {actor}", $"actor {actor} (player {raw}) claims to be the host, but the room's master client is actor {master}: not trusted");
                        continue;
                    }
                    host = fields;
                    hostRaw = raw;
                }
                Host(host, hostRaw, now);
                return;
            }
            // The host: who left first (their hitched trailers parked), then who is here and what they pressed
            var seen = new HashSet<int>();
            foreach (var (raw, _, _, _) in heard)
                seen.Add(raw);
            foreach (var raw in new List<int>(Peers.Keys))
                if (!seen.Contains(raw))
                {
                    Peers.Remove(raw);
                    Says.Remove(raw);
                    MelonLogger.Msg($"Test Trailer: co-op: player {raw} left, or no longer tells the trailer mod");
                    Trailer.GuestLeft(raw);
                }
            foreach (var (raw, _, name, fields) in heard)
            {
                int want = SizeOf(fields.TryGetValue("want", out var w) ? w : null);
                var counts = Counts(fields.TryGetValue("act", out var act) ? act : null);
                if (!Peers.TryGetValue(raw, out var peer))
                {
                    // first seen: its counters as they are now (no press from before is acted on again)
                    Peers[raw] = new Peer { Raw = raw, Name = name, Last = counts };
                    MelonLogger.Msg($"Test Trailer: co-op: player {raw} ({(name != null ? $"'{name}'" : "its name unread: its trailer for this session only")}) " +
                                    $"has the trailer mod (wants {(want >= 0 ? Look.Presets[want].Name : "none")})");
                    Trailer.GuestSeen(raw, name, want);
                    continue;
                }
                if (name != null && peer.Name == null)
                    peer.Name = name;
                Trailer.GuestSeen(raw, peer.Name, want);
                for (int k = 0; k < Kinds.Length; k++)
                {
                    int presses = counts[k] - peer.Last[k];
                    peer.Last[k] = counts[k];
                    // a counter that went back: that game started again; at most 3 presses of a key acted on at once
                    for (int i = 0; i < Math.Min(presses, 3); i++)
                        Trailer.GuestPressed(raw, peer.Name, Kinds[k], want);
                }
            }
        }

        private static void TellUnread(string shape, string text)
        {
            if (Unread.Count >= 64 || !Unread.Add(shape))
                return;
            MelonLogger.Msg($"Test Trailer: co-op: {text}");
        }

        // A guest: the host's flag, list and lines
        private static void Host(Dictionary<string, string> host, int raw, float now)
        {
            if (host == null)
            {
                if (HostState == 1)
                {
                    HostState = -1;
                    HostList.Clear();
                    ListVersion++;
                    MelonLogger.Msg("Test Trailer: co-op: the host's flag is gone (its mod off, or it left): towing is off here, nothing drawn");
                }
                else if (HostState == 0 && now - _roomSince >= HostGrace)
                {
                    HostState = -1;
                    MelonLogger.Msg($"Test Trailer: co-op: host flag missing after {HostGrace:0} s: the host has no trailer mod, towing is off here");
                }
                return;
            }
            if (HostState != 1 || raw != _hostRaw)
            {
                HostState = 1;
                _hostRaw = raw;
                MelonLogger.Msg($"Test Trailer: co-op: host flag seen (player {raw}, after {now - _roomSince:0.0} s in the room): the host simulates every trailer, this game draws them");
            }
            string list = host.TryGetValue("t", out var t) ? t : "";
            if (list != _hostText)
            {
                _hostText = list;
                HostList.Clear();
                foreach (var part in list.Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    var item = ParseItem(part);
                    if (item != null)
                        HostList.Add(item);
                    else
                    {
                        // keyed by the entry's head (id, size, owner, car), not its moving pose
                        var head = part.Split(':');
                        TellUnread("item " + string.Join(":", head, 0, Math.Min(4, head.Length)), $"the host's trailer '{part}' unread, not drawn");
                    }
                }
                ListVersion++;
            }
            // The host's lines for this player, each once
            if (host.TryGetValue("say", out var says))
                foreach (var part in says.Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    var bits = part.Split(':', 3);
                    if (bits.Length != 3 || !int.TryParse(bits[0], out int to) || to != Me || !int.TryParse(bits[1], out int n))
                        continue;
                    if (_lastSay < 0)
                    {
                        // from before this game read the host: not shown again
                        _lastSay = n;
                        continue;
                    }
                    if (n == _lastSay)
                        continue;
                    _lastSay = n;
                    MelonLogger.Msg($"Test Trailer: co-op: the host says «{bits[2]}»");
                    Look.Say(bits[2]);
                }
            if (_lastSay < 0)
                _lastSay = 0;
        }

        private static Listed ParseItem(string part)
        {
            var bits = part.Split(':');
            if (bits.Length < 4 || !int.TryParse(bits[2], out int owner) || !uint.TryParse(bits[3], out uint car) || SizeOf(bits[1]) < 0)
                return null;
            var item = new Listed { Id = bits[0], Size = bits[1], Owner = owner, Car = car, Parked = car == 0u };
            if (item.Parked)
            {
                if (bits.Length < 5)
                    return null;
                var n = bits[4].Split(',');
                if (n.Length != 6 || !Fl(n[0], out float x) || !Fl(n[1], out float y) || !Fl(n[2], out float z) ||
                    !Fl(n[3], out item.Yaw) || !Fl(n[4], out item.Pitch) || !Fl(n[5], out item.Roll))
                    return null;
                item.Base = new N3(x, y, z);
            }
            return item;
        }

        // act=<T>,<ST>,<CT>
        private static int[] Counts(string text)
        {
            var counts = new int[3];
            if (string.IsNullOrEmpty(text))
                return counts;
            var bits = text.Split(',');
            for (int i = 0; i < counts.Length && i < bits.Length; i++)
                int.TryParse(bits[i], out counts[i]);
            return counts;
        }

        private static Dictionary<string, string> Fields(string text)
        {
            var fields = new Dictionary<string, string>();
            foreach (var part in text.Split(';'))
            {
                int at = part.IndexOf('=');
                if (at > 0)
                    fields[part.Substring(0, at)] = part.Substring(at + 1);
            }
            return fields;
        }

        private static int SizeOf(string name) => string.IsNullOrEmpty(name) ? -1 : Array.FindIndex(Look.Presets, p => p.Name == name);

        // A player's name as the game shows it (OverlandSessionPlayers.GetPlayerName; this game leaves the room's Photon
        // nickname empty – RealFuel's finding of 15.11), or null: then that player's trailer is for this session only
        public static string PlayerName(int raw) => GameName(raw);

        private static string GameName(int raw)
        {
            try
            {
                var players = OverlandSessionPlayers.Instance;
                if (players == null)
                    return null;
                string name = players.GetPlayerName(new Il2CppFusion.PlayerRef { Raw = raw });
                return string.IsNullOrWhiteSpace(name) ? null : Clean(name.Trim());
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Clean(string text) => (text ?? "").Replace(';', ',').Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');

        private static string F2(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static string F1(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        private static bool Fl(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        // Keys and values of the room's properties are il2cpp strings
        private static Il2CppSystem.Object Native(string text) => new Il2CppSystem.Object(IL2CPP.ManagedStringToIl2Cpp(text));
    }
}
