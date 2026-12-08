using System;
using SolidSprite.Core;
using SolidSprite.Editor;
using Xunit;

namespace SolidSprite.Tests
{
    public sealed class Slice3ContractTests
    {
        [Fact]
        [Trait("Scenario", "AC-5")]
        public void ComputeScaledSubRect_IdentityDimensions_ReturnsExactRect()
        {
            ScaledRect result = CpuPixelSource.ComputeScaledSubRect(
                rectX: 16, rectY: 32, rectW: 64, rectH: 48,
                impW: 512, impH: 512, srcW: 512, srcH: 512);

            Assert.Equal(16, result.X);
            Assert.Equal(32, result.Y);
            Assert.Equal(64, result.Width);
            Assert.Equal(48, result.Height);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void ComputeScaledSubRect_PowerOfTwoDownscale_UsesDoublePrecisionScaling()
        {
            ScaledRect result = CpuPixelSource.ComputeScaledSubRect(
                rectX: 100, rectY: 200, rectW: 64, rectH: 32,
                impW: 2048, impH: 2048, srcW: 4096, srcH: 4096);

            Assert.Equal(200, result.X);
            Assert.Equal(400, result.Y);
            Assert.Equal(128, result.Width);
            Assert.Equal(64, result.Height);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void ComputeScaledSubRect_NonPowerOfTwo_AvoidsPrematureIntegerTruncation()
        {
            ScaledRect result = CpuPixelSource.ComputeScaledSubRect(
                rectX: 128, rectY: 256, rectW: 64, rectH: 48,
                impW: 512, impH: 512, srcW: 1000, srcH: 1000);

            Assert.Equal(250, result.X);
            Assert.Equal(500, result.Y);
            Assert.Equal(125, result.Width);
            Assert.InRange(result.Height, 93, 94);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void ComputeScaledSubRect_AnisotropicDimensions_ScalesAxesIndependently()
        {
            ScaledRect result = CpuPixelSource.ComputeScaledSubRect(
                rectX: 50, rectY: 25, rectW: 40, rectH: 30,
                impW: 500, impH: 250, srcW: 1000, srcH: 1000);

            Assert.Equal(100, result.X);
            Assert.Equal(100, result.Y);
            Assert.Equal(80, result.Width);
            Assert.Equal(120, result.Height);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void ComputeScaledSubRect_OverflowingRect_ClampsToSourceBounds()
        {
            ScaledRect result = CpuPixelSource.ComputeScaledSubRect(
                rectX: 480, rectY: 490, rectW: 64, rectH: 64,
                impW: 512, impH: 512, srcW: 1000, srcH: 1000);

            Assert.InRange(result.X, 0, 1000);
            Assert.InRange(result.Y, 0, 1000);
            Assert.True(result.Width >= 0);
            Assert.True(result.Height >= 0);
            Assert.True(result.X + result.Width <= 1000);
            Assert.True(result.Y + result.Height <= 1000);
        }

        [Theory]
        [InlineData(0, 512, 512, 512)]
        [InlineData(512, 0, 512, 512)]
        [InlineData(512, 512, 0, 512)]
        [InlineData(512, 512, 512, 0)]
        [InlineData(-1, 512, 512, 512)]
        [InlineData(512, -16, 512, 512)]
        [InlineData(512, 512, -4, 512)]
        [InlineData(512, 512, 512, -8)]
        public void ComputeScaledSubRect_InvalidDimensions_ThrowsArgumentOutOfRangeException(
            int impW, int impH, int srcW, int srcH)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CpuPixelSource.ComputeScaledSubRect(0, 0, 16, 16, impW, impH, srcW, srcH));
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void AnalyzeDiagnostics_CrispBinaryMask_ReturnsZeroFringe()
        {
            byte[] alpha = { 0, 255, 255, 0, 255, 0, 12, 243 };

            var (fringeRatio, mipmapBleedRisk) = CpuPixelSource.AnalyzeDiagnostics(
                alpha, hasMipmaps: false, gutterPx: 0);

            Assert.Equal(0f, fringeRatio, precision: 5);
            Assert.False(mipmapBleedRisk);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void AnalyzeDiagnostics_SemiTransparentFringe_ComputesExactRatioOverNonZeroPixels()
        {
            var alpha = new byte[100];
            for (int i = 10; i < 90; i++)
            {
                alpha[i] = 255;
            }
            for (int i = 90; i < 100; i++)
            {
                alpha[i] = 128;
            }

            var (fringeRatio, _) = CpuPixelSource.AnalyzeDiagnostics(
                alpha, hasMipmaps: true, gutterPx: 2);

            Assert.InRange(fringeRatio, (10f / 90f) - 1e-5f, (10f / 90f) + 1e-5f);
            Assert.True(fringeRatio > 0.05f);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void AnalyzeDiagnostics_BoundaryFringeThresholds_Includes13And242()
        {
            byte[] alpha = { 13, 242, 255, 255 };

            var (fringeRatio, _) = CpuPixelSource.AnalyzeDiagnostics(
                alpha, hasMipmaps: false, gutterPx: 4);

            Assert.InRange(fringeRatio, 0.5f - 1e-5f, 0.5f + 1e-5f);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void AnalyzeDiagnostics_AllZeroOrEmptyAlpha_DoesNotDivideByZero()
        {
            byte[] zeros = new byte[64];

            var (zeroRatio, _) = CpuPixelSource.AnalyzeDiagnostics(zeros, hasMipmaps: false, gutterPx: 0);
            var (emptyRatio, _) = CpuPixelSource.AnalyzeDiagnostics(ReadOnlySpan<byte>.Empty, hasMipmaps: false, gutterPx: 0);

            Assert.Equal(0f, zeroRatio, precision: 5);
            Assert.Equal(0f, emptyRatio, precision: 5);
            Assert.False(float.IsNaN(zeroRatio));
            Assert.False(float.IsInfinity(zeroRatio));
        }

        [Theory]
        [InlineData(true, 0, true)]
        [InlineData(true, 1, true)]
        [InlineData(true, 2, false)]
        [InlineData(true, 4, false)]
        [InlineData(false, 0, false)]
        [InlineData(false, 1, false)]
        [InlineData(false, 2, false)]
        public void AnalyzeDiagnostics_MipmapBleedRisk_MatchesGutterAndMipmapRule(
            bool hasMipmaps, int gutterPx, bool expectedRisk)
        {
            byte[] alpha = { 255, 255 };

            var (_, mipmapBleedRisk) = CpuPixelSource.AnalyzeDiagnostics(
                alpha, hasMipmaps, gutterPx);

            Assert.Equal(expectedRisk, mipmapBleedRisk);
        }

        [Fact]
        [Trait("Scenario", "AC-5")]
        public void PixelExtractionResult_ContractProperties_AreAccessibleAndConsistent()
        {
            var result = new PixelExtractionResult
            {
                AlphaBytes = new byte[16],
                Width = 4,
                Height = 4,
                FringePixelRatio = 0f,
                MipmapBleedRisk = false,
                RequiresReadWriteEnable = false
            };

            Assert.Equal(result.Width * result.Height, result.AlphaBytes.Length);
            Assert.False(result.RequiresReadWriteEnable);
        }
    }

    public sealed class Slice13ContractTests
    {
        private static void AssertCommonPresetInvariants(SolidSpritePreset preset, string presetName)
        {
            Assert.False(
                float.IsNaN(preset.ExtrusionDepth) || float.IsInfinity(preset.ExtrusionDepth),
                $"{presetName}.ExtrusionDepth must be finite."
            );
            Assert.True(
                preset.ExtrusionDepth > 0f,
                $"{presetName}.ExtrusionDepth must be > 0, got {preset.ExtrusionDepth}."
            );
            Assert.InRange(preset.AlphaCutoffByte, (byte)1, (byte)255);
            Assert.True(
                Enum.IsDefined(typeof(UvFilterMode), preset.FilterMode),
                $"{presetName}.FilterMode must be a defined UvFilterMode."
            );
            Assert.True(
                Enum.IsDefined(typeof(PivotAlignmentMode), preset.PivotMode),
                $"{presetName}.PivotMode must be a defined PivotAlignmentMode."
            );
            Assert.True(
                Enum.IsDefined(typeof(ExtrusionProfile), preset.Profile),
                $"{presetName}.Profile must be a defined ExtrusionProfile."
            );
        }

        /// <summary>
        /// Scenario ID: AC-2, AC-3, AC-5 — PixelVoxel preset invariants
        /// </summary>
        [Fact]
        public void PixelVoxelPreset_HasPointFilter_NoSmoothContours_AndValidDepthAndCutoff()
        {
            SolidSpritePreset preset = SolidSpritePresets.PixelVoxel;

            AssertCommonPresetInvariants(preset, nameof(SolidSpritePresets.PixelVoxel));
            Assert.Equal(UvFilterMode.Point, preset.FilterMode);
            Assert.False(preset.SmoothContours);
            Assert.Equal(ExtrusionProfile.Flat, preset.Profile);
        }

        /// <summary>
        /// Scenario ID: AC-2, AC-3, AC-5 — SmoothCutout preset invariants
        /// </summary>
        [Fact]
        public void SmoothCutoutPreset_HasBilinearFilter_SmoothContours_AndValidDepthAndCutoff()
        {
            SolidSpritePreset preset = SolidSpritePresets.SmoothCutout;

            AssertCommonPresetInvariants(preset, nameof(SolidSpritePresets.SmoothCutout));
            Assert.Equal(UvFilterMode.Bilinear, preset.FilterMode);
            Assert.True(preset.SmoothContours);
        }

        /// <summary>
        /// Scenario ID: AC-2, AC-3, AC-5 — BeveledCutout preset invariants
        /// </summary>
        [Fact]
        public void BeveledCutoutPreset_UsesBeveledProfile_AndValidDepthAndCutoff()
        {
            SolidSpritePreset preset = SolidSpritePresets.BeveledCutout;

            AssertCommonPresetInvariants(preset, nameof(SolidSpritePresets.BeveledCutout));
            Assert.Equal(ExtrusionProfile.Beveled, preset.Profile);
        }

        /// <summary>
        /// Scenario ID: AC-2, AC-3, AC-5 — InflatedPillow preset invariants
        /// </summary>
        [Fact]
        public void InflatedPillowPreset_UsesInflatedProfile_AndValidDepthAndCutoff()
        {
            SolidSpritePreset preset = SolidSpritePresets.InflatedPillow;

            AssertCommonPresetInvariants(preset, nameof(SolidSpritePresets.InflatedPillow));
            Assert.Equal(ExtrusionProfile.Inflated, preset.Profile);
        }

        /// <summary>
        /// Scenario ID: AC-5 — Presets are deterministic across repeated reads
        /// </summary>
        [Fact]
        public void Presets_ReturnDeterministicValues_AcrossRepeatedAccess()
        {
            SolidSpritePreset[] first =
            {
                SolidSpritePresets.PixelVoxel,
                SolidSpritePresets.SmoothCutout,
                SolidSpritePresets.BeveledCutout,
                SolidSpritePresets.InflatedPillow,
            };
            SolidSpritePreset[] second =
            {
                SolidSpritePresets.PixelVoxel,
                SolidSpritePresets.SmoothCutout,
                SolidSpritePresets.BeveledCutout,
                SolidSpritePresets.InflatedPillow,
            };

            for (int i = 0; i < first.Length; i++)
            {
                Assert.True(Math.Abs(first[i].ExtrusionDepth - second[i].ExtrusionDepth) <= 1e-5f);
                Assert.Equal(first[i].AlphaCutoffByte, second[i].AlphaCutoffByte);
                Assert.Equal(first[i].FilterMode, second[i].FilterMode);
                Assert.Equal(first[i].SmoothContours, second[i].SmoothContours);
                Assert.Equal(first[i].PivotMode, second[i].PivotMode);
                Assert.Equal(first[i].Profile, second[i].Profile);
            }
        }
    }
}
