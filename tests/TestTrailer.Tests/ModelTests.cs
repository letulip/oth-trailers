using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Xunit;

namespace TestTrailer.Tests
{
    // The authors' bodies as embedded (Model.cs reading Models/*.bin, OTHM v5)
    public class ModelTests
    {
        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void ReadsAtTheVersionModelExpects(string name)
        {
            using (var stream = typeof(TrailerModel).Assembly.GetManifestResourceStream($"TestTrailer.Models.{name}.bin"))
            {
                Assert.NotNull(stream);
                var head = new byte[8];
                Assert.Equal(8, stream.Read(head, 0, 8));
                Assert.Equal("OTHM", System.Text.Encoding.ASCII.GetString(head, 0, 4));
                Assert.Equal(TrailerModel.Version, BitConverter.ToInt32(head, 4));
            }
            var model = TrailerModel.Get(name, out string why);
            Assert.True(model != null, why);
        }

        [Theory]
        [InlineData("S", 1, 2.653f, 1.775f, 0.913f)]
        [InlineData("M", 1, 3.335f, 2.4f, 1.503f)]
        [InlineData("L", 2, 5.068f, 2.4f, 1.503f)]
        public void MeasuresSane(string name, int axles, float length, float width, float height)
        {
            // within 2 % of the bake of 28 November 2026 (tools/bake_model.py)
            var m = TrailerModel.Get(name, out _);
            Assert.InRange(m.Length, 0.98f * length, 1.02f * length);
            Assert.InRange(m.Width, 0.98f * width, 1.02f * width);
            Assert.InRange(m.Height, 0.98f * height, 1.02f * height);
            Assert.Equal(axles, m.AxlesFromFront.Length);
            foreach (float a in m.AxlesFromFront)
                Assert.InRange(a, 0.1f * m.Length, 0.9f * m.Length);
            Assert.True(m.AxlesFromFront.SequenceEqual(m.AxlesFromFront.OrderBy(a => a)), "the foremost axle first");
            Assert.InRange(m.WheelX, m.Width / 2f - 0.5f, m.Width / 2f + 0.5f);
            Assert.InRange(m.RailX, 0.1f, m.Width / 2f);
            // the arches in the body's z (0 its front, back toward -z), every axle under them
            Assert.True(m.ArchFront > m.ArchBack);
            foreach (float a in m.AxlesFromFront)
                Assert.InRange(-a, m.ArchBack, m.ArchFront);
            Assert.InRange(Math.Abs(m.RailBack - m.RailFront), 0.5f, m.Length + 1f);
            // the mesh: every index within the vertices (the reader checks), normals unit, the body within its measures
            Assert.Equal(m.Positions.Length, m.Normals.Length);
            Assert.Equal(m.Positions.Length, m.Uvs.Length);
            Assert.True(m.Triangles > 100);
            // normals unit – L.bin as baked on 28 November has two zero ones (vertices 786 and 873, x ±1.26, z −2.01): at most
            // those two, so a worse bake shows
            int odd = m.Normals.Count(n => n.Length() < 0.9f || n.Length() > 1.1f);
            Assert.True(odd <= 2, $"{odd} of {m.Normals.Length} normals not unit");
            float minY = m.Positions.Min(p => p.Y), maxZ = m.Positions.Max(p => p.Z), minZ = m.Positions.Min(p => p.Z);
            Assert.InRange(minY, -1.0f, 0.2f);
            Assert.InRange(maxZ - minZ, m.Length - 0.05f, m.Length + 2.5f);
            Assert.True(m.ColliderPositions.Length >= 4);
            Assert.Equal(0, m.ColliderIndices.Length % 3);
            Assert.All(m.ColliderIndices, i => Assert.InRange(i, 0, m.ColliderPositions.Length - 1));
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void LampLenses(string name)
        {
            // TrailerLamps.ModelLens: the part named exactly; a tail lamp each side, one reverse lamp (the left, as baked)
            var m = TrailerModel.Get(name, out _);
            foreach (string lens in new[] { "LAMP_TAIL", "LAMP_REVERSE" })
            {
                int part = m.Parts.FindIndex(p => p.material == lens);
                Assert.True(part >= 0, $"no part '{lens}' in {name}");
                var indices = m.Parts[part].indices;
                Assert.NotEmpty(indices);
                Assert.Equal(0, indices.Length % 3);
                Assert.Contains(indices, i => m.Positions[i].X < 0f);
                if (lens == "LAMP_TAIL")
                    Assert.Contains(indices, i => m.Positions[i].X > 0f);
                // at the body's back
                Assert.All(indices, i => Assert.InRange(m.Positions[i].Z, -m.Length - 0.2f, -m.Length + 0.3f));
            }
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void TwoRearStands(string name)
        {
            var m = TrailerModel.Get(name, out _);
            Assert.Equal(2, m.Stands.Count);
            Assert.True(m.Stands[0].FootX * m.Stands[1].FootX < 0f, "one each side");
            foreach (var s in m.Stands)
            {
                Assert.True(s.PostTop > s.PostBottom);
                Assert.True(s.PostHalf > 0f && s.FootHalfX > 0f && s.FootHalfZ > 0f && s.FootThick > 0f);
                // at the back half of the body (z negative from the front)
                Assert.InRange(s.FootZ, -m.Length - 0.5f, -m.Length / 2f);
            }
        }

        [Theory]
        [InlineData("S")]
        [InlineData("M")]
        [InlineData("L")]
        public void AmbientOcclusionPngDecodes(string name)
        {
            var png = TrailerModel.Get(name, out _).AoPng;
            Assert.True(png.Length > 64);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
            // the chunks: IHDR first, then IDAT ones, IEND last; the image data inflates to its rows
            int at = 8, width = 0, height = 0, depth = 0, colour = -1;
            var data = new MemoryStream();
            bool ended = false;
            while (at + 8 <= png.Length)
            {
                int length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
                string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
                Assert.InRange(length, 0, png.Length - at - 12);
                if (at == 8)
                {
                    Assert.Equal("IHDR", type);
                    width = (png[at + 8] << 24) | (png[at + 9] << 16) | (png[at + 10] << 8) | png[at + 11];
                    height = (png[at + 12] << 24) | (png[at + 13] << 16) | (png[at + 14] << 8) | png[at + 15];
                    depth = png[at + 16];
                    colour = png[at + 17];
                    Assert.Equal(0, png[at + 20]);   // not interlaced
                }
                if (type == "IDAT")
                    data.Write(png, at + 8, length);
                if (type == "IEND")
                {
                    ended = true;
                    break;
                }
                at += 12 + length;
            }
            Assert.True(ended, "no IEND");
            Assert.InRange(width, 16, 8192);
            Assert.InRange(height, 16, 8192);
            Assert.Equal(8, depth);
            int channels = colour switch { 0 => 1, 2 => 3, 4 => 2, 6 => 4, _ => -1 };
            Assert.True(channels > 0, $"colour type {colour}");
            data.Position = 0;
            using var inflate = new ZLibStream(data, CompressionMode.Decompress);
            var rows = new MemoryStream();
            inflate.CopyTo(rows);
            Assert.Equal((long)height * (1 + width * channels), rows.Length);
        }
    }
}
