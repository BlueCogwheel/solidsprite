// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SolidSprite.Editor
{
    [InitializeOnLoad]
    internal static class SolidSpritePreviewCache
    {
        internal sealed class Entry
        {
            public SolidSpriteAuthoring? Authoring;
            public Mesh? PreviewMesh;
            public Material? PreviewMaterial;
            public Material? BackPreviewMaterial;
        }

        private static readonly List<Entry> Entries = new List<Entry>();

        static SolidSpritePreviewCache()
        {
            EditorApplication.hierarchyChanged += PruneDestroyed;
            ObjectChangeEvents.changesPublished += HandleObjectChanges;
            AssemblyReloadEvents.beforeAssemblyReload += ClearAll;
            AssemblyReloadEvents.afterAssemblyReload += RebuildAllInScene;
            EditorSceneManager.sceneSaving += HandleSceneSaving;
            EditorSceneManager.sceneSaved += HandleSceneSaved;
            EditorSceneManager.sceneClosing += HandleSceneClosing;
            Undo.undoRedoPerformed += HandleUndoRedo;
        }

        private static void HandleObjectChanges(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy) continue;

                stream.GetCreateGameObjectHierarchyEvent(i, out CreateGameObjectHierarchyEventArgs args);
#if UNITY_6000_3_OR_NEWER
                GameObject? root = EditorUtility.EntityIdToObject(args.entityId) as GameObject;
#else
                GameObject? root = EditorUtility.InstanceIDToObject(args.instanceId) as GameObject;
#endif
                if (root == null) continue;

                SolidSpriteAuthoring[] components = root.GetComponentsInChildren<SolidSpriteAuthoring>(true);
                for (int c = 0; c < components.Length; c++)
                {
                    SolidSpriteAuthoring authoring = components[c];
                    if (authoring == null || authoring.Sprite == null) continue;

                    MeshFilter? mf = authoring.GetComponent<MeshFilter>();
                    bool untracked = IndexOf(authoring) < 0;
                    bool sharedWithOther = false;
                    if (mf != null && mf.sharedMesh != null)
                    {
                        for (int e = 0; e < Entries.Count; e++)
                        {
                            if (!ReferenceEquals(Entries[e].Authoring, authoring) && Entries[e].PreviewMesh == mf.sharedMesh)
                            {
                                sharedWithOther = true;
                                break;
                            }
                        }
                    }

                    if (untracked || sharedWithOther || (mf != null && mf.sharedMesh == null))
                    {
                        if (sharedWithOther && mf != null) mf.sharedMesh = null;
                        RebuildSingle(authoring, out _, out _);
                    }
                }
            }
        }

        private static int IndexOf(SolidSpriteAuthoring authoring)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (ReferenceEquals(Entries[i].Authoring, authoring) || Entries[i].Authoring == authoring) return i;
            }
            return -1;
        }

        public static Entry GetOrCreate(SolidSpriteAuthoring authoring)
        {
            int idx = IndexOf(authoring);
            if (idx >= 0)
            {
                Entries[idx].Authoring = authoring;
                return Entries[idx];
            }
            var entry = new Entry { Authoring = authoring };
            Entries.Add(entry);
            return entry;
        }

        public static Mesh? GetPreviewMesh(SolidSpriteAuthoring authoring)
        {
            int idx = IndexOf(authoring);
            return idx >= 0 ? Entries[idx].PreviewMesh : null;
        }

        public static void DestroyFor(SolidSpriteAuthoring? authoring)
        {
            if (authoring == null) { PruneDestroyed(); return; }
            int idx = IndexOf(authoring);
            if (idx >= 0)
            {
                DetachAndDestroyEntry(Entries[idx]);
                Entries.RemoveAt(idx);
            }
        }

        public static void ClearAll()
        {
            for (int i = 0; i < Entries.Count; i++) DetachAndDestroyEntry(Entries[i]);
            Entries.Clear();
        }

        public static void PruneDestroyed()
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                if (Entries[i].Authoring == null)
                {
                    DetachAndDestroyEntry(Entries[i]);
                    Entries.RemoveAt(i);
                }
            }
        }

        public static void RebuildAllInScene()
        {
            PruneDestroyed();
#if UNITY_6000_3_OR_NEWER
            SolidSpriteAuthoring[] all = UnityEngine.Object.FindObjectsByType<SolidSpriteAuthoring>();
#else
            SolidSpriteAuthoring[] all = UnityEngine.Object.FindObjectsByType<SolidSpriteAuthoring>(FindObjectsSortMode.None);
#endif
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].Sprite != null) RebuildSingle(all[i], out _, out _);
            }
        }

        public static bool RebuildSingle(SolidSpriteAuthoring authoring, out PixelExtractionResult extraction, out string? error)
        {
            extraction = default;
            error = null;

            if (authoring.Sprite == null) { DestroyFor(authoring); return false; }

            try
            {
                extraction = CpuPixelSource.Extract(authoring.Sprite);
                if (extraction.RequiresReadWriteEnable) { DestroyFor(authoring); return false; }

                AffineUvTransform atlas = CpuPixelSource.ResolveAtlasTransform(authoring.Sprite);
                MesherOptions options = authoring.BuildOptions(extraction.Width);
                options.RgbaBytes = extraction.RgbaBytes;
                if (authoring.BackSprite != null && authoring.BackSprite.texture != null)
                {
                    options.HasBackAtlas = true;
                    options.SameBackTexture = authoring.BackSprite.texture == authoring.Sprite.texture;
                    options.BackAtlasTransform = CpuPixelSource.ResolveAtlasTransform(authoring.BackSprite);
                    options.BackWidth = Mathf.Max(1, Mathf.RoundToInt(authoring.BackSprite.rect.width));
                    options.BackHeight = Mathf.Max(1, Mathf.RoundToInt(authoring.BackSprite.rect.height));
                }

                MeshData meshData = SolidSpriteMesher.Generate(
                    new PixelMask(extraction.Width, extraction.Height, extraction.AlphaBytes),
                    in options,
                    in atlas);

                Entry entry = GetOrCreate(authoring);
                if (entry.PreviewMesh == null)
                {
                    entry.PreviewMesh = new Mesh
                    {
                        name = $"{authoring.Sprite.name}_Preview",
                        hideFlags = HideFlags.HideAndDontSave
                    };
                }

                SolidSpriteAuthoring.ApplyToUnityMesh(in meshData, entry.PreviewMesh);
                authoring.EnsureManagedComponentsLocked();

                MeshFilter? mf = authoring.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = entry.PreviewMesh;

                ApplyPreviewMaterials(authoring, entry);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                DestroyFor(authoring);
                return false;
            }
        }

        private static void ApplyPreviewMaterials(SolidSpriteAuthoring authoring, Entry entry)
        {
            MeshRenderer? mr = authoring.GetComponent<MeshRenderer>();
            if (mr == null || authoring.Sprite == null) return;

            Shader? litShader = Shader.Find("SolidSprite/URP/Lit");
            if (litShader == null) return;

            if (entry.PreviewMaterial == null || entry.PreviewMaterial.shader != litShader)
            {
                if (entry.PreviewMaterial != null) UnityEngine.Object.DestroyImmediate(entry.PreviewMaterial);
                entry.PreviewMaterial = new Material(litShader)
                {
                    name = $"{authoring.Sprite.name}_PreviewMat",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            entry.PreviewMaterial.SetTexture("_BaseMap", authoring.Sprite.texture);
            entry.PreviewMaterial.SetColor("_BaseColor", Color.white);
            entry.PreviewMaterial.SetColor("_RimTint", authoring.RimTint);

            bool hasSeparateBack = authoring.BackSprite != null
                && authoring.BackSprite.texture != null
                && authoring.BackSprite.texture != authoring.Sprite.texture;
            Material? backMat = null;
            if (hasSeparateBack)
            {
                if (authoring.BackMaterial != null)
                {
                    backMat = authoring.BackMaterial;
                }
                else
                {
                    Sprite? backSprite = authoring.BackSprite;
                    if (entry.BackPreviewMaterial == null || entry.BackPreviewMaterial.shader != litShader)
                    {
                        if (entry.BackPreviewMaterial != null) UnityEngine.Object.DestroyImmediate(entry.BackPreviewMaterial);
                        entry.BackPreviewMaterial = new Material(litShader)
                        {
                            name = $"{(backSprite != null ? backSprite.name : "SolidSprite")}_BackPreviewMat",
                            hideFlags = HideFlags.HideAndDontSave
                        };
                    }
                    if (backSprite != null) entry.BackPreviewMaterial.SetTexture("_BaseMap", backSprite.texture);
                    entry.BackPreviewMaterial.SetColor("_BaseColor", Color.white);
                    entry.BackPreviewMaterial.SetColor("_RimTint", authoring.RimTint);
                    backMat = entry.BackPreviewMaterial;
                }
            }

            Material resolvedBackMat = backMat ?? entry.PreviewMaterial;
            if (authoring.SplitSideSubmesh && hasSeparateBack)
            {
                Material rimMat = authoring.SideMaterial != null ? authoring.SideMaterial : entry.PreviewMaterial;
                mr.sharedMaterials = new[] { entry.PreviewMaterial, rimMat, resolvedBackMat };
            }
            else if (authoring.SplitSideSubmesh)
            {
                Material rimMat = authoring.SideMaterial != null ? authoring.SideMaterial : entry.PreviewMaterial;
                mr.sharedMaterials = new[] { entry.PreviewMaterial, rimMat };
            }
            else if (hasSeparateBack)
            {
                mr.sharedMaterials = new[] { entry.PreviewMaterial, resolvedBackMat };
            }
            else
            {
                mr.sharedMaterials = new[] { entry.PreviewMaterial };
            }
        }

        private static void DetachAndDestroyEntry(Entry entry)
        {
            if (entry.Authoring != null)
            {
                MeshFilter? mf = entry.Authoring.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh == entry.PreviewMesh) mf.sharedMesh = null;

                MeshRenderer? mr = entry.Authoring.GetComponent<MeshRenderer>();
                if (mr != null && entry.PreviewMaterial != null)
                {
                    Material[] mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == entry.PreviewMaterial)
                        {
                            mr.sharedMaterials = Array.Empty<Material>();
                            break;
                        }
                    }
                }
            }

            if (entry.PreviewMesh != null) { UnityEngine.Object.DestroyImmediate(entry.PreviewMesh); entry.PreviewMesh = null; }
            if (entry.PreviewMaterial != null) { UnityEngine.Object.DestroyImmediate(entry.PreviewMaterial); entry.PreviewMaterial = null; }
            if (entry.BackPreviewMaterial != null) { UnityEngine.Object.DestroyImmediate(entry.BackPreviewMaterial); entry.BackPreviewMaterial = null; }
        }

        private static void HandleSceneSaving(Scene scene, string path) => ClearAll();
        private static void HandleSceneSaved(Scene scene) => RebuildAllInScene();
        private static void HandleSceneClosing(Scene scene, bool removingScene) => ClearAll();
        private static void HandleUndoRedo() => RebuildAllInScene();
    }
}
#endif
