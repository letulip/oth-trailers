using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace TestTrailer
{
    // A parked trailer under the snow and the rain (0.0.50; the owner, 11 December 2026: the car and its wheels go white,
    // the parked trailer and its wheels do not). Hitched, everything the car wears is copied (Dirt, Rig.CopyBlocks);
    // parked, that is off – the trailer stays as dusty, muddy and scratched as it was – and only what the weather brings
    // is taken, from its owner's car while it is near: the game's snow and rain amounts, and its wet drying off. Written
    // into the blocks the trailer's body, wheels and spare wear already, everything else in them left. The game works a
    // car's amounts out itself; there is none for a trailer, so with its car away the trailer keeps what it has.
    internal sealed class ParkedWeather
    {
        private readonly MaterialPropertyBlock _block = new();
        private readonly int _snowId, _rainId, _wetId;
        private (IntPtr pointer, int instance) _carId;
        private MeshRenderer _source;
        private PropertyBlockSetter _setter;
        private float _snow, _rain, _wet, _told;
        private bool _started, _broken;
        private double _next, _nextSource;

        public ParkedWeather()
        {
            _snowId = PropertyBlockSetter.SnowAmountPropertyID;
            _rainId = PropertyBlockSetter.RainAmountPropertyID;
            _wetId = PropertyBlockSetter.WetAmountPropertyID;
        }

        // Every frame while parked; does nothing but every half second. `body` is the renderer whose amounts are the
        // trailer's own at the start.
        public void Tick(Car car, Vector3 at, Renderer body, IEnumerable<Renderer> targets, double now)
        {
            if (_broken || now < _next)
                return;
            _next = now + Weathering.Every;
            try
            {
                if (car == null || !car.Alive || body == null || Vector3.Distance(car.Root.position, at) > Weathering.Near)
                    return;
                if (!Source(car, now))
                    return;
                bool first = !_started;
                if (first)
                {
                    _started = true;
                    body.GetPropertyBlock(_block);
                    _snow = _told = Held(_snowId) ?? 0f;
                    _rain = Held(_rainId) ?? 0f;
                    _wet = Held(_wetId) ?? 0f;
                }
                _source.GetPropertyBlock(_block);
                float? snows = Held(_snowId), rains = Held(_rainId), wets = Held(_wetId);
                float snow = Weathering.Fallen(_snow, snows ?? Set(_snowId) ?? _snow);
                float rain = Weathering.Fallen(_rain, rains ?? Set(_rainId) ?? _rain);
                float wet = Weathering.Wet(_wet, wets ?? Set(_wetId) ?? _wet);
                if (!first && Same(snow, _snow) && Same(rain, _rain) && Same(wet, _wet))
                    return;
                _snow = snow;
                _rain = rain;
                _wet = wet;
                foreach (var target in targets)
                {
                    if (target == null)
                        continue;
                    target.GetPropertyBlock(_block);
                    _block.SetFloat(_snowId, _snow);
                    _block.SetFloat(_rainId, _rain);
                    _block.SetFloat(_wetId, _wet);
                    target.SetPropertyBlock(_block);
                }
                if (Math.Abs(_snow - _told) >= 0.2f)
                {
                    MelonLogger.Msg($"Test Trailer: parked in the weather: snow {_told:0.00} → {_snow:0.00}, rain {_rain:0.00}, wet {_wet:0.00} (the car's snow {snows ?? Set(_snowId):0.00}, {Vector3.Distance(car.Root.position, at):0} m away)");
                    _told = _snow;
                }
            }
            catch (Exception e)
            {
                _broken = true;
                MelonLogger.Warning($"Test Trailer: the weather on a parked trailer stopped ({e.GetType().Name}: {e.Message}); it stays as it is");
            }
        }

        private static bool Same(float a, float b) => Math.Abs(a - b) < 0.0005f;

        // The car's body and amounts: found again for another car, or when a part was swapped
        private bool Source(Car car, double now)
        {
            if (car.Id != _carId || _source == null)
            {
                if (car.Id == _carId && now < _nextSource)
                    return false;
                _carId = car.Id;
                _nextSource = now + 2.0;
                _source = Look.BodyRenderer(car.Root);
                _setter = car.Root.GetComponentInChildren<PropertyBlockSetter>(true);
            }
            return _source != null;
        }

        private float? Held(int id) => _block.HasFloat(id) ? _block.GetFloat(id) : null;

        private float? Set(int id)
        {
            try
            {
                return _setter != null ? _setter.GetMaterialPropertyValue(id) : null;
            }
            catch (Exception)
            {
                _setter = null;
                return null;
            }
        }
    }
}
