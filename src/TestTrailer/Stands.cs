using System;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace TestTrailer
{
    // One rear corner stand of the author's model (spec 15, OTHM v4's Model.Stands): a square post sliding down through a
    // collar on the rear bar and a foot plate under it (its top at the post's bottom), in the model's space (floor y 0,
    // front z 0; the model sits at (0, FloorY, Front) in the trailer's). Hitched it is drawn as baked (raised). Parked,
    // once the trailer has stood still a second (or sleeps), the post slides down at 0.25 m/s until the foot meets the
    // ground under it (a ray as the wheels take the ground), at most the post's length less 5 cm; hitched again it goes up
    // in 0.4 s. Down, it is a corner steady: a compression-only spring along the ground's normal with no preload (it only
    // resists the rear dipping or rolling) and a stick point in the ground's plane (0.7 of its normal force, sliding 0.55),
    // its gains shared with the braked wheels and the jockey wheel on the effective mass there (Rig.Sticks). A foot that
    // finds no ground within its reach stays where it stopped and carries nothing.
    internal sealed class CornerStand
    {
        public const float Lowering = 0.25f, RaiseSeconds = 0.4f, Short = 0.05f, PeakMu = 0.7f, SlideMu = 0.55f, Reach = 1.0f, InnerShare = 0.75f;
        private const float Above = 0.2f;

        public readonly TrailerModel.Stand Baked;
        public readonly string Name;
        private readonly N3 _model;      // the model's origin in the trailer's space
        public readonly float MaxSlide, PostTravel;
        public Transform Inner;
        public float Slide, RaiseFrom;
        public bool Down, NoGround;
        public Transform Post, Foot;
        // physics
        private float _k, _c, _stick, _stickDamper, _maxForce;
        private N3 _anchor;
        private bool _anchored;
        public float Force, Largest;
        public bool Sliding;
        // 0.0.42 (spec 42): its grip in the ground's plane and its stick point's offset this step, for the settling line
        public float PlaneForce, Held;

        public CornerStand(TrailerModel.Stand baked, N3 model, float maxForce)
        {
            Baked = baked;
            _model = model;
            Name = baked.PostX < 0f ? "left" : "right";
            // telescopic (spec 16): the post slides down through its collar to its length less 5 cm, then an inner tube out of
            // it – 1.0 m below the baked foot in all (0.0.12's 0.60 m did not reach flat ground)
            PostTravel = Math.Max(0f, baked.PostTop - baked.PostBottom - Short);
            MaxSlide = Math.Max(Reach, PostTravel);
            _maxForce = maxForce;
        }

        public float MaxForce => _maxForce;

        // The foot's bottom middle in the trailer's space, the post slid down by `slide`
        public N3 FootBottom(float slide) => _model + new N3(Baked.FootX, Baked.PostBottom - Baked.FootThick - slide, Baked.FootZ);

        // The post goes down first, as far as its own length allows; the inner tube takes the rest
        public float PostSlide(float slide) => Math.Min(slide, PostTravel);
        public float InnerOut(float slide) => Math.Max(0f, slide - PostTravel);

        public N3 PostCentre(float slide) => _model + new N3(Baked.PostX, (Baked.PostBottom + Baked.PostTop) / 2f - PostSlide(slide), Baked.PostZ);

        public void SetGains(float verticalMass, float planeMass, float dt)
        {
            (_k, _c, _, _) = Wheel.StickGains(verticalMass, dt);
            (_stick, _stickDamper, _, _) = Wheel.StickGains(planeMass, dt);
        }

        public string Gains => $"{_k:0} N/m and {_c:0} N·s/m along the ground's normal (compression only, no preload), stick {_stick:0} N/m, at most {_maxForce:0} N";

        // The ground under the foot: its distance below the foot's bottom (negative: the foot is in it), or false
        private bool Ground(Rig rig, N3 position, NQ rotation, float reach, out float below, out N3 point, out N3 normal)
        {
            below = 0f;
            point = normal = default;
            var up = N3.Transform(new N3(0f, 1f, 0f), rotation);
            var foot = position + N3.Transform(FootBottom(Slide), rotation);
            var origin = foot + up * Above;
            int count = rig.Scene.Raycast(Rig.U(origin), Rig.U(-up), rig.Hits, Above + reach, rig.GroundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count && i < rig.Hits.Length; i++)
            {
                var hit = rig.Hits[i];
                if (hit.m_Distance >= best || hit.m_Normal.y < 0.45f || !rig.IsGround(hit))
                    continue;
                best = hit.m_Distance;
                point = new N3(hit.m_Point.x, hit.m_Point.y, hit.m_Point.z);
                normal = new N3(hit.m_Normal.x, hit.m_Normal.y, hit.m_Normal.z);
            }
            if (best == float.MaxValue)
                return false;
            below = best - Above;
            return true;
        }

        // One drawn frame while it stands: slide down until the foot meets the ground; true when it stopped this frame
        public bool Lower(Rig rig, N3 position, NQ rotation, float frame)
        {
            if (Down || NoGround)
                return false;
            float step = Lowering * frame;
            float left = MaxSlide - Slide;
            if (Ground(rig, position, rotation, left + 0.05f, out float below, out _, out _) && below <= step)
            {
                // a foot already in the ground comes up to its surface: down with no preload
                Slide = Math.Clamp(Slide + below, 0f, MaxSlide);
                Down = true;
                return true;
            }
            Slide = Math.Min(MaxSlide, Slide + step);
            if (Slide >= MaxSlide - 1e-4f)
            {
                NoGround = true;
                return true;
            }
            return false;
        }

        // No ground in reach: back up to the baked height (as fast as it goes up hitched)
        public void Retract(float frame)
        {
            if (Slide <= 0f)
                return;
            Slide = Math.Max(0f, Slide - Math.Max(MaxSlide, 0.05f) / RaiseSeconds * frame);
        }

        // Whether ground is now in reach of the foot from where it is (a foot that found none looks again)
        public bool Reaches(Rig rig, N3 position, NQ rotation) =>
            Ground(rig, position, rotation, MaxSlide - Slide + 0.05f, out float below, out _, out _) && below <= MaxSlide - Slide;

        // The trailer moved while it stood on its feet: they go down again, from where they are, once it is still
        public void Lift()
        {
            Down = false;
            _anchored = false;
            Force = 0f;
        }

        // Hitched: up again, the whole way in 0.4 s; true when up
        public bool Raise(float frame)
        {
            Down = NoGround = false;
            _anchored = false;
            Force = 0f;
            if (Slide <= 0f)
                return true;
            if (RaiseFrom <= 0f)
                RaiseFrom = Slide;
            Slide = Math.Max(0f, Slide - RaiseFrom / RaiseSeconds * frame);
            if (Slide > 0f)
                return false;
            RaiseFrom = 0f;
            return true;
        }

        // The physics step (parked, awake): the corner steady's forces
        public void Step(Rig rig, N3 position, NQ rotation)
        {
            Force = 0f;
            PlaneForce = Held = 0f;
            Sliding = false;
            if (!Down || _k <= 0f)
                return;
            if (!Ground(rig, position, rotation, 0.3f, out float below, out var point, out var normal))
            {
                _anchored = false;
                return;
            }
            float pen = -below;
            if (pen <= 0f)
            {
                _anchored = false;
                return;
            }
            var foot = position + N3.Transform(FootBottom(Slide), rotation);
            var v = rig.Body.GetPointVelocity(Rig.U(foot));
            var velocity = new N3(v.x, v.y, v.z);
            float closing = -N3.Dot(velocity, normal);
            float force = Math.Clamp(_k * pen + _c * closing, 0f, _maxForce);
            if (force <= 0f)
                return;
            // the stick point in the ground's plane
            if (!_anchored)
            {
                _anchor = point;
                _anchored = true;
            }
            var away = point - _anchor;
            _anchor += normal * N3.Dot(away, normal);
            var d = point - _anchor;
            if (d.Length() > 0.3f)
            {
                _anchor = point;
                d = N3.Zero;
            }
            var plane = velocity - normal * N3.Dot(velocity, normal);
            var spring = -_stick * d;
            var grip = spring - _stickDamper * plane;
            float peak = PeakMu * force, slide = SlideMu * force;
            if (grip.Length() > peak)
            {
                Sliding = true;
                var against = plane.Length() > 1e-3f ? -N3.Normalize(plane) : spring.Length() > 1e-6f ? N3.Normalize(spring) : N3.Zero;
                grip = against * slide;
                d = -grip / Math.Max(1f, _stick);
                _anchor = point - d;
            }
            rig.Body.AddForceAtPosition(Rig.U(normal * force + grip), Rig.U(foot), ForceMode.Force);
            Force = force;
            PlaneForce = grip.Length();
            Held = d.Length();
            Largest = Math.Max(Largest, force);
        }

        // Drawn where the slide puts it: the post, the inner tube between the post's bottom and the foot, the foot
        public void Draw()
        {
            if (Post != null)
                Post.localPosition = Rig.U(PostCentre(Slide));
            if (Inner != null)
            {
                float out_ = InnerOut(Slide);
                bool shown = out_ > 0.002f;
                if (Inner.gameObject.activeSelf != shown)
                    Inner.gameObject.SetActive(shown);
                if (shown)
                {
                    float bottom = Baked.PostBottom - PostSlide(Slide);
                    Inner.localPosition = Rig.U(_model + new N3(Baked.PostX, bottom - out_ / 2f, Baked.PostZ));
                    // the unit box is in the car's units (spec 19): ×100
                    Inner.localScale = new Vector3(2f * Baked.PostHalf * InnerShare, out_ + 0.02f, 2f * Baked.PostHalf * InnerShare) * Look.CarScale;
                }
            }
            if (Foot != null)
                Foot.localPosition = Rig.U(FootBottom(Slide) + new N3(0f, Baked.FootThick / 2f, 0f));
        }
    }
}
