using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class DistanceFieldProofTests
    {
        [Fact]
        public void DistanceField_HybridMicroDetail_And_DisplacedProfiles_ExecuteRealPipeline()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            var rgba = new byte[w * h * 4];
            for (int y = 2; y < h - 2; y++)
            {
                for (int x = 2; x < w - 2; x++)
                {
                    int idx = y * w + x;
                    alpha[idx] = 255;
                    byte v = (x == 8 && y == 8) ? (byte)255 : (byte)110;
                    rgba[idx * 4 + 0] = v;
                    rgba[idx * 4 + 1] = v;
                    rgba[idx * 4 + 2] = v;
                    rgba[idx * 4 + 3] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            var opts = MesherOptions.Default;
            opts.Profile = ExtrusionProfile.Inflated;
            opts.BevelWidth = 0.5f;
            opts.ReliefStrength = 1.0f;
            opts.MicroDetailWeight = 0.25f;
            opts.RgbaBytes = rgba;

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);
            Assert.True(mesh.Vertices.Length > 0 && mesh.Vertices.Length < 32768);
            Assert.True(mesh.Submesh0Triangles.Length > 0);
        }

        [Fact]
        public void DisplacedCaps_XYBounds_MatchFlatCapsAndWallsExactly()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 2; y < 12; y++)
            {
                for (int x = 3; x < 11; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            foreach (PivotAlignmentMode pivot in new[] { PivotAlignmentMode.SpritePivot, PivotAlignmentMode.Center })
            {
                var flatOpts = MesherOptions.Default;
                flatOpts.PivotAlignment = pivot;
                flatOpts.Profile = ExtrusionProfile.Flat;
                MeshData flat = SolidSpriteMesher.Generate(in mask, in flatOpts);
                GetXyBounds(flat.Vertices, out float fMinX, out float fMaxX, out float fMinY, out float fMaxY);

                foreach (ExtrusionProfile profile in new[] { ExtrusionProfile.Beveled, ExtrusionProfile.Inflated })
                {
                    var dispOpts = MesherOptions.Default;
                    dispOpts.PivotAlignment = pivot;
                    dispOpts.Profile = profile;
                    dispOpts.BevelWidth = 0.5f;
                    dispOpts.ReliefStrength = 0.85f;
                    MeshData disp = SolidSpriteMesher.Generate(in mask, in dispOpts);
                    GetXyBounds(disp.Vertices, out float dMinX, out float dMaxX, out float dMinY, out float dMaxY);

                    Assert.InRange(MathF.Abs(dMinX - fMinX), 0f, 1e-4f);
                    Assert.InRange(MathF.Abs(dMaxX - fMaxX), 0f, 1e-4f);
                    Assert.InRange(MathF.Abs(dMinY - fMinY), 0f, 1e-4f);
                    Assert.InRange(MathF.Abs(dMaxY - fMaxY), 0f, 1e-4f);
                }
            }
        }

        [Fact]
        public void DisplacedCaps_TriangleWinding_MatchesOutwardNormalDirection()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 3; y < 13; y++)
            {
                for (int x = 3; x < 13; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            foreach (ExtrusionProfile profile in new[] { ExtrusionProfile.Beveled, ExtrusionProfile.Inflated })
            {
                var opts = MesherOptions.Default;
                opts.Profile = profile;
                opts.BevelWidth = 0.5f;
                opts.ReliefStrength = 0.85f;
                MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);

                int capTriIndices = mesh.Diagnostics.CapTriangleCount * 3;
                Assert.True(capTriIndices > 0);
                for (int t = 0; t < capTriIndices; t += 3)
                {
                    Vector3f v0 = mesh.Vertices[mesh.Submesh0Triangles[t]];
                    Vector3f v1 = mesh.Vertices[mesh.Submesh0Triangles[t + 1]];
                    Vector3f v2 = mesh.Vertices[mesh.Submesh0Triangles[t + 2]];
                    Vector3f n0 = mesh.Normals[mesh.Submesh0Triangles[t]];

                    float ex1 = v1.X - v0.X, ey1 = v1.Y - v0.Y, ez1 = v1.Z - v0.Z;
                    float ex2 = v2.X - v0.X, ey2 = v2.Y - v0.Y, ez2 = v2.Z - v0.Z;
                    float cx = ey1 * ez2 - ez1 * ey2;
                    float cy = ez1 * ex2 - ex1 * ez2;
                    float cz = ex1 * ey2 - ey1 * ex2;
                    float dot = cx * n0.X + cy * n0.Y + cz * n0.Z;
                    Assert.True(dot > 0f, $"Inverted cap triangle {t / 3} for {profile}: cross.z={cz}, normal.z={n0.Z}");
                }
            }
        }

        private static void GetXyBounds(Vector3f[] verts, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = float.MaxValue;
            maxX = float.MinValue;
            minY = float.MaxValue;
            maxY = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].X < minX) minX = verts[i].X;
                if (verts[i].X > maxX) maxX = verts[i].X;
                if (verts[i].Y < minY) minY = verts[i].Y;
                if (verts[i].Y > maxY) maxY = verts[i].Y;
            }
        }
    }
}
