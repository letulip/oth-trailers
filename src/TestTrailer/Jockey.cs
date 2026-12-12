using System;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace TestTrailer
{
    // A parked trailer's jockey wheel (spec 13): a small caster (radius 0.12 m) clamped beside the drawbar's front, a ray
    // down from its clamp and a spring holding the coupling at the height it had on the ball – preloaded with the
    // trailer's tow-ball load, so parking does not drop the front, stiff enough that it sags 2 cm more under that load
    // again, critically damped on the effective mass at the coupling. In the ground's plane a stick point both ways (spec
    // 15: 0.0.11's caster had no friction, and on a side slope the nose slid downhill round the braked axle) – a spring
    // and damper toward it on the effective mass there, kept steady in the step (Wheel.StickGains), up to 0.7 of its
    // load, past it sliding at 0.55 and dragging the point along, sticking again under the tyre's adherent speed.
    internal sealed class Jockey
    {
        public const float Radius = 0.12f, Width = 0.06f, Sag = 0.02f, HubRadius = 0.075f;
        // Its clamp in the trailer's space: beside the coupling head's rear end
        public static readonly N3 Mount = Gains.JockeyMount;
        private const float Above = 0.3f, Below = 0.6f;

        public const float PeakMu = 0.7f, SlideMu = 0.55f;
        private readonly float _load, _k, _c, _max;
        private float _stick, _stickDamper;
        // 0.0.26: on a rope it rolls – no stick point in the ground's plane
        public bool Rolling;
        private N3 _anchor;
        private bool _anchored;
        public bool Armed, Grounded, Sliding;
        public float StickMass, Offset, PlaneForce;
        public float Rest, Distance, Force;
        public int GroundId;
        public N3 Contact;
        private N3 _normal;

        public Jockey(float load, float effectiveMass)
        {
            _load = Math.Max(10f, load);
            _k = _load / Sag;
            _c = 2f * (float)Math.Sqrt(_k * Math.Max(10f, effectiveMass));
            _max = 4f * _load;
        }

        // The stick point's gains on the effective mass in the ground's plane at the jockey wheel, for the physics step
        public void SetStick(float mass, float dt)
        {
            StickMass = mass;
            (_stick, _stickDamper, _, _) = Wheel.StickGains(mass, dt);
        }

        public string Describe() => $"preload {_load:0} N (the tow-ball load), {_k:0} N/m, damper {_c:0} N·s/m, at most {_max:0} N; " +
                                    $"in the ground's plane a stick point, {_stick:0} N/m and {_stickDamper:0} N·s/m on {StickMass:0} kg, grip {PeakMu} (sliding {SlideMu})";

        // The ground under the clamp now: its distance along the trailer's down
        public bool Find(Rig rig, N3 position, NQ rotation)
        {
            var up = N3.Transform(new N3(0f, 1f, 0f), rotation);
            var origin = position + N3.Transform(Mount, rotation) + up * Above;
            float reach = Above + (Armed ? Rest : 2f) + Below;
            int count = rig.Scene.Raycast(Rig.U(origin), Rig.U(-up), rig.Hits, reach, rig.GroundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count && i < rig.Hits.Length; i++)
            {
                var hit = rig.Hits[i];
                if (hit.m_Distance >= best || hit.m_Normal.y < 0.3f || !rig.IsGround(hit))
                    continue;
                best = hit.m_Distance;
                GroundId = hit.m_Collider;
                Contact = new N3(hit.m_Point.x, hit.m_Point.y, hit.m_Point.z);
                _normal = new N3(hit.m_Normal.x, hit.m_Normal.y, hit.m_Normal.z);
            }
            Grounded = best < float.MaxValue;
            if (Grounded)
                Distance = best - Above;
            return Grounded;
        }

        // The coupling's height as it stands now becomes the one held
        public bool Arm(Rig rig, N3 position, NQ rotation)
        {
            Armed = false;
            if (!Find(rig, position, rotation))
                return false;
            Rest = JockeyLogic.ArmRest(Distance);
            Armed = true;
            return true;
        }

        // Spec 34: the leg set to its stance (after a rope, a put-back, a push): the coupling at the ball's height over the
        // ground, the drawbar along it
        public bool Stance(Rig rig, N3 position, NQ rotation, float ground)
        {
            Armed = false;
            if (!Find(rig, position, rotation))
                return false;
            Rest = JockeyLogic.StanceRest(Mount.Y, ground);
            Armed = true;
            return true;
        }

        public void Step(Rig rig, N3 position, NQ rotation)
        {
            Force = 0f;
            PlaneForce = 0f;
            if (!Armed && !Arm(rig, position, rotation))
                return;
            if (!Find(rig, position, rotation))
            {
                _anchored = false;
                Sliding = false;
                return;
            }
            var clamp = position + N3.Transform(Mount, rotation);
            var v = rig.Body.GetPointVelocity(Rig.U(clamp));
            float closing = -N3.Dot(new N3(v.x, v.y, v.z), _normal);
            float force = Math.Clamp(_load + _k * (Rest - Distance) + _c * closing, 0f, _max);
            var grip = Grip(rig, force);
            PlaneForce = grip.Length();
            rig.Body.AddForceAtPosition(Rig.U(_normal * force + grip), Rig.U(Contact), ForceMode.Force);
            Force = force;
        }

        // The stick point in the ground's plane, both ways
        private N3 Grip(Rig rig, float normalForce)
        {
            if (_stick <= 0f || Rolling)
            {
                _anchored = false;
                Sliding = false;
                Offset = 0f;
                return N3.Zero;
            }
            if (!_anchored)
            {
                _anchor = Contact;
                _anchored = true;
                Sliding = false;
            }
            var away = Contact - _anchor;
            _anchor += _normal * N3.Dot(away, _normal);
            var d = Contact - _anchor;
            if (d.Length() > 0.5f)
            {
                _anchor = Contact;
                d = N3.Zero;
                Sliding = false;
            }
            var c = rig.Body.GetPointVelocity(Rig.U(Contact));
            var v = new N3(c.x, c.y, c.z);
            v -= _normal * N3.Dot(v, _normal);
            var spring = -_stick * d;
            var grip = spring - _stickDamper * v;
            float peak = PeakMu * normalForce, slide = SlideMu * normalForce;
            if (Sliding && v.Length() < rig.AdherentSpeed && spring.Length() <= peak)
                Sliding = false;
            if (Sliding || grip.Length() > peak)
            {
                Sliding = true;
                var against = v.Length() > 1e-3f ? -N3.Normalize(v) : spring.Length() > 1e-6f ? N3.Normalize(spring) : N3.Zero;
                grip = against * slide;
                d = -grip / _stick;
                _anchor = Contact - d;
            }
            Offset = d.Length();
            return grip;
        }

        // Where its wheel's hub is drawn, in the trailer's space: under the clamp, on the ground when it has one
        public N3 Hub => Mount - new N3(0f, Math.Max(0.1f, (Grounded ? Distance : Armed ? Rest : 0.5f) - Radius), 0f);
    }
}
