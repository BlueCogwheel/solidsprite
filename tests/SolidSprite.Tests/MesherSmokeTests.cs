using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class MesherSmokeTests
    {
        [Fact]
        public void EmptyMask_ReturnsEmptyMesh_NeverFallbackQuad()
        {
            var mask = new PixelMask(4, 4, new byte[16]);
            var options = MesherOptions.Default;

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options);

            Assert.Empty(mesh.Vertices);
            Assert.Empty(mesh.Normals);
            Assert.Empty(mesh.Uvs);
            Assert.Empty(mesh.Colors);
            Assert.Empty(mesh.Submesh0Triangles);
            Assert.Empty(mesh.Submesh1Triangles);
            Assert.Equal(1, mesh.SubmeshCount);
            Assert.Equal(0, mesh.Diagnostics.OpaquePixelCount);
        }

        [Fact]
        public void DeterministicHash_IsIdenticalAcrossRepeatedRuns()
        {
            var alpha = new byte[16];
            alpha[5] = 255;
            alpha[6] = 255;
            alpha[9] = 255;
            var mask = new PixelMask(4, 4, alpha);
            var options = MesherOptions.Default;

            MeshData meshA = SolidSpriteMesher.Generate(in mask, in options);
            MeshData meshB = SolidSpriteMesher.Generate(in mask, in options);

            string hashA = SolidSpriteMesher.ComputeDeterministicHash(in meshA);
            string hashB = SolidSpriteMesher.ComputeDeterministicHash(in meshB);

            Assert.Equal(64, hashA.Length);
            Assert.Equal(hashA, hashB);
            Assert.Equal(meshA.Vertices.Length, meshA.Normals.Length);
            Assert.Equal(meshA.Vertices.Length, meshA.Uvs.Length);
            Assert.Equal(meshA.Vertices.Length, meshA.Colors.Length);
        }

        [Fact]
        public void SplitSideSubmesh_ControlsSubmeshCountAndPartitions()
        {
            var alpha = new byte[] { 255 };
            var mask = new PixelMask(1, 1, alpha);

            var singleOptions = MesherOptions.Default;
            singleOptions.SplitSideSubmesh = false;
            MeshData single = SolidSpriteMesher.Generate(in mask, in singleOptions);

            Assert.Equal(1, single.SubmeshCount);
            Assert.NotEmpty(single.Submesh0Triangles);
            Assert.Empty(single.Submesh1Triangles);

            var splitOptions = MesherOptions.Default;
            splitOptions.SplitSideSubmesh = true;
            MeshData split = SolidSpriteMesher.Generate(in mask, in splitOptions);

            Assert.Equal(2, split.SubmeshCount);
            Assert.NotEmpty(split.Submesh0Triangles);
            Assert.NotEmpty(split.Submesh1Triangles);
        }

        [Fact]
        public void InvalidOptions_ThrowArgumentOutOfRangeException()
        {
            var mask = new PixelMask(1, 1, new byte[] { 255 });

            var badDepth = MesherOptions.Default;
            badDepth.ExtrusionDepth = 0f;
            Assert.Throws<ArgumentOutOfRangeException>(() => SolidSpriteMesher.Generate(in mask, in badDepth));

            var badPpu = MesherOptions.Default;
            badPpu.PixelsPerUnit = 0f;
            Assert.Throws<ArgumentOutOfRangeException>(() => SolidSpriteMesher.Generate(in mask, in badPpu));

            var badCutoff = MesherOptions.Default;
            badCutoff.AlphaCutoffByte = 0;
            Assert.Throws<ArgumentOutOfRangeException>(() => SolidSpriteMesher.Generate(in mask, in badCutoff));
        }
    }
}
