using System;
using System.Collections.Generic;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // The springs and dampers the explicit physics step must keep steady (specs 15 and 20), Unity-free so the tests check
    // them for every size (tests/TestTrailer.Tests): the stick points' gains, the parked system's shared division, the
    // bump stop and the shocks, all on the effective mass the body offers at a contact.
    internal static class Gains
    {
        // The stick point's spring: 3 Hz at most and ζ 1 at most, within ω·dt ≤ 0.5 and c·dt/m ≤ 0.5 (Wheel)
        public const float StickOmega = 2f * (float)Math.PI * 3f, StickZeta = 1f, StickOmegaDt = 0.5f, StickDampDt = 0.5f;

        // The stick spring and damper on a mass, kept steady in the explicit step: ω = min(3 Hz, 0.5 / dt), ζ = min(1,
        // 0.5 / (2 ω dt)), so k·dt²/m ≤ 0.25 and c·dt/m ≤ 0.5
        public static (float k, float c, float omega, float zeta) Stick(float mass, float dt)
        {
            float omega = Math.Min(StickOmega, StickOmegaDt / Math.Max(1e-3f, dt));
            float zeta = Math.Min(StickZeta, StickDampDt / (2f * omega * Math.Max(1e-3f, dt)));
            return (mass * omega * omega, 2f * zeta * omega * mass, omega, zeta);
        }

        // 1 / (1/M + Σ (r × n)ᵢ² / Iᵢ) for the contact r round the centre of mass, the inertia's principal axes being the
        // trailer's (Rig.Sticks)
        public static float Effective(float mass, N3 com, N3 inertia, N3 at, N3 n)
        {
            var c = N3.Cross(at - com, n);
            return 1f / (1f / mass + c.X * c.X / Math.Max(1f, inertia.X) + c.Y * c.Y / Math.Max(1f, inertia.Y) + c.Z * c.Z / Math.Max(1f, inertia.Z));
        }

        // The vertical effective mass at a wheel's mount, as Rig.Bumps takes it (pitch round x, roll round z)
        public static float Vertical(float mass, N3 com, N3 inertia, N3 mount)
        {
            var r = mount - com;
            return 1f / (1f / mass + r.Z * r.Z / Math.Max(1f, inertia.X) + r.X * r.X / Math.Max(1f, inertia.Z));
        }

        // The boxes' inertia round the centre of mass (Trailer Lab's BoxInertia), as the mass is split (spec 10): the
        // chassis with its axles and wheels (20 %) at the rails' middle, the shell (15 %) as the body's box, the load (65 %)
        // packed on the floor (Rig.Inertia)
        public static N3 Inertia(Layout l, N3 com)
        {
            var preset = l.Preset;
            var chassis = new N3(2f * l.WheelX + l.Wheels.Width, 0.4f, preset.Length);
            var load = new N3(preset.Width, l.LoadHeight, preset.Length - 2f * Math.Abs(l.LoadZ));
            return BoxInertia(Layout.ChassisShare * preset.Mass, chassis, new N3(0f, l.LineY, l.BodyCentre.Z) - com)
                   + BoxInertia(Layout.ShellShare * preset.Mass, l.BodySize, l.BodyCentre - com)
                   + BoxInertia(Layout.LoadShare * preset.Mass, load, new N3(0f, l.FloorY + l.LoadHeight / 2f, l.BodyCentre.Z + l.LoadZ) - com);
        }

        private static N3 BoxInertia(float mass, N3 size, N3 offset)
        {
            var m = size * size / 12f + offset * offset;
            return mass * new N3(m.Y + m.Z, m.X + m.Z, m.X + m.Y);
        }

        // Parked, every in-plane stick point holds the one body at once: each contact's effective mass ÷ D, D the count of
        // all those in-plane directions, then ÷ more if the sum over them on the smallest of those masses would still pass
        // ω·dt 0.5 or c·dt/m 0.5 (the whole parked system's worst case)
        public readonly struct Share
        {
            public readonly float Directions, Smallest, Total, SystemOmegaDt, SystemDamp, Scale, Divisor;

            public Share(float directions, float smallest, float total, float systemOmegaDt, float systemDamp, float scale, float divisor)
            {
                Directions = directions;
                Smallest = smallest;
                Total = total;
                SystemOmegaDt = systemOmegaDt;
                SystemDamp = systemDamp;
                Scale = scale;
                Divisor = divisor;
            }

            // The whole system's worst ω·dt and c·dt/m once divided
            public float WorstOmegaDt => (float)Math.Sqrt(1f / Scale) * SystemOmegaDt;
            public float WorstDamp => SystemDamp / Scale;
        }

        public static Share Parked(IReadOnlyList<float> masses, float dt)
        {
            float directions = masses.Count, smallest = float.MaxValue, total = 0f;
            foreach (var m in masses)
            {
                smallest = Math.Min(smallest, m);
                total += m;
            }
            var (_, _, omegaP, zetaP) = Stick(1f, dt);
            // the sum of k = (m / D) ω² and c = 2 ζ ω m / D over all directions, on the smallest mass
            float systemOmegaDt = (float)Math.Sqrt(total / directions / smallest) * omegaP * dt;
            float systemDamp = 2f * zetaP * omegaP * dt * total / directions / smallest;
            float scale = Math.Max(1f, Math.Max(systemDamp / StickDampDt, (systemOmegaDt / StickOmegaDt) * (systemOmegaDt / StickOmegaDt)));
            return new Share(directions, smallest, total, systemOmegaDt, systemDamp, scale, directions * scale);
        }

        // The jockey wheel's clamp on the drawbar, in the trailer's space (Jockey.Mount)
        public static readonly N3 JockeyMount = new(0.12f, 0f, -0.2f);
        private static readonly N3 Up = new(0f, 1f, 0f), Forward = new(0f, 0f, 1f), Right = new(1f, 0f, 0f);

        // What every stick point gets (Rig.Sticks): hitched, each wheel's effective mass across and along ÷ that way's
        // divisor – the wheels, more when their sum on the smallest would pass ω·dt 0.5 or c·dt/m 0.5 (0.0.20: L's tandem
        // wheels differ, their sum reached c·dt/m 0.54) – the whole-system scale as parked; parked, each contact's ÷ the
        // parked system's divisor (Parked), the stands' vertical ÷ (wheels + jockey + stands)
        public sealed class Sharing
        {
            public float[] Across, Along, ParkedAcross, ParkedAlong, StandVertical, StandPlane;
            public float Jockey, JockeyPlane;
            public int Vertical;
            public Share Parked, HitchedAcross, HitchedAlong;
        }

        public static Sharing Shared(float mass, N3 com, N3 inertia, IReadOnlyList<N3> wheels, N3 jockeyAt, IReadOnlyList<N3> feet, float dt)
        {
            float Mass(N3 at, N3 n) => Effective(mass, com, inertia, at, n);
            int count = wheels.Count;
            var s = new Sharing
            {
                Across = new float[count], Along = new float[count], ParkedAcross = new float[count], ParkedAlong = new float[count],
                StandVertical = new float[feet.Count], StandPlane = new float[feet.Count],
            };
            var masses = new List<float>();
            var acrossMasses = new List<float>();
            var alongMasses = new List<float>();
            for (int i = 0; i < count; i++)
            {
                float across = Mass(wheels[i], Right), along = Mass(wheels[i], Forward);
                acrossMasses.Add(across);
                alongMasses.Add(along);
                masses.Add(across);
                masses.Add(along);
            }
            if (count > 0)
            {
                s.HitchedAcross = Parked(acrossMasses, dt);
                s.HitchedAlong = Parked(alongMasses, dt);
                for (int i = 0; i < count; i++)
                {
                    s.Across[i] = acrossMasses[i] / s.HitchedAcross.Divisor;
                    s.Along[i] = alongMasses[i] / s.HitchedAlong.Divisor;
                }
            }
            s.JockeyPlane = Math.Min(Mass(jockeyAt, Right), Mass(jockeyAt, Forward));
            masses.Add(s.JockeyPlane);
            masses.Add(s.JockeyPlane);
            foreach (var foot in feet)
            {
                float plane = Math.Min(Mass(foot, Right), Mass(foot, Forward));
                masses.Add(plane);
                masses.Add(plane);
            }
            s.Parked = Parked(masses, dt);
            float divisor = s.Parked.Divisor;
            for (int i = 0; i < count; i++)
            {
                s.ParkedAcross[i] = Mass(wheels[i], Right) / divisor;
                s.ParkedAlong[i] = Mass(wheels[i], Forward) / divisor;
            }
            s.Jockey = s.JockeyPlane / divisor;
            s.Vertical = count + 1 + feet.Count;
            for (int i = 0; i < feet.Count; i++)
            {
                s.StandVertical[i] = Mass(feet[i], Up) / s.Vertical;
                s.StandPlane[i] = Math.Min(Mass(feet[i], Right), Mass(feet[i], Forward)) / divisor;
            }
            return s;
        }

        // The wheel's spring (spec 10): 1.2 Hz with its rate scaled to the load. Spec 25: a light wheel rides softer – 1.0 Hz
        // at 180 kg a wheel and under, 1.2 Hz at 300 kg and over, linear between (S 178 kg: 1.0 Hz; M 356 and L 312: 1.2 as
        // before) – and its bump stop's ramp starts later, +0.06 m over static against +0.04 (it still ends at +0.10, under
        // S's arches 0.11 m over the static tyre). Its travel grows by the extra sag, so the room above static stays.
        public const float SpringOmegaMin = 7.54f, DampingK = 1.5f;
        public const float LightLoad = 180f, HeavyLoad = 300f, LightHz = 1.0f, HeavyHz = 1.2f, LightBumpFrom = 0.06f, HeavyBumpFrom = 0.04f;

        // 0 for a heavy wheel, 1 for a light one
        public static float Lightness(float load) => Math.Clamp((HeavyLoad - load) / (HeavyLoad - LightLoad), 0f, 1f);

        public static float SpringOmega(float load) => SpringOmegaMin * (HeavyHz - (HeavyHz - LightHz) * Lightness(load)) / HeavyHz;

        // Spec 33: an anti-roll link across each axle of a light trailer – the wheel compressed more than its partner on the
        // axle is pushed up, the other let down, by the difference × this rate: the spring's rate × Lightness (S: as stiff
        // again in roll, its bounce as soft as before; M and L none). From the owner's run of 0.0.29: S turned over five
        // times at 20–36 km/h, rolled 57° with the car at 25°.
        public const float AntiRollTimes = 1f;

        public static float AntiRoll(float load) => AntiRollTimes * Lightness(load) * load * SpringOmega(load) * SpringOmega(load);

        public static float BumpFrom(float load) => HeavyBumpFrom + (LightBumpFrom - HeavyBumpFrom) * Lightness(load);

        // The travel for that spring: the set's own plus how much more it sags than the heavy wheel's spring
        public static float Travel(float travel, float gravity, float load)
        {
            float omega = SpringOmega(load);
            return travel + gravity / (omega * omega) - gravity / (SpringOmegaMin * SpringOmegaMin);
        }

        // The bump stop from the wheel's effective mass and the step: k = (0.9 / dt)² × m less the spring (at least the
        // spring), ζ 0.7; and ω·dt with the spring counted
        public const float BumpOmegaDt = 0.9f, BumpZeta = 0.7f;

        public static (float stiffness, float damper, float omegaDt) Bump(float effectiveMass, float spring, float dt)
        {
            float k = BumpOmegaDt * BumpOmegaDt * effectiveMass / (dt * dt) - spring;
            float stiffness = Math.Max(k, spring);
            float damper = 2f * BumpZeta * (float)Math.Sqrt(stiffness * effectiveMass);
            float omegaDt = (float)Math.Sqrt((stiffness + spring) / effectiveMass) * dt;
            return (stiffness, damper, omegaDt);
        }

        // The shock (spec 20) within the step's stability on that mass: rebound twice compression, rebound at most c·dt/m 0.5
        public const float ReboundTimes = 2f, DampDt = 0.5f;

        public static (float compression, float rebound) Shock(float load, float springOmega, float effectiveMass, float dt)
        {
            float limit = DampDt * effectiveMass / dt;
            float rebound = Math.Min(ReboundTimes * DampingK * load * springOmega, limit);
            float compression = Math.Min(DampingK * load * springOmega, rebound / ReboundTimes);
            return (compression, rebound);
        }
    }
}
