// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    [Serializable]
    public struct ExtrusionSettings
    {
        public float extrusionDepth;
        public bool proportionalDepth;
        public float depthRatio;
        public PivotAlignmentMode pivotAlignment;
        public bool useEarcutCaps;

        public static readonly ExtrusionSettings Default = new ExtrusionSettings
        {
            extrusionDepth = 0.25f,
            proportionalDepth = false,
            depthRatio = 0.08f,
            pivotAlignment = PivotAlignmentMode.SpritePivot,
            useEarcutCaps = false
        };
    }

    [Serializable]
    public struct ContourAndReliefSettings
    {
        public byte alphaCutoff;
        public UvFilterMode filterMode;
        public bool smoothContours;
        public bool despeckleAlpha;
        public bool dehaloBorder;
        public ExtrusionProfile profile;
        public float bevelWidth;
        public float reliefStrength;
        public float microDetailWeight;
        public bool taubinSmoothRelief;

        public static readonly ContourAndReliefSettings Default = new ContourAndReliefSettings
        {
            alphaCutoff = 128,
            filterMode = UvFilterMode.Point,
            smoothContours = false,
            despeckleAlpha = false,
            dehaloBorder = false,
            profile = ExtrusionProfile.Flat,
            bevelWidth = 0.35f,
            reliefStrength = 0f,
            microDetailWeight = 0f,
            taubinSmoothRelief = false
        };
    }

    [Serializable]
    public struct MaterialAndBakeSettingsData
    {
        public bool splitSideSubmesh;
        public float rimTintR;
        public float rimTintG;
        public float rimTintB;
        public float rimTintA;
        public bool syncSortingGroup;
        public BakeColliderMode colliderMode;
        public string meshOutputPath;
        public string prefabOutputPath;

        public static readonly MaterialAndBakeSettingsData Default = new MaterialAndBakeSettingsData
        {
            splitSideSubmesh = false,
            rimTintR = 0.72f,
            rimTintG = 0.72f,
            rimTintB = 0.78f,
            rimTintA = 1f,
            syncSortingGroup = false,
            colliderMode = BakeColliderMode.None,
            meshOutputPath = "Assets/SolidSprite_Baked/BakedSprite_Mesh.asset",
            prefabOutputPath = "Assets/SolidSprite_Baked/BakedSprite.prefab"
        };
    }

    public static class AuthoringSettingsMigrator
    {
        public static void MigrateIfNeeded(
            ref bool migratedToGroupedConfig,
            ref ExtrusionSettings extrusion,
            ref ContourAndReliefSettings contour,
            ref MaterialAndBakeSettingsData materialAndBake,
            float legacyExtrusionDepth,
            bool legacyProportionalDepth,
            float legacyDepthRatio,
            PivotAlignmentMode legacyPivotAlignment,
            bool legacyUseEarcutCaps,
            byte legacyAlphaCutoff,
            UvFilterMode legacyFilterMode,
            bool legacySmoothContours,
            bool legacyDespeckleAlpha,
            bool legacyDehaloBorder,
            ExtrusionProfile legacyProfile,
            float legacyBevelWidth,
            float legacyReliefStrength,
            float legacyMicroDetailWeight,
            bool legacyTaubinSmoothRelief,
            bool legacySplitSideSubmesh,
            float legacyRimTintR,
            float legacyRimTintG,
            float legacyRimTintB,
            float legacyRimTintA,
            bool legacySyncSortingGroup,
            BakeColliderMode legacyColliderMode,
            string? legacyMeshOutputPath,
            string? legacyPrefabOutputPath)
        {
            if (migratedToGroupedConfig)
            {
                return;
            }

            extrusion = new ExtrusionSettings
            {
                extrusionDepth = legacyExtrusionDepth > 0f ? legacyExtrusionDepth : ExtrusionSettings.Default.extrusionDepth,
                proportionalDepth = legacyProportionalDepth,
                depthRatio = legacyDepthRatio > 0f ? legacyDepthRatio : ExtrusionSettings.Default.depthRatio,
                pivotAlignment = legacyPivotAlignment,
                useEarcutCaps = legacyUseEarcutCaps
            };

            contour = new ContourAndReliefSettings
            {
                alphaCutoff = legacyAlphaCutoff > 0 ? legacyAlphaCutoff : ContourAndReliefSettings.Default.alphaCutoff,
                filterMode = legacyFilterMode,
                smoothContours = legacySmoothContours,
                despeckleAlpha = legacyDespeckleAlpha,
                dehaloBorder = legacyDehaloBorder,
                profile = legacyProfile,
                bevelWidth = legacyBevelWidth > 0f ? legacyBevelWidth : ContourAndReliefSettings.Default.bevelWidth,
                reliefStrength = legacyReliefStrength,
                microDetailWeight = legacyMicroDetailWeight,
                taubinSmoothRelief = legacyTaubinSmoothRelief
            };

            bool hasRim = legacyRimTintA > 0f || legacyRimTintR > 0f || legacyRimTintG > 0f || legacyRimTintB > 0f;
            materialAndBake = new MaterialAndBakeSettingsData
            {
                splitSideSubmesh = legacySplitSideSubmesh,
                rimTintR = hasRim ? legacyRimTintR : MaterialAndBakeSettingsData.Default.rimTintR,
                rimTintG = hasRim ? legacyRimTintG : MaterialAndBakeSettingsData.Default.rimTintG,
                rimTintB = hasRim ? legacyRimTintB : MaterialAndBakeSettingsData.Default.rimTintB,
                rimTintA = hasRim ? legacyRimTintA : MaterialAndBakeSettingsData.Default.rimTintA,
                syncSortingGroup = legacySyncSortingGroup,
                colliderMode = legacyColliderMode,
                meshOutputPath = legacyMeshOutputPath is string mPath && !string.IsNullOrEmpty(mPath)
                    ? mPath
                    : MaterialAndBakeSettingsData.Default.meshOutputPath,
                prefabOutputPath = legacyPrefabOutputPath is string pPath && !string.IsNullOrEmpty(pPath)
                    ? pPath
                    : MaterialAndBakeSettingsData.Default.prefabOutputPath
            };

            migratedToGroupedConfig = true;
        }
    }
}
