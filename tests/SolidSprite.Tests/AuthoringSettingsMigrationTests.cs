using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public sealed class AuthoringSettingsMigrationTests
    {
        [Fact]
        public void DefaultTemplates_MatchLegacyDefaults()
        {
            Assert.Equal(0.25f, ExtrusionSettings.Default.extrusionDepth);
            Assert.False(ExtrusionSettings.Default.proportionalDepth);
            Assert.Equal(0.08f, ExtrusionSettings.Default.depthRatio);
            Assert.Equal(PivotAlignmentMode.SpritePivot, ExtrusionSettings.Default.pivotAlignment);
            Assert.False(ExtrusionSettings.Default.useEarcutCaps);

            Assert.Equal((byte)128, ContourAndReliefSettings.Default.alphaCutoff);
            Assert.Equal(UvFilterMode.Point, ContourAndReliefSettings.Default.filterMode);
            Assert.False(ContourAndReliefSettings.Default.smoothContours);
            Assert.Equal(ExtrusionProfile.Flat, ContourAndReliefSettings.Default.profile);
            Assert.Equal(0.35f, ContourAndReliefSettings.Default.bevelWidth);

            Assert.False(MaterialAndBakeSettingsData.Default.splitSideSubmesh);
            Assert.Equal(0.72f, MaterialAndBakeSettingsData.Default.rimTintR);
            Assert.Equal(0.72f, MaterialAndBakeSettingsData.Default.rimTintG);
            Assert.Equal(0.78f, MaterialAndBakeSettingsData.Default.rimTintB);
            Assert.Equal(1.0f, MaterialAndBakeSettingsData.Default.rimTintA);
            Assert.Equal(BakeColliderMode.None, MaterialAndBakeSettingsData.Default.colliderMode);
        }

        [Fact]
        public void MigrateIfNeeded_PreservesCustomLegacyValues_AndIsIdempotent()
        {
            bool migrated = false;
            ExtrusionSettings extrusion = ExtrusionSettings.Default;
            ContourAndReliefSettings contour = ContourAndReliefSettings.Default;
            MaterialAndBakeSettingsData mat = MaterialAndBakeSettingsData.Default;

            AuthoringSettingsMigrator.MigrateIfNeeded(
                ref migrated,
                ref extrusion,
                ref contour,
                ref mat,
                legacyExtrusionDepth: 0.42f,
                legacyProportionalDepth: true,
                legacyDepthRatio: 0.12f,
                legacyPivotAlignment: PivotAlignmentMode.BottomCenter,
                legacyUseEarcutCaps: true,
                legacyAlphaCutoff: 192,
                legacyFilterMode: UvFilterMode.Bilinear,
                legacySmoothContours: true,
                legacyDespeckleAlpha: true,
                legacyDehaloBorder: true,
                legacyProfile: ExtrusionProfile.Inflated,
                legacyBevelWidth: 0.55f,
                legacyReliefStrength: 0.85f,
                legacyMicroDetailWeight: 0.25f,
                legacyTaubinSmoothRelief: true,
                legacySplitSideSubmesh: true,
                legacyRimTintR: 0.5f,
                legacyRimTintG: 0.6f,
                legacyRimTintB: 0.7f,
                legacyRimTintA: 1.0f,
                legacySyncSortingGroup: true,
                legacyColliderMode: BakeColliderMode.Box,
                legacyMeshOutputPath: "Assets/Custom/Hero_Mesh.asset",
                legacyPrefabOutputPath: "Assets/Custom/Hero.prefab");

            Assert.True(migrated);
            Assert.Equal(0.42f, extrusion.extrusionDepth);
            Assert.True(extrusion.proportionalDepth);
            Assert.Equal(PivotAlignmentMode.BottomCenter, extrusion.pivotAlignment);
            Assert.Equal((byte)192, contour.alphaCutoff);
            Assert.Equal(ExtrusionProfile.Inflated, contour.profile);
            Assert.True(mat.splitSideSubmesh);
            Assert.Equal(BakeColliderMode.Box, mat.colliderMode);
            Assert.Equal("Assets/Custom/Hero_Mesh.asset", mat.meshOutputPath);

            // Second call with zeroed legacy fields must be a no-op once migrated == true.
            AuthoringSettingsMigrator.MigrateIfNeeded(
                ref migrated,
                ref extrusion,
                ref contour,
                ref mat,
                0f, false, 0f, PivotAlignmentMode.SpritePivot, false,
                0, UvFilterMode.Point, false, false, false,
                ExtrusionProfile.Flat, 0f, 0f, 0f, false,
                false, 0f, 0f, 0f, 0f, false, BakeColliderMode.None, null, null);

            Assert.Equal(0.42f, extrusion.extrusionDepth);
            Assert.Equal((byte)192, contour.alphaCutoff);
            Assert.Equal("Assets/Custom/Hero_Mesh.asset", mat.meshOutputPath);
        }
    }
}
