// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
#endif

namespace SolidSprite.Editor
{
    public struct BakeOutputPaths
    {
        public string MeshAssetPath;
        public string PrefabAssetPath;
        public bool SyncSortingGroup;

        public BakeOutputPaths(string meshAssetPath, string prefabAssetPath, bool syncSortingGroup = false)
        {
            MeshAssetPath = meshAssetPath;
            PrefabAssetPath = prefabAssetPath;
            SyncSortingGroup = syncSortingGroup;
        }
    }

    public static partial class AssetBaker
    {
        public const int BakeBatchChunkSize = 32;

        private static readonly HashSet<string> WindowsReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        public static string SanitizeAssetName(string? name)
        {
            if (name == null || string.IsNullOrWhiteSpace(name)) return "SolidSprite";
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] buf = name.Trim().ToCharArray();
            for (int i = 0; i < buf.Length; i++)
            {
                char c = buf[i];
                if (c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0)
                {
                    buf[i] = '_';
                }
            }
            string sanitized = new string(buf).TrimEnd('.', ' ');
            if (string.IsNullOrWhiteSpace(sanitized)) return "SolidSprite";
            return WindowsReservedNames.Contains(sanitized) ? "_" + sanitized : sanitized;
        }

        public static void ValidatePaths(string meshPath, string prefabPath)
        {
            ValidateSingleAssetPath(meshPath, ".asset", nameof(meshPath), "Mesh");
            ValidateSingleAssetPath(prefabPath, ".prefab", nameof(prefabPath), "Prefab");
        }

        private static void ValidateSingleAssetPath(string path, string expectedExt, string paramName, string label)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException($"{label} output path must start with 'Assets/'.", paramName);
            }
            string normalized = path.Replace('\\', '/');
            if (!normalized.StartsWith("Assets/", StringComparison.Ordinal))
            {
                throw new ArgumentException($"{label} output path must start with 'Assets/'.", paramName);
            }
            string[] segments = normalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "." || segments[i] == "..")
                {
                    throw new ArgumentException($"{label} output path must not contain relative traversal segments ('.' or '..').", paramName);
                }
            }
            if (!normalized.EndsWith(expectedExt, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"{label} output path must end with '{expectedExt}'.", paramName);
            }
        }

#if UNITY_EDITOR
        public static void BakeSingle(SolidSpriteAuthoring authoring)
        {
            if (authoring == null) throw new ArgumentNullException(nameof(authoring));
            BakeToPaths(authoring, authoring.MeshOutputPath, authoring.PrefabOutputPath);
        }

        public static void BakeToPaths(SolidSpriteAuthoring authoring, string meshPath, string prefabPath)
        {
            BakeToPathsCore(authoring, meshPath, prefabPath, saveAssets: true);
        }

        private static void BakeToPathsCore(SolidSpriteAuthoring authoring, string meshPath, string prefabPath, bool saveAssets)
        {
            if (authoring == null) throw new ArgumentNullException(nameof(authoring));
            if (authoring.Sprite == null) throw new InvalidOperationException("Assign a Sprite before baking.");

            ValidatePaths(meshPath, prefabPath);

            string spriteAssetPath = AssetDatabase.GetAssetPath(authoring.Sprite.texture);
            if (string.Equals(spriteAssetPath, meshPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(spriteAssetPath, prefabPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Bake output paths must never overwrite source sprite textures.");
            }

            PixelExtractionResult extracted = CpuPixelSource.Extract(authoring.Sprite);
            if (extracted.RequiresReadWriteEnable)
            {
                throw new InvalidOperationException("Source texture requires Read/Write enabled before baking.");
            }

            AffineUvTransform atlas = CpuPixelSource.ResolveAtlasTransform(authoring.Sprite);
            MesherOptions options = authoring.BuildOptions(extracted.Width);
            options.RgbaBytes = extracted.RgbaBytes;
            if (authoring.BackSprite != null && authoring.BackSprite.texture != null)
            {
                options.HasBackAtlas = true;
                options.SameBackTexture = authoring.BackSprite.texture == authoring.Sprite.texture;
                options.BackAtlasTransform = CpuPixelSource.ResolveAtlasTransform(authoring.BackSprite);
                options.BackWidth = Mathf.Max(1, Mathf.RoundToInt(authoring.BackSprite.rect.width));
                options.BackHeight = Mathf.Max(1, Mathf.RoundToInt(authoring.BackSprite.rect.height));
            }
            MeshData meshData = SolidSpriteMesher.Generate(
                new PixelMask(extracted.Width, extracted.Height, extracted.AlphaBytes),
                in options,
                in atlas);

            if (meshData.Vertices.Length == 0)
            {
                throw new InvalidOperationException("Generated mesh has zero vertices; cannot bake empty sprite.");
            }

            EnsureParentFolder(meshPath);
            EnsureParentFolder(prefabPath);

            Mesh? existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            Mesh bakedMesh;
            if (existingMesh != null)
            {
                Undo.RecordObject(existingMesh, "Update SolidSprite Baked Mesh");
                SolidSpriteAuthoring.ApplyToUnityMesh(in meshData, existingMesh);
                EditorUtility.SetDirty(existingMesh);
                bakedMesh = existingMesh;
            }
            else
            {
                bakedMesh = new Mesh { name = Path.GetFileNameWithoutExtension(meshPath) };
                SolidSpriteAuthoring.ApplyToUnityMesh(in meshData, bakedMesh);
                AssetDatabase.CreateAsset(bakedMesh, meshPath);
                Undo.RegisterCreatedObjectUndo(bakedMesh, "Create SolidSprite Baked Mesh");
            }

            GameObject? existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Material[]? preservedMaterials = null;
            if (existingPrefab != null)
            {
                MeshRenderer? existingRenderer = existingPrefab.GetComponent<MeshRenderer>();
                if (existingRenderer != null && existingRenderer.sharedMaterials != null && existingRenderer.sharedMaterials.Length > 0)
                {
                    preservedMaterials = existingRenderer.sharedMaterials;
                }
            }

            GameObject tempRoot = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            try
            {
                MeshFilter mf = tempRoot.AddComponent<MeshFilter>();
                MeshRenderer mr = tempRoot.AddComponent<MeshRenderer>();
                mf.sharedMesh = bakedMesh;

                AssignMaterials(mr, authoring, meshData.SubmeshCount, preservedMaterials);

                AttachCollider(tempRoot, bakedMesh, meshData, authoring.ColliderMode);

                if (authoring.SyncSortingGroup)
                {
                    SortingGroup sg = tempRoot.GetComponent<SortingGroup>();
                    if (sg == null)
                    {
                        sg = tempRoot.AddComponent<SortingGroup>();
                    }
                    SortingGroup? srcGroup = authoring.GetComponent<SortingGroup>();
                    if (srcGroup != null)
                    {
                        sg.sortingLayerID = srcGroup.sortingLayerID;
                        sg.sortingOrder = srcGroup.sortingOrder;
                    }
                }

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, prefabPath);
                if (savedPrefab != null)
                {
                    Undo.RegisterCreatedObjectUndo(savedPrefab, "Bake SolidSprite Prefab");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempRoot);
            }

            if (saveAssets)
            {
                AssetDatabase.SaveAssets();
            }
        }

        [MenuItem("Tools/SolidSprite/Bake Selected")]
        public static void BakeSelectionBatch()
        {
            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                Debug.LogWarning("SolidSprite: Select one or more GameObjects with a SolidSpriteAuthoring component before batch baking.");
                return;
            }

            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("SolidSprite Batch Bake");
            int bakedCount = 0;
            int errorCount = 0;
            var usedMeshPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedPrefabPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool cancelled = false;
            try
            {
                for (int chunkStart = 0; chunkStart < selected.Length && !cancelled; chunkStart += BakeBatchChunkSize)
                {
                    int chunkEnd = Math.Min(selected.Length, chunkStart + BakeBatchChunkSize);
                    AssetDatabase.StartAssetEditing();
                    try
                    {
                        for (int i = chunkStart; i < chunkEnd; i++)
                        {
                            GameObject go = selected[i];
                            float progress = (float)i / selected.Length;
                            if (EditorUtility.DisplayCancelableProgressBar("SolidSprite Batch Bake", $"Baking {go.name} ({i + 1}/{selected.Length})...", progress))
                            {
                                Debug.LogWarning($"SolidSprite batch bake cancelled after {bakedCount} item(s).");
                                cancelled = true;
                                break;
                            }

                            SolidSpriteAuthoring? authoring = go.GetComponent<SolidSpriteAuthoring>();
                            if (authoring == null || authoring.Sprite == null) continue;

                            try
                            {
                                string safeName = SanitizeAssetName(go.name);
                                string meshPath = !string.IsNullOrWhiteSpace(authoring.MeshOutputPath)
                                    && authoring.MeshOutputPath.StartsWith("Assets/", StringComparison.Ordinal)
                                    && authoring.MeshOutputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                                    && authoring.MeshOutputPath != "Assets/SolidSprite_Baked/BakedSprite_Mesh.asset"
                                    ? authoring.MeshOutputPath
                                    : $"Assets/SolidSprite_Baked/{safeName}_Mesh.asset";
                                string prefabPath = !string.IsNullOrWhiteSpace(authoring.PrefabOutputPath)
                                    && authoring.PrefabOutputPath.StartsWith("Assets/", StringComparison.Ordinal)
                                    && authoring.PrefabOutputPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                                    && authoring.PrefabOutputPath != "Assets/SolidSprite_Baked/BakedSprite.prefab"
                                    ? authoring.PrefabOutputPath
                                    : $"Assets/SolidSprite_Baked/{safeName}.prefab";

                                if (!usedMeshPaths.Add(meshPath))
                                {
                                    meshPath = $"Assets/SolidSprite_Baked/{safeName}_{i}_Mesh.asset";
                                    usedMeshPaths.Add(meshPath);
                                }
                                if (!usedPrefabPaths.Add(prefabPath))
                                {
                                    prefabPath = $"Assets/SolidSprite_Baked/{safeName}_{i}.prefab";
                                    usedPrefabPaths.Add(prefabPath);
                                }

                                BakeToPathsCore(authoring, meshPath, prefabPath, saveAssets: false);
                                bakedCount++;
                            }
                            catch (Exception ex)
                            {
                                errorCount++;
                                Debug.LogError($"SolidSprite failed to bake '{go.name}': {ex.Message}");
                            }
                        }
                    }
                    finally
                    {
                        AssetDatabase.StopAssetEditing();
                    }

                    AssetDatabase.SaveAssets();
                    EditorUtility.UnloadUnusedAssetsImmediate();
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Undo.CollapseUndoOperations(group);
            }

            if (bakedCount == 0 && errorCount == 0)
            {
                Debug.LogWarning("SolidSprite: No selected GameObjects had an assigned SolidSpriteAuthoring sprite.");
            }
            else
            {
                Debug.Log($"SolidSprite batch bake complete: {bakedCount} baked, {errorCount} error(s).");
            }
        }
#endif
    }
}
