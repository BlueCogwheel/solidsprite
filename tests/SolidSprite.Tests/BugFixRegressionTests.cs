using System;
using SolidSprite.Core;
using SolidSprite.Editor;
using Xunit;

namespace SolidSprite.Tests
{
    public class BugFixRegressionTests
    {
        [Theory]
        [InlineData(float.NaN, 16f)]
        [InlineData(float.PositiveInfinity, 16f)]
        [InlineData(0.25f, float.NaN)]
        [InlineData(0.25f, float.PositiveInfinity)]
        public void Generate_ThrowsArgumentOutOfRange_OnNaNOrInfinityOptions(float depth, float ppu)
        {
            var alpha = new byte[4] { 255, 255, 255, 255 };
            var mask = new PixelMask(2, 2, alpha);
            var opts = new MesherOptions
            {
                ExtrusionDepth = depth,
                AlphaCutoffByte = 128,
                FilterMode = UvFilterMode.Point,
                UseEarcutCaps = false,
                SplitSideSubmesh = false,
                PixelsPerUnit = ppu
            };

            Assert.Throws<ArgumentOutOfRangeException>(() => SolidSpriteMesher.Generate(in mask, in opts));
        }

        [Theory]
        [InlineData("Prop:Crate*1?", "Prop_Crate_1_")]
        [InlineData("Sub/Folder\\Item", "Sub_Folder_Item")]
        [InlineData("   ", "SolidSprite")]
        public void SanitizeAssetName_ReplacesWindowsInvalidChars(string rawName, string expected)
        {
            string actual = AssetBaker.SanitizeAssetName(rawName);
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void ScaleAtlasTransformForSourcePixels_PreservesImportedUvBounds()
        {
            // Imported 1024x1024 sub-rect [0, 1024] -> [0, 1], source PNG was 2048x2048
            var importedTransform = AffineAtlasSolver.FromSubRect(0, 0, 1024, 1024);
            var scaled = CpuPixelSource.ScaleAtlasTransformForSourcePixels(in importedTransform, 1024, 1024, 2048, 2048);

            // At source pixel (2048, 2048), UV must map to (1.0, 1.0), not (2.0, 2.0)
            Vector2f uv = AffineAtlasSolver.Transform(in scaled, 2048f, 2048f);
            Assert.InRange(uv.X, 0.9999f, 1.0001f);
            Assert.InRange(uv.Y, 0.9999f, 1.0001f);
        }
    }
}
