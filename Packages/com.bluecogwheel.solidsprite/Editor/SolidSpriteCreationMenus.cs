// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SolidSprite.Editor
{
    [InitializeOnLoad]
    public static class SolidSpriteCreationMenus
    {
        private const string GameObjectMenuPath = "GameObject/3D Object/SolidSprite";
        private const string AssetMenuPath = "Assets/SolidSprite/Create 3D Cutout in Scene";
        private static readonly HashSet<SceneView> AttachedSceneViews = new HashSet<SceneView>();

        static SolidSpriteCreationMenus()
        {
            SceneView.beforeSceneGui -= OnSceneGUI;
            SceneView.beforeSceneGui += OnSceneGUI;
            SceneView.duringSceneGui -= OnSceneGUI;
#if UNITY_6000_0_OR_NEWER
            DragAndDrop.RemoveDropHandlerV2(OnSceneDrop);
            DragAndDrop.AddDropHandlerV2(OnSceneDrop);
#endif
            EditorApplication.delayCall += AttachAllOpenSceneViews;
        }

        private static void AttachAllOpenSceneViews()
        {
            AttachedSceneViews.RemoveWhere(sv => sv == null);
            foreach (SceneView sv in SceneView.sceneViews)
            {
                EnsureSceneViewDropAttached(sv);
            }
        }

        private static void EnsureSceneViewDropAttached(SceneView? sceneView)
        {
            if (sceneView == null || sceneView.rootVisualElement == null) return;
            if (!AttachedSceneViews.Add(sceneView)) return;

            VisualElement root = sceneView.rootVisualElement;
            root.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (!HasAnyImagePayload()) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);

            root.RegisterCallback<DragPerformEvent>(evt =>
            {
                List<DroppedImagePayload> items = ExtractImagePayloads();
                if (items.Count == 0) return;
                DragAndDrop.AcceptDrag();
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopPropagation();

                Vector3 dropPos = ComputeDropWorldPoint(sceneView, evt.localMousePosition);
                EditorApplication.delayCall += () => SpawnFromDroppedPayloads(items, dropPos, null);
            }, TrickleDown.TrickleDown);
        }

        private readonly struct DroppedImagePayload
        {
            public readonly Sprite? Sprite;
            public readonly Texture2D? Texture;
            public readonly string? Path;

            public DroppedImagePayload(Sprite? sprite, Texture2D? texture, string? path)
            {
                Sprite = sprite;
                Texture = texture;
                Path = path;
            }
        }

        private static void SpawnFromDroppedPayloads(List<DroppedImagePayload> items, Vector3 dropPos, Transform? parent)
        {
            if (items.Count == 0) return;
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(items.Count == 1 ? "Drop SolidSprite in Scene" : $"Drop {items.Count} SolidSprites in Scene");
            var spawned = new List<UnityEngine.Object>(items.Count);

            for (int i = 0; i < items.Count; i++)
            {
                DroppedImagePayload item = items[i];
                Sprite? resolved = item.Sprite;
                if (resolved == null && item.Texture != null)
                {
                    resolved = ResolveSpriteFromObject(item.Texture);
                }
                if (resolved == null && item.Path is string extPath && !string.IsNullOrEmpty(extPath))
                {
                    resolved = SolidSpriteAuthoringEditor.ImportOrLoadSpriteFromFile(extPath);
                }
                if (resolved != null)
                {
                    Vector3 offsetPos = dropPos + new Vector3(i * 1.25f, 0f, 0f);
                    SolidSpriteAuthoring created = CreateFromSpriteAsset(resolved, offsetPos);
                    if (parent != null)
                    {
                        created.transform.SetParent(parent, true);
                    }
                    spawned.Add(created.gameObject);
                }
            }

            if (spawned.Count > 0)
            {
                Selection.objects = spawned.ToArray();
            }
            Undo.CollapseUndoOperations(undoGroup);
        }

#if UNITY_6000_0_OR_NEWER
        private static DragAndDropVisualMode OnSceneDrop(
            UnityEngine.Object dropUpon,
            Vector3 worldPosition,
            Vector2 viewportPosition,
            Transform parentForDraggedObjects,
            bool perform)
        {
            List<DroppedImagePayload> items = ExtractImagePayloads();
            if (items.Count == 0)
            {
                return DragAndDropVisualMode.None;
            }

            if (perform)
            {
                Vector3 targetPos = worldPosition;
                EditorApplication.delayCall += () => SpawnFromDroppedPayloads(items, targetPos, parentForDraggedObjects);
            }

            return DragAndDropVisualMode.Copy;
        }
#endif

        [MenuItem(GameObjectMenuPath, false, 10)]
        public static void CreateFromMenu(MenuCommand menuCommand)
        {
            var go = new GameObject("SolidSprite");
            GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go, "Create SolidSprite");

            var authoring = go.AddComponent<SolidSpriteAuthoring>();
            string safeName = AssetBaker.SanitizeAssetName(go.name);
            authoring.MeshOutputPath = $"Assets/SolidSprite_Baked/{safeName}_Mesh.asset";
            authoring.PrefabOutputPath = $"Assets/SolidSprite_Baked/{safeName}.prefab";
            EditorUtility.SetDirty(authoring);

            Selection.activeGameObject = go;
        }

        [MenuItem(AssetMenuPath, true)]
        public static bool ValidateCreateFromSelectedAsset()
        {
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                if (obj is Sprite || obj is Texture2D) return true;
            }
            return Selection.activeObject is Sprite || Selection.activeObject is Texture2D;
        }

        [MenuItem(AssetMenuPath, false, 20)]
        public static void CreateFromSelectedAsset()
        {
            var sprites = new List<Sprite>();
            var seenTextures = new HashSet<Texture2D>();
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                if (obj is Sprite s)
                {
                    if (s.texture != null) seenTextures.Add(s.texture);
                    sprites.Add(s);
                }
            }
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                if (obj is Texture2D t && seenTextures.Add(t))
                {
                    Sprite? resolved = ResolveSpriteFromObject(t);
                    if (resolved != null) sprites.Add(resolved);
                }
            }
            if (sprites.Count == 0 && Selection.activeObject != null)
            {
                Sprite? fallback = ResolveSpriteFromObject(Selection.activeObject);
                if (fallback != null) sprites.Add(fallback);
            }
            if (sprites.Count == 0)
            {
                Debug.LogWarning("SolidSprite: Select a valid Sprite or Texture2D asset.");
                return;
            }

            Vector3 basePos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(sprites.Count == 1 ? $"Create SolidSprite ({sprites[0].name})" : $"Create {sprites.Count} SolidSprites");
            var spawned = new List<UnityEngine.Object>(sprites.Count);
            for (int i = 0; i < sprites.Count; i++)
            {
                SolidSpriteAuthoring created = CreateFromSpriteAsset(sprites[i], basePos + new Vector3(i * 1.25f, 0f, 0f));
                spawned.Add(created.gameObject);
            }
            Selection.objects = spawned.ToArray();
            Undo.CollapseUndoOperations(undoGroup);
        }

        public static SolidSpriteAuthoring CreateFromSpriteAsset(Sprite sprite, Vector3? worldPos = null)
        {
            if (sprite == null) throw new ArgumentNullException(nameof(sprite));

            if (sprite.texture != null && !sprite.texture.isReadable)
            {
                string assetPath = AssetDatabase.GetAssetPath(sprite.texture);
                string ext = Path.GetExtension(assetPath);
                if (string.Equals(ext, ".psd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".psb", StringComparison.OrdinalIgnoreCase))
                {
                    string targetName = sprite.name;
                    Sprite? reloaded = SolidSpriteAuthoringEditor.EnsureTextureImportedAsSprite(assetPath);
                    foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
                    {
                        if (obj is Sprite candidate && candidate.name == targetName)
                        {
                            reloaded = candidate;
                            break;
                        }
                    }
                    if (reloaded != null) sprite = reloaded;
                }
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Create SolidSprite ({sprite.name})");

            var go = new GameObject(string.IsNullOrWhiteSpace(sprite.name) ? "SolidSprite" : sprite.name);
            if (worldPos.HasValue)
            {
                go.transform.position = worldPos.Value;
            }
            else if (SceneView.lastActiveSceneView != null)
            {
                go.transform.position = SceneView.lastActiveSceneView.pivot;
            }
            Undo.RegisterCreatedObjectUndo(go, $"Create SolidSprite ({sprite.name})");

            var authoring = go.AddComponent<SolidSpriteAuthoring>();
            authoring.Sprite = sprite;
            string safeName = AssetBaker.SanitizeAssetName(go.name);
            authoring.MeshOutputPath = $"Assets/SolidSprite_Baked/{safeName}_Mesh.asset";
            authoring.PrefabOutputPath = $"Assets/SolidSprite_Baked/{safeName}.prefab";
            EditorUtility.SetDirty(authoring);

            SolidSpritePreviewCache.RebuildSingle(authoring, out _, out _);
            Selection.activeGameObject = go;
            Undo.CollapseUndoOperations(undoGroup);
            return authoring;
        }

        private static void OnSceneGUI(SceneView sceneView)
        {
            EnsureSceneViewDropAttached(sceneView);
            Event evt = Event.current;
            if (evt == null || (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform))
            {
                return;
            }

            List<DroppedImagePayload> items = ExtractImagePayloads();
            if (items.Count == 0)
            {
                return;
            }

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            evt.Use();

            if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Vector3 dropPos = ComputeDropWorldPoint(sceneView, evt.mousePosition);
                EditorApplication.delayCall += () => SpawnFromDroppedPayloads(items, dropPos, null);
            }
        }

        private static bool HasAnyImagePayload()
        {
            if (DragAndDrop.objectReferences != null)
            {
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    UnityEngine.Object obj = DragAndDrop.objectReferences[i];
                    if (obj is Sprite || obj is Texture2D) return true;
                }
            }
            if (DragAndDrop.paths != null)
            {
                for (int i = 0; i < DragAndDrop.paths.Length; i++)
                {
                    if (IsSupportedImageExtension(DragAndDrop.paths[i])) return true;
                }
            }
            return false;
        }

        private static List<DroppedImagePayload> ExtractImagePayloads()
        {
            var items = new List<DroppedImagePayload>();
            var seenTextures = new HashSet<Texture2D>();
            var seenSprites = new HashSet<Sprite>();

            if (DragAndDrop.objectReferences != null)
            {
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    if (DragAndDrop.objectReferences[i] is Sprite s && seenSprites.Add(s))
                    {
                        if (s.texture != null) seenTextures.Add(s.texture);
                        items.Add(new DroppedImagePayload(s, null, null));
                    }
                }
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    if (DragAndDrop.objectReferences[i] is Texture2D t && seenTextures.Add(t))
                    {
                        items.Add(new DroppedImagePayload(null, t, null));
                    }
                }
            }

            if (items.Count == 0 && DragAndDrop.paths != null)
            {
                for (int i = 0; i < DragAndDrop.paths.Length; i++)
                {
                    string p = DragAndDrop.paths[i];
                    if (IsSupportedImageExtension(p))
                    {
                        items.Add(new DroppedImagePayload(null, null, p));
                    }
                }
            }
            return items;
        }

        private static bool IsSupportedImageExtension(string p)
        {
            string ext = Path.GetExtension(p);
            return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".psd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".psb", StringComparison.OrdinalIgnoreCase);
        }

        private static Sprite? ResolveSpriteFromObject(UnityEngine.Object? obj)
        {
            if (obj is Sprite s) return s;
            if (obj is Texture2D tex)
            {
                string path = AssetDatabase.GetAssetPath(tex);
                return string.IsNullOrEmpty(path) ? null : SolidSpriteAuthoringEditor.EnsureTextureImportedAsSprite(path);
            }
            return null;
        }

        private static Vector3 ComputeDropWorldPoint(SceneView sceneView, Vector2 guiPos)
        {
            Camera? cam = sceneView.camera;
            Ray ray;
            if (cam != null)
            {
                Vector2 px = EditorGUIUtility.PointsToPixels(guiPos);
                ray = cam.ScreenPointToRay(new Vector3(px.x, cam.pixelHeight - px.y, 0f));
            }
            else
            {
                ray = HandleUtility.GUIPointToWorldRay(guiPos);
            }
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (ground.Raycast(ray, out float enter) && enter > 0f && enter < 200f)
            {
                return ray.GetPoint(enter);
            }
            return sceneView.pivot;
        }
    }
}
