using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    // The explicit step's stability (Pure/Gains.cs, specs 15 and 20): every size, on every car case of LayoutTests, at the
    // game's 50 Hz and at 60 and 30 Hz – the stick points hitched and parked (with their shared divisions), the shocks
    // and the bump stop, each on the effective mass the body offers at its contact. The car's own mass does not enter
    // these gains; what a car changes is the hitch's height and the wheel's width.
    public class GainsTests
    {
        private const float Gravity = 9.81f, Eps = 1e-4f;
        private static readonly N3 Up = new(0f, 1f, 0f), Forward = new(0f, 0f, 1f), Right = new(1f, 0f, 0f);
        public static readonly float[] Steps = { 0.02f, 1f / 60f, 1f / 30f };

        public static IEnumerable<object[]> Cases()
        {
            foreach (var preset in Sizes.Presets)
                foreach (float hitch in LayoutTests.HitchHeights)
                    foreach (var (radius, width) in LayoutTests.CarWheels)
                        foreach (float dt in Steps)
                            yield return new object[] { preset.Name, hitch, radius, width, dt };
        }

        // The trailer as Rig.Build makes it: wheels (their mounts and rest contacts as Wheel's), the jockey wheel's clamp and
        // the model's stands' feet (CornerStand.FootBottom(0))
        private sealed class Body
        {
            public Layout L;
            public N3 Com, Inertia, JockeyAt;
            public float WheelLoad, SpringOmega, Spring;
            public List<N3> Mounts = new(), Contacts = new(), Feet = new();

            public Body(string size, float hitch, float radius, float width)
            {
                L = LayoutTests.Make(size, hitch, radius, width);
                var w = L.Wheels;
                Com = L.Com;
                Inertia = Gains.Inertia(L, Com);
                WheelLoad = L.Preset.Mass * (1f - L.TonguePercent / 100f) / (L.Axles.Length * 2);
                SpringOmega = Gains.SpringOmega(WheelLoad);
                Spring = WheelLoad * SpringOmega * SpringOmega;
                float compression = Gravity / (SpringOmega * SpringOmega);
                float travel = Gains.Travel(w.Travel, Gravity, WheelLoad);
                foreach (float z in L.Axles)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var mount = new N3(side * L.WheelX, L.HubY, z) + new N3(0f, travel - compression, 0f);
                        Mounts.Add(mount);
                        Contacts.Add(mount - new N3(0f, travel - compression + w.Radius, 0f));
                    }
                JockeyAt = Gains.JockeyMount - new N3(0f, -L.Ground, 0f);
                var at = new N3(0f, L.FloorY, L.Front);
                foreach (var s in L.Preset.Model.Stands)
                    Feet.Add(at + new N3(s.FootX, s.PostBottom - s.FootThick, s.FootZ));
            }

            public float Effective(N3 at, N3 n) => Gains.Effective(L.Preset.Mass, Com, Inertia, at, n);
        }

        // ω·dt and c·dt/m of a stick gain set on a mass, felt on the contact's own effective mass
        private static (float omegaDt, float damp) Felt(float sharedMass, float effective, float dt)
        {
            var (k, c, _, _) = Gains.Stick(sharedMass, dt);
            return ((float)Math.Sqrt(k / effective) * dt, c * dt / effective);
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void StickPointsSteady(string size, float hitch, float radius, float width, float dt)
        {
            var b = new Body(size, hitch, radius, width);
            Assert.Equal(2, b.Feet.Count);
            var s = Gains.Shared(b.L.Preset.Mass, b.Com, b.Inertia, b.Contacts, b.JockeyAt, b.Feet, dt);
            int n = b.Contacts.Count;
            // the gains themselves within ω·dt 0.5 and c·dt/m 0.5 on the mass they are set on
            foreach (float m in s.Across.Concat(s.Along).Concat(s.ParkedAcross).Concat(s.ParkedAlong).Concat(s.StandPlane).Concat(s.StandVertical).Append(s.Jockey))
            {
                var (k, c, _, _) = Gains.Stick(m, dt);
                Assert.True((float)Math.Sqrt(k / m) * dt <= 0.5f + Eps);
                Assert.True(c * dt / m <= 0.5f + Eps);
            }
            // hitched: each wheel's share ÷ the wheels, felt on its contact's effective mass
            for (int i = 0; i < n; i++)
            {
                var across = Felt(s.Across[i], b.Effective(b.Contacts[i], Right), dt);
                var along = Felt(s.Along[i], b.Effective(b.Contacts[i], Forward), dt);
                Assert.True(across.omegaDt <= 0.5f + Eps && across.damp <= 0.5f + Eps, $"hitched across ω·dt {across.omegaDt:0.000}, c·dt/m {across.damp:0.000}");
                Assert.True(along.omegaDt <= 0.5f + Eps && along.damp <= 0.5f + Eps, $"hitched along ω·dt {along.omegaDt:0.000}, c·dt/m {along.damp:0.000}");
            }
            // hitched, the wheels' sticks pushing the same way all at once, on the smallest of their effective masses (0.0.20:
            // the whole-system scale as parked, so L's differing tandem wheels too stay within 0.5)
            float smallestAcross = Enumerable.Range(0, n).Min(i => b.Effective(b.Contacts[i], Right));
            float kSum = s.Across.Sum(m => Gains.Stick(m, dt).k), cSum = s.Across.Sum(m => Gains.Stick(m, dt).c);
            float sumOmegaDt = (float)Math.Sqrt(kSum / smallestAcross) * dt, sumDamp = cSum * dt / smallestAcross;
            float bound = 0.5f + Eps;
            Assert.True(sumOmegaDt <= bound, $"hitched sum ω·dt {sumOmegaDt:0.000}");
            Assert.True(sumDamp <= bound, $"hitched sum c·dt/m {sumDamp:0.000}");
            float smallestAlong = Enumerable.Range(0, n).Min(i => b.Effective(b.Contacts[i], Forward));
            float cAlong = s.Along.Sum(m => Gains.Stick(m, dt).c), kAlong = s.Along.Sum(m => Gains.Stick(m, dt).k);
            Assert.True((float)Math.Sqrt(kAlong / smallestAlong) * dt <= bound && cAlong * dt / smallestAlong <= bound, "hitched sum along");
            // two equal wheels (S, M): ÷ the wheels as before
            if (n == 2)
                Assert.Equal(b.Effective(b.Contacts[0], Right) / 2f, s.Across[0], 2);
            // parked: the whole system's worst case once divided, and the division the same for every contact
            Assert.Equal(2 * n + 2 + 2 * b.Feet.Count, (int)s.Parked.Directions);
            Assert.True(s.Parked.WorstOmegaDt <= 0.5f + Eps, $"parked system ω·dt {s.Parked.WorstOmegaDt:0.000}");
            Assert.True(s.Parked.WorstDamp <= 0.5f + Eps, $"parked system c·dt/m {s.Parked.WorstDamp:0.000}");
            Assert.True(s.Parked.Divisor >= s.Parked.Directions);
            for (int i = 0; i < n; i++)
            {
                Assert.Equal(b.Effective(b.Contacts[i], Right) / s.Parked.Divisor, s.ParkedAcross[i], 3);
                Assert.Equal(b.Effective(b.Contacts[i], Forward) / s.Parked.Divisor, s.ParkedAlong[i], 3);
            }
            Assert.Equal(s.JockeyPlane / s.Parked.Divisor, s.Jockey, 3);
            Assert.Equal(n + 1 + b.Feet.Count, s.Vertical);
            for (int i = 0; i < b.Feet.Count; i++)
                Assert.Equal(b.Effective(b.Feet[i], Up) / s.Vertical, s.StandVertical[i], 3);
            // the parked sum over every direction on the smallest mass
            float parkedK = 0f, parkedC = 0f;
            foreach (float m in s.ParkedAcross.Concat(s.ParkedAlong).Append(s.Jockey).Append(s.Jockey).Concat(s.StandPlane).Concat(s.StandPlane))
            {
                var (k, c, _, _) = Gains.Stick(m, dt);
                parkedK += k;
                parkedC += c;
            }
            Assert.True((float)Math.Sqrt(parkedK / s.Parked.Smallest) * dt <= 0.5f + 1e-3f);
            Assert.True(parkedC * dt / s.Parked.Smallest <= 0.5f + 1e-3f);
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void ShocksAndBumpStopSteady(string size, float hitch, float radius, float width, float dt)
        {
            var b = new Body(size, hitch, radius, width);
            foreach (var mount in b.Mounts)
            {
                float m = Gains.Vertical(b.L.Preset.Mass, b.Com, b.Inertia, mount);
                Assert.InRange(m, 1f, b.L.Preset.Mass);
                // the shocks: rebound twice compression where the limit allows, both within c·dt/m 0.5
                var (compression, rebound) = Gains.Shock(b.WheelLoad, b.SpringOmega, m, dt);
                Assert.True(rebound * dt / m <= 0.5f + Eps, $"rebound c·dt/m {rebound * dt / m:0.000}");
                Assert.True(compression * dt / m <= 0.5f + Eps, $"compression c·dt/m {compression * dt / m:0.000}");
                Assert.True(compression <= rebound / Gains.ReboundTimes + Eps);
                // the wheel's own spring within ω·dt 0.5 on that mass
                Assert.True((float)Math.Sqrt(b.Spring / m) * dt <= 0.5f + Eps);
                // the bump stop: ω·dt 0.9 with the spring counted (under 1), never softer than the spring; its ζ 0.7 damper is
                // past c·dt/m 0.5 by design (≈ 1.26) and held by Wheel.BumpStop's per-step limit (the impulse that stops
                // the wheel's mass plus its weight)
                var (stiffness, damper, omegaDt) = Gains.Bump(m, b.Spring, dt);
                Assert.True(stiffness >= b.Spring);
                Assert.True(omegaDt <= Gains.BumpOmegaDt + 1e-3f || stiffness == b.Spring, $"bump ω·dt {omegaDt:0.000}");
                Assert.True(omegaDt < 1f);
                Assert.Equal(2f * Gains.BumpZeta * (float)Math.Sqrt(stiffness * m), damper, 2);
            }
        }

        [Fact]
        public void StickGainsAtTheStep()
        {
            // 3 Hz and ζ 1 where the step allows; at 50 Hz ω stays 3 Hz (ω·dt 0.38) and ζ is held to 0.66 (c·dt/m 0.5)
            var (k, c, omega, zeta) = Gains.Stick(100f, 0.02f);
            Assert.Equal(Math.Min(Gains.StickOmega, 25f), omega, 4);
            Assert.Equal(100f * omega * omega, k, 2);
            Assert.Equal(0.5f, c * 0.02f / 100f, 4);
            Assert.True(zeta <= Gains.StickZeta);
            var slow = Gains.Stick(100f, 0.001f);
            Assert.Equal(Gains.StickOmega, slow.omega, 4);
            Assert.Equal(Gains.StickZeta, slow.zeta, 4);
        }

        [Fact]
        public void LightWheelsRideSofter()
        {
            // spec 25: the heavy wheels exactly as before (1.2 Hz, travel 0.35, the bump stop from +0.04), a light one 1.0 Hz
            // with the ramp from +0.06; the room over static (travel − sag) the same for all
            float heavyRoom = WheelSpec.MaxTravel - Gravity / (Gains.SpringOmegaMin * Gains.SpringOmegaMin);
            foreach (float load in new[] { 300f, 312f, 356f, 600f })
            {
                Assert.Equal(Gains.SpringOmegaMin, Gains.SpringOmega(load), 4);
                Assert.Equal(WheelSpec.MaxTravel, Gains.Travel(WheelSpec.MaxTravel, Gravity, load), 4);
                Assert.Equal(Gains.HeavyBumpFrom, Gains.BumpFrom(load), 4);
            }
            foreach (float load in new[] { 80f, 178f, 180f })
            {
                Assert.Equal(2f * (float)Math.PI * Gains.LightHz, Gains.SpringOmega(load), 2);
                Assert.Equal(Gains.LightBumpFrom, Gains.BumpFrom(load), 4);
            }
            float previous = 0f;
            for (float load = 100f; load <= 400f; load += 10f)
            {
                float omega = Gains.SpringOmega(load);
                Assert.True(omega >= previous - 1e-5f, $"ω falls at {load} kg");
                previous = omega;
                float travel = Gains.Travel(WheelSpec.MaxTravel, Gravity, load);
                Assert.Equal(heavyRoom, travel - Gravity / (omega * omega), 4);
                // the ramp starts before it ends at the drawn limit
                Assert.True(Gains.BumpFrom(load) < 0.10f);
            }
            // the sizes as built: S light, M and L heavy
            var loads = Sizes.Presets.ToDictionary(p => p.Name, p => p.Mass * (1f - Layout.Tongue) / (2 * p.Axles));
            Assert.True(loads["S"] <= Gains.LightLoad, $"S {loads["S"]:0} kg a wheel");
            Assert.True(loads["M"] >= Gains.HeavyLoad && loads["L"] >= Gains.HeavyLoad);
        }
    }
}
