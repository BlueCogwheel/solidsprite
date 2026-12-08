using System;
using System.Collections.Generic;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public sealed class Slice14ContractTests
    {
        private const float UvTolerance = 1e-4f;

        private static PixelMask CreateAsymmetric8x8Mask(out byte[] rgbaBytes)
        {
            const int width = 8;
            const int height = 8;
            var alpha = new byte[width * height];
            rgbaBytes = new byte[width * height * 4];

            // Asymmetric L-shaped silhouette inside [1..6] x [1..6] so front and mirrored back differ.
            for (int y = 1; y < 7; y++)
            {
                for (int x = 1; x < 7; x++)
                {
                    bool solid = x <= 2 || y <= 2;
                    if (solid)
                    {
                        int idx = y * width + x;
                        alpha[idx] = 255;
                        rgbaBytes[idx * 4 + 0] = (byte)(30 + x * 30);
                        rgbaBytes[idx * 4 + 1] = (byte)(40 + y * 30);
                        rgbaBytes[idx * 4 + 2] = 180;
                        rgbaBytes[idx * 4 + 3] = 255;
                    }
                }
            }

            return new PixelMask(width, height, alpha);
        }

        private static PixelMask CreateAsymmetric4x4Mask(out byte[] rgbaBytes)
        {
            const int width = 4;
            const int height = 4;
            var alpha = new byte[width * height];
            rgbaBytes = new byte[width * height * 4];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    // Asymmetric corner-cut block: missing top-right (3,3) and (3,2)
                    bool solid = !(x == 3 && y >= 2);
                    if (solid)
                    {
                        int idx = y * width + x;
                        alpha[idx] = 255;
                        rgbaBytes[idx * 4 + 0] = (byte)(60 + x * 40);
                        rgbaBytes[idx * 4 + 1] = (byte)(80 + y * 40);
                        rgbaBytes[idx * 4 + 2] = 200;
                        rgbaBytes[idx * 4 + 3] = 255;
                    }
                }
            }

            return new PixelMask(width, height, alpha);
        }

        private static AffineUvTransform CreateSubRectTransform(
            float uMin, float vMin, float uSize, float vSize, int texWidth, int texHeight)
        {
            return new AffineUvTransform(
                uSize / texWidth,
                0f,
                0f,
                vSize / texHeight,
                uMin,
                vMin,
                0f);
        }

        private static int[] GetAllTriangles(in MeshData mesh)
        {
            var all = new List<int>(
                (mesh.Submesh0Triangles?.Length ?? 0) +
                (mesh.Submesh1Triangles?.Length ?? 0) +
                (mesh.Submesh2Triangles?.Length ?? 0));
            if (mesh.Submesh0Triangles != null) all.AddRange(mesh.Submesh0Triangles);
            if (mesh.Submesh1Triangles != null) all.AddRange(mesh.Submesh1Triangles);
            if (mesh.Submesh2Triangles != null) all.AddRange(mesh.Submesh2Triangles);
            return all.ToArray();
        }

        private static List<int> CollectBackCapVertexIndices(in MeshData mesh)
        {
            var indices = new List<int>();
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                if (mesh.Vertices[i].Z > 1e-5f && mesh.Normals[i].Z > 0.1f)
                {
                    indices.Add(i);
                }
            }
            return indices;
        }

        private static (double expectedU, double expectedV) EvalExpectedBackUv(
            double px, double py, int width, int height, int backWidth, int backHeight, in AffineUvTransform backAtlas)
        {
            double scaleX = backWidth / Math.Max(1.0, (double)width);
            double scaleY = backHeight / Math.Max(1.0, (double)height);
            double pxBack = (width - px) * scaleX;
            double pyBack = py * scaleY;
            double u = backAtlas.M00 * pxBack + backAtlas.M01 * pyBack + backAtlas.Bx;
            double v = backAtlas.M10 * pxBack + backAtlas.M11 * pyBack + backAtlas.By;
            return (u, v);
        }

        /// <summary>Scenario ID: AC-1 (EQ-BACK-UV-MIRROR-1) — Greedy and Earcut back-cap UVs mirror X and use BackAtlasTransform.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BackCapUvs_AreMirroredInX_AndMappedThroughBackAtlasTransform_GreedyAndEarcut(bool useEarcutCaps)
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.25f, 0.125f, 0.5f, 0.5f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                UseEarcutCaps = useEarcutCaps,
                SmoothContours = false,
                SplitSideSubmesh = false,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);
            List<int> backVerts = CollectBackCapVertexIndices(in mesh);
            Assert.NotEmpty(backVerts);

            // Derive front (px, py) from front cap vertices' UVs (which use [0,1] frontAtlas) at matching (X, Y)
            var frontPxByXY = new Dictionary<(int xKey, int yKey), (double px, double py)>();
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                if (mesh.Vertices[i].Z < -1e-5f && mesh.Normals[i].Z < -0.5f)
                {
                    int xKey = (int)Math.Round(mesh.Vertices[i].X * 1000.0);
                    int yKey = (int)Math.Round(mesh.Vertices[i].Y * 1000.0);
                    frontPxByXY[(xKey, yKey)] = (mesh.Uvs[i].X * 8.0, mesh.Uvs[i].Y * 8.0);
                }
            }
            Assert.NotEmpty(frontPxByXY);

            foreach (int idx in backVerts)
            {
                Vector2f uv = mesh.Uvs[idx];
                Assert.InRange(uv.X, 0.25f - UvTolerance, 0.75f + UvTolerance);
                Assert.InRange(uv.Y, 0.125f - UvTolerance, 0.625f + UvTolerance);

                int xKey = (int)Math.Round(mesh.Vertices[idx].X * 1000.0);
                int yKey = (int)Math.Round(mesh.Vertices[idx].Y * 1000.0);
                Assert.True(frontPxByXY.TryGetValue((xKey, yKey), out var frontPx),
                    $"Missing matching front cap vertex for back vertex at ({mesh.Vertices[idx].X}, {mesh.Vertices[idx].Y})");

                (double expectedU, double expectedV) = EvalExpectedBackUv(
                    frontPx.px, frontPx.py, 8, 8, 8, 8, in backAtlas);

                Assert.True(Math.Abs(uv.X - expectedU) <= UvTolerance,
                    $"Back UV.X {uv.X} deviated from mirrored expected {expectedU}");
                Assert.True(Math.Abs(uv.Y - expectedV) <= UvTolerance,
                    $"Back UV.Y {uv.Y} deviated from expected {expectedV}");
            }
        }

        /// <summary>Scenario ID: AC-1 (EQ-BACK-UV-MIRROR-1) — Different BackWidth/BackHeight scaling preserves mirrored UVs.</summary>
        [Fact]
        public void BackCapUvs_ScaleCorrectly_WhenBackDimensionsDifferFromFront()
        {
            var mask = CreateAsymmetric4x4Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 4, 4);
            var backAtlas = CreateSubRectTransform(0.1f, 0.2f, 0.5f, 0.5f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.25f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                UseEarcutCaps = false,
                SmoothContours = false,
                SplitSideSubmesh = false,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);
            List<int> backVerts = CollectBackCapVertexIndices(in mesh);
            Assert.NotEmpty(backVerts);

            var frontPxByXY = new Dictionary<(int, int), (double px, double py)>();
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                if (mesh.Vertices[i].Z < -1e-5f && mesh.Normals[i].Z < -0.5f)
                {
                    frontPxByXY[((int)Math.Round(mesh.Vertices[i].X * 1000.0), (int)Math.Round(mesh.Vertices[i].Y * 1000.0))] =
                        (mesh.Uvs[i].X * 4.0, mesh.Uvs[i].Y * 4.0);
                }
            }

            foreach (int idx in backVerts)
            {
                Vector2f uv = mesh.Uvs[idx];
                Assert.InRange(uv.X, 0.1f - UvTolerance, 0.6f + UvTolerance);
                Assert.InRange(uv.Y, 0.2f - UvTolerance, 0.7f + UvTolerance);

                var key = ((int)Math.Round(mesh.Vertices[idx].X * 1000.0), (int)Math.Round(mesh.Vertices[idx].Y * 1000.0));
                Assert.True(frontPxByXY.TryGetValue(key, out var frontPx));

                (double expectedU, double expectedV) = EvalExpectedBackUv(
                    frontPx.px, frontPx.py, 4, 4, 8, 8, in backAtlas);

                Assert.True(Math.Abs(uv.X - expectedU) <= 2e-3f,
                    $"Scaled Back UV.X {uv.X} deviated from expected {expectedU}");
                Assert.True(Math.Abs(uv.Y - expectedV) <= 2e-3f,
                    $"Scaled Back UV.Y {uv.Y} deviated from expected {expectedV}");
            }
        }

        /// <summary>Scenario ID: AC-1 (EQ-BACK-UV-MIRROR-1) — Smooth and displaced profile modes mirror back-cap UVs.</summary>
        [Theory]
        [InlineData(true, ExtrusionProfile.Flat)]
        [InlineData(false, ExtrusionProfile.Beveled)]
        [InlineData(false, ExtrusionProfile.Inflated)]
        public void BackCapUvs_AreMirroredInX_AcrossSmoothAndDisplacedModes(bool smoothContours, ExtrusionProfile profile)
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.25f, 0.125f, 0.5f, 0.5f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Bilinear,
                UseEarcutCaps = false,
                SmoothContours = smoothContours,
                Profile = profile,
                SplitSideSubmesh = false,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);
            List<int> backVerts = CollectBackCapVertexIndices(in mesh);
            Assert.NotEmpty(backVerts);

            float minX = float.MaxValue, maxX = float.MinValue;
            float uAtMinX = 0f, uAtMaxX = 0f;

            foreach (int idx in backVerts)
            {
                Vector2f uv = mesh.Uvs[idx];
                Assert.InRange(uv.X, 0.25f - UvTolerance, 0.75f + UvTolerance);
                Assert.InRange(uv.Y, 0.125f - UvTolerance, 0.625f + UvTolerance);

                float x = mesh.Vertices[idx].X;
                if (x < minX) { minX = x; uAtMinX = uv.X; }
                if (x > maxX) { maxX = x; uAtMaxX = uv.X; }
            }

            // Mirrored X means smaller world X maps to larger back UV.X
            Assert.True(maxX > minX);
            Assert.True(uAtMinX > uAtMaxX,
                $"Expected mirrored back UV.X: uAtMinX ({uAtMinX}) should be > uAtMaxX ({uAtMaxX})");
        }

        /// <summary>Scenario ID: AC-4 — SameBackTexture=true and SplitSideSubmesh=false emits 1 submesh with mirrored back UVs.</summary>
        [Fact]
        public void SubmeshRouting_SameBackTexture_NoSplit_EmitsSingleSubmesh()
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 0.5f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.5f, 0f, 0.5f, 1f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = false,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = true,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);

            Assert.Equal(1, mesh.SubmeshCount);
            Assert.NotEmpty(mesh.Submesh0Triangles);
            Assert.Empty(mesh.Submesh1Triangles ?? Array.Empty<int>());
            Assert.Empty(mesh.Submesh2Triangles ?? Array.Empty<int>());

            List<int> backVerts = CollectBackCapVertexIndices(in mesh);
            Assert.NotEmpty(backVerts);
            foreach (int idx in backVerts)
            {
                Assert.InRange(mesh.Uvs[idx].X, 0.5f - UvTolerance, 1.0f + UvTolerance);
            }
        }

        /// <summary>Scenario ID: AC-4 — SameBackTexture=false and SplitSideSubmesh=false routes back-cap triangles to Submesh1.</summary>
        [Fact]
        public void SubmeshRouting_DifferentBackTexture_NoSplit_EmitsTwoSubmeshes()
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = false,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);

            Assert.Equal(2, mesh.SubmeshCount);
            Assert.NotEmpty(mesh.Submesh0Triangles);
            Assert.NotEmpty(mesh.Submesh1Triangles);
            Assert.Empty(mesh.Submesh2Triangles ?? Array.Empty<int>());

            foreach (int triIdx in mesh.Submesh1Triangles)
            {
                Assert.True(mesh.Vertices[triIdx].Z > 1e-5f,
                    $"Submesh1 (back-cap) referenced non-back vertex at Z={mesh.Vertices[triIdx].Z}");
            }
        }

        /// <summary>Scenario ID: AC-4 — SameBackTexture=false and SplitSideSubmesh=true emits 3 submeshes (Front, Sides, Back).</summary>
        [Fact]
        public void SubmeshRouting_DifferentBackTexture_WithSplitSides_EmitsThreeSubmeshes()
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.25f, 0.25f, 0.5f, 0.5f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = true,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);

            Assert.Equal(3, mesh.SubmeshCount);
            Assert.NotEmpty(mesh.Submesh0Triangles);
            Assert.NotEmpty(mesh.Submesh1Triangles);
            Assert.NotNull(mesh.Submesh2Triangles);
            Assert.NotEmpty(mesh.Submesh2Triangles);

            foreach (int triIdx in mesh.Submesh0Triangles)
            {
                Assert.True(mesh.Vertices[triIdx].Z < -1e-5f,
                    $"Submesh0 (front) referenced non-front vertex at Z={mesh.Vertices[triIdx].Z}");
            }

            foreach (int triIdx in mesh.Submesh2Triangles)
            {
                Assert.True(mesh.Vertices[triIdx].Z > 1e-5f,
                    $"Submesh2 (back-cap) referenced non-back vertex at Z={mesh.Vertices[triIdx].Z}");
            }
        }

        /// <summary>Scenario ID: AC-4 — SameBackTexture=true and SplitSideSubmesh=true emits 2 submeshes (Front+Back, Sides).</summary>
        [Fact]
        public void SubmeshRouting_SameBackTexture_WithSplitSides_EmitsTwoSubmeshes()
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 0.5f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.5f, 0f, 0.5f, 1f, 8, 8);

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = true,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = true,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in options, in frontAtlas);

            Assert.Equal(2, mesh.SubmeshCount);
            Assert.NotEmpty(mesh.Submesh0Triangles);
            Assert.NotEmpty(mesh.Submesh1Triangles);
            Assert.Empty(mesh.Submesh2Triangles ?? Array.Empty<int>());

            bool hasFrontInSubmesh0 = false;
            bool hasBackInSubmesh0 = false;
            foreach (int triIdx in mesh.Submesh0Triangles)
            {
                if (mesh.Vertices[triIdx].Z < -1e-5f) hasFrontInSubmesh0 = true;
                if (mesh.Vertices[triIdx].Z > 1e-5f)
                {
                    hasBackInSubmesh0 = true;
                    Assert.InRange(mesh.Uvs[triIdx].X, 0.5f - UvTolerance, 1.0f + UvTolerance);
                }
            }
            Assert.True(hasFrontInSubmesh0);
            Assert.True(hasBackInSubmesh0);
        }

        /// <summary>Scenario ID: AC-5 — Back-atlas generation is deterministic and conserves total triangles across all 3 submeshes.</summary>
        [Fact]
        public void BackAtlasGeneration_IsDeterministic_AndConservesTrianglesAcrossAllSubmeshes()
        {
            var mask = CreateAsymmetric8x8Mask(out byte[] rgbaBytes);
            var frontAtlas = CreateSubRectTransform(0f, 0f, 1f, 1f, 8, 8);
            var backAtlas = CreateSubRectTransform(0.25f, 0.25f, 0.5f, 0.5f, 8, 8);

            var baselineOptions = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = true,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = false
            };

            var backOptions = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                SplitSideSubmesh = true,
                PixelsPerUnit = 16f,
                RgbaBytes = rgbaBytes,
                HasBackAtlas = true,
                SameBackTexture = false,
                BackAtlasTransform = backAtlas,
                BackWidth = 8,
                BackHeight = 8
            };

            MeshData baseline = SolidSpriteMesher.Generate(in mask, in baselineOptions, in frontAtlas);
            MeshData run1 = SolidSpriteMesher.Generate(in mask, in backOptions, in frontAtlas);
            MeshData run2 = SolidSpriteMesher.Generate(in mask, in backOptions, in frontAtlas);

            Assert.Equal(3, run1.SubmeshCount);
            Assert.NotNull(run1.Submesh2Triangles);
            Assert.NotEmpty(run1.Submesh2Triangles);

            Assert.Equal(run1.Vertices, run2.Vertices);
            Assert.Equal(run1.Normals, run2.Normals);
            Assert.Equal(run1.Uvs, run2.Uvs);
            Assert.Equal(run1.Colors, run2.Colors);
            Assert.Equal(run1.Submesh0Triangles, run2.Submesh0Triangles);
            Assert.Equal(run1.Submesh1Triangles, run2.Submesh1Triangles);
            Assert.Equal(run1.Submesh2Triangles, run2.Submesh2Triangles);

            int[] baselineAll = GetAllTriangles(in baseline);
            int[] run1All = GetAllTriangles(in run1);
            Assert.Equal(0, run1All.Length % 3);
            Assert.Equal(baselineAll.Length, run1All.Length);
        }

        [Theory]
        [InlineData("CON", "_CON")]
        [InlineData("nul", "_nul")]
        [InlineData("COM1", "_COM1")]
        [InlineData("lpt9", "_lpt9")]
        [InlineData("hero...", "hero")]
        [InlineData("foo/bar", "foo_bar")]
        public void SanitizeAssetName_GuardsWindowsReservedDeviceNamesAndTrailingDots(string raw, string expected)
        {
            Assert.Equal(expected, SolidSprite.Editor.AssetBaker.SanitizeAssetName(raw));
        }
    }
}
