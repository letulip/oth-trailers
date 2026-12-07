using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace TestTrailer
{
    // The towing car's own lamps as this game shows them (spec 13): its LightsController's rear, braking and reverse
    // groups (TurnableLights: Lights, Config, ShaderParameterID), each read every frame as a level – its first light's
    // intensity over the group's configured one (CarLightConfig.Intensity) while that light is on; when it is off or
    // cannot be read, the car shader's value for the group (the LightsController's block at ShaderParameterID, else the
    // car's PropertyBlockSetter), else the LightsController's on flag, else (reverse) the car's gear – held 0.3 s against
    // flicker (Pure/LampLevel.cs, 0.0.20); the log says which source each group's level comes from whenever it changes
    internal sealed class CarLamps
    {
        public sealed class Group
        {
            public readonly string Name;
            public LightsController.TurnableLights Lamps;
            public float Level, Intensity, Base, Range = 4f, Block = -1f;
            public Color Colour;
            public int Count;
            public string How = "unread", Source;
            public bool Broken;
            public int SourceTold;
            public readonly LampLevel Held = new();
            // The group's first lens flare (the small halo the car's lamps wear), or null
            public LensFlareComponentSRP Flare;

            // Its flare's strength as the car shows it now (0 when off)
            public float FlareNow()
            {
                try
                {
                    return Flare != null && Flare.enabled && Flare.gameObject.activeInHierarchy ? Flare.intensity : 0f;
                }
                catch (Exception)
                {
                    Flare = null;
                    return 0f;
                }
            }

            public Group(string name, Color colour)
            {
                Name = name;
                Colour = colour;
            }
        }

        private readonly LightsController _controller;
        private PropertyBlockSetter _setter;
        private bool _flagsBroken, _gearBroken;
        public readonly Group Tail = new("rearlights", new Color(1f, 0.05f, 0.03f));
        public readonly Group Brake = new("brakingRearlights", new Color(1f, 0.03f, 0.02f));
        public readonly Group Reverse = new("reverselights", new Color(1f, 0.97f, 0.9f));
        public readonly string How;

        private CarLamps(LightsController controller, string how)
        {
            _controller = controller;
            How = how;
        }

        public static CarLamps Of(Transform root)
        {
            LightsController controller = null;
            string how;
            try
            {
                controller = root.GetComponentInChildren<LightsController>(true);
                how = controller != null ? $"the car's LightsController on '{controller.name}'" : "the car has no LightsController: the lamps stay off";
            }
            catch (Exception e)
            {
                how = $"the car's LightsController unread ({e.Message}): the lamps stay off";
            }
            var lamps = new CarLamps(controller, how);
            try
            {
                lamps._setter = controller != null ? controller.propertyBlockSetter : null;
                if (lamps._setter == null)
                    lamps._setter = root.GetComponentInChildren<PropertyBlockSetter>(true);
            }
            catch (Exception)
            {
                lamps._setter = null;
            }
            if (controller != null)
            {
                lamps.Bind(lamps.Tail, () => controller.rearlights);
                lamps.Bind(lamps.Brake, () => controller.brakingRearlights);
                lamps.Bind(lamps.Reverse, () => controller.reverselights);
            }
            return lamps;
        }

        private void Bind(Group group, Func<LightsController.TurnableLights> read)
        {
            try
            {
                group.Lamps = read();
                if (group.Lamps == null)
                {
                    group.How = "no such group";
                    return;
                }
                var lights = group.Lamps.Lights;
                group.Count = lights != null ? lights.Count : 0;
                try
                {
                    var flares = group.Lamps.LensFlares;
                    group.Flare = flares != null && flares.Count > 0 ? flares[0] : null;
                }
                catch (Exception)
                {
                    group.Flare = null;
                }
                var config = group.Lamps.Config;
                if (config != null)
                {
                    group.Base = config.Intensity;
                    if (config.Range > 0.1f)
                        group.Range = config.Range;
                    group.Colour = config.Color;
                }
                group.How = $"'{group.Name}' ({group.Count} light{(group.Count == 1 ? "" : "s")}, configured intensity {group.Base:0.###}, range {group.Range:0.#} m, " +
                            $"{(group.Flare != null ? $"a lens flare ('{(group.Flare.lensFlareData != null ? group.Flare.lensFlareData.name : "no data")}', intensity {group.Flare.intensity:0.##}, scale {group.Flare.scale:0.##})" : "no lens flare")})";
            }
            catch (Exception e)
            {
                group.Lamps = null;
                group.How = $"'{group.Name}' unread ({e.Message})";
            }
        }

        // Every frame while towing
        public void Read()
        {
            Read(Tail);
            Read(Brake);
            Read(Reverse);
        }

        private void Read(Group group)
        {
            group.Level = 0f;
            if (group.Lamps == null || group.Broken)
                return;
            try
            {
                // The car shader's own value for the group (what its lenses glow with), read every frame
                try
                {
                    var block = _controller != null ? _controller.carMaterialPropertyBlock : null;
                    group.Block = block != null ? block.GetFloat(group.Lamps.ShaderParameterID) : -1f;
                }
                catch (Exception)
                {
                    group.Block = -1f;
                }
                // The first light's intensity over its configured one while that light is on; when it is disabled or
                // inactive (the game may switch the components off), the next source that reads (LampLevel.Pick)
                var lights = group.Lamps.Lights;
                var first = lights != null && lights.Count > 0 ? lights[0] : null;
                bool on = first != null && first.enabled && first.gameObject.activeInHierarchy;
                group.Intensity = on ? first.intensity : 0f;
                float light = on && group.Base > 1e-4f ? group.Intensity / group.Base : -1f;
                float setter = -1f;
                if (_setter != null && light < 0f && group.Block < 0f)
                {
                    try
                    {
                        setter = _setter.GetMaterialPropertyValue(group.Lamps.ShaderParameterID);
                    }
                    catch (Exception)
                    {
                        _setter = null;
                    }
                }
                bool? flag = null, gear = null;
                if (light < 0f && group.Block < 0f && setter < 0f)
                {
                    if (_controller != null && !_flagsBroken)
                    {
                        try
                        {
                            flag = group == Tail ? _controller.AreHeadlightsOn : group == Brake ? _controller.AreBrakingLightsOn : _controller.AreReverseLightsOn;
                        }
                        catch (Exception)
                        {
                            _flagsBroken = true;
                        }
                    }
                    if (group == Reverse && flag == null && _controller != null && !_gearBroken)
                    {
                        try
                        {
                            var status = _controller.networkedVehicleStatus;
                            gear = status != null ? status.GearboxGear < 0 : null;
                        }
                        catch (Exception)
                        {
                            _gearBroken = true;
                        }
                    }
                }
                var (raw, source) = LampLevel.Pick(light, group.Block, setter, flag, gear);
                bool changed = group.Held.Step(raw, source, Time.unscaledTimeAsDouble);
                group.Level = group.Held.Level;
                if (changed)
                {
                    group.Source = group.Held.Source;
                    if (group.SourceTold < 20)
                    {
                        group.SourceTold++;
                        MelonLogger.Msg($"Test Trailer: lamps: '{group.Name}' level from {group.Source} (now {group.Level:0.00}){(group.SourceTold == 20 ? "; its further changes not said" : "")}");
                    }
                }
            }
            catch (Exception e)
            {
                group.Broken = true;
                Once.Warn("lamp " + group.Name, $"the car's '{group.Name}' unread from now ({e.GetType().Name}: {e.Message}); those lamps stay off");
            }
        }

        public string Levels() => $"lamps tail {Tail.Level:0.00}, brake {Brake.Level:0.00}, reverse {Reverse.Level:0.00} " +
                                  $"(the car shader's {Show(Tail.Block)}/{Show(Brake.Block)}/{Show(Reverse.Block)})";

        private static string Show(float v) => v < 0f ? "-" : v.ToString("0.00");
    }

    // The trailer's lamps: each side a tail-and-brake lens (red) and a reverse lens (white), glowing through a material
    // of their own (URP Unlit, an HDR colour scaled by the level). 0.0.13 (spec 16, the owner: the car's tail lamps wear a
    // small red halo, braking only a little brighter; ours blinded and lit the ground): the glow calibrated low – tail 1.6,
    // braking adds 1.2 – no red point lights any more, at each tail lens a copy of the car's own rear lens flare driven by
    // the car's flare as it is now, and the reverse spot at 0.4 of the car's own reverse light. A model's lenses are the author's (the bake's LAMP_TAIL and LAMP_REVERSE);
    // what it has none of are boxes of ours on the frame rails' square rear ends.
    internal sealed class TrailerLamps
    {
        public const string RedLens = "LAMP_TAIL", WhiteLens = "LAMP_REVERSE";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly Color RedOff = new(0.30f, 0.025f, 0.02f), WhiteOff = new(0.55f, 0.55f, 0.52f);
        private const float TailGlow = 1.6f, BrakeGlow = 1.2f, ReverseGlow = 2.5f, ReverseShare = 0.4f, ReverseRange = 5f;

        public Material Red, White;
        private readonly List<Light> _white = new();
        private readonly List<(Transform at, LensFlareComponentSRP flare)> _flares = new();
        private bool _flaresMade, _flaresTold;
        public string FlareHow = "none yet (from the towing car's rear lamps)";
        private float _tail = -1f, _brake = -1f, _reverse = -1f;
        public string How = "";

        // The lens materials: URP Unlit when the game has it, else a tinted copy of the trailer's own material
        public static Material Lens(Material fallback, Color off, string name, out string how)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                var material = new Material(shader) { name = "TestTrailer lens " + name };
                if (material.HasProperty(BaseColor))
                    material.SetColor(BaseColor, off);
                how = "URP Unlit, an HDR colour";
                return material;
            }
            var copy = Look.Tinted(fallback, off.r, off.g, off.b, "lens " + name);
            try
            {
                copy.EnableKeyword("_EMISSION");
            }
            catch (Exception)
            {
                // no emission keyword: the colour alone
            }
            how = "a tinted copy of the trailer's material (Shader.Find(\"Universal Render Pipeline/Unlit\") found nothing)";
            return copy;
        }

        public void Make(Material trailer, out Material red, out Material white)
        {
            Red = red = Lens(trailer, RedOff, "red", out string redHow);
            White = white = Lens(trailer, WhiteOff, "white", out _);
            How = redHow;
        }

        // A small light of ours at a lens: red point (tail and brake) or white spot backwards (reverse)
        public void AddLight(Transform parent, N3 at, bool reverse, Color colour, float range)
        {
            var go = new GameObject(reverse ? "TestTrailer reverse light" : "TestTrailer tail light");
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(at.X, at.Y, at.Z);
            // the trailer's back is -z: the spot looks back and a little down
            go.transform.localRotation = Quaternion.Euler(12f, 180f, 0f);
            var light = go.AddComponent<Light>();
            light.type = reverse ? LightType.Spot : LightType.Point;
            if (reverse)
            {
                light.spotAngle = 110f;
                light.innerSpotAngle = 60f;
            }
            light.color = colour;
            light.range = reverse ? ReverseRange : range;
            light.shadows = LightShadows.None;
            light.intensity = 0f;
            light.enabled = false;
            _white.Add(light);
        }

        // A place for the halo at a tail lens (the flare itself made from the car's on the first towing frame)
        public void AddFlarePlace(Transform parent, N3 at)
        {
            var go = new GameObject("TestTrailer tail flare");
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(at.X, at.Y, at.Z);
            // looking back, as the car's rear lamps do
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _flares.Add((go.transform, null));
        }

        // The car's rear flare copied onto each tail lens: its data, scale, occlusion and attenuation; a disabled spot light
        // looking back gives it the lamp's shape, so it shows from behind as the car's does
        private void MakeFlares(CarLamps car)
        {
            _flaresMade = true;
            var source = car.Tail.Flare ?? car.Brake.Flare;
            if (source == null || _flares.Count == 0)
            {
                FlareHow = source == null ? "none: the car's rear lamps have no lens flare" : "none: no tail lens";
                return;
            }
            int made = 0;
            for (int i = 0; i < _flares.Count; i++)
            {
                var at = _flares[i].at;
                if (at == null)
                    continue;
                try
                {
                    var shape = at.gameObject.AddComponent<Light>();
                    shape.type = LightType.Spot;
                    shape.spotAngle = 120f;
                    shape.range = 0.01f;
                    shape.intensity = 0f;
                    shape.shadows = LightShadows.None;
                    shape.enabled = false;
                    var flare = at.gameObject.AddComponent<LensFlareComponentSRP>();
                    flare.lensFlareData = source.lensFlareData;
                    flare.scale = source.scale;
                    flare.intensity = 0f;
                    Try(() => flare.useOcclusion = source.useOcclusion);
                    Try(() => flare.occlusionRadius = source.occlusionRadius);
                    Try(() => flare.occlusionOffset = source.occlusionOffset);
                    Try(() => flare.sampleCount = source.sampleCount);
                    Try(() => flare.allowOffScreen = source.allowOffScreen);
                    Try(() => flare.maxAttenuationDistance = source.maxAttenuationDistance);
                    Try(() => flare.maxAttenuationScale = source.maxAttenuationScale);
                    Try(() => flare.distanceAttenuationCurve = source.distanceAttenuationCurve);
                    Try(() => flare.scaleByDistanceCurve = source.scaleByDistanceCurve);
                    Try(() => flare.radialScreenAttenuationCurve = source.radialScreenAttenuationCurve);
                    // no lightOverride: the flare takes the light on its own object (a disabled spot looking back) and,
                    // without one the pipeline will read, its own transform
                    Try(() => flare.attenuationByLightShape = source.attenuationByLightShape);
                    flare.enabled = false;
                    _flares[i] = (at, flare);
                    made++;
                }
                catch (Exception e)
                {
                    FlareHow = $"not made ({e.GetType().Name}: {e.Message})";
                    return;
                }
            }
            FlareHow = $"{made} copies of the car's rear lens flare ('{(source.lensFlareData != null ? source.lensFlareData.name : "no data")}', scale {source.scale:0.##}, " +
                       $"attenuated by the lamp's shape: {source.attenuationByLightShape}, from a disabled spot light looking back on its own object, lightOverride not set), " +
                       "as strong as the car's flare is now";
        }

        private static void Try(Action set)
        {
            try
            {
                set();
            }
            catch (Exception)
            {
                // a field this build of the pipeline lacks
            }
        }

        // The halos as strong as the car's own rear (or braking) flare is now
        private void Flares(CarLamps car)
        {
            if (car != null && !_flaresMade)
                MakeFlares(car);
            float strength = car == null ? 0f : Math.Max(car.Tail.FlareNow(), car.Brake.FlareNow());
            foreach (var (_, flare) in _flares)
            {
                if (flare == null)
                    continue;
                flare.intensity = strength;
                bool on = strength > 1e-3f;
                if (flare.enabled != on)
                    flare.enabled = on;
            }
            if (car != null && _flaresMade && !_flaresTold)
            {
                _flaresTold = true;
                MelonLogger.Msg($"Test Trailer: lamps: halos: {FlareHow}");
            }
        }

        // Every drawn frame: the levels onto the lenses and the lights (null: parked, all off)
        public void Apply(CarLamps car)
        {
            Flares(car);
            float tail = car != null ? car.Tail.Level : 0f;
            float brake = car != null ? car.Brake.Level : 0f;
            float reverse = car != null ? car.Reverse.Level : 0f;
            if (Math.Abs(tail - _tail) < 0.002f && Math.Abs(brake - _brake) < 0.002f && Math.Abs(reverse - _reverse) < 0.002f)
                return;
            _tail = tail;
            _brake = brake;
            _reverse = reverse;
            float red = Math.Min(1.5f, tail) * TailGlow + Math.Min(1.5f, brake) * BrakeGlow;
            Set(Red, red > 0.01f ? new Color(1f * red, 0.04f * red, 0.03f * red) : RedOff);
            float white = Math.Min(1.5f, reverse) * ReverseGlow;
            Set(White, white > 0.01f ? new Color(white, 0.97f * white, 0.9f * white) : WhiteOff);
            foreach (var light in _white)
            {
                if (light == null)
                    continue;
                float intensity = car == null ? 0f : reverse * ReverseShare * Base(car.Reverse, 3f);
                light.intensity = intensity;
                light.enabled = intensity > 0.001f;
            }
        }

        // The car's own configured intensity for the group, else a plain one
        private static float Base(CarLamps.Group group, float plain) => group.Base > 1e-3f ? group.Base : plain;

        private static void Set(Material material, Color colour)
        {
            if (material == null)
                return;
            if (material.HasProperty(BaseColor))
                material.SetColor(BaseColor, colour);
            else if (material.HasProperty(ColorId))
                material.SetColor(ColorId, colour);
            if (material.HasProperty(Emission))
                material.SetColor(Emission, colour);
        }

        // Where the model's lens is: the middle of its vertices with x below 0 and of those above, in the model's space
        // (one place when it has the lamp on one side only); none when the model has no such lens
        public static List<N3> ModelLens(TrailerModel model, string name, out int part)
        {
            var places = new List<N3>();
            part = model.Parts.FindIndex(p => p.material == name);
            if (part < 0)
                return places;
            var l = new List<N3>();
            var r = new List<N3>();
            foreach (int i in model.Parts[part].indices)
                (model.Positions[i].X < 0f ? l : r).Add(model.Positions[i]);
            if (l.Count > 0)
                places.Add(Mean(l));
            if (r.Count > 0)
                places.Add(Mean(r));
            return places;
        }

        private static N3 Mean(List<N3> points)
        {
            var sum = N3.Zero;
            foreach (var p in points)
                sum += p;
            return sum / points.Count;
        }

        public static void Swap(MeshRenderer renderer, int part, Material lens)
        {
            var materials = renderer.sharedMaterials;
            if (part < 0 || part >= materials.Length)
                return;
            var list = new Material[materials.Length];
            for (int i = 0; i < list.Length; i++)
                list[i] = i == part ? lens : materials[i];
            renderer.sharedMaterials = new Il2CppReferenceArray<Material>(list);
        }

        public void Destroy()
        {
            // the lights are children of the trailer's look (destroyed with it); the materials go with the rig's assets
            _white.Clear();
        }
    }
}
