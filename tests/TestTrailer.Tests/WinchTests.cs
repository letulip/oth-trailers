using System.Linq;
using Xunit;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    // spec 23 and 24 (Pure/WinchLogic.cs): which rope pulls go to the trailer, where the towing car's Rear point stands,
    // and that it is always put back
    public class WinchTests
    {
        private static readonly N3 Rear = new(10f, 1f, -6f);

        [Theory]
        [InlineData(true, true, 0.0f, true)]
        [InlineData(true, true, 0.49f, true)]
        [InlineData(true, true, 0.51f, false)]
        [InlineData(true, false, 0.0f, false)]   // another body (a static anchor's dummy, another car)
        [InlineData(false, true, 0.0f, false)]   // a guest: the host's trailer has the physics
        public void RedirectOnlyTheTowingCarAtItsMovedRear(bool physics, bool towingCar, float off, bool redirects)
        {
            var pB = Rear + new N3(0f, 0f, off);
            Assert.Equal(redirects, WinchRedirect.Redirects(physics, towingCar, pB, Rear, out float distance));
            Assert.Equal(off, distance, 4);
        }

        [Theory]
        // 29 November 11:13: the car's own winch took the moved point as its rope's start – never while it is in use
        [InlineData(true, false, true, "AtTrailer")]
        [InlineData(true, true, true, "AtBumper")]
        [InlineData(true, false, false, "AtBumper")]
        [InlineData(false, false, true, "AtBumper")]
        public void RearAtTheTrailerOnlyForAnotherCarsWinch(bool hitched, bool own, bool other, string mode)
        {
            Assert.Equal(mode, WinchModes.Decide(hitched, own, other).ToString());
            Assert.False(string.IsNullOrEmpty(WinchModes.Why(hitched, own, other)));
        }

        private const int CarA = 101, CarB = 202, Rig1 = 1, Rig2 = 2;
        private static (N3, float) Pose(float x) => (new N3(x, 0.5f, -2.8f), 0f);

        [Fact]
        public void ParkPutsItBack()
        {
            var r = new RearRegistry<(N3, float)>();
            int reads = 0;
            Assert.True(r.Move(CarA, Rig1, () => { reads++; return Pose(0f); }));
            for (int i = 0; i < 10; i++)
                Assert.False(r.Move(CarA, Rig1, () => { reads++; return Pose(9f); }));
            Assert.Equal(1, reads);
            // the rig's own Park: back at once, exactly
            Assert.True(r.BackBy(CarA, Rig1, out var pose));
            Assert.Equal(Pose(0f), pose);
            Assert.False(r.IsMoved(CarA));
            Assert.False(r.BackBy(CarA, Rig1, out _));
        }

        [Fact]
        public void AMissedEndIsCaughtByTheSweep()
        {
            // 0.0.21: the point was moved and its trailer parked, removed and rebuilt, and nothing ever put it back (the
            // per-keeper poll missed every end): the registry's Stale finds it whatever path the end took
            var r = new RearRegistry<(N3, float)>();
            r.Move(CarA, Rig1, () => Pose(0f));
            bool rig1Hitched = false;   // parked, without its Back
            var stale = r.Stale((owner, car) => owner == Rig1 && car == CarA && rig1Hitched);
            Assert.Equal(new[] { CarA }, stale);
            Assert.True(r.Back(CarA, out var pose));
            Assert.Equal(Pose(0f), pose);
            Assert.Empty(r.Stale((_, _) => false));
        }

        [Fact]
        public void RebuildKeepsTheNewRigsPoint()
        {
            // Shift+T: the new rig holds the car's point before the old rig's late Back – that Back must not undo it
            var r = new RearRegistry<(N3, float)>();
            r.Move(CarA, Rig1, () => Pose(0f));
            Assert.True(r.BackBy(CarA, Rig1, out _));
            Assert.True(r.Move(CarA, Rig2, () => Pose(7f)));
            Assert.False(r.BackBy(CarA, Rig1, out _));
            Assert.True(r.IsMoved(CarA));
            // the original stays the first one, never a moved pose
            Assert.True(r.Original(CarA, out var original));
            Assert.Equal(Pose(0f), original);
        }

        [Fact]
        public void CarChangeAndSceneChange()
        {
            var r = new RearRegistry<(N3, float)>();
            r.Move(CarA, Rig1, () => Pose(0f));
            // the trailer hitched to another car: the old car's point is stale at once
            r.Move(CarB, Rig1, () => Pose(1f));
            Assert.Equal(new[] { CarA }, r.Stale((owner, car) => owner == Rig1 && car == CarB));
            // a new world: everything back, then forgotten
            foreach (int car in r.MovedCars.ToList())
                Assert.True(r.Back(car, out _));
            r.Clear();
            Assert.Equal(0, r.Count);
            Assert.False(r.Original(CarA, out _));
        }

        [Fact]
        public void FreePlaceTriesInOrder()
        {
            var tries = FreePlace.Tries(new N3(1f, 0f, 0f), new N3(0f, 0f, 1f));
            Assert.Equal(17, tries.Count);
            Assert.Equal(N3.Zero, tries[0]);
            Assert.Equal(new N3(0.5f, 0f, 0f), tries[1]);    // right
            Assert.Equal(new N3(-0.5f, 0f, 0f), tries[2]);   // left
            Assert.Equal(new N3(0f, 0f, -0.5f), tries[3]);   // back
            Assert.Equal(new N3(0f, 0f, 0.5f), tries[4]);    // front
            Assert.Equal(2f, tries[^1].Length(), 4);
            for (int i = 1; i < tries.Count; i++)
                Assert.True(tries[i].Length() >= tries[i - 1].Length() - 1e-5f, "never further before nearer");
            // the first that fits; none: -1 (the keeper removes the trailer and its line)
            Assert.Equal(0, FreePlace.First(tries, _ => true));
            Assert.Equal(6, FreePlace.First(tries, t => t.X < -0.9f));
            Assert.Equal(-1, FreePlace.First(tries, _ => false));
        }

        [Theory]
        [InlineData("WorldGone", true)]
        [InlineData("GameClosing", true)]
        [InlineData("Failure", false)]
        [InlineData("NoFreePlace", false)]
        [InlineData("Removed", false)]
        public void NoLineForATrailerThatIsNotThere(string end, bool keeps) => Assert.Equal(keeps, KeptLine.Keeps(System.Enum.Parse<KeptLine.End>(end)));

        // spec 28: a rope on the trailer's own point pulls it with the game's force scaled to its mass over the winching car's
        [Theory]
        [InlineData(400f, 1600f, 0.25f)]
        [InlineData(1400f, 1600f, 0.875f)]
        [InlineData(2000f, 1600f, 1f)]
        [InlineData(400f, 0f, 1f)]
        public void HookShareByMass(float pulled, float car, float share) => Assert.Equal(share, WinchHookLogic.Share(pulled, car), 3);

        [Fact]
        public void HooksOnEverySize()
        {
            // the front point on the drawbar behind the coupling, the rear one inside the body's back, both at the frame's line
            foreach (var preset in Sizes.Presets)
            {
                var l = LayoutTests.Make(preset.Name, LayoutTests.HitchHeights[0], LayoutTests.CarWheels[0].Item1, LayoutTests.CarWheels[0].Item2);
                float frontZ = -WinchHookLogic.FrontBehindCoupling, rearZ = l.Back + WinchHookLogic.RearInsideBack;
                Assert.True(frontZ < 0f && frontZ > l.Front, $"{preset.Name}: the front point on the drawbar");
                Assert.True(rearZ < l.Front && rearZ > l.Back, $"{preset.Name}: the rear point inside the body");
                Assert.True(System.Math.Abs(frontZ - rearZ) > 2f * WinchHookLogic.Match, $"{preset.Name}: the two points apart");
            }
        }

        // 0.0.27: the force on the trailer never past the winch's ceiling × the share (the game's own went to 115 kN)
        [Theory]
        [InlineData(23118f, 32000f, 0.2f, 6400f)]
        [InlineData(1200f, 32000f, 0.2f, 1200f)]
        [InlineData(40000f, 32000f, 1f, 32000f)]
        [InlineData(5000f, 0f, 0.2f, 5000f)]
        public void HookForceCapped(float wanted, float ceiling, float share, float expected) =>
            Assert.Equal(expected, WinchHookLogic.Capped(wanted, ceiling, share), 1);
    }
}
