using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class VisualPolishRegressionTests
    {
        [Fact]
        public void SmoothContour_ConcaveNotch_ForcesHardSideNormalWithoutPinching()
        {
            // Build a 32x32 shape with a gentle concave V-notch on the top edge (<= 40 deg turn)
            // so smooth normals would interpolate across the notch unless reflex detection splits it.
            const int w = 32;
            const int h = 32;
            var alpha = new byte[w * h];
            for (int y = 4; y < 28; y++)
            {
                for (int x = 4; x < 28; x++)
                {
                    // Carve a shallow V-notch at the top center (y >= 24, |x-16| < (y-22))
                    int dy = y - 22;
                    if (y >= 23 && Math.Abs(x - 16) <= dy)
                    {
                        continue;
                    }
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            var opts = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Bilinear,
                SmoothContours = true,
                PixelsPerUnit = 16f,
                SplitSideSubmesh = true,
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);
            Assert.True(mesh.Vertices.Length > 0);

            // At every concave corner, side-wall quad vertices must share the exact planar face normal
            // (all 4 vertices of each side quad around the notch must have identical normals, not averaged across the reflex crease).
            int[] sideTris = mesh.Submesh1Triangles;
            Assert.True(sideTris.Length >= 6);

            // Find the concave apex vertex inside the top V-notch (x in [0.85, 1.15], y in [1.3, 1.7] with minimum y)
            float minNotchY = float.MaxValue;
            for (int t = 0; t < sideTris.Length; t += 6)
            {
                Vector3f v0 = mesh.Vertices[sideTris[t]];
                Vector3f v1 = mesh.Vertices[sideTris[t + 1]];
                if (v0.X > 0.85f && v0.X < 1.15f && v0.Y > 1.3f && v0.Y < 1.7f)
                    minNotchY = Math.Min(minNotchY, v0.Y);
                if (v1.X > 0.85f && v1.X < 1.15f && v1.Y > 1.3f && v1.Y < 1.7f)
                    minNotchY = Math.Min(minNotchY, v1.Y);
            }
            Assert.True(minNotchY < 1.7f);

            int apexAveragedNormals = 0;
            for (int t = 0; t < sideTris.Length; t += 6)
            {
                int i0 = sideTris[t];
                int i1 = sideTris[t + 1];
                Vector3f p0 = mesh.Vertices[i0];
                Vector3f p1 = mesh.Vertices[i1];
                float dx = p1.X - p0.X;
                float dy = p1.Y - p0.Y;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6f) continue;
                float fx = dy / len;
                float fy = -dx / len;

                if (p0.X > 0.85f && p0.X < 1.15f && MathF.Abs(p0.Y - minNotchY) < 0.02f)
                {
                    Vector3f n0 = mesh.Normals[i0];
                    if (MathF.Abs(n0.X * fx + n0.Y * fy) < 0.999f) apexAveragedNormals++;
                }
                if (p1.X > 0.85f && p1.X < 1.15f && MathF.Abs(p1.Y - minNotchY) < 0.02f)
                {
                    Vector3f n1 = mesh.Normals[i1];
                    if (MathF.Abs(n1.X * fx + n1.Y * fy) < 0.999f) apexAveragedNormals++;
                }
            }

            Assert.Equal(0, apexAveragedNormals);
        }
    }
}
