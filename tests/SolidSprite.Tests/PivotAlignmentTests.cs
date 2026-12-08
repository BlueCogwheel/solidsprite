using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class PivotAlignmentTests
    {
        private static PixelMask MakeAsymmetricMask()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 4; y < 12; y++)
            {
                for (int x = 6; x < 14; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }
            return new PixelMask(w, h, alpha);
        }

        private static (float minX, float maxX, float minY, float maxY) BoundsXY(in MeshData mesh)
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (Vector3f v in mesh.Vertices)
            {
                if (v.X < minX) minX = v.X;
                if (v.X > maxX) maxX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Y > maxY) maxY = v.Y;
            }
            return (minX, maxX, minY, maxY);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PivotAlignment_Center_CentersXYBoundsWithinTolerance(bool smoothContours)
        {
            PixelMask mask = MakeAsymmetricMask();
            var opts = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = smoothContours ? UvFilterMode.Bilinear : UvFilterMode.Point,
                SmoothContours = smoothContours,
                PivotAlignment = PivotAlignmentMode.Center,
                PixelsPerUnit = 16f
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);
            Assert.True(mesh.Vertices.Length > 0);
            var (minX, maxX, minY, maxY) = BoundsXY(in mesh);
            Assert.True(MathF.Abs(0.5f * (minX + maxX)) <= 1e-5f);
            Assert.True(MathF.Abs(0.5f * (minY + maxY)) <= 1e-5f);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PivotAlignment_BottomCenter_GroundsMinYToZeroWithinTolerance(bool smoothContours)
        {
            PixelMask mask = MakeAsymmetricMask();
            var opts = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = smoothContours ? UvFilterMode.Bilinear : UvFilterMode.Point,
                SmoothContours = smoothContours,
                PivotAlignment = PivotAlignmentMode.BottomCenter,
                PixelsPerUnit = 16f
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);
            Assert.True(mesh.Vertices.Length > 0);
            var (minX, maxX, minY, _) = BoundsXY(in mesh);
            Assert.True(MathF.Abs(0.5f * (minX + maxX)) <= 1e-5f);
            Assert.True(MathF.Abs(minY) <= 1e-5f);
        }
    }
}
