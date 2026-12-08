using System;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public class Slice10ContractTests
    {
        private static float[] ComputeBruteForceEdt(in PixelMask mask)
        {
            int w = mask.Width;
            int h = mask.Height;
            var result = new float[w * h];
            if (w <= 0 || h <= 0)
            {
                return result;
            }

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (mask.Alpha[idx] == 0)
                    {
                        result[idx] = 0f;
                        continue;
                    }

                    float minDistSq = float.MaxValue;
                    for (int qy = 0; qy < h; qy++)
                    {
                        for (int qx = 0; qx < w; qx++)
                        {
                            if (mask.Alpha[qy * w + qx] == 0)
                            {
                                float dx = x - qx;
                                float dy = y - qy;
                                float dSq = dx * dx + dy * dy;
                                if (dSq < minDistSq)
                                {
                                    minDistSq = dSq;
                                }
                            }
                        }
                    }

                    result[idx] = minDistSq == float.MaxValue ? 0f : MathF.Sqrt(minDistSq);
                }
            }

            return result;
        }

        [Fact]
        public void ComputeExactEdt_MatchesBruteForce_On12x12Rectangle()
        {
            const int w = 12;
            const int h = 12;
            var alpha = new byte[w * h];
            for (int y = 2; y <= 9; y++)
            {
                for (int x = 2; x <= 9; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            float[] edt = DistanceField2D.ComputeExactEdt(in mask);
            float[] bf = ComputeBruteForceEdt(in mask);

            Assert.Equal(w * h, edt.Length);
            for (int i = 0; i < edt.Length; i++)
            {
                Assert.False(float.IsNaN(edt[i]));
                Assert.True(MathF.Abs(edt[i] - bf[i]) <= 1e-4f,
                    $"Mismatch at index {i}: edt={edt[i]}, bf={bf[i]}");
            }
        }

        [Fact]
        public void ComputeExactEdt_MatchesBruteForce_OnHollowRing()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 2; y <= 13; y++)
            {
                for (int x = 2; x <= 13; x++)
                {
                    bool inHole = x >= 6 && x <= 9 && y >= 6 && y <= 9;
                    if (!inHole)
                    {
                        alpha[y * w + x] = 255;
                    }
                }
            }

            var mask = new PixelMask(w, h, alpha);
            float[] edt = DistanceField2D.ComputeExactEdt(in mask);
            float[] bf = ComputeBruteForceEdt(in mask);

            Assert.Equal(w * h, edt.Length);
            for (int i = 0; i < edt.Length; i++)
            {
                Assert.False(float.IsNaN(edt[i]));
                Assert.True(MathF.Abs(edt[i] - bf[i]) <= 1e-4f,
                    $"Ring mismatch at index {i}: edt={edt[i]}, bf={bf[i]}");
            }
        }

        [Fact]
        public void ComputeExactEdt_Handles1pxAndEmptyMasksSafely()
        {
            var singlePx = new PixelMask(1, 1, new byte[] { 255 });
            float[] singleEdt = DistanceField2D.ComputeExactEdt(in singlePx);
            Assert.Single(singleEdt);
            Assert.False(float.IsNaN(singleEdt[0]) || float.IsInfinity(singleEdt[0]));
            Assert.True(singleEdt[0] >= 0f);

            var emptyAllZero = new PixelMask(4, 4, new byte[16]);
            float[] zeroEdt = DistanceField2D.ComputeExactEdt(in emptyAllZero);
            Assert.Equal(16, zeroEdt.Length);
            for (int i = 0; i < zeroEdt.Length; i++)
            {
                Assert.Equal(0f, zeroEdt[i]);
            }

            var emptyZeroDim = new PixelMask(0, 0, Array.Empty<byte>());
            float[] zeroDimEdt = DistanceField2D.ComputeExactEdt(in emptyZeroDim);
            Assert.Empty(zeroDimEdt);
        }

        [Fact]
        public void EvaluateProfileHeight_MatchesExactEquations()
        {
            const float radius = 4f;

            Assert.Equal(0f, DistanceField2D.EvaluateProfileHeight(0f, radius, ExtrusionProfile.Flat), 5);
            Assert.Equal(0f, DistanceField2D.EvaluateProfileHeight(2f, radius, ExtrusionProfile.Flat), 5);
            Assert.Equal(0f, DistanceField2D.EvaluateProfileHeight(10f, radius, ExtrusionProfile.Flat), 5);

            Assert.Equal(0f, DistanceField2D.EvaluateProfileHeight(0f, radius, ExtrusionProfile.Beveled), 5);
            Assert.Equal(0.5f, DistanceField2D.EvaluateProfileHeight(2f, radius, ExtrusionProfile.Beveled), 5);
            Assert.Equal(1f, DistanceField2D.EvaluateProfileHeight(4f, radius, ExtrusionProfile.Beveled), 5);
            Assert.Equal(1f, DistanceField2D.EvaluateProfileHeight(8f, radius, ExtrusionProfile.Beveled), 5);

            float expectedQuarter = MathF.Sqrt(16f - 9f) / 4f; // d=1, R=4 => sqrt(4^2 - (4-1)^2)/4
            float expectedHalf = MathF.Sqrt(16f - 4f) / 4f;    // d=2, R=4 => sqrt(4^2 - (4-2)^2)/4
            Assert.Equal(0f, DistanceField2D.EvaluateProfileHeight(0f, radius, ExtrusionProfile.Inflated), 5);
            Assert.Equal(expectedQuarter, DistanceField2D.EvaluateProfileHeight(1f, radius, ExtrusionProfile.Inflated), 4);
            Assert.Equal(expectedHalf, DistanceField2D.EvaluateProfileHeight(2f, radius, ExtrusionProfile.Inflated), 4);
            Assert.Equal(1f, DistanceField2D.EvaluateProfileHeight(4f, radius, ExtrusionProfile.Inflated), 5);
            Assert.Equal(1f, DistanceField2D.EvaluateProfileHeight(9f, radius, ExtrusionProfile.Inflated), 5);

            // Guard against zero radius divide-by-zero
            float safeZeroR = DistanceField2D.EvaluateProfileHeight(2f, 0f, ExtrusionProfile.Inflated);
            Assert.False(float.IsNaN(safeZeroR) || float.IsInfinity(safeZeroR));
        }

        [Fact]
        public void BuildHybridHeightField_InkGatedLuminance_ProtectsDarkOutlinesAndScalesBrightDetail()
        {
            const int w = 9;
            const int h = 9;
            const float radius = 2f;
            int cx = 4;
            int cy = 4;
            int centerIdx = cy * w + cx;

            // Uniform interior distance >= radius so macro height is 1.0f at center
            var edt = new float[w * h];
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    edt[y * w + x] = 3f;
                }
            }

            // 1) Dark outline pixel (Y_rec709 < 0.08) surrounded by mid-gray must NOT dent below macro height
            var darkOutlineRgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                darkOutlineRgba[i * 4 + 0] = 128;
                darkOutlineRgba[i * 4 + 1] = 128;
                darkOutlineRgba[i * 4 + 2] = 128;
                darkOutlineRgba[i * 4 + 3] = 255;
            }
            darkOutlineRgba[centerIdx * 4 + 0] = 10;
            darkOutlineRgba[centerIdx * 4 + 1] = 10;
            darkOutlineRgba[centerIdx * 4 + 2] = 10;

            float[] darkField = DistanceField2D.BuildHybridHeightField(
                edt, w, h, radius, ExtrusionProfile.Beveled, darkOutlineRgba, 0.5f);
            float macroCenter = DistanceField2D.EvaluateProfileHeight(edt[centerIdx], radius, ExtrusionProfile.Beveled);

            Assert.True(MathF.Abs(darkField[centerIdx] - macroCenter) <= 1e-4f,
                $"Dark outline dented macro height: got {darkField[centerIdx]}, expected {macroCenter}");

            // 2) Bright interior detail (Y_rec709 > 0.25) modulates height proportionally to microDetailWeight
            var brightDetailRgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                brightDetailRgba[i * 4 + 0] = 100;
                brightDetailRgba[i * 4 + 1] = 100;
                brightDetailRgba[i * 4 + 2] = 100;
                brightDetailRgba[i * 4 + 3] = 255;
            }
            brightDetailRgba[centerIdx * 4 + 0] = 255;
            brightDetailRgba[centerIdx * 4 + 1] = 255;
            brightDetailRgba[centerIdx * 4 + 2] = 255;

            float[] detailW1 = DistanceField2D.BuildHybridHeightField(
                edt, w, h, radius, ExtrusionProfile.Beveled, brightDetailRgba, 0.2f);
            float[] detailW2 = DistanceField2D.BuildHybridHeightField(
                edt, w, h, radius, ExtrusionProfile.Beveled, brightDetailRgba, 0.4f);

            float delta1 = detailW1[centerIdx] - macroCenter;
            float delta2 = detailW2[centerIdx] - macroCenter;

            Assert.True(delta1 > 1e-3f, $"Expected positive micro-detail bump, got {delta1}");
            Assert.True(MathF.Abs(delta2 - 2f * delta1) <= 1e-4f,
                $"Micro-detail must scale proportionally with weight: delta1={delta1}, delta2={delta2}");
        }

        [Fact]
        public void ComputeSobelNormal_UnitLength_NoNaNsOnCliffs_AndFlipParity()
        {
            const int w = 7;
            const int h = 7;
            var cliffField = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 3; x < w; x++)
                {
                    cliffField[y * w + x] = 100f;
                }
            }

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector3f nFront = DistanceField2D.ComputeSobelNormal(cliffField, w, h, x, y, 5.0f, 1.0f);
                    Vector3f nBack = DistanceField2D.ComputeSobelNormal(cliffField, w, h, x, y, 5.0f, -1.0f);

                    Assert.False(float.IsNaN(nFront.X) || float.IsNaN(nFront.Y) || float.IsNaN(nFront.Z));
                    Assert.False(float.IsNaN(nBack.X) || float.IsNaN(nBack.Y) || float.IsNaN(nBack.Z));

                    float lenFront = MathF.Sqrt(nFront.X * nFront.X + nFront.Y * nFront.Y + nFront.Z * nFront.Z);
                    float lenBack = MathF.Sqrt(nBack.X * nBack.X + nBack.Y * nBack.Y + nBack.Z * nBack.Z);

                    Assert.True(MathF.Abs(lenFront - 1.0f) <= 1e-4f, $"Non-unit front normal: {lenFront}");
                    Assert.True(MathF.Abs(lenBack - 1.0f) <= 1e-4f, $"Non-unit back normal: {lenBack}");
                    Assert.True(MathF.Abs(nFront.Z + nBack.Z) <= 1e-5f,
                        $"Expected symmetric Z flip parity: front={nFront.Z}, back={nBack.Z}");
                }
            }
        }

        [Fact]
        public void ComputeCreviceAo_BoundaryValues_EdgeAndBaseAreDarker()
        {
            const float radius = 4f;

            float edgeUpper = DistanceField2D.ComputeCreviceAo(0f, radius, 1.0f);
            float interiorUpper = DistanceField2D.ComputeCreviceAo(radius, radius, 1.0f);
            Assert.True(edgeUpper < interiorUpper, $"Expected edge AO ({edgeUpper}) < interior AO ({interiorUpper})");
            Assert.Equal(0.55f, edgeUpper, 4);
            Assert.Equal(1.0f, interiorUpper, 4);

            float baseInterior = DistanceField2D.ComputeCreviceAo(radius, radius, 0f);
            Assert.True(baseInterior < interiorUpper, $"Expected base AO ({baseInterior}) < upper AO ({interiorUpper})");
            Assert.Equal(0.72f, baseInterior, 4);
        }

        [Theory]
        [InlineData(ExtrusionProfile.Beveled)]
        [InlineData(ExtrusionProfile.Inflated)]
        public void MesherGenerate_DisplacedProfiles_DisplaceZ_StayUnder32k_WatertightSeam_AndPackAo(ExtrusionProfile profile)
        {
            const int w = 24;
            const int h = 24;
            var alpha = new byte[w * h];
            for (int y = 2; y < h - 2; y++)
            {
                for (int x = 2; x < w - 2; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            var opts = MesherOptions.Default;
            opts.Profile = profile;
            opts.ExtrusionDepth = 0.25f;
            opts.BevelWidth = 0.35f;
            opts.ReliefStrength = 1.0f;

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);

            Assert.True(mesh.Vertices.Length > 0);
            Assert.True(mesh.Vertices.Length < 32768);

            float halfDepth = opts.ExtrusionDepth * 0.5f;
            float maxAbsZ = 0f;
            bool hasFrontDisplaced = false;
            bool hasBackDisplaced = false;
            bool hasBoundarySeamZ = false;

            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                float z = mesh.Vertices[i].Z;
                float absZ = MathF.Abs(z);
                if (absZ > maxAbsZ)
                {
                    maxAbsZ = absZ;
                }

                if (z > halfDepth + 1e-4f)
                {
                    hasFrontDisplaced = true;
                }
                else if (z < -halfDepth - 1e-4f)
                {
                    hasBackDisplaced = true;
                }
                else if (MathF.Abs(absZ - halfDepth) <= 1e-5f)
                {
                    hasBoundarySeamZ = true;
                }
            }

            Assert.True(hasFrontDisplaced, $"{profile} must displace +Z cap beyond +{halfDepth}");
            Assert.True(hasBackDisplaced, $"{profile} must displace -Z cap beyond -{halfDepth}");
            Assert.True(hasBoundarySeamZ, $"{profile} boundary seam must align to ±{halfDepth} within 1e-5f");

            // Crevice AO packed in vertex color G < 255 near edges/base
            bool hasDarkenedAo = false;
            for (int i = 0; i < mesh.Colors.Length; i++)
            {
                if (mesh.Colors[i].G < 255)
                {
                    hasDarkenedAo = true;
                    break;
                }
            }
            Assert.True(hasDarkenedAo, $"{profile} must pack crevice AO (< 255) into vertex color G");

            // Verify large sprite stays < 32768 via adaptive gridStep
            const int bigW = 256;
            const int bigH = 256;
            var bigAlpha = new byte[bigW * bigH];
            for (int i = 0; i < bigAlpha.Length; i++)
            {
                bigAlpha[i] = 255;
            }
            var bigMask = new PixelMask(bigW, bigH, bigAlpha);
            MeshData bigMesh = SolidSpriteMesher.Generate(in bigMask, in opts);
            Assert.True(bigMesh.Vertices.Length < 32768,
                $"Large {bigW}x{bigH} displaced mesh exceeded 32768 vertices: {bigMesh.Vertices.Length}");
        }

        [Fact]
        public void MesherGenerate_FlatWithReliefStrength_BendsNormalsWithoutExtraTriangles()
        {
            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 2; y < h - 2; y++)
            {
                for (int x = 2; x < w - 2; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }

            var mask = new PixelMask(w, h, alpha);

            var flatOpts = MesherOptions.Default;
            flatOpts.Profile = ExtrusionProfile.Flat;
            flatOpts.ReliefStrength = 0f;
            MeshData flatMesh = SolidSpriteMesher.Generate(in mask, in flatOpts);

            var reliefOpts = MesherOptions.Default;
            reliefOpts.Profile = ExtrusionProfile.Flat;
            reliefOpts.BevelWidth = 0.4f;
            reliefOpts.ReliefStrength = 1.0f;
            MeshData reliefMesh = SolidSpriteMesher.Generate(in mask, in reliefOpts);

            Assert.Equal(flatMesh.Submesh0Triangles.Length, reliefMesh.Submesh0Triangles.Length);
            Assert.Equal(flatMesh.Submesh1Triangles.Length, reliefMesh.Submesh1Triangles.Length);

            bool hasBentCapNormal = false;
            for (int i = 0; i < reliefMesh.Normals.Length; i++)
            {
                Vector3f n = reliefMesh.Normals[i];
                // Cap normals have non-zero Z and bent X/Y away from pure (0,0,±1)
                if (MathF.Abs(n.Z) > 0.1f && (MathF.Abs(n.X) > 1e-3f || MathF.Abs(n.Y) > 1e-3f))
                {
                    hasBentCapNormal = true;
                    break;
                }
            }

            Assert.True(hasBentCapNormal, "Flat profile with ReliefStrength > 0 must bend cap normals away from (0,0,±1)");
        }
    }

    public class Slice11ContractTests
    {
        private static PixelMask MakeMask(int width, int height, byte[] alpha)
        {
            return new PixelMask(width, height, alpha);
        }

        private static double ReferenceProportionalDepth(int widthPx, int heightPx, double ppu, double depthRatio)
        {
            if (widthPx <= 0 || heightPx <= 0 || ppu <= 0.0)
            {
                return 0.008;
            }

            double w = widthPx / ppu;
            double h = heightPx / ppu;
            double maxDim = Math.Max(w, h);
            double minDim = Math.Min(w, h);
            double refDim = Math.Min(maxDim, 2.0 * minDim);
            double raw = refDim * depthRatio;
            return Math.Clamp(raw, 0.008, 0.40);
        }

        // Scenario ID: AC-3, EQ-DEPTH-1
        [Theory]
        [InlineData(32, 32, 32f, 0.08f)]
        [InlineData(64, 32, 32f, 0.08f)]
        [InlineData(256, 16, 16f, 0.08f)]
        [InlineData(16, 512, 16f, 0.10f)]
        [InlineData(4, 4, 100f, 0.08f)]
        [InlineData(1024, 1024, 16f, 0.25f)]
        public void ComputeProportionalDepth_MatchesDoubleReferenceAndClamps(
            int widthPx, int heightPx, float ppu, float depthRatio)
        {
            float actual = SolidSpriteMesher.ComputeProportionalDepth(widthPx, heightPx, ppu, depthRatio);
            double expected = ReferenceProportionalDepth(widthPx, heightPx, ppu, depthRatio);

            Assert.True(float.IsFinite(actual), $"Depth must be finite, got {actual}");
            Assert.InRange(actual, 0.008f, 0.40f);
            Assert.True(
                Math.Abs(actual - expected) <= 1e-5,
                $"Expected {expected:F6} within 1e-5f, got {actual:F6}");
        }

        // Edge Case Guard: 0-size or non-positive PPU without divide-by-zero
        [Theory]
        [InlineData(0, 32, 32f, 0.08f)]
        [InlineData(32, 0, 32f, 0.08f)]
        [InlineData(0, 0, 32f, 0.08f)]
        [InlineData(32, 32, 0f, 0.08f)]
        public void ComputeProportionalDepth_ZeroDimensionsOrPpu_GuardsWithoutNaN(
            int widthPx, int heightPx, float ppu, float depthRatio)
        {
            float actual = SolidSpriteMesher.ComputeProportionalDepth(widthPx, heightPx, ppu, depthRatio);
            Assert.True(float.IsFinite(actual), "Zero-dimension/PPU guard must not return NaN or Infinity");
            Assert.InRange(actual, 0.008f, 0.40f);
        }

        // Scenario ID: AC-1, AC-3, EQ-DESPECKLE-1
        [Fact]
        public void DespeckleMask_PrunesIsolatedDegreeZeroPixels_PreservesOrthoAndDiagonalStems()
        {
            const int w = 9;
            const int h = 9;
            const byte cutoff = 128;
            var alpha = new byte[w * h];

            // Degree-0 isolated speckles (must be removed)
            alpha[1 * w + 1] = 200;
            alpha[0 * w + 8] = 255;

            // 1px orthogonal horizontal stem at y=4, x=1..3 (must be preserved)
            alpha[4 * w + 1] = 255;
            alpha[4 * w + 2] = 255;
            alpha[4 * w + 3] = 255;

            // 1px 45-degree diagonal stem with zero orthogonal neighbors: (5,5), (6,6), (7,7) (must be preserved)
            alpha[5 * w + 5] = 220;
            alpha[6 * w + 6] = 220;
            alpha[7 * w + 7] = 220;

            var mask = MakeMask(w, h, alpha);
            byte[] cleaned = DistanceField2D.DespeckleMask(in mask, cutoff);

            Assert.Equal(w * h, cleaned.Length);

            // Isolated pixels removed
            Assert.True(cleaned[1 * w + 1] < cutoff, "Interior isolated 1px speckle must be pruned");
            Assert.True(cleaned[0 * w + 8] < cutoff, "Corner isolated 1px speckle must be pruned");

            // 1px orthogonal stem preserved
            Assert.Equal(255, cleaned[4 * w + 1]);
            Assert.Equal(255, cleaned[4 * w + 2]);
            Assert.Equal(255, cleaned[4 * w + 3]);

            // 1px 45-deg diagonal stem preserved
            Assert.Equal(220, cleaned[5 * w + 5]);
            Assert.Equal(220, cleaned[6 * w + 6]);
            Assert.Equal(220, cleaned[7 * w + 7]);
        }

        // Scenario ID: AC-1, EQ-DEHALO-1
        [Fact]
        public void DehaloBorderRgb_WashesMatteNeutralBorderPixels_LeavesSaturatedAndInteriorUnchanged()
        {
            const int w = 5;
            const int h = 5;
            const byte cutoff = 128;
            var rgba = new byte[w * h * 4];

            void SetPx(int x, int y, byte r, byte g, byte b, byte a)
            {
                int i = (y * w + x) * 4;
                rgba[i + 0] = r;
                rgba[i + 1] = g;
                rgba[i + 2] = b;
                rgba[i + 3] = a;
            }

            SetPx(2, 1, 128, 128, 128, 255);
            SetPx(1, 1, 210, 30, 30, 255);
            SetPx(3, 1, 190, 50, 30, 255);
            SetPx(2, 2, 200, 40, 60, 255);
            SetPx(1, 2, 220, 40, 40, 255);
            SetPx(2, 3, 100, 100, 100, 255);
            SetPx(3, 2, 100, 100, 100, 255);

            byte[] result = DistanceField2D.DehaloBorderRgb(rgba, w, h, cutoff);
            Assert.Equal(rgba.Length, result.Length);

            int targetIdx = (1 * w + 2) * 4;
            Assert.InRange(Math.Abs(result[targetIdx + 0] - 200), 0, 1);
            Assert.InRange(Math.Abs(result[targetIdx + 1] - 40), 0, 1);
            Assert.InRange(Math.Abs(result[targetIdx + 2] - 40), 0, 1);
            Assert.Equal(255, result[targetIdx + 3]);

            int satIdx = (2 * w + 1) * 4;
            Assert.Equal(220, result[satIdx + 0]);
            Assert.Equal(40, result[satIdx + 1]);
            Assert.Equal(40, result[satIdx + 2]);
            Assert.Equal(255, result[satIdx + 3]);
        }

        // Scenario ID: AC-2, EQ-SCHARR-1
        [Fact]
        public void SmoothHeightField3x3_MatchesSeparable121Over4Kernel()
        {
            const int w = 5;
            const int h = 5;
            var field = new float[w * h];
            field[2 * w + 2] = 16.0f;
            field[1 * w + 2] = 4.0f;

            float[] smoothed = DistanceField2D.SmoothHeightField3x3(field, w, h);
            Assert.Equal(field.Length, smoothed.Length);

            double expectedCenter = (4.0 * 16.0 + 2.0 * 4.0) / 16.0;
            Assert.True(
                Math.Abs(smoothed[2 * w + 2] - expectedCenter) <= 1e-5,
                $"Expected center {expectedCenter:F6}, got {smoothed[2 * w + 2]:F6}");

            var constant = new float[w * h];
            Array.Fill(constant, 3.25f);
            float[] smoothedConst = DistanceField2D.SmoothHeightField3x3(constant, w, h);
            Assert.True(Math.Abs(smoothedConst[2 * w + 2] - 3.25) <= 1e-5);
        }

        // Scenario ID: AC-2, EQ-SCHARR-1, Edge Case Guard (boundary Z == 0)
        [Fact]
        public void TaubinSmoothHeight_PreservesBoundaryZero_AndSmoothsInteriorWithoutCollapse()
        {
            const int w = 7;
            const int h = 7;
            var alpha = new byte[w * h];
            var height = new float[w * h];

            for (int y = 1; y <= 5; y++)
            {
                for (int x = 1; x <= 5; x++)
                {
                    alpha[y * w + x] = 255;
                    bool isBoundary = x == 1 || x == 5 || y == 1 || y == 5;
                    height[y * w + x] = isBoundary ? 0.0f : ((x == 3 && y == 3) ? 2.0f : 1.0f);
                }
            }

            var mask = MakeMask(w, h, alpha);
            float[] smoothed = DistanceField2D.TaubinSmoothHeight(height, in mask, iterations: 4, lambda: 0.33f, mu: -0.34f);

            Assert.Equal(height.Length, smoothed.Length);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    bool isTransparent = alpha[idx] == 0;
                    bool isBoundary = x == 1 || x == 5 || y == 1 || y == 5;
                    if (isTransparent || isBoundary)
                    {
                        Assert.True(
                            Math.Abs(smoothed[idx]) <= 1e-6f,
                            $"Boundary/transparent pixel ({x},{y}) must stay Z==0, got {smoothed[idx]}");
                    }
                }
            }

            float center = smoothed[3 * w + 3];
            Assert.InRange(center, 0.5f, 1.99f);
        }

        // Scenario ID: AC-2, EQ-SCHARR-1
        [Fact]
        public void ComputeScharrNormal_UnitLengthAndExactRampDirection()
        {
            const int w = 5;
            const int h = 5;
            var rampX = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    rampX[y * w + x] = x * 1.0f;
                }
            }

            const float strength = 2.0f;
            Vector3f nFront = DistanceField2D.ComputeScharrNormal(rampX, w, h, 2, 2, strength, 1.0f);
            double lenFront = Math.Sqrt(nFront.X * nFront.X + nFront.Y * nFront.Y + nFront.Z * nFront.Z);
            Assert.True(Math.Abs(lenFront - 1.0) <= 1e-4, $"Normal must be unit length, got {lenFront}");

            double invNorm = 1.0 / Math.Sqrt(strength * strength + 1.0);
            Assert.True(Math.Abs(nFront.X - (-strength * invNorm)) <= 1e-4);
            Assert.True(Math.Abs(nFront.Y) <= 1e-4);
            Assert.True(Math.Abs(nFront.Z - (1.0 * invNorm)) <= 1e-4);

            Vector3f nBack = DistanceField2D.ComputeScharrNormal(rampX, w, h, 2, 2, strength, -1.0f);
            double lenBack = Math.Sqrt(nBack.X * nBack.X + nBack.Y * nBack.Y + nBack.Z * nBack.Z);
            Assert.True(Math.Abs(lenBack - 1.0) <= 1e-4);
            Assert.True(nBack.Z < 0f, "zSign = -1 must orient Z normal backward");
        }

        // Scenario ID: AC-1, AC-2, AC-3, AC-5
        [Fact]
        public void MesherOptionsDefault_KeepsSlice11OptInFlagsFalse_AndGenerateAppliesPolishWhenEnabled()
        {
            var defaults = MesherOptions.Default;
            Assert.False(defaults.ProportionalDepth);
            Assert.False(defaults.DespeckleAlpha);
            Assert.False(defaults.DehaloBorder);
            Assert.False(defaults.TaubinSmoothRelief);
            Assert.True(Math.Abs(defaults.DepthRatio - 0.08f) <= 1e-5f);

            const int w = 16;
            const int h = 16;
            var alpha = new byte[w * h];
            for (int y = 3; y <= 12; y++)
            {
                for (int x = 3; x <= 12; x++)
                {
                    alpha[y * w + x] = 255;
                }
            }
            alpha[0] = 255;

            var mask = MakeMask(w, h, alpha);

            var optsNoDespeckle = MesherOptions.Default;
            optsNoDespeckle.PixelsPerUnit = 16f;
            optsNoDespeckle.ProportionalDepth = true;
            optsNoDespeckle.DepthRatio = 0.08f;
            optsNoDespeckle.DespeckleAlpha = false;
            optsNoDespeckle.Profile = ExtrusionProfile.Inflated;
            optsNoDespeckle.TaubinSmoothRelief = true;

            var optsFullPolish = optsNoDespeckle;
            optsFullPolish.DespeckleAlpha = true;
            optsFullPolish.DehaloBorder = true;

            MeshData meshRaw = SolidSpriteMesher.Generate(in mask, in optsNoDespeckle);
            MeshData meshPolishA = SolidSpriteMesher.Generate(in mask, in optsFullPolish);
            MeshData meshPolishB = SolidSpriteMesher.Generate(in mask, in optsFullPolish);

            Assert.True(meshPolishA.Vertices.Length > 0);
            Assert.Equal(meshPolishA.Vertices.Length, meshPolishA.Normals.Length);
            Assert.Equal(meshPolishA.Vertices.Length, meshPolishA.Uvs.Length);
            Assert.Equal(meshPolishA.Vertices.Length, meshPolishA.Colors.Length);

            Assert.True(
                meshPolishA.Submesh0Triangles.Length < meshRaw.Submesh0Triangles.Length,
                "DespeckleAlpha=true must prune the isolated 1px speckle geometry");

            Assert.Equal(meshPolishA.Vertices, meshPolishB.Vertices);
            Assert.Equal(meshPolishA.Normals, meshPolishB.Normals);
            Assert.Equal(meshPolishA.Uvs, meshPolishB.Uvs);
            Assert.Equal(meshPolishA.Submesh0Triangles, meshPolishB.Submesh0Triangles);

            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            for (int i = 0; i < meshPolishA.Vertices.Length; i++)
            {
                var v = meshPolishA.Vertices[i];
                var n = meshPolishA.Normals[i];
                var uv = meshPolishA.Uvs[i];

                Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z));
                double nLen = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                Assert.True(Math.Abs(nLen - 1.0) <= 1e-4, $"Vertex {i} normal not unit length: {nLen}");
                Assert.InRange(uv.X, 0f, 1f);
                Assert.InRange(uv.Y, 0f, 1f);

                if (v.Z < minZ) minZ = v.Z;
                if (v.Z > maxZ) maxZ = v.Z;
            }

            float expectedDepth = SolidSpriteMesher.ComputeProportionalDepth(w, h, 16f, 0.08f);
            Assert.True(maxZ - minZ >= expectedDepth - 1e-4f, "Extruded Z span must reflect ProportionalDepth");
        }
    }

    public sealed class Slice12ContractTests
    {
        private static PixelMask MakeMask(int width, int height, Action<byte[]> paintAlpha)
        {
            var alpha = new byte[width * height];
            paintAlpha(alpha);
            return new PixelMask(width, height, alpha);
        }

        private static void FillRect(byte[] alpha, int width, int x0, int y0, int w, int h, byte value = 255)
        {
            for (int y = y0; y < y0 + h; y++)
            {
                for (int x = x0; x < x0 + w; x++)
                {
                    alpha[y * width + x] = value;
                }
            }
        }

        /// <summary>
        /// Scenario ID: AC-1, AC-3, EQ-ISLAND-1
        /// </summary>
        [Fact]
        public void PruneMicroIslands_Removes2To3PxDust_PreservesSmallMultiIslandExclamationAnd45DegDiagonalStems()
        {
            const byte cutoff = 128;
            const int minPixels = 4;
            const float minRatio = 0.05f;

            var largeMask = MakeMask(32, 32, a =>
            {
                FillRect(a, 32, 6, 6, 20, 20);
                a[5 * 32 + 5] = 255;
                a[4 * 32 + 4] = 255;
                a[3 * 32 + 3] = 255;
                a[2 * 32 + 2] = 255;
                a[29 * 32 + 1] = 255;
                a[29 * 32 + 2] = 255;
                a[1 * 32 + 28] = 255;
                a[1 * 32 + 29] = 255;
                a[2 * 32 + 28] = 255;
                FillRect(a, 32, 28, 28, 2, 2);
            });

            byte[] prunedLarge = DistanceField2D.PruneMicroIslands(in largeMask, cutoff, minPixels, minRatio);
            Assert.Equal(32 * 32, prunedLarge.Length);

            for (int y = 6; y < 26; y++)
            {
                for (int x = 6; x < 26; x++)
                {
                    Assert.True(prunedLarge[y * 32 + x] >= cutoff, $"Body pixel ({x},{y}) must be preserved.");
                }
            }

            for (int d = 2; d <= 5; d++)
            {
                Assert.True(prunedLarge[d * 32 + d] >= cutoff, $"45-deg diagonal stem pixel ({d},{d}) must be preserved.");
            }

            Assert.Equal(0, prunedLarge[29 * 32 + 1]);
            Assert.Equal(0, prunedLarge[29 * 32 + 2]);
            Assert.Equal(0, prunedLarge[1 * 32 + 28]);
            Assert.Equal(0, prunedLarge[1 * 32 + 29]);
            Assert.Equal(0, prunedLarge[2 * 32 + 28]);

            Assert.True(prunedLarge[28 * 32 + 28] >= cutoff);
            Assert.True(prunedLarge[28 * 32 + 29] >= cutoff);
            Assert.True(prunedLarge[29 * 32 + 28] >= cutoff);
            Assert.True(prunedLarge[29 * 32 + 29] >= cutoff);

            int expectedRatioThreshold = (int)Math.Ceiling(14.0 * 0.05);
            Assert.Equal(1, expectedRatioThreshold);

            var tinyExclamation = MakeMask(12, 12, a =>
            {
                FillRect(a, 12, 5, 4, 2, 7);
                FillRect(a, 12, 5, 1, 2, 1);
            });

            byte[] prunedTiny = DistanceField2D.PruneMicroIslands(in tinyExclamation, cutoff, minPixels, minRatio);
            Assert.Equal(12 * 12, prunedTiny.Length);

            Assert.True(prunedTiny[1 * 12 + 5] >= cutoff);
            Assert.True(prunedTiny[1 * 12 + 6] >= cutoff);
            for (int y = 4; y < 11; y++)
            {
                Assert.True(prunedTiny[y * 12 + 5] >= cutoff);
                Assert.True(prunedTiny[y * 12 + 6] >= cutoff);
            }
        }

        /// <summary>
        /// Scenario ID: AC-1, AC-2, EQ-QUINTIC-DOME-1
        /// </summary>
        [Fact]
        public void EvaluateQuinticDomeHeight_UsesC2QuinticSmootherstep_WithZeroBoundaryAndCrownSlope()
        {
            const float radius = 10.0f;
            double[] ts = { 0.0, 0.25, 0.5, 0.75, 1.0 };

            foreach (double t in ts)
            {
                double expectedQuintic = t * t * t * (t * (6.0 * t - 15.0) + 10.0);
                float actualInflated = DistanceField2D.EvaluateQuinticDomeHeight((float)(t * radius), radius);
                Assert.True(
                    Math.Abs(actualInflated - expectedQuintic) <= 1e-5,
                    $"Inflated at t={t}: expected {expectedQuintic}, got {actualInflated}"
                );

                float actualBeveled = DistanceField2D.EvaluateProfileHeight((float)(t * radius), radius, ExtrusionProfile.Beveled);
                Assert.True(
                    Math.Abs(actualBeveled - t) <= 1e-5,
                    $"Beveled at t={t}: expected {t}, got {actualBeveled}"
                );
            }

            const float eps = 1e-3f;
            float h0 = DistanceField2D.EvaluateQuinticDomeHeight(0.0f, radius);
            float hEps = DistanceField2D.EvaluateQuinticDomeHeight(eps * radius, radius);
            float h1MinusEps = DistanceField2D.EvaluateQuinticDomeHeight((1.0f - eps) * radius, radius);
            float h1 = DistanceField2D.EvaluateQuinticDomeHeight(radius, radius);

            float slopeAt0 = Math.Abs((hEps - h0) / eps);
            float slopeAt1 = Math.Abs((h1 - h1MinusEps) / eps);
            Assert.True(slopeAt0 < 1e-3f, $"Expected h'(0) ~ 0, measured {slopeAt0}");
            Assert.True(slopeAt1 < 1e-3f, $"Expected h'(1) ~ 0, measured {slopeAt1}");
        }

        /// <summary>
        /// Scenario ID: AC-1, AC-2, EQ-GAUSS-5X5-1
        /// </summary>
        [Fact]
        public void SmoothHeightField5x5_MatchesSeparable14641Over16Kernel()
        {
            const int w = 9;
            const int h = 9;

            var constantField = new float[w * h];
            Array.Fill(constantField, 0.75f);
            float[] smoothedConst = DistanceField2D.SmoothHeightField5x5(constantField, w, h);
            Assert.Equal(w * h, smoothedConst.Length);
            for (int i = 0; i < smoothedConst.Length; i++)
            {
                Assert.True(
                    Math.Abs(smoothedConst[i] - 0.75) <= 1e-5,
                    $"Constant invariance failed at index {i}: expected 0.75, got {smoothedConst[i]}"
                );
            }

            var impulse = new float[w * h];
            impulse[4 * w + 4] = 1.0f;
            float[] smoothedImpulse = DistanceField2D.SmoothHeightField5x5(impulse, w, h);
            Assert.Equal(w * h, smoothedImpulse.Length);

            double[] weights = { 1.0 / 16.0, 4.0 / 16.0, 6.0 / 16.0, 4.0 / 16.0, 1.0 / 16.0 };
            double totalSum = 0.0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int dx = x - 4;
                    int dy = y - 4;
                    double expected = (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2)
                        ? weights[dx + 2] * weights[dy + 2]
                        : 0.0;

                    float actual = smoothedImpulse[y * w + x];
                    totalSum += actual;
                    Assert.True(
                        Math.Abs(actual - expected) <= 1e-5,
                        $"Impulse mismatch at ({x},{y}): expected {expected}, got {actual}"
                    );
                }
            }

            Assert.True(Math.Abs(totalSum - 1.0) <= 1e-5, $"Kernel mass conservation failed: sum={totalSum}");
        }

        /// <summary>
        /// Scenario ID: AC-1, AC-3, AC-5
        /// </summary>
        [Fact]
        public void MesherGenerate_WithDespeckleAlphaAndInflated_Prunes3PxDustAndNormalizesDome()
        {
            const int w = 32;
            const int h = 32;

            var cleanMask = MakeMask(w, h, a =>
            {
                FillRect(a, w, 8, 8, 16, 16);
            });

            var dustyMask = MakeMask(w, h, a =>
            {
                FillRect(a, w, 8, 8, 16, 16);
                FillRect(a, w, 1, 1, 3, 1);
            });

            var options = new MesherOptions
            {
                ExtrusionDepth = 0.2f,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                UseEarcutCaps = true,
                SplitSideSubmesh = false,
                PixelsPerUnit = 32f,
                Profile = ExtrusionProfile.Inflated,
                DespeckleAlpha = true,
            };

            var atlas = new AffineUvTransform(1.0f / w, 0.0f, 0.0f, 1.0f / h, 0.0f, 0.0f, 0.0f);

            MeshData cleanMesh = SolidSpriteMesher.Generate(in cleanMask, in options, in atlas);
            MeshData dustyMeshA = SolidSpriteMesher.Generate(in dustyMask, in options, in atlas);
            MeshData dustyMeshB = SolidSpriteMesher.Generate(in dustyMask, in options, in atlas);

            Assert.True(cleanMesh.Vertices.Length > 0);
            Assert.True(cleanMesh.Submesh0Triangles.Length > 0);
            Assert.Equal(cleanMesh.Vertices.Length, cleanMesh.Normals.Length);
            Assert.Equal(cleanMesh.Vertices.Length, cleanMesh.Uvs.Length);
            Assert.Equal(cleanMesh.Vertices.Length, cleanMesh.Colors.Length);

            Assert.Equal(cleanMesh.Vertices.Length, dustyMeshA.Vertices.Length);
            Assert.Equal(cleanMesh.Submesh0Triangles.Length, dustyMeshA.Submesh0Triangles.Length);

            Assert.Equal(dustyMeshA.Vertices, dustyMeshB.Vertices);
            Assert.Equal(dustyMeshA.Normals, dustyMeshB.Normals);
            Assert.Equal(dustyMeshA.Uvs, dustyMeshB.Uvs);
            Assert.Equal(dustyMeshA.Submesh0Triangles, dustyMeshB.Submesh0Triangles);

            Assert.Equal(0, dustyMeshA.Submesh0Triangles.Length % 3);
            foreach (int idx in dustyMeshA.Submesh0Triangles)
            {
                Assert.InRange(idx, 0, dustyMeshA.Vertices.Length - 1);
            }

            foreach (var n in dustyMeshA.Normals)
            {
                double len = Math.Sqrt((double)n.X * n.X + (double)n.Y * n.Y + (double)n.Z * n.Z);
                Assert.False(double.IsNaN(len) || double.IsInfinity(len));
                Assert.InRange(len, 0.99, 1.01);
            }
        }

        [Fact]
        public void MesherGenerate_BeveledHighWallCount_DoesNotSpinOrDivideByZero()
        {
            const int w = 128;
            const int h = 128;
            var alpha = new byte[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    alpha[y * w + x] = ((x + y) & 1) == 0 ? (byte)255 : (byte)0;
                }
            }

            var mask = new PixelMask(w, h, alpha);
            var opts = MesherOptions.Default;
            opts.Profile = ExtrusionProfile.Beveled;
            opts.SmoothContours = false;
            opts.DespeckleAlpha = false;
            opts.ExtrusionDepth = 0.25f;
            opts.BevelWidth = 0.35f;

            MeshData mesh = SolidSpriteMesher.Generate(in mask, in opts);
            Assert.True(mesh.Vertices.Length > 28000);
            Assert.Equal(0, mesh.Submesh0Triangles.Length % 3);
        }
    }
}
