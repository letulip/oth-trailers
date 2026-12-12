using System;
using System.Collections.Generic;
using System.Text;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;

namespace TestTrailer
{
    // The towing car's dirt, wet and damage on the trailer (spec 15). The car's shader draws its dirt and damage textures
    // by amounts the game's PropertyBlockSetter puts into the car renderers' MaterialPropertyBlocks (its Dust, Mud, Snow,
    // Sand, Wet, Rain and Damage amount property ids). At hitching: a probe of the car body material's shader properties
    // and of what its body renderer's block holds now, logged once. Every 2 s while towing: every Float, Range and Vector
    // the block holds is copied onto the trailer's own renderers (their blocks), except anything named for the livery, a
    // texture, the main colour, a colour, a mask, the lamps or the fade – the trailer keeps its own colours and its lamps
    // their own light; textures are never copied (the trailer's material copies keep the car material's dirt and damage
    // textures as they are; only the livery and main textures are white on them). A change over 0.02 is said, so a muddy
    // drive shows which properties are dirt, wet or damage. Parked, nothing is copied: it stays as dirty as it was.
    // The values are read from the whole renderer's block, else each material's own block, and the game's seven amounts
    // from the car's PropertyBlockSetter wherever the blocks give none (it keeps its blocks per material).
    internal sealed class Dirt
    {
        private const float Changed = 0.02f;
        private static readonly string[] Never = { "livery", "texture", "tex", "main", "colour", "color", "mask", "light", "lamp", "emission", "fade", "switchable" };

        private enum Kind
        {
            Float,
            Vector,
            Int,
        }

        private readonly Transform _car;
        private MeshRenderer _source;
        private PropertyBlockSetter _setter;
        private readonly MaterialPropertyBlock _theirs = new(), _ours = new(), _check = new();
        private readonly List<(string name, int id, Kind kind)> _copied = new();
        private readonly Dictionary<int, (Vector4 value, double at)> _said = new();
        private readonly Dictionary<int, string> _known = new();
        private bool _broken, _first = true, _setterBroken;
        private string _from;

        private Dirt(Transform car, MeshRenderer source)
        {
            _car = car;
            _source = source;
            try
            {
                _setter = car.GetComponentInChildren<PropertyBlockSetter>(true);
            }
            catch (Exception)
            {
                _setter = null;
            }
        }

        public static Dirt Of(Transform car, out string how)
        {
            how = "none";
            try
            {
                var renderer = Look.BodyRenderer(car);
                var material = renderer != null ? renderer.sharedMaterial : null;
                var shader = material != null ? material.shader : null;
                if (shader == null)
                {
                    how = "no car body renderer with a shader under Parts: the trailer stays clean";
                    return null;
                }
                var dirt = new Dirt(car, renderer);
                how = dirt.Probe(shader);
                return dirt;
            }
            catch (Exception e)
            {
                how = $"unread ({e.GetType().Name}: {e.Message}): the trailer stays clean";
                return null;
            }
        }

        // The game's own names for its amounts (PropertyBlockSetter's ids), to name the shader's properties by
        private void KnownIds()
        {
            void Add(Func<int> id, string name)
            {
                try
                {
                    _known[id()] = name;
                }
                catch (Exception)
                {
                    // a build without it
                }
            }
            Add(() => PropertyBlockSetter.DustAmountPropertyID, "dust");
            Add(() => PropertyBlockSetter.MudAmountPropertyID, "mud");
            Add(() => PropertyBlockSetter.SnowAmountPropertyID, "snow");
            Add(() => PropertyBlockSetter.SandAmountPropertyID, "sand");
            Add(() => PropertyBlockSetter.WetAmountPropertyID, "wet");
            Add(() => PropertyBlockSetter.RainAmountPropertyID, "rain");
            Add(() => PropertyBlockSetter.DamageAmountPropertyID, "damage");
        }

        private string Probe(Shader shader)
        {
            KnownIds();
            var all = new StringBuilder();
            int count = shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                string name = shader.GetPropertyName(i);
                int id = shader.GetPropertyNameId(i);
                var type = shader.GetPropertyType(i);
                string flags = "";
                try
                {
                    var f = shader.GetPropertyFlags(i);
                    if (f != ShaderPropertyFlags.None)
                        flags = "," + f;
                }
                catch (Exception)
                {
                    // flags unread
                }
                string game = _known.TryGetValue(id, out var known) ? $"={known}" : "";
                all.Append(all.Length > 0 ? " " : "").Append($"{name}({Short(type)}{flags}{game})");
                Kind? kind = type switch
                {
                    ShaderPropertyType.Float or ShaderPropertyType.Range => Kind.Float,
                    ShaderPropertyType.Vector => Kind.Vector,
                    ShaderPropertyType.Int => Kind.Int,
                    _ => null,
                };
                if (kind != null && Allowed(name))
                    _copied.Add((name, id, kind.Value));
            }
            var values = Read(out string from);
            var held = new StringBuilder();
            foreach (var (name, id, _) in _copied)
                if (values.TryGetValue(id, out var v))
                    held.Append(held.Length > 0 ? ", " : "").Append($"{name}={V(v)}");
            _from = from;
            var names = new List<string>();
            foreach (var (name, _, kind) in _copied)
                names.Add(kind == Kind.Float ? name : $"{name}({kind})");
            MelonLogger.Msg($"Test Trailer: dirt: the car body '{_source.name}', shader '{shader.name}', {count} properties: {all}");
            MelonLogger.Msg($"Test Trailer: dirt: read from {from}; it holds {(held.Length > 0 ? held.ToString() : "nothing")}; " +
                            $"the car's PropertyBlockSetter {(_setter != null ? $"on '{_setter.name}'" : "not found")}");
            // the scratches' layout (spec 19): the damage texture's tilings, the coverage and the seed as the car has them
            var layout = new StringBuilder();
            foreach (var name in new[] { "_Tiling_Offset", "_Tiling_Offset_Scratches", "_Tiling_Offset_Cracks", "_Tiling_Offset_Dents", "_Total_Coverage", "_Random_Seed", "_Damage" })
            {
                int id = Shader.PropertyToID(name);
                string value = values.TryGetValue(id, out var v) ? V(v)
                    : Has(() => _theirs.HasVector(id)) ? V4(_theirs.GetVector(id))
                    : Has(() => _theirs.HasFloat(id)) ? _theirs.GetFloat(id).ToString("0.###")
                    : (_source.sharedMaterial != null && _source.sharedMaterial.HasProperty(id) ? $"the material's {Material(_source.sharedMaterial, id)}" : "none");
                layout.Append(layout.Length > 0 ? ", " : "").Append($"{name}={value}");
            }
            MelonLogger.Msg($"Test Trailer: dirt: the car's damage layout: {layout}");
            return $"{_copied.Count} floats, ints and vectors from '{_source.name}' copied every 2 s while towing (those it holds): {string.Join(", ", names)}; " +
                   $"never {string.Join("/", Never)}, never textures";
        }

        // The values the car's renderer wears now: the whole renderer's block; else each material's own block (the game may
        // set them per material index); the game's seven amounts from its PropertyBlockSetter for any the blocks do not
        // give. `from` says which source gave them.
        private Dictionary<int, Vector4> Read(out string from)
        {
            var values = new Dictionary<int, Vector4>();
            _source.GetPropertyBlock(_theirs);
            Take(values);
            from = values.Count > 0 ? "the whole renderer's block" : null;
            if (values.Count == 0)
            {
                int materials = 0;
                try
                {
                    materials = _source.sharedMaterials.Length;
                }
                catch (Exception)
                {
                    materials = 1;
                }
                var found = new List<int>();
                for (int i = 0; i < materials; i++)
                {
                    _theirs.Clear();
                    _source.GetPropertyBlock(_theirs, i);
                    int before = values.Count;
                    Take(values);
                    if (values.Count > before)
                        found.Add(i);
                }
                if (found.Count > 0)
                    from = $"material {string.Join("/", found)}'s own block";
            }
            int fromSetter = 0;
            if (_setter != null && !_setterBroken)
            {
                foreach (var (id, _) in _known)
                {
                    if (values.ContainsKey(id))
                        continue;
                    try
                    {
                        values[id] = new Vector4(_setter.GetMaterialPropertyValue(id), 0f, 0f, 0f);
                        fromSetter++;
                    }
                    catch (Exception)
                    {
                        _setterBroken = true;
                        break;
                    }
                }
            }
            if (fromSetter > 0)
                from = (from != null ? from + " and " : "") + $"the car's PropertyBlockSetter ({fromSetter} of the game's amounts)";
            from ??= "nothing (no block value, no PropertyBlockSetter)";
            return values;
        }

        private void Take(Dictionary<int, Vector4> values)
        {
            foreach (var (_, id, kind) in _copied)
            {
                if (values.ContainsKey(id))
                    continue;
                switch (kind)
                {
                    case Kind.Float when Has(() => _theirs.HasFloat(id)):
                        values[id] = new Vector4(_theirs.GetFloat(id), 0f, 0f, 0f);
                        break;
                    case Kind.Vector when Has(() => _theirs.HasVector(id)):
                        values[id] = _theirs.GetVector(id);
                        break;
                    case Kind.Int when Has(() => _theirs.HasInteger(id)):
                        values[id] = new Vector4(_theirs.GetInteger(id), 0f, 0f, 0f);
                        break;
                }
            }
        }

        // A material's own value of a float or vector property, for the log
        private static string Material(Material material, int id)
        {
            try
            {
                var v = material.GetVector(id);
                return V(v);
            }
            catch (Exception)
            {
                try
                {
                    return material.GetFloat(id).ToString("0.###");
                }
                catch (Exception)
                {
                    return "unread";
                }
            }
        }

        private static string V(Vector4 v) => v.y == 0f && v.z == 0f && v.w == 0f ? v.x.ToString("0.###") : V4(v);

        private static string V4(Vector4 v) => $"({v.x:0.###}, {v.y:0.###}, {v.z:0.###}, {v.w:0.###})";

        private static string Short(ShaderPropertyType type) => type switch
        {
            ShaderPropertyType.Float => "f",
            ShaderPropertyType.Range => "r",
            ShaderPropertyType.Vector => "v",
            ShaderPropertyType.Color => "c",
            ShaderPropertyType.Texture => "t",
            ShaderPropertyType.Int => "i",
            _ => type.ToString(),
        };

        private static bool Allowed(string name)
        {
            // spec 50: the trailer's own, part by part (SnowScale): the car's would lay the snow two to three times too big
            if (name == "_Tiling_Offset")
                return false;
            string lower = name.ToLowerInvariant();
            foreach (var word in Never)
                if (lower.Contains(word))
                    return false;
            return true;
        }

        // A check that throws counts as not there
        private static bool Has(Func<bool> has)
        {
            try
            {
                return has();
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Every 2 s while towing (Rig.CopyDirt): the car's values onto the trailer's renderers, whole; a change said
        public void Copy(IEnumerable<Renderer> targets, double now)
        {
            if (_broken)
                return;
            try
            {
                if (_source == null)
                {
                    // the car's body renderer gone (a part swapped at the mechanic): found again, at most every 2 s
                    _source = _car != null ? Look.BodyRenderer(_car) : null;
                    if (_source == null)
                        return;
                    var size = _source.bounds.size;
                    MelonLogger.Msg($"Test Trailer: dirt: the car body renderer found again: '{_source.name}', its bounds {size.x:0.00} x {size.y:0.00} x {size.z:0.00} m");
                }
                var values = Read(out string from);
                if (from != _from)
                {
                    _from = from;
                    MelonLogger.Msg($"Test Trailer: dirt: read from {from} now");
                }
                int set = 0;
                bool damage = false;
                foreach (var (name, id, kind) in _copied)
                {
                    if (!values.TryGetValue(id, out var value))
                        continue;
                    switch (kind)
                    {
                        case Kind.Vector:
                            _ours.SetVector(id, value);
                            break;
                        case Kind.Int:
                            _ours.SetInteger(id, (int)value.x);
                            break;
                        default:
                            _ours.SetFloat(id, value.x);
                            break;
                    }
                    set++;
                    if (Say(name, id, value, now) && _known.TryGetValue(id, out var known) && known == "damage")
                        damage = true;
                }
                if (set == 0)
                    return;
                Renderer first = null;
                foreach (var target in targets)
                    if (target != null)
                    {
                        target.SetPropertyBlock(_ours);
                        first ??= target;
                    }
                // the damage read back from the trailer's own renderer, to prove it lands there
                if (damage && first != null)
                {
                    try
                    {
                        first.GetPropertyBlock(_check);
                        int id = PropertyBlockSetter.DamageAmountPropertyID;
                        MelonLogger.Msg($"Test Trailer: dirt: on the trailer: _Damage {_check.GetFloat(id):0.###} (read back from '{first.name}''s block)");
                    }
                    catch (Exception e)
                    {
                        MelonLogger.Msg($"Test Trailer: dirt: on the trailer: _Damage unread ({e.Message})");
                    }
                }
                if (_first)
                {
                    _first = false;
                    MelonLogger.Msg($"Test Trailer: dirt: {set} values copied onto the trailer from {from} (every 2 s while towing)");
                }
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: dirt: copying stopped ({e.GetType().Name}: {e.Message}); the trailer keeps what it has");
            }
        }

        // true when the change was said
        private bool Say(string name, int id, Vector4 value, double now)
        {
            if (!_said.TryGetValue(id, out var was))
            {
                _said[id] = (value, now);
                return false;
            }
            float change = Math.Max(Math.Max(Math.Abs(value.x - was.value.x), Math.Abs(value.y - was.value.y)),
                Math.Max(Math.Abs(value.z - was.value.z), Math.Abs(value.w - was.value.w)));
            if (change <= Changed || now - was.at < 10.0)
                return false;
            _said[id] = (value, now);
            string game = _known.TryGetValue(id, out var known) ? $" (the game's {known})" : "";
            MelonLogger.Msg($"Test Trailer: dirt: '{name}'{game} {V(was.value)} → {V(value)}");
            return true;
        }
    }
}
