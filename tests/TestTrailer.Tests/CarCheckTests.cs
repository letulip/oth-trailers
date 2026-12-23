using System.Linq;
using System.Numerics;
using Xunit;

namespace TestTrailer.Tests
{
    // Spec 45: a moved tow bar is not the hitch; the car check names what is odd and nothing else
    public class CarCheckTests
    {
        // the winch's rear point and the tow ball of cars as the game's files have them (y, z)
        [Theory]
        [InlineData(0.431f, -2.46f, 0.302f, -2.925f)]   // Rust Ox, the furthest of the 21
        [InlineData(0.935f, -2.238f, 0.855f, -2.39f)]   // Mammoth
        [InlineData(0.486f, -1.87f, 0.375f, -2.105f)]   // Protector
        [InlineData(0.715f, -3.018f, 0.673f, -3.202f)]  // our Brick Double Cab
        [InlineData(0.559f, -3.164f, 0.478f, -3.348f)]  // our long Trail Burner
        public void FittedWhereTheCarWearsIt(float y, float z, float ballY, float ballZ) =>
            Assert.True(TowBarTrust.Ok(new Vector3(0f, y, z), new Vector3(0f, ballY, ballZ)));

        [Theory]
        [InlineData(0f, 0.95f, -1.2f)]     // in the bed
        [InlineData(0f, 1.9f, -1.8f)]      // on the roof
        [InlineData(0.9f, 0.4f, -2.1f)]    // at the side
        [InlineData(0f, 0.4f, 2.1f)]       // on the front bumper
        public void MovedByAMod(float x, float y, float z) =>
            Assert.False(TowBarTrust.Ok(new Vector3(0f, 0.486f, -1.87f), new Vector3(x, y, z)));

        private static CarCheck Good() => new()
        {
            HitchHeight = 0.75f, Step = 0.14f, HasRear = true, TyreRead = true, Tracks = true, HasSpares = true, OwnSpare = true,
            CarWheels = 4, Wheels = 4, WheelsCopied = 4, Spares = 2, SparesCopied = 2, Tail = 2, Brake = 2, Reverse = 1,
            DrawnRadius = 0.39f, WheelRadius = 0.40f, CarMass = 2000f, TrailerMass = 1400f, Body = "Brick_body_LOD0", Shader = "Shader Graphs/CarMainShader",
        };

        [Fact]
        public void NothingOddOnAUsualCar() => Assert.Empty(Good().Odd());

        [Fact]
        public void EachOddThingIsNamedOnce()
        {
            void One(System.Action<CarCheck> change, string word)
            {
                var check = Good();
                change(check);
                Assert.Contains(word, Assert.Single(check.Odd()));
            }
            One(c => c.TowBarIgnored = true, "tow bar");
            One(c => c.HasRear = false, "guess");
            One(c => c.HitchHeight = 1.3f, "over the ground");
            One(c => c.CarWheels = 6, "6 wheels");
            One(c => c.WheelsCopied = 3, "3 of 4 wheels");
            One(c => c.DrawnRadius = 0.55f, "of physics");
            One(c => c.SparesCopied = 1, "1 of 2 spares");
            One(c => c.OwnSpare = false, "road wheel");
            One(c => c.Body = null, "no car body");
            One(c => c.BodyIsCosmetic = true, "cosmetic");
            One(c => c.Shader = "Universal Render Pipeline/Lit", "shader");
            One(c => c.Tail = 0, "tail");
            One(c => c.Brake = 0, "brake");
            One(c => c.Reverse = 0, "reverse");
            One(c => c.TyreRead = false, "tyre");
            One(c => c.Tracks = false, "tracks");
            One(c => c.CarMass = 1230f, "heavier");
        }

        [Fact]
        public void ASizeWithoutSparesSaysNothingOfThem()
        {
            var check = Good();
            check.HasSpares = check.OwnSpare = false;
            check.Spares = check.SparesCopied = 0;
            Assert.False(check.Odd().Any());
        }
    }
}
