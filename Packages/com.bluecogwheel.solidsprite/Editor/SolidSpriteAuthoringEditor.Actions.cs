// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SolidSprite.Editor
{
    public partial class SolidSpriteAuthoringEditor
    {
        private static readonly Dictionary<string, string> LegacyToGroupedPropertyMap = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["extrusionDepth"] = "extrusion.extrusionDepth",
            ["proportionalDepth"] = "extrusion.proportionalDepth",
            ["depthRatio"] = "extrusion.depthRatio",
            ["pivotAlignment"] = "extrusion.pivotAlignment",
            ["useEarcutCaps"] = "extrusion.useEarcutCaps",
            ["alphaCutoff"] = "contour.alphaCutoff",
            ["filterMode"] = "contour.filterMode",
            ["smoothContours"] = "contour.smoothContours",
            ["despeckleAlpha"] = "contour.despeckleAlpha",
            ["dehaloBorder"] = "contour.dehaloBorder",
            ["profile"] = "contour.profile",
            ["bevelWidth"] = "contour.bevelWidth",
            ["reliefStrength"] = "contour.reliefStrength",
            ["microDetailWeight"] = "contour.microDetailWeight",
            ["taubinSmoothRelief"] = "contour.taubinSmoothRelief",
            ["splitSideSubmesh"] = "materialAndBake.splitSideSubmesh",
            ["sideMaterial"] = "materialAndBake.sideMaterial",
            ["backSprite"] = "materialAndBake.backSprite",
            ["backMaterial"] = "materialAndBake.backMaterial",
            ["rimTint"] = "materialAndBake.rimTint",
            ["syncSortingGroup"] = "materialAndBake.syncSortingGroup",
            ["colliderMode"] = "materialAndBake.colliderMode",
            ["meshOutputPath"] = "materialAndBake.meshOutputPath",
            ["prefabOutputPath"] = "materialAndBake.prefabOutputPath"
        };

        private void OnSceneGUI()
        {
            var authoring = target as SolidSpriteAuthoring;
            if (authoring == null || authoring.Sprite == null) return;

            MeshFilter? mf = authoring.GetComponent<MeshFilter>();
            Mesh? mesh = mf != null ? mf.sharedMesh : SolidSpritePreviewCache.GetPreviewMesh(authoring);
            if (mesh == null || mesh.vertexCount == 0) return;

            Bounds bounds = mesh.bounds;
            float maxDim = Mathf.Max(bounds.size.x, bounds.size.y);
            float depth = authoring.ProportionalDepth
                ? Mathf.Max(0.001f, maxDim * authoring.DepthRatio)
                : Mathf.Max(0.001f, authoring.ExtrusionDepth);
            Transform tr = authoring.transform;
            Vector3 forward = tr.forward;
            Vector3 localCorner = bounds.center + new Vector3(bounds.extents.x * 0.65f, bounds.extents.y * 0.65f, depth * 0.5f);
            Vector3 handlePos = tr.TransformPoint(localCorner);
            float size = HandleUtility.GetHandleSize(handlePos) * 0.10f;

            Handles.color = new Color(0.25f, 0.85f, 1.0f, 0.95f);
            EditorGUI.BeginChangeCheck();
            Vector3 nextPos = Handles.Slider(handlePos, forward, size, Handles.DotHandleCap, 0.005f);
            if (EditorGUI.EndChangeCheck())
            {
                float delta = Vector3.Dot(nextPos - handlePos, forward);
                Undo.RecordObject(authoring, "Adjust SolidSprite Depth");
                authoring.ProportionalDepth = false;
                authoring.ExtrusionDepth = Mathf.Max(0.001f, depth + delta * 2.0f);
                EditorUtility.SetDirty(authoring);
                RebuildPreview(authoring);
            }

            string depthText = $"Depth: {depth.ToString("0.000", CultureInfo.InvariantCulture)} u";
            Handles.Label(handlePos + tr.right * (-size * 1.5f) + forward * (size * 0.3f), depthText);
        }

        internal static Sprite? ImportOrLoadSpriteFromFile(string fullPath)
        {
            string normalizedFull = System.IO.Path.GetFullPath(fullPath).Replace('\\', '/');
            string dataRoot = System.IO.Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/');
            string assetPath;
            if (normalizedFull.StartsWith(dataRoot + "/", StringComparison.OrdinalIgnoreCase))
            {
                assetPath = "Assets" + normalizedFull.Substring(dataRoot.Length);
            }
            else
            {
                const string importFolder = "Assets/SolidSprite_Imported";
                if (!AssetDatabase.IsValidFolder(importFolder)) AssetDatabase.CreateFolder("Assets", "SolidSprite_Imported");
                string fileName = System.IO.Path.GetFileName(normalizedFull);
                assetPath = AssetDatabase.GenerateUniqueAssetPath($"{importFolder}/{fileName}");
                System.IO.File.Copy(normalizedFull, System.IO.Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length)), false);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }
            return EnsureTextureImportedAsSprite(assetPath);
        }

        internal static Sprite? EnsureTextureImportedAsSprite(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return null;
            string ext = System.IO.Path.GetExtension(assetPath);
            bool isPsd = string.Equals(ext, ".psd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".psb", StringComparison.OrdinalIgnoreCase);

            AssetImporter? rawImporter = AssetImporter.GetAtPath(assetPath);
            if (rawImporter is TextureImporter importer)
            {
                bool needsReimport = importer.textureType != TextureImporterType.Sprite
                    || importer.spriteImportMode == SpriteImportMode.None
                    || (isPsd && !importer.isReadable);
                if (needsReimport)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    if (importer.spriteImportMode == SpriteImportMode.None)
                    {
                        importer.spriteImportMode = SpriteImportMode.Single;
                    }
                    if (isPsd)
                    {
                        importer.isReadable = true;
                    }
                    importer.SaveAndReimport();
                }
            }
            else if (isPsd && rawImporter != null)
            {
                using var so = new SerializedObject(rawImporter);
                SerializedProperty? prop = so.FindProperty("m_TextureImporterSettings.m_IsReadable")
                    ?? so.FindProperty("m_IsReadable");
                if (prop != null && !prop.boolValue)
                {
                    prop.boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    rawImporter.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private void ApplyPresetSpec(SolidSpritePreset p, float bevelWidth = 0.35f, float reliefStrength = 0f, bool resetAll = false)
        {
            serializedObject.FindProperty("extrusion.extrusionDepth").floatValue = p.ExtrusionDepth;
            serializedObject.FindProperty("contour.alphaCutoff").intValue = p.AlphaCutoffByte;
            serializedObject.FindProperty("contour.filterMode").enumValueIndex = (int)p.FilterMode;
            serializedObject.FindProperty("contour.smoothContours").boolValue = p.SmoothContours;
            serializedObject.FindProperty("extrusion.pivotAlignment").enumValueIndex = (int)p.PivotMode;
            serializedObject.FindProperty("contour.profile").enumValueIndex = (int)p.Profile;
            serializedObject.FindProperty("contour.bevelWidth").floatValue = bevelWidth;
            serializedObject.FindProperty("contour.reliefStrength").floatValue = reliefStrength;
            serializedObject.FindProperty("extrusion.proportionalDepth").boolValue = !resetAll;
            serializedObject.FindProperty("extrusion.depthRatio").floatValue = 0.08f;
            serializedObject.FindProperty("contour.despeckleAlpha").boolValue = !resetAll;
            serializedObject.FindProperty("contour.dehaloBorder").boolValue = !resetAll;
            serializedObject.FindProperty("contour.taubinSmoothRelief").boolValue = !resetAll && p.Profile != ExtrusionProfile.Flat;
            if (resetAll)
            {
                serializedObject.FindProperty("extrusion.useEarcutCaps").boolValue = ExtrusionSettings.Default.useEarcutCaps;
                serializedObject.FindProperty("materialAndBake.splitSideSubmesh").boolValue = MaterialAndBakeSettings.Default.splitSideSubmesh;
                serializedObject.FindProperty("materialAndBake.sideMaterial").objectReferenceValue = null;
                serializedObject.FindProperty("materialAndBake.rimTint").colorValue = MaterialAndBakeSettings.Default.rimTint;
                serializedObject.FindProperty("materialAndBake.syncSortingGroup").boolValue = MaterialAndBakeSettings.Default.syncSortingGroup;
                serializedObject.FindProperty("contour.microDetailWeight").floatValue = ContourAndReliefSettings.Default.microDetailWeight;
            }
            serializedObject.ApplyModifiedProperties();
            RebuildPreview((SolidSpriteAuthoring)target);
        }

        private void RebuildPreview(SolidSpriteAuthoring authoring)
        {
            _lastError = null;
            _hasDiagnostics = false;
            if (authoring.Sprite == null) { SolidSpritePreviewCache.DestroyFor(authoring); return; }
            bool ok = SolidSpritePreviewCache.RebuildSingle(authoring, out _lastExtraction, out _lastError);
            _hasDiagnostics = ok || _lastExtraction.RequiresReadWriteEnable;
        }

        [MenuItem("Tools/SolidSprite/Migrate Legacy Scene & Prefab Settings", false, 200)]
        public static void MigrateLegacySceneAndPrefabSettings()
        {
            int migratedCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool touched = false;
                    foreach (SolidSpriteAuthoring auth in contents.GetComponentsInChildren<SolidSpriteAuthoring>(true))
                    {
                        if (MigratePrefabInstanceModifications(auth)) touched = true;
                        EditorUtility.SetDirty(auth);
                    }
                    if (touched || contents.GetComponentsInChildren<SolidSpriteAuthoring>(true).Length > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                        if (touched) migratedCount++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"SolidSprite: Migrated {migratedCount} prefab asset(s) to grouped settings.");
        }

        private static bool MigratePrefabInstanceModifications(SolidSpriteAuthoring instance)
        {
            PropertyModification[]? mods = PrefabUtility.GetPropertyModifications(instance);
            if (mods == null || mods.Length == 0) return false;
            bool changed = false;
            for (int i = 0; i < mods.Length; i++)
            {
                if (LegacyToGroupedPropertyMap.TryGetValue(mods[i].propertyPath, out string? mapped))
                {
                    mods[i].propertyPath = mapped;
                    changed = true;
                }
            }
            if (changed) PrefabUtility.SetPropertyModifications(instance, mods);
            return changed;
        }
    }
}
#endif
