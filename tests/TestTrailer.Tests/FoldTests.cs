using System;
using System.Linq;
using Xunit;
using N3 = System.Numerics.Vector3;

namespace TestTrailer.Tests
{
    // What unfolds on the trailers (spec 46): Fold/*.bin as embedded, and where each part is as it opens
    public class FoldTests
    {
        private static (Fold fold, TrailerModel model) Get(string name)
        {
            var fold = Fold.Get(name, out string why);
            Assert.True(fold != null, why);
            return (fold, TrailerModel.Get(name, out _));
        }

        private static N3 Placed(N3 p, (N3 scale, N3 pivot, N3 shift, bool shown) at) => at.pivot + (p - at.pivot) * at.scale + at.shift;

        [Theory]
        [InlineData("S", false)]
        [InlineData("M", true)]
        [InlineData("L", true)]
        public void EveryIndexAndPartIsThere(string name, bool roof)
        {
            var (fold, model) = Get(name);
            Assert.Equal(roof, fold.HasRoof);
            Assert.Equal(roof ? 2 : 0, fold.Legs.Count);
            // the lid, and the hatch: its frame and (M, L: spec 53) its painted front
            Assert.Equal(roof ? 3 : 1, fold.Cuts.Count);
            Assert.Equal(fold.Legs.Count, fold.Pieces.Count(p => p.Kind == FoldKind.Leg));
            Assert.Single(fold.Pieces, p => p.Kind == FoldKind.Kitchen);
            foreach (var kind in new[] { FoldKind.Canvas, FoldKind.Awning })
                Assert.Equal(roof ? 1 : 0, fold.Pieces.Count(p => p.Kind == kind));
            foreach (var piece in fold.Pieces)
            {
                Assert.All(piece.Normals, n => Assert.InRange(n.Length(), 0.99f, 1.01f));
                Assert.All(piece.Uvs, u => Assert.True(u.X >= 0f && u.X <= 1f && u.Y >= 0f && u.Y <= 1f));
                foreach (var g in piece.Groups)
                {
                    Assert.NotEmpty(g.Indices);
                    Assert.Equal(0, g.Indices.Length % 3);
                    Assert.All(g.Indices, i => Assert.InRange(i, 0, piece.Positions.Length - 1));
                    if (g.Worn)
                        Assert.Contains(model.Parts, p => p.material == g.Name);
                }
            }
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void TheCutsAreTheLidAndTheHatchAlone(string name)
        {
            var (fold, model) = Get(name);
            foreach (var (kind, part, triangles) in fold.Cuts)
            {
                var all = model.Parts.First(p => p.material == part).indices;
                Assert.Equal(triangles.Length, triangles.Distinct().Count());
                Assert.All(triangles, t => Assert.InRange(t, 0, all.Length / 3 - 1));
                var points = triangles.SelectMany(t => new[] { all[3 * t], all[3 * t + 1], all[3 * t + 2] }).Select(i => model.Positions[i]).ToArray();
                if (kind == FoldKind.Roof)
                {
                    Assert.All(points, p => Assert.InRange(p.Y, 1.39f, model.Height + 0.01f));
                    continue;
                }
                Assert.Equal(FoldKind.Kitchen, kind);
                // on the drawer's side, ahead of the wheels
                Assert.All(points, p => Assert.True(p.X * fold.Slide > 0f));
                Assert.All(points, p => Assert.InRange(p.Z, model.ArchFront - 0.05f, 0f));
            }
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void FoldedEverythingIsHiddenOrInPlace(string name)
        {
            var (fold, model) = Get(name);
            var pose = FoldPose.At(0f);
            Assert.False(pose.Place(fold, FoldKind.Canvas).shown);
            Assert.False(pose.Place(fold, FoldKind.Awning).shown);
            Assert.False(pose.Place(fold, FoldKind.Kitchen).shown);
            if (fold.HasRoof)
                Assert.False(pose.Place(fold, FoldKind.Leg).shown);
            Assert.Equal(N3.Zero, pose.Place(fold, FoldKind.Roof).shift);
            // the drawer slid all the way in is inside the body
            var drawer = fold.Pieces.First(p => p.Kind == FoldKind.Kitchen);
            Assert.All(drawer.Positions, p => Assert.InRange(Math.Abs(Placed(p, pose.Place(fold, FoldKind.Kitchen)).X), 0f, model.Width / 2f));
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void OpenTheDrawerIsWholeAtItsHatch(string name)
        {
            var (fold, model) = Get(name);
            var at = FoldPose.At(1f).Place(fold, FoldKind.Kitchen);
            Assert.True(at.shown);
            float side = Math.Sign(fold.Slide);
            var (_, part, triangles) = fold.Cuts.First(c => c.Kind == FoldKind.Kitchen);
            var all = model.Parts.First(p => p.material == part).indices;
            // a hatch is baked where it is closed, a drawer where it is open: together at any time
            var hatchAt = FoldPose.At(1f).Place(fold, FoldKind.Kitchen, cut: true);
            float hatch = triangles.Max(t => side * Placed(model.Positions[all[3 * t]], hatchAt).X);
            Assert.InRange(hatch, model.Width / 2f + 0.4f, model.Width / 2f + 1.1f);
            for (float t = 0f; t <= 1f; t += 0.1f)
            {
                var pose = FoldPose.At(t);
                var gap = pose.Place(fold, FoldKind.Kitchen, cut: true).shift - pose.Place(fold, FoldKind.Kitchen).shift;
                Assert.InRange(gap.X - fold.Slide, -0.0001f, 0.0001f);
            }
            Assert.Equal(N3.Zero, FoldPose.At(0f).Place(fold, FoldKind.Kitchen, cut: true).shift);
            var xs = fold.Pieces.First(p => p.Kind == FoldKind.Kitchen).Positions.Select(p => side * p.X).ToArray();
            Assert.InRange(xs.Max(), hatch - 0.25f, hatch + 0.001f);
            Assert.InRange(xs.Min(), 0.6f, model.Width / 2f);
        }

        [Theory]
        [InlineData("M")]
        [InlineData("L")]
        public void OpenTheLidSitsOnTheCanvas(string name)
        {
            var (fold, _) = Get(name);
            var canvas = fold.Pieces.First(p => p.Kind == FoldKind.Canvas);
            Assert.InRange(canvas.Positions.Min(p => p.Y), FoldPose.CanvasBase - 0.01f, FoldPose.CanvasBase + 0.01f);
            Assert.InRange(canvas.Positions.Max(p => p.Y), FoldPose.CanvasBase + fold.Rise - 0.01f, FoldPose.CanvasBase + fold.Rise + 0.01f);
            // and all the way up its top stays at the lid
            for (float t = 0.05f; t <= 1f; t += 0.05f)
            {
                var pose = FoldPose.At(t);
                float top = canvas.Positions.Max(p => Placed(p, pose.Place(fold, FoldKind.Canvas)).Y);
                Assert.InRange(top - FoldPose.CanvasBase, pose.Roof * fold.Rise - 0.01f, pose.Roof * fold.Rise + 0.01f);
            }
        }

        [Theory]
        [InlineData("M")]
        [InlineData("L")]
        public void TheLegsStandUnderTheAwningsEdge(string name)
        {
            var (fold, _) = Get(name);
            for (int i = 0; i < 2; i++)
            {
                var leg = fold.Legs[i];
                Assert.InRange(Math.Abs(leg.X), Math.Abs(fold.OuterX) - 0.2f, Math.Abs(fold.OuterX));
                Assert.InRange(leg.Z, fold.AwningZ0, fold.AwningZ1);
                var piece = fold.Pieces.Where(p => p.Kind == FoldKind.Leg).ElementAt(i);
                foreach (float length in new[] { 0.8f, 2.2f })
                {
                    var at = FoldPose.At(1f).Place(fold, FoldKind.Leg, i, length);
                    Assert.InRange(piece.Positions.Min(p => Placed(p, at).Y), leg.Top - length - 0.01f, leg.Top - length + 0.01f);
                    Assert.InRange(piece.Positions.Max(p => Placed(p, at).Y), leg.Top - 0.01f, leg.Top + 0.01f);
                }
            }
        }

        [Fact]
        public void ItGoesOneWay()
        {
            var last = FoldPose.At(0f);
            for (float t = 0.02f; t <= 1.001f; t += 0.02f)
            {
                var now = FoldPose.At(t);
                Assert.True(now.Roof >= last.Roof && now.Kitchen >= last.Kitchen && now.Awning >= last.Awning && now.Legs >= last.Legs);
                Assert.True(now.Roof >= now.Awning && now.Awning >= now.Legs);
                last = now;
            }
            Assert.Equal(1f, last.Roof);
            Assert.Equal(1f, last.Legs);
        }

        [Fact]
        public void AMissingOneSaysWhy()
        {
            Assert.Null(Fold.Get("XL", out string why));
            Assert.Contains("XL", why);
        }

        // spec 48: one skin: at each distance from the wall one height, all along the trailer, so nothing comes through it
        [Theory]
        [InlineData("M")]
        [InlineData("L")]
        public void TheAwningIsOneSkin(string name)
        {
            var (fold, _) = Get(name);
            var cloth = fold.Pieces.First(p => p.Kind == FoldKind.Awning);
            foreach (var row in cloth.Positions.GroupBy(p => (float)Math.Round(p.X, 3)))
                Assert.InRange(row.Max(p => p.Y) - row.Min(p => p.Y), 0f, 0.0005f);
            Assert.Equal(cloth.Normals.Count(n => n.Y > 0.5f), cloth.Normals.Count(n => n.Y < -0.5f));
        }

        // spec 48: 20 cm over the author's 0.40 and 0.35 m
        [Theory]
        [InlineData("M", 0.597f)]
        [InlineData("L", 0.548f)]
        public void TheRoofsHeight(string name, float rise) => Assert.InRange(Get(name).fold.Rise, rise - 0.005f, rise + 0.005f);
    }
}
