// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System.IO;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
#endif

namespace SolidSprite.Editor
{
    public static partial class AssetBaker
    {
#if UNITY_EDITOR
        private static void AttachCollider(GameObject root, Mesh bakedMesh, in MeshData meshData, BakeColliderMode mode)
        {
            switch (mode)
            {
                case BakeColliderMode.Box:
                    BoxCollider box = root.AddComponent<BoxCollider>();
                    box.center = bakedMesh.bounds.center;
                    box.size = bakedMesh.bounds.size;
                    break;
                case BakeColliderMode.MeshConvex:
                    int triCount = (meshData.Submesh0Triangles.Length
                        + meshData.Submesh1Triangles.Length
                        + (meshData.Submesh2Triangles?.Length ?? 0)) / 3;
                    if (triCount > 255)
                    {
                        Debug.LogWarning(
                            $"SolidSprite: '{root.name}' has {triCount} triangles, exceeding the 255-triangle PhysX convex hull limit. Consider BakeColliderMode.Box or BakeColliderMode.MeshNonConvex.");
                    }
                    MeshCollider convexMc = root.AddComponent<MeshCollider>();
                    convexMc.sharedMesh = bakedMesh;
                    convexMc.convex = true;
                    break;
                case BakeColliderMode.MeshNonConvex:
                    MeshCollider nonConvexMc = root.AddComponent<MeshCollider>();
                    nonConvexMc.sharedMesh = bakedMesh;
                    nonConvexMc.convex = false;
                    break;
            }
        }

        private static Material? ResolveOrCreateSharedSpriteMaterial(Sprite sprite, Color rimTint, Material? templateMat)
        {
            Texture2D? tex = sprite != null ? sprite.texture : null;
            if (tex == null) return templateMat;

            string safeTexName = string.Join("_", tex.name.Split(Path.GetInvalidFileNameChars()));
            if (string.IsNullOrWhiteSpace(safeTexName)) safeTexName = "SolidSprite";
            string matPath = $"Assets/SolidSprite_Baked/Materials/{safeTexName}_SolidSprite.mat";

            Material? existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null)
            {
                if (existing.HasProperty("_BaseMap")) existing.SetTexture("_BaseMap", tex);
                if (existing.HasProperty("_RimTint")) existing.SetColor("_RimTint", rimTint);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            Shader? litShader = Shader.Find("SolidSprite/URP/Lit");
            Material? created = templateMat != null
                ? new Material(templateMat)
                : (litShader != null ? new Material(litShader) : null);
            if (created == null) return null;

            created.name = $"{safeTexName}_SolidSprite";
            if (created.HasProperty("_BaseMap")) created.SetTexture("_BaseMap", tex);
            if (created.HasProperty("_BaseColor")) created.SetColor("_BaseColor", Color.white);
            if (created.HasProperty("_RimTint")) created.SetColor("_RimTint", rimTint);
            EnsureParentFolder(matPath);
            AssetDatabase.CreateAsset(created, matPath);
            return created;
        }

        private static void AssignMaterials(
            MeshRenderer renderer,
            SolidSpriteAuthoring authoring,
            int submeshCount,
            Material[]? preserved)
        {
            Sprite? sprite = authoring.Sprite;
            if (sprite == null) return;
            Sprite? backSprite = authoring.BackSprite;
            Color rimTint = authoring.RimTint;
            bool splitSides = authoring.SplitSideSubmesh;
            Material? sideMaterial = authoring.SideMaterial;
            Material? backMaterial = authoring.BackMaterial;
            Material? defaultLit = AssetDatabase.LoadAssetAtPath<Material>(
                "Packages/com.bluecogwheel.solidsprite/Materials/SolidSprite-URPLit.mat");
            Material? sharedSpriteMat = ResolveOrCreateSharedSpriteMaterial(sprite, rimTint, defaultLit) ?? defaultLit;

            Material? capMat = (preserved != null && preserved.Length > 0 && preserved[0] != null)
                ? preserved[0]
                : sharedSpriteMat;
            if (capMat != null && capMat.HasProperty("_RimTint"))
            {
                capMat.SetColor("_RimTint", rimTint);
                EditorUtility.SetDirty(capMat);
            }

            if (capMat == null) return;

            Material rimMat = sideMaterial != null
                ? sideMaterial
                : (preserved != null && preserved.Length > 1 && preserved[1] != null ? preserved[1] : capMat);

            Material resolvedBackMat = backMaterial != null
                ? backMaterial
                : (backSprite != null && backSprite.texture != sprite.texture
                    ? ResolveOrCreateSharedSpriteMaterial(backSprite, rimTint, defaultLit) ?? capMat
                    : capMat);

            if (submeshCount >= 3)
            {
                renderer.sharedMaterials = new[] { capMat, rimMat, resolvedBackMat };
            }
            else if (submeshCount == 2)
            {
                renderer.sharedMaterials = splitSides
                    ? new[] { capMat, rimMat }
                    : new[] { capMat, resolvedBackMat };
            }
            else
            {
                renderer.sharedMaterials = new[] { capMat };
            }
        }

        private static void EnsureParentFolder(string assetPath)
        {
            string? dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (dir == null || string.IsNullOrEmpty(dir) || AssetDatabase.IsValidFolder(dir)) return;

            string[] parts = dir.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
#endif
    }
}
