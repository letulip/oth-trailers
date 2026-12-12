using System;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // One passive trailer wheel, the towing car's own size (Trailer Lab's PassiveWheel at its root): three rays down from
    // its mount – the tread's middle and two shoulders ahead and behind – find the ground; a spring and a damper hold the
    // trailer up at the contact. Sideways the tyre sticks: a stick point at the contact held by a stiff spring and damper
    // up to the peak grip (the car's tyre's lateral peak friction × the surface's grip, read per wheel from the game's
    // ground materials), past it the tyre slides at the limit grip and drags the stick point along, and sticks again
    // when it slides slower than the tyre's adherent speed – so a trailer standing on a slope does not creep. Forward it
    // rolls freely (no brake), with a little rolling resistance. Stepped once per physics step from Fusion's (Rig.Step).
    internal sealed class Wheel
    {
        // The spring's natural frequency (1.2 Hz, spec 10; the Mammoth's own is 1.1) with its rate scaled to the wheel's
        // load: the static compression is g / ω², about 17 cm, whatever the size. A travel too short for that sag gets
        // the spring that sags half of it.
        public const float Omega = Gains.SpringOmegaMin, Padding = 0.15f;
        private const float DampingK = Gains.DampingK, RollingResistance = 0.015f, MinNormalUp = 0.45f;
        // The stick point's spring (spec 15): 3 Hz at most and ζ 1 at most, on the effective mass the body offers at the
        // contact (SetStick: not the wheel's load – the body rolls and yaws, so a contact moves far more easily), and
        // within what the explicit 50 Hz step keeps steady: ω·dt ≤ 0.5 and the damper's c·dt/m ≤ 0.5. 0.0.11's 3 Hz
        // critically damped on the load jittered standing (c·dt/m about 1.5–2 on the real mass)
        public const float StickOmega = Gains.StickOmega, StickZeta = Gains.StickZeta, StickOmegaDt = Gains.StickOmegaDt, StickDampDt = Gains.StickDampDt;
        private const float Rebase = 1f;
        private const float SurfaceEvery = 0.25f;
        // The bump stop: a linear ramp from 0.04 to 0.10 m above the static height, its stiffness set from the wheel's
        // effective mass so ω·dt stays under 1 in the 50 Hz step, a compression-only damper at ζ 0.7, the compression
        // predicted one step ahead (a fast wheel does not skip the ramp), its impulse in a step limited to what stops the
        // wheel's mass plus its weight; spring, damper and bump together never past 8 × the wheel's weight
        public const float BumpRise = 0.10f, StartRoom = 0.03f, BumpOmegaDt = Gains.BumpOmegaDt, BumpZeta = Gains.BumpZeta, MaxTimes = 8f;

        public readonly string Name;
        public readonly N3 Mount;               // the hub at full compression, in the trailer's space
        public readonly float Radius, Width, Travel, Load, StaticCompression, SpringOmega;
        // Where the bump stop's ramp starts over static (spec 25: later on a light wheel)
        public readonly float BumpFrom;
        // Spec 33: the anti-roll link's rate on this wheel (0 on a heavy one) and its push this step
        public readonly float AntiRollRate;
        public float AntiRollForce;
        private readonly float _shoulder, _shoulderRadius, _spring, _maxForce, _weight;
        // spec 20: the shock's two ways – rebound (extending) twice compression, as real ones, both within c·dt/m ≤ 0.5 on
        // the wheel's effective vertical mass (SetBump)
        private float _damper, _rebound;
        public const float ReboundTimes = Gains.ReboundTimes, DampDt = Gains.DampDt, BumpRebound = 0.3f, BumpReboundSpeed = 0.1f;
        private float _stick, _stickDamper, _stickAlong, _stickAlongDamper;
        // braked (parked): the same on the mass shared with the other wheels and the jockey wheel
        private float _parkStick, _parkStickDamper, _parkAlong, _parkAlongDamper;
        public float LateralMass, AlongMass;
        // The bump stop's stiffness and damper, from the wheel's effective mass (SetBump, at hitching)
        public float EffectiveMass, BumpStiffness, BumpDamper, BumpOmegaDtActual;

        public Transform Visual;
        public bool Grounded, Sliding, AtBumpStop;
        public int GroundId;                    // the ground collider's instance id
        public float Extension, HitDistance, Force, LateralSlip, Offset;
        // The drawn wheel's turn, advanced every drawn frame from the trailer's ground speed at the wheel (Rig.Visuals)
        public float Spin, SpinSpeed, AirTime;
        public N3 Contact;
        private N3 _normal, _anchor;
        private bool _anchored;
        private int _missed;
        // Steps of missed rays the stick point outlives (a bump, a rut): past them it is dropped
        private const int KeepAnchor = 3;

        // Grip: the surface under the wheel (refreshed when it changes and four times a second) times the car's tyre
        public string Surface = "?";
        public float Grip = 1f, PeakMu, SlideMu;
        private int _surfaceId = int.MinValue;
        private float _surfaceAge;

        public Wheel(string name, N3 hubAtRest, float radius, float width, float travel, float load, float gravity)
        {
            Name = name;
            Radius = radius;
            Width = width;
            Load = load;
            SpringOmega = Gains.SpringOmega(load);
            Travel = Gains.Travel(travel, gravity, load);
            BumpFrom = Gains.BumpFrom(load);
            AntiRollRate = Gains.AntiRoll(load);
            StaticCompression = gravity / (SpringOmega * SpringOmega);
            Mount = hubAtRest + new N3(0f, Travel - StaticCompression, 0f);
            Extension = Travel - StaticCompression;
            _shoulder = radius * 0.5f;
            _shoulderRadius = (float)Math.Sqrt(radius * radius - _shoulder * _shoulder);
            _spring = load * SpringOmega * SpringOmega;
            _damper = DampingK * load * SpringOmega;
            _rebound = ReboundTimes * _damper;
            _maxForce = MaxTimes * load * gravity;
            _weight = load * gravity;
            // until SetStick: the load's, as before
            _stick = _stickAlong = _parkStick = _parkAlong = load * StickOmega * StickOmega;
            _stickDamper = _stickAlongDamper = _parkStickDamper = _parkAlongDamper = 2f * StickZeta * load * StickOmega;
        }

        // The stick spring and damper on a mass, kept steady in the explicit step: ω = min(3 Hz, 0.5 / dt), ζ = min(1,
        // 0.5 / (2 ω dt)), so k·dt²/m ≤ 0.25 and c·dt/m ≤ 0.5
        public static (float k, float c, float omega, float zeta) StickGains(float mass, float dt) => Gains.Stick(mass, dt);

        public void SetStick(float lateralMass, float alongMass, float dt)
        {
            LateralMass = lateralMass;
            AlongMass = alongMass;
            (_stick, _stickDamper, _, _) = StickGains(lateralMass, dt);
            (_stickAlong, _stickAlongDamper, _, _) = StickGains(alongMass, dt);
        }

        public void SetParkedStick(float lateralMass, float alongMass, float dt)
        {
            (_parkStick, _parkStickDamper, _, _) = StickGains(lateralMass, dt);
            (_parkAlong, _parkAlongDamper, _, _) = StickGains(alongMass, dt);
        }

        // The contact at rest, in the trailer's space
        public N3 RestContact => Mount - new N3(0f, Travel - StaticCompression + Radius, 0f);

        public float Compression => Travel - Extension;
        // Above its static height, the wheel as drawn never goes past the bump stop
        public N3 Hub => Mount - new N3(0f, Math.Max(Extension, Travel - StaticCompression - BumpRise), 0f);

        // The bump stop from the wheel's effective mass (the smallest vertical mass the trailer offers at this wheel, the
        // body free) and the physics step: k = (0.9 / dt)² × m, so ω·dt = 0.9 with the spring counted
        public void SetBump(float effectiveMass, float dt)
        {
            EffectiveMass = effectiveMass;
            (BumpStiffness, BumpDamper, BumpOmegaDtActual) = Gains.Bump(effectiveMass, _spring, dt);
            // the shock within the step's stability on that mass: rebound twice compression, rebound at most c·dt/m 0.5
            (_damper, _rebound) = Gains.Shock(Load, SpringOmega, effectiveMass, dt);
        }

        public string Shock(float dt) => $"compression {_damper:0} N·s/m, rebound {_rebound:0} N·s/m (c·dt/m {_damper * dt / Math.Max(1f, EffectiveMass):0.00} / {_rebound * dt / Math.Max(1f, EffectiveMass):0.00} on {EffectiveMass:0} kg)";

        // The bump stop's force: from the compression predicted one step ahead (now + dt × the closing speed), linear
        // from 0.04 m above static, damped while closing only, and no more in a step than stops the wheel's mass and
        // carries its weight
        private float BumpStop(float compression, float closing, float dt)
        {
            float predicted = compression + dt * Math.Max(0f, closing) - StaticCompression;
            AtBumpStop = predicted > BumpFrom;
            if (!AtBumpStop || BumpStiffness <= 0f)
                return 0f;
            // spec 20: it absorbs – damped closing, and on rebound its spring's push fades from all of it to 0.3 over a
            // rebound speed of 0–0.1 m/s (no stored kick; a wheel resting on the stop keeps its full support)
            float spring = BumpStiffness * (predicted - BumpFrom);
            float share = 1f - (1f - BumpRebound) * Math.Clamp(-closing / BumpReboundSpeed, 0f, 1f);
            float force = share * spring + BumpDamper * Math.Max(0f, closing);
            float limit = EffectiveMass * Math.Max(0f, closing) / Math.Max(dt, 1e-3f) + _weight;
            return Math.Min(force, limit);
        }

        // The ground under the wheel now, from its mount in the world: the shortest acceptable hit of the three rays.
        // `reach` lets the rays look further than the travel (at hitching, on a slope); the wheel then hangs at full travel.
        public bool Find(Rig rig, N3 mount, N3 up, N3 forward, float reach = 0f)
        {
            Grounded = false;
            Extension = Travel + reach;
            var origin = mount + up * Padding;
            Ray(rig, origin, Radius, up, reach);
            Ray(rig, origin + forward * _shoulder, _shoulderRadius, up, reach);
            Ray(rig, origin - forward * _shoulder, _shoulderRadius, up, reach);
            if (Extension < 0f)
                Extension = 0f;
            if (Extension > Travel)
                Extension = Travel;
            return Grounded;
        }

        private void Ray(Rig rig, N3 origin, float tread, N3 up, float reach)
        {
            int count = rig.Scene.Raycast(Rig.U(origin), Rig.U(-up), rig.Hits, Padding + Travel + reach + tread, rig.GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && i < rig.Hits.Length; i++)
            {
                var hit = rig.Hits[i];
                float candidate = hit.m_Distance - Padding - tread;
                if (candidate >= Extension || hit.m_Normal.y < MinNormalUp)
                    continue;
                if (!rig.IsGround(hit))
                    continue;
                Grounded = true;
                GroundId = hit.m_Collider;
                HitDistance = hit.m_Distance;
                Contact = new N3(hit.m_Point.x, hit.m_Point.y, hit.m_Point.z);
                Extension = candidate;
                _normal = new N3(hit.m_Normal.x, hit.m_Normal.y, hit.m_Normal.z);
            }
        }

        // A drawn copy's wheel on the ground under it (spec 52): where it stands from the copy's drawn pose, no forces. Over
        // a hole it hangs; where this game has no ground at all it stays at rest.
        public void Ride(Rig rig, N3 position, System.Numerics.Quaternion rotation, bool known)
        {
            if (!Find(rig, position + N3.Transform(Mount, rotation), N3.Transform(Rig.Up, rotation), N3.Transform(Rig.Forward, rotation)) && !known)
                Extension = Travel - StaticCompression;
        }

        // The surface's grip under the wheel and the friction it gives with the car's tyre
        public void Refresh(Rig rig)
        {
            if (!Grounded)
                return;
            rig.Surface(this);
            _surfaceId = GroundId;
            _surfaceAge = 0f;
            PeakMu = rig.TirePeak * Grip;
            SlideMu = rig.TireSlide * Grip;
        }

        // One physics step: the ground, then the spring, damper, stick-slip grip and rolling forces at the contact. Braked
        // (a parked trailer's handbrake, spec 13): the stick point holds along the wheel as well as across it.
        public void Step(Rig rig, N3 position, System.Numerics.Quaternion rotation, N3 up, N3 forward, float dt, bool braked = false, bool loadOnly = false)
        {
            Force = 0f;
            PlaneForce = 0f;
            LateralSlip = 0f;
            var mount = position + N3.Transform(Mount, rotation);
            if (!Find(rig, mount, up, forward))
            {
                AtBumpStop = false;
                if (++_missed >= KeepAnchor)
                {
                    _anchored = false;
                    Sliding = false;
                    Offset = 0f;
                }
                return;
            }
            _missed = 0;
            _surfaceAge += dt;
            if (GroundId != _surfaceId || _surfaceAge >= SurfaceEvery)
                Refresh(rig);
            var hub = mount - up * Extension;
            var v = rig.Body.GetPointVelocity(Rig.U(hub));
            var velocity = new N3(v.x, v.y, v.z);
            var normal = _normal;
            // closing: the hub moving into the ground along its normal (the suspension compressing)
            float closing = -N3.Dot(velocity, normal);
            float bump = BumpStop(Compression, closing, dt);
            // spec 33: the anti-roll link's push (Rig.AntiRoll, from the axle's two compressions a step ago)
            float normalForce = Math.Clamp(_spring * Compression + (closing >= 0f ? _damper : _rebound) * closing + bump + AntiRollForce, 0f, _maxForce);
            var tangent = forward - normal * N3.Dot(forward, normal);
            if (tangent.LengthSquared() < 1e-6f)
                return;
            tangent = N3.Normalize(tangent);
            var lateral = N3.Cross(normal, tangent);
            float forwardSpeed = N3.Dot(velocity, tangent);
            // The tyre's sideways speed where it meets the ground, not at the hub
            var c = rig.Body.GetPointVelocity(Rig.U(Contact));
            LateralSlip = N3.Dot(new N3(c.x, c.y, c.z), lateral);
            // spec 43: the joint handbrake holds it in the ground's plane; the wheel gives only its load
            if (loadOnly)
            {
                _anchored = false;
                Sliding = false;
                Offset = Along = 0f;
                rig.Body.AddForceAtPosition(Rig.U(normal * normalForce), Rig.U(Contact), ForceMode.Force);
                Force = normal.Y * normalForce;
                return;
            }
            if (braked)
            {
                Braked(rig, normal, lateral, new N3(c.x, c.y, c.z), normalForce);
                return;
            }
            Along = 0f;

            // The stick point: only its sideways offset counts (the wheel rolls on); a sideways jump drops it
            if (!_anchored)
            {
                _anchor = Contact;
                _anchored = true;
                Sliding = false;
            }
            var away = Contact - _anchor;
            _anchor += tangent * N3.Dot(away, tangent) + normal * N3.Dot(away, normal);
            Offset = N3.Dot(Contact - _anchor, lateral);
            if (Math.Abs(Offset) > Rebase)
            {
                _anchor = Contact;
                Offset = 0f;
                Sliding = false;
            }
            float spring = -_stick * Offset;
            float sideways = spring - _stickDamper * LateralSlip;
            float peak = PeakMu * normalForce, slide = SlideMu * normalForce;
            // Sticking again: slow enough, and the spring alone within the grip
            if (Sliding && Math.Abs(LateralSlip) < rig.AdherentSpeed && Math.Abs(spring) <= peak)
                Sliding = false;
            if (Sliding || Math.Abs(sideways) > peak)
            {
                Sliding = true;
                float push = Math.Abs(LateralSlip) > 1e-3f ? -Math.Sign(LateralSlip) : -Math.Sign(Offset);
                sideways = push * slide;
                // The stick point dragged along, so the spring alone would give the sliding force
                Offset = -sideways / _stick;
                _anchor = Contact - lateral * Offset;
            }
            float rolling = -Math.Clamp(forwardSpeed / 0.5f, -1f, 1f) * RollingResistance * normalForce;
            // The overrun brake (spec 17): the force asked of this wheel against its rolling, scaled by its speed up to 0.6 m/s
            // (it never locks), at most what its grip leaves beside the sideways force (the friction circle)
            AlongSpeed = forwardSpeed;
            Braking = 0f;
            if (BrakeAsk > 0f)
            {
                // fading out toward standstill (full from 0.6 m/s): it never locks the wheel
                float room = (float)Math.Sqrt(Math.Max(0f, peak * peak - sideways * sideways));
                Braking = Math.Min(BrakeAsk * Math.Min(1f, Math.Abs(forwardSpeed) / BrakeFullSpeed), room);
                rolling -= Math.Sign(forwardSpeed) * Braking;
            }
            var force = normal * normalForce + lateral * sideways + tangent * rolling;
            rig.Body.AddForceAtPosition(Rig.U(force), Rig.U(Contact), ForceMode.Force);
            Force = force.Y;
        }

        // The stick point's offset along the wheel (braked only)
        public float Along;
        // 0.0.42 (spec 42): the handbrake's grip in the ground's plane this step (N), for the settling line
        public float PlaneForce;

        // The overrun brake (spec 17): what the rig asks of this wheel this step (N), what it gave, its rolling speed
        public const float BrakeFullSpeed = 0.6f;
        public float BrakeAsk, Braking, AlongSpeed;

        // The handbrake: the stick point held in the ground's plane both ways – a spring and damper toward it up to the
        // peak grip, past it sliding at the limit grip against the contact's motion with the point dragged along, sticking
        // again under the tyre's adherent speed; no rolling
        private void Braked(Rig rig, N3 normal, N3 lateral, N3 contactVelocity, float normalForce)
        {
            if (!_anchored)
            {
                _anchor = Contact;
                _anchored = true;
                Sliding = false;
            }
            var away = Contact - _anchor;
            _anchor += normal * N3.Dot(away, normal);
            var d = Contact - _anchor;
            if (d.Length() > Rebase)
            {
                _anchor = Contact;
                d = N3.Zero;
                Sliding = false;
            }
            var v = contactVelocity - normal * N3.Dot(contactVelocity, normal);
            // across and along the wheel, each with its own spring and damper (their effective masses differ)
            var along = N3.Cross(lateral, normal);
            float dl = N3.Dot(d, lateral), da = N3.Dot(d, along);
            var spring = lateral * (-_parkStick * dl) + along * (-_parkAlong * da);
            var grip = spring - lateral * (_parkStickDamper * N3.Dot(v, lateral)) - along * (_parkAlongDamper * N3.Dot(v, along));
            float peak = PeakMu * normalForce, slide = SlideMu * normalForce;
            if (Sliding && v.Length() < rig.AdherentSpeed && spring.Length() <= peak)
                Sliding = false;
            if (Sliding || grip.Length() > peak)
            {
                Sliding = true;
                var against = v.Length() > 1e-3f ? -N3.Normalize(v) : spring.Length() > 1e-6f ? N3.Normalize(spring) : N3.Zero;
                grip = against * slide;
                dl = -N3.Dot(grip, lateral) / _parkStick;
                da = -N3.Dot(grip, along) / _parkAlong;
                d = lateral * dl + along * da;
                _anchor = Contact - d;
            }
            Offset = dl;
            Along = da;
            PlaneForce = grip.Length();
            var force = normal * normalForce + grip;
            rig.Body.AddForceAtPosition(Rig.U(force), Rig.U(Contact), ForceMode.Force);
            Force = force.Y;
        }
    }
}
