using System;
using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // A parked trailer on the game's map (spec 13): a copy of the map's own icon (MapView.mapIconPrefab) with the label
    // «Trailer», on the map's layer over the fog (aboveFogOfWarTransform), placed by the map's own world-to-map transform
    // (MapView.WorldToUIPosition) – used only once it has been checked: the local player's car put through it lands
    // within a few pixels of the game's own pin for that player (a MapPlayerImage of playerIndicators). If it does not,
    // no icon is drawn rather than one in a wrong place, and the log says why. Nothing here may throw into the game's UI:
    // a failure is said once and the icon is given up for the session. Every parked trailer this game knows gets one
    // (spec 20): its own, and in co-op the other players' (the host's keepers, or the host's list on a guest), labelled
    // with their names, each on its owner's player colour (UIManager.GetPlayerColor, as the game's pins), the last
    // known colour once that player has left.
    internal static class MapMark
    {
        public sealed class Mark
        {
            public string Id, Label;
            public N3 At;
            public int Owner = -1;
        }

        private sealed class Entry
        {
            public GameObject Icon;
            public MapIcon MapIcon;
            public string Label;
            public bool Dressed;
            public Color? Colour;
            public int Owner = -1;
        }

        private const float MaxOff = 6f;
        private static MapView _view;
        private static IntPtr _viewPointer;
        private static readonly System.Collections.Generic.Dictionary<string, Entry> Entries = new();
        private static readonly System.Collections.Generic.Dictionary<int, Color> Colours = new();
        private static double _next, _nextFind;
        private static bool _open, _checked, _ok, _broken, _toldOk, _colourTold;
        private static int _failuresTold;
        // the entry being handled (the drawing helpers below work on it)
        private static GameObject _icon;
        private static MapIcon _mapIcon;
        private static Entry _entry;

        // One parked trailer (the single player's own; the old way)
        public static void Tick(N3? trailer, string label, Car car)
        {
            var marks = new System.Collections.Generic.List<Mark>();
            if (trailer != null)
                marks.Add(new Mark { Id = "mine", At = trailer.Value, Label = label, Owner = Cars.Local });
            Tick(marks, car);
        }

        public static void Tick(System.Collections.Generic.List<Mark> marks, Car car)
        {
            if (_broken)
                return;
            try
            {
                Run(marks, car);
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: map icon: given up for this session ({e.GetType().Name}: {e.Message})");
                try
                {
                    Hide();
                }
                catch (Exception)
                {
                    _icon = null;
                }
            }
        }

        private static void Run(System.Collections.Generic.List<Mark> marks, Car car)
        {
            if (marks.Count == 0)
            {
                Hide();
                return;
            }
            double now = Time.unscaledTimeAsDouble;
            // the size on the screen every frame, as the map zooms (spec 20)
            if (_view != null && _open)
                foreach (var entry in Entries.Values)
                    if (Use(entry) && _icon.activeSelf)
                        Zoom();
            if (now < _next)
                return;
            _next = now + 0.25;
            if (_view == null)
            {
                Entries.Clear();
                if (now < _nextFind)
                    return;
                _nextFind = now + 2.0;
                var found = Object.FindObjectOfType(Il2CppType.Of<MapView>());
                _view = found != null ? found.TryCast<MapView>() : null;
                if (_view == null)
                    return;
                if (_view.Pointer != _viewPointer)
                {
                    _viewPointer = _view.Pointer;
                    _checked = _ok = _toldOk = false;
                }
            }
            bool open = _view.isActiveAndEnabled;
            if (open != _open)
            {
                _open = open;
                // each opening checks the transform again
                _checked = false;
            }
            if (!open)
                return;
            // the icons no longer listed go
            var listed = new System.Collections.Generic.HashSet<string>();
            foreach (var mark in marks)
                listed.Add(mark.Id);
            foreach (var id in new System.Collections.Generic.List<string>(Entries.Keys))
                if (!listed.Contains(id))
                {
                    if (Entries[id].Icon != null)
                        Object.Destroy(Entries[id].Icon);
                    Entries.Remove(id);
                }
            foreach (var mark in marks)
            {
                if (!Entries.TryGetValue(mark.Id, out var entry))
                    Entries[mark.Id] = entry = new Entry();
                if (mark.Owner >= 0)
                    entry.Owner = mark.Owner;
                Use(entry);
                if (!Ensure(mark.Label))
                    return;
                if (!_checked)
                {
                    Check(car);
                    if (!_checked)
                        return;
                }
                if (!_ok)
                {
                    if (_icon.activeSelf)
                        _icon.SetActive(false);
                    continue;
                }
                if (!_icon.activeSelf)
                    _icon.SetActive(true);
                Dress();
                _mapIcon.UpdateAnchoredPosition(_view.WorldToUIPosition(new Vector3(mark.At.X, mark.At.Y, mark.At.Z)));
            }
        }

        // The helpers below work on one entry at a time
        private static bool Use(Entry entry)
        {
            _entry = entry;
            _icon = entry.Icon;
            _mapIcon = entry.MapIcon;
            _dressed = entry.Dressed;
            return _icon != null && _mapIcon != null;
        }

        private static bool Ensure(string label)
        {
            if (_icon != null && _mapIcon != null)
            {
                if (label != _entry.Label)
                {
                    _entry.Label = label;
                    _mapIcon.SetLabelText(label);
                }
                return true;
            }
            var prefab = _view.mapIconPrefab;
            var parent = _view.aboveFogOfWarTransform;
            if (prefab == null || parent == null)
            {
                Tell($"not drawn: the map has no {(prefab == null ? "mapIconPrefab" : "aboveFogOfWarTransform")}");
                _checked = true;
                _ok = false;
                return false;
            }
            var made = Object.Instantiate(prefab, parent, false);
            _icon = made != null ? made.TryCast<GameObject>() : null;
            if (_icon == null)
                return false;
            _icon.name = "TestTrailer map icon";
            _dressed = false;
            _icon.SetActive(false);
            _mapIcon = _icon.GetComponent<MapIcon>();
            if (_mapIcon == null)
            {
                Object.Destroy(_icon);
                _icon = null;
                Tell("not drawn: the map's icon prefab has no MapIcon");
                _checked = true;
                _ok = false;
                return false;
            }
            _entry.Icon = _icon;
            _entry.MapIcon = _mapIcon;
            _entry.Dressed = false;
            _entry.Label = label;
            _mapIcon.SetInteractable(false);
            _mapIcon.SetLabelText(label);
            _mapIcon.SetLabelTextVisibility(true);
            Dress();
            return true;
        }

        // The owner's icon (spec 15): black on a white round background, at the prefab's own size (the game's other icons')
        private static Sprite _sprite;
        private static bool _spriteTried, _dressTold;

        private static Sprite Sprite()
        {
            if (_spriteTried)
                return _sprite;
            _spriteTried = true;
            try
            {
                using var stream = typeof(MapMark).Assembly.GetManifestResourceStream("TestTrailer.Icons.trailer.png");
                if (stream == null)
                {
                    MelonLogger.Msg("Test Trailer: map icon: no embedded trailer.png, the prefab's sprite stays");
                    return null;
                }
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0)
                        break;
                    read += n;
                }
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "TestTrailer map icon" };
                if (!ImageConversion.LoadImage(texture, new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(bytes), false))
                {
                    MelonLogger.Msg("Test Trailer: map icon: trailer.png did not load, the prefab's sprite stays");
                    return null;
                }
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _sprite = UnityEngine.Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                _sprite.name = "TestTrailer trailer";
                _sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            catch (Exception e)
            {
                _sprite = null;
                MelonLogger.Msg($"Test Trailer: map icon: trailer.png not made into a sprite ({e.GetType().Name}: {e.Message}), the prefab's sprite stays");
            }
            return _sprite;
        }

        // The sprite and the colours, again each look (the game may set its icons' colours itself)
        private static void Dress()
        {
            var sprite = Sprite();
            if (sprite != null && !_dressed)
                _mapIcon.SetIconSprite(sprite);
            _mapIcon.hasFixedColor = true;
            _mapIcon.SetBackgroundVisibility(true);
            var icon = _mapIcon.iconImage;
            if (icon != null)
            {
                icon.color = Color.black;
                icon.preserveAspect = true;
            }
            // the background its owner's player colour (spec 20: the game's pin colour), the last known once they left,
            // else the prefab's own
            var background = _mapIcon.backgroundImage;
            var colour = OwnerColour(_entry);
            if (background != null && colour != null)
                background.color = colour.Value;
            Zoom();
            _dressed = true;
            _entry.Dressed = true;
            if (_dressTold)
                return;
            _dressTold = true;
            var size = _mapIcon.rectTransform != null ? _mapIcon.rectTransform.rect.size : Vector2.zero;
            MelonLogger.Msg($"Test Trailer: map icon: {(sprite != null ? $"the owner's trailer.png ({sprite.texture.width}×{sprite.texture.height})" : "the prefab's sprite")} " +
                            $"black on {(background != null ? $"the prefab's own background ('{(background.sprite != null ? background.sprite.name : "no sprite")}', its colour {background.color})" : "no background")}, " +
                            $"at the prefab's size {size.x:0}×{size.y:0}; scaled with the map's zoom as {(_sibling != null ? $"the game's icon '{_sibling.name}'" : "no other icon yet")}");
        }

        private static bool _dressed;

        // A player's colour as the game colours their pin (UIManager.GetPlayerColor), kept per player and per icon
        private static Color? OwnerColour(Entry entry)
        {
            if (entry.Owner >= 0)
            {
                try
                {
                    var colour = UIManager.GetPlayerColor(new Il2CppFusion.PlayerRef { Raw = entry.Owner });
                    // a player who left may read as no colour: the last known stays
                    if (colour.a > 0.01f && (colour.r + colour.g + colour.b) > 0.01f)
                    {
                        Colours[entry.Owner] = colour;
                        entry.Colour = colour;
                    }
                    else if (Colours.TryGetValue(entry.Owner, out var last))
                        entry.Colour = last;
                    if (!_colourTold)
                    {
                        _colourTold = true;
                        MelonLogger.Msg($"Test Trailer: map icon: the background its owner's player colour, from the game's UIManager.GetPlayerColor (player {entry.Owner}: {colour})");
                    }
                }
                catch (Exception e)
                {
                    if (!_colourTold)
                    {
                        _colourTold = true;
                        MelonLogger.Msg($"Test Trailer: map icon: the players' colours unread ({e.Message}): the prefab's own background");
                    }
                    if (Colours.TryGetValue(entry.Owner, out var known))
                        entry.Colour = known;
                }
            }
            return entry.Colour;
        }
        private static Transform _sibling;
        private static bool _zoomTold;
        private static double _nextScan;

        // The map's zoom as its own icons wear it (spec 20): ours as big on the screen as a point of interest's icon –
        // its world scale (lossyScale) over our parent's, set every frame. The point-of-interest icons come from the map's
        // own table (MapView.POIMapIconsByPOI), not selected or highlighted; else another of the game's icons beside ours
        private static void Zoom()
        {
            if (_icon == null)
                return;
            var parent = _icon.transform.parent;
            if (parent == null)
                return;
            if (_sibling == null || !_sibling.gameObject.activeInHierarchy)
            {
                // while none is found, looked for at most once a second
                double clock = Time.unscaledTimeAsDouble;
                if (clock < _nextScan)
                    return;
                _nextScan = clock + 1.0;
                _sibling = null;
                // spec 26: a cabin's icon first (the map's own list, MapView.mapIcons, not a point of interest) – the
                // point-of-interest icons keep one size whatever the zoom (0.0.22: world scale 1 at every zoom), the cabins'
                // follow it
                try
                {
                    var list = _view.mapIcons;
                    if (list != null)
                        for (int i = 0; i < list.Count && _sibling == null; i++)
                        {
                            var icon = list[i];
                            if (icon != null && icon.gameObject.activeInHierarchy && icon.GetComponent<PointOfInterestMapIcon>() == null &&
                                icon.transform.Pointer != _icon.transform.Pointer && !Selected(icon))
                                _sibling = icon.transform;
                        }
                }
                catch (Exception)
                {
                    // the list unread: a point of interest's icon, then the icons beside ours
                }
                try
                {
                    var table = _sibling != null ? null : _view.POIMapIconsByPOI;
                    if (table != null)
                        foreach (var entry in table)
                        {
                            var poi = entry.Value;
                            if (poi != null && poi.gameObject.activeInHierarchy && !Selected(poi))
                            {
                                _sibling = poi.transform;
                                break;
                            }
                        }
                }
                catch (Exception)
                {
                    // the table unread: the icons beside ours
                }
                for (int i = 0; _sibling == null && i < parent.childCount; i++)
                {
                    var child = parent.GetChild(i);
                    if (child == null || child.Pointer == _icon.transform.Pointer || !child.gameObject.activeInHierarchy)
                        continue;
                    var icon = child.GetComponent<MapIcon>();
                    if (icon != null && !Selected(icon))
                        _sibling = child;
                }
                if (_sibling != null && !_zoomTold)
                {
                    _zoomTold = true;
                    bool beside = _sibling.parent != null && _sibling.parent.Pointer == parent.Pointer;
                    MelonLogger.Msg($"Test Trailer: map icon: as big on the screen as the game's {(_sibling.GetComponent<PointOfInterestMapIcon>() != null ? "point-of-interest " : "cabin's (MapView.mapIcons) ")}icon '{_sibling.name}' " +
                                    $"({(beside ? "beside ours" : $"under '{(_sibling.parent != null ? _sibling.parent.name : "?")}'")}): its world scale {_sibling.lossyScale.x:0.###}, our layer's {parent.lossyScale.x:0.###}, set every frame");
                }
            }
            if (_sibling == null)
                return;
            var want = _sibling.lossyScale;
            var layer = parent.lossyScale;
            if (Math.Abs(layer.x) < 1e-6f || Math.Abs(layer.y) < 1e-6f || Math.Abs(layer.z) < 1e-6f)
                return;
            SizeUp(parent);
            float f = _sizeFactor;
            _icon.transform.localScale = new Vector3(f * want.x / layer.x, f * want.y / layer.y, f * want.z / layer.z);
            ZoomProbe(parent);
        }

        // Spec 40: ours as big on the screen as the game's icons – a game icon's round background (or its picture, where
        // it shows none) against ours, measured once a second until a game icon with a background is found, then kept
        private static float _sizeFactor = 1f;
        private static bool _sizeByBackground, _sizeTold, _sizeBroken;
        private static double _nextSize;
        private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> Corners = new(4);

        private static void SizeUp(Transform parent)
        {
            if (_sizeByBackground || _sizeBroken || _mapIcon == null)
                return;
            double clock = Time.unscaledTimeAsDouble;
            if (clock < _nextSize)
                return;
            _nextSize = clock + 1.0;
            try
            {
                float ourBack = Width(_mapIcon.backgroundImage), ourPicture = Width(_mapIcon.iconImage);
                MapIcon withBack = null, withPicture = null;
                float theirBack = 0f, theirPicture = 0f;
                void Look(MapIcon icon)
                {
                    if (withBack != null || icon == null || icon.Pointer == _mapIcon.Pointer || !icon.gameObject.activeInHierarchy || Selected(icon))
                        return;
                    float back = Width(icon.backgroundImage);
                    if (back > 0f)
                    {
                        withBack = icon;
                        theirBack = back;
                        return;
                    }
                    if (withPicture == null)
                    {
                        float picture = Width(icon.iconImage);
                        if (picture > 0f)
                        {
                            withPicture = icon;
                            theirPicture = picture;
                        }
                    }
                }
                var list = _view.mapIcons;
                if (list != null)
                    for (int i = 0; i < list.Count && withBack == null; i++)
                        Look(list[i]);
                var table = _view.POIMapIconsByPOI;
                if (table != null && withBack == null)
                    foreach (var entry in table)
                    {
                        Look(entry.Value);
                        if (withBack != null)
                            break;
                    }
                for (int i = 0; withBack == null && i < parent.childCount; i++)
                {
                    var child = parent.GetChild(i);
                    if (child != null)
                        Look(child.GetComponent<MapIcon>());
                }
                float ourScale = _icon.transform.lossyScale.x;
                if (withBack != null && ourBack > 0f)
                {
                    _sizeFactor = MapSize.Factor(theirBack, withBack.transform.lossyScale.x, ourBack, ourScale);
                    _sizeByBackground = true;
                    TellSize($"the round background of the game's icon '{withBack.name}' ({theirBack:0} px on the screen at world scale {withBack.transform.lossyScale.x:0.###}) against ours ({ourBack:0} px at {ourScale:0.###})");
                }
                else if (withPicture != null && ourPicture > 0f)
                {
                    _sizeFactor = MapSize.Factor(theirPicture, withPicture.transform.lossyScale.x, ourPicture, ourScale);
                    TellSize($"the picture of the game's icon '{withPicture.name}' ({theirPicture:0} px at world scale {withPicture.transform.lossyScale.x:0.###}; no game icon with a round background shown yet) against ours ({ourPicture:0} px at {ourScale:0.###})");
                }
            }
            catch (Exception e)
            {
                _sizeBroken = true;
                MelonLogger.Msg($"Test Trailer: map icon: the game's icons not measured ({e.GetType().Name}: {e.Message}): ours stays at the prefab's size");
            }
        }

        private static void TellSize(string how)
        {
            if (_sizeTold && !_sizeByBackground)
                return;
            _sizeTold = true;
            MelonLogger.Msg($"Test Trailer: map icon: sized as the game's: {how} – ours × {_sizeFactor:0.###}");
        }

        // The width on the screen of a picture that shows, else 0
        private static float Width(UnityEngine.UI.Image image)
        {
            if (image == null || !image.enabled || !image.gameObject.activeInHierarchy || image.color.a < 0.05f)
                return 0f;
            image.rectTransform.GetWorldCorners(Corners);
            return Vector3.Distance(Corners[0], Corners[3]);
        }

        // spec 26: at most 8 lines a session, each when the map's zoom has changed by a quarter since the last: the zoom,
        // the icon ours follows and a point of interest's icon, their world scales and ours
        private static float _probedZoom = float.NaN;
        private static int _zoomProbes;

        private static void ZoomProbe(Transform parent)
        {
            if (_zoomProbes >= 8)
                return;
            try
            {
                var manager = MapManager.Instance;
                if (manager == null)
                    return;
                float zoom = manager.MapCurrentZoom;
                if (!float.IsNaN(_probedZoom) && Math.Abs(zoom - _probedZoom) < 0.25f * Math.Max(Math.Abs(_probedZoom), 1e-3f))
                    return;
                _probedZoom = zoom;
                _zoomProbes++;
                string poi = "none";
                var table = _view.POIMapIconsByPOI;
                if (table != null)
                    foreach (var entry in table)
                        if (entry.Value != null && entry.Value.gameObject.activeInHierarchy)
                        {
                            poi = $"'{entry.Value.name}' {entry.Value.transform.lossyScale.x:0.###}";
                            break;
                        }
                MelonLogger.Msg($"Test Trailer: map icon: zoom {zoom:0.###}: ours follows '{_sibling.name}' (world scale {_sibling.lossyScale.x:0.###}{(_sibling.GetComponent<PointOfInterestMapIcon>() != null ? ", a point of interest" : "")}), " +
                                $"a point of interest {poi}; ours {_icon.transform.lossyScale.x:0.###} on a layer of {parent.lossyScale.x:0.###}");
            }
            catch (Exception)
            {
                _zoomProbes = 8;
            }
        }

        private static bool Selected(MapIcon icon)
        {
            try
            {
                return icon.isSelectedImage != null && icon.isSelectedImage.gameObject.activeSelf;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The local player's car through the map's transform against the game's own pin for it (the nearest pin):
        // compared on the map's layer, in its units (pixels at the map's own scale)
        private static void Check(Car car)
        {
            if (car == null || !car.Alive)
                return;
            var parent = _view.aboveFogOfWarTransform;
            var pins = _view.playerIndicators;
            var carAt = car.Root.position;
            var ui = _view.WorldToUIPosition(carAt);
            _mapIcon.UpdateAnchoredPosition(ui);
            var ours = parent.InverseTransformPoint(_mapIcon.transform.position);
            float best = float.MaxValue;
            Vector3 pinAt = default;
            int count = 0;
            for (int i = 0; pins != null && i < pins.Count; i++)
            {
                var pin = pins[i];
                if (pin == null || !pin.gameObject.activeInHierarchy)
                    continue;
                var moving = pin.MovingParent;
                if (moving == null)
                    continue;
                count++;
                var at = parent.InverseTransformPoint(moving.position);
                float off = (float)Math.Sqrt((at.x - ours.x) * (at.x - ours.x) + (at.y - ours.y) * (at.y - ours.y));
                if (off < best)
                {
                    best = off;
                    pinAt = at;
                }
            }
            if (count == 0)
            {
                Tell("not drawn yet: no player pin on the map to check the world-to-map transform against");
                return;
            }
            _checked = true;
            _ok = best <= MaxOff;
            string numbers = $"the car at {Measure.F(carAt)} → WorldToUIPosition ({ui.x:0.0}, {ui.y:0.0}), on the map's layer ({ours.x:0.0}, {ours.y:0.0}); " +
                             $"the game's pin at ({pinAt.x:0.0}, {pinAt.y:0.0}), {count} pin{(count == 1 ? "" : "s")}";
            if (_ok && !_toldOk)
            {
                _toldOk = true;
                MelonLogger.Msg($"Test Trailer: map icon: world-to-map checked against the game's pin, off by {best:0.0} px – {numbers}");
            }
            else if (!_ok)
                Tell($"not drawn: world-to-map off by {best:0.0} px from the game's pin (more than {MaxOff:0}) – {numbers}");
        }

        private static void Tell(string text)
        {
            if (_failuresTold >= 3)
                return;
            _failuresTold++;
            MelonLogger.Msg($"Test Trailer: map icon: {text}");
        }

        public static void Hide()
        {
            foreach (var entry in Entries.Values)
                if (entry.Icon != null)
                    Object.Destroy(entry.Icon);
            Entries.Clear();
            _icon = null;
            _mapIcon = null;
            _entry = null;
            _dressed = false;
        }
    }
}
