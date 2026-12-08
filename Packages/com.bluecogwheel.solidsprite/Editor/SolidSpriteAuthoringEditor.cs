// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace SolidSprite.Editor
{
    [CustomEditor(typeof(SolidSpriteAuthoring))]
    public partial class SolidSpriteAuthoringEditor : UnityEditor.Editor
    {
        private const string InspectorUxmlPath = "Packages/com.bluecogwheel.solidsprite/Editor/UI/Layouts/SolidSpriteAuthoringInspector.uxml";
        private const string EditorUssPath = "Packages/com.bluecogwheel.solidsprite/Editor/UI/Styles/SolidSpriteEditor.uss";

        private bool _isEnabled;
        private bool _hasDiagnostics;
        private PixelExtractionResult _lastExtraction;
        private string? _lastError;
        private string? _lastBakeSuccess;

        private VisualElement? _warningsHost;
        private Label? _meshReadout;
        private Button? _bakeBtn;
        private HelpBox? _bakeStatus;

        private static bool GetFoldout(string key, bool defaultVal = true)
            => SessionState.GetBool($"SolidSprite.Authoring.{key}", defaultVal);

        private static void SetFoldout(string key, bool val)
            => SessionState.SetBool($"SolidSprite.Authoring.{key}", val);

        private void OnEnable()
        {
            _isEnabled = true;
            var authoring = target as SolidSpriteAuthoring;
            if (authoring == null) return;

            serializedObject.Update();
            SerializedProperty meshProp = serializedObject.FindProperty("materialAndBake.meshOutputPath");
            SerializedProperty prefabProp = serializedObject.FindProperty("materialAndBake.prefabOutputPath");
            string safeName = AssetBaker.SanitizeAssetName(authoring.gameObject.name);
            bool pathChanged = false;
            if (meshProp != null &&
                (string.IsNullOrWhiteSpace(meshProp.stringValue) ||
                 meshProp.stringValue == "Assets/SolidSprite_Baked/BakedSprite_Mesh.asset"))
            {
                meshProp.stringValue = $"Assets/SolidSprite_Baked/{safeName}_Mesh.asset";
                pathChanged = true;
            }
            if (prefabProp != null &&
                (string.IsNullOrWhiteSpace(prefabProp.stringValue) ||
                 prefabProp.stringValue == "Assets/SolidSprite_Baked/BakedSprite.prefab"))
            {
                prefabProp.stringValue = $"Assets/SolidSprite_Baked/{safeName}.prefab";
                pathChanged = true;
            }
            if (pathChanged) serializedObject.ApplyModifiedPropertiesWithoutUndo();
            RebuildPreview(authoring);
        }

        private void OnDisable() => _isEnabled = false;

        private void OnDestroy()
        {
            _isEnabled = false;
            SolidSpritePreviewCache.PruneDestroyed();
        }

        public override VisualElement CreateInspectorGUI()
        {
            var authoring = (SolidSpriteAuthoring)target;
            var root = new VisualElement();

            VisualTreeAsset? tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InspectorUxmlPath);
            StyleSheet? uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(EditorUssPath);
            if (uss != null) root.styleSheets.Add(uss);
            if (!EditorGUIUtility.isProSkin) root.AddToClassList("ss-light-theme");
            if (tree != null) tree.CloneTree(root);

            SerializedProperty spriteProp = serializedObject.FindProperty("sprite");
            var spriteSlot = root.Q<VisualElement>("ss-sprite-slot");
            if (spriteSlot != null && spriteProp != null)
            {
                var spriteField = new PropertyField(spriteProp, "Source Sprite");
                spriteField.BindProperty(spriteProp);
                spriteSlot.Add(spriteField);
            }

            root.Q<Button>("ss-browse-btn")?.RegisterCallback<ClickEvent>(_ => BrowseForSprite(authoring));

            root.Q<Button>("ss-preset-voxel")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.PixelVoxel));
            root.Q<Button>("ss-preset-standee")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(new SolidSpritePreset(0.12f, 128, UvFilterMode.Point, false, PivotAlignmentMode.BottomCenter, ExtrusionProfile.Flat)));
            root.Q<Button>("ss-preset-smooth")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.SmoothCutout));
            root.Q<Button>("ss-preset-beveled")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.BeveledCutout, 0.35f, 0.85f));
            root.Q<Button>("ss-preset-inflated")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.InflatedPillow, 0.65f, 1.0f));
            root.Q<Button>("ss-preset-reset")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(new SolidSpritePreset(0.25f, 128, UvFilterMode.Point, false, PivotAlignmentMode.SpritePivot, ExtrusionProfile.Flat), resetAll: true));

            BuildExtrusionFoldout(root.Q<Foldout>("ss-fold-extrusion"));
            BuildAdvancedFoldout(root.Q<Foldout>("ss-fold-advanced"));
            BuildUvFoldout(root.Q<Foldout>("ss-fold-uv"));
            BuildMaterialsFoldout(root.Q<Foldout>("ss-fold-materials"));
            BuildBakeFoldout(root, authoring);

            _warningsHost = root.Q<VisualElement>("ss-warnings-host");
            _meshReadout = root.Q<Label>("ss-mesh-readout");

            root.TrackSerializedObjectValue(serializedObject, _ =>
            {
                _lastBakeSuccess = null;
                RebuildPreview(authoring);
                RefreshStatusViews(authoring);
            });

            RefreshStatusViews(authoring);
            return root;
        }

        private void BuildExtrusionFoldout(Foldout? fold)
        {
            if (fold == null) return;
            BindFoldoutSession(fold, "FoldExtrusion", true);
            PropertyField? depthField = AddBoundField(fold, "extrusion.extrusionDepth", "Extrusion Depth");
            SerializedProperty? depthProp = serializedObject.FindProperty("extrusion.extrusionDepth");
            SerializedProperty? propDepthProp = serializedObject.FindProperty("extrusion.proportionalDepth");
            if (depthField != null && depthProp != null && propDepthProp != null)
            {
                depthField.TrackPropertyValue(depthProp, _ =>
                {
                    if (propDepthProp.boolValue)
                    {
                        serializedObject.Update();
                        propDepthProp.boolValue = false;
                        serializedObject.ApplyModifiedProperties();
                    }
                });
            }
            AddBoundField(fold, "contour.alphaCutoff", "Alpha Cutoff (1-255)");
            AddBoundField(fold, "extrusion.pivotAlignment", "Pivot Alignment");

            SerializedProperty? profileProp = serializedObject.FindProperty("contour.profile");
            PropertyField? profileField = AddBoundField(fold, "contour.profile", "Edge Profile");
            PropertyField? bevelField = AddBoundField(fold, "contour.bevelWidth", "Bevel Width");
            PropertyField? reliefField = AddBoundField(fold, "contour.reliefStrength", "Relief Normals");

            void UpdateProfileVisibility()
            {
                bool show = profileProp != null && profileProp.enumValueIndex != (int)ExtrusionProfile.Flat;
                bevelField?.EnableInClassList("ss-hidden", !show);
                reliefField?.EnableInClassList("ss-hidden", !show);
            }

            UpdateProfileVisibility();
            if (profileProp != null && profileField != null)
            {
                profileField.TrackPropertyValue(profileProp, _ => UpdateProfileVisibility());
            }
        }

        private void BuildAdvancedFoldout(Foldout? fold)
        {
            if (fold == null) return;
            BindFoldoutSession(fold, "FoldAdvanced", false);
            AddBoundField(fold, "contour.microDetailWeight", "Micro Detail");

            SerializedProperty? propDepthProp = serializedObject.FindProperty("extrusion.proportionalDepth");
            PropertyField? propDepthField = AddBoundField(fold, "extrusion.proportionalDepth", "Proportional Depth");
            PropertyField? depthRatioField = AddBoundField(fold, "extrusion.depthRatio", "Depth Ratio");

            void UpdateDepthRatioVisibility()
                => depthRatioField?.EnableInClassList("ss-hidden", propDepthProp == null || !propDepthProp.boolValue);

            UpdateDepthRatioVisibility();
            if (propDepthProp != null && propDepthField != null)
            {
                propDepthField.TrackPropertyValue(propDepthProp, _ => UpdateDepthRatioVisibility());
            }

            AddBoundField(fold, "contour.despeckleAlpha", "Despeckle Fringe");
            AddBoundField(fold, "contour.dehaloBorder", "Dehalo Border");
            AddBoundField(fold, "contour.taubinSmoothRelief", "Smooth Relief Caps");

            SerializedProperty? smoothProp = serializedObject.FindProperty("contour.smoothContours");
            PropertyField? smoothField = AddBoundField(fold, "contour.smoothContours", "Smooth Contours");
            PropertyField? earcutField = AddBoundField(fold, "extrusion.useEarcutCaps", "Smooth Triangulated Caps");

            void UpdateEarcutEnabled() => earcutField?.SetEnabled(smoothProp == null || !smoothProp.boolValue);
            UpdateEarcutEnabled();
            if (smoothProp != null && smoothField != null)
            {
                smoothField.TrackPropertyValue(smoothProp, _ => UpdateEarcutEnabled());
            }
        }

        private void BuildUvFoldout(Foldout? fold)
        {
            if (fold == null) return;
            BindFoldoutSession(fold, "FoldUv", true);
            AddBoundField(fold, "contour.filterMode", "Filter Mode");
        }

        private void BuildMaterialsFoldout(Foldout? fold)
        {
            if (fold == null) return;
            BindFoldoutSession(fold, "FoldMaterials", true);

            SerializedProperty? splitProp = serializedObject.FindProperty("materialAndBake.splitSideSubmesh");
            PropertyField? splitField = AddBoundField(fold, "materialAndBake.splitSideSubmesh", "Split Side Submesh");
            PropertyField? sideMatField = AddBoundField(fold, "materialAndBake.sideMaterial", "Side Rim Material");

            void UpdateSideMatVisibility()
                => sideMatField?.EnableInClassList("ss-hidden", splitProp == null || !splitProp.boolValue);

            UpdateSideMatVisibility();
            if (splitProp != null && splitField != null)
            {
                splitField.TrackPropertyValue(splitProp, _ => UpdateSideMatVisibility());
            }

            SerializedProperty? backSpriteProp = serializedObject.FindProperty("materialAndBake.backSprite");
            PropertyField? backSpriteField = AddBoundField(fold, "materialAndBake.backSprite", "Back Sprite (Optional)");
            PropertyField? backMatField = AddBoundField(fold, "materialAndBake.backMaterial", "Back Material (Optional)");

            void UpdateBackMatVisibility()
                => backMatField?.EnableInClassList("ss-hidden", backSpriteProp == null || backSpriteProp.objectReferenceValue == null);

            UpdateBackMatVisibility();
            if (backSpriteProp != null && backSpriteField != null)
            {
                backSpriteField.TrackPropertyValue(backSpriteProp, _ => UpdateBackMatVisibility());
            }

            AddBoundField(fold, "materialAndBake.rimTint", "Rim Tint");
            AddBoundField(fold, "materialAndBake.syncSortingGroup", "Sync SortingGroup");
        }

        private void BuildBakeFoldout(VisualElement root, SolidSpriteAuthoring authoring)
        {
            Foldout? fold = root.Q<Foldout>("ss-fold-bake");
            if (fold != null) BindFoldoutSession(fold, "FoldBake", true);

            VisualElement? host = root.Q<VisualElement>("ss-bake-fields");
            if (host != null)
            {
                AddBoundField(host, "materialAndBake.colliderMode", "Bake Collider");
                AddPathRowWithBrowse(host, "materialAndBake.meshOutputPath", "Mesh Asset Path", "Select Mesh Asset Path", "asset", authoring.MeshOutputPath, path => authoring.MeshOutputPath = path, authoring);
                AddPathRowWithBrowse(host, "materialAndBake.prefabOutputPath", "Prefab Asset Path", "Select Prefab Asset Path", "prefab", authoring.PrefabOutputPath, path => authoring.PrefabOutputPath = path, authoring);
            }

            _bakeStatus = root.Q<HelpBox>("ss-bake-status");
            _bakeBtn = root.Q<Button>("ss-bake-btn");
            if (_bakeBtn != null)
            {
                _bakeBtn.clicked += () =>
                {
                    try
                    {
                        _lastError = null;
                        BakeOutputPaths paths = new BakeOutputPaths(
                            authoring.MeshOutputPath,
                            authoring.PrefabOutputPath,
                            authoring.SyncSortingGroup);
                        AssetBaker.BakeToPaths(authoring, paths.MeshAssetPath, paths.PrefabAssetPath);
                        _lastBakeSuccess = $"Baked {paths.MeshAssetPath} and {paths.PrefabAssetPath}";
                        UnityEngine.Object? prefabObj = AssetDatabase.LoadAssetAtPath<GameObject>(paths.PrefabAssetPath);
                        if (prefabObj != null) EditorGUIUtility.PingObject(prefabObj);
                    }
                    catch (Exception ex)
                    {
                        _lastBakeSuccess = null;
                        _lastError = ex.Message;
                    }
                    RefreshStatusViews(authoring);
                };
            }
        }

        private PropertyField? AddBoundField(VisualElement parent, string propPath, string label)
        {
            SerializedProperty? prop = serializedObject.FindProperty(propPath);
            if (prop == null) return null;
            var field = new PropertyField(prop, label);
            field.BindProperty(prop);
            parent.Add(field);
            return field;
        }

        private static void BindFoldoutSession(Foldout fold, string key, bool defaultOpen)
        {
            fold.value = GetFoldout(key, defaultOpen);
            fold.RegisterValueChangedCallback(evt => SetFoldout(key, evt.newValue));
        }

        private void RefreshStatusViews(SolidSpriteAuthoring authoring)
        {
            if (_warningsHost != null)
            {
                _warningsHost.Clear();
                if (!string.IsNullOrEmpty(_lastError))
                {
                    _warningsHost.Add(new HelpBox(_lastError, HelpBoxMessageType.Error));
                }
                if (authoring.Sprite == null)
                {
                    _warningsHost.Add(new HelpBox("Assign a 2D Sprite above to preview and bake its 3D cutout mesh.", HelpBoxMessageType.Info));
                }
                else if (!authoring.SmoothContours && (authoring.Sprite.rect.width > 64f || authoring.Sprite.rect.height > 64f))
                {
                    _warningsHost.Add(new HelpBox("High-res sprite (>64px) with Smooth Contours off: enable Smooth Contours or click 'Smooth Cutout' preset.", HelpBoxMessageType.Info));
                }
                if (_hasDiagnostics && _lastExtraction.RequiresReadWriteEnable && authoring.Sprite != null)
                {
                    string assetPath = AssetDatabase.GetAssetPath(authoring.Sprite.texture);
                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    _warningsHost.Add(new HelpBox("Source texture is not readable. Enable Read/Write to extract silhouette pixels.", HelpBoxMessageType.Warning));
                    if (importer != null)
                    {
                        _warningsHost.Add(new Button(() =>
                        {
                            importer.isReadable = true;
                            importer.SaveAndReimport();
                            RebuildPreview(authoring);
                            RefreshStatusViews(authoring);
                        })
                        { text = "Enable Read/Write on Asset" });
                    }
                }
                if (_hasDiagnostics && _lastExtraction.MipmapBleedRisk)
                {
                    _warningsHost.Add(new HelpBox("Mipmaps enabled with sprite gutter < 2px. Disable mipmaps to prevent edge bleed.", HelpBoxMessageType.Warning));
                }
                if (_hasDiagnostics && authoring.Sprite != null && _lastExtraction.FringePixelRatio > CpuPixelSource.AlphaFringeWarnThreshold)
                {
                    _warningsHost.Add(new HelpBox($"Detected {_lastExtraction.FringePixelRatio * 100f:0.0}% semi-transparent alpha fringe pixels. Despeckle Fringe and Dehalo Border help keep edges crisp.", HelpBoxMessageType.Info));
                }
            }

            if (_meshReadout != null)
            {
                MeshFilter? mf = authoring.GetComponent<MeshFilter>();
                Mesh? mesh = mf != null ? mf.sharedMesh : SolidSpritePreviewCache.GetPreviewMesh(authoring);
                if (authoring.Sprite != null && mesh != null)
                {
                    _meshReadout.text = $"Preview Mesh: {mesh.vertexCount} vertices | {mesh.triangles.Length / 3} triangles | {mesh.subMeshCount} submesh(es)";
                    _meshReadout.RemoveFromClassList("ss-hidden");
                }
                else
                {
                    _meshReadout.AddToClassList("ss-hidden");
                }
            }

            bool canBake = authoring.Sprite != null && !(_hasDiagnostics && _lastExtraction.RequiresReadWriteEnable);
            _bakeBtn?.SetEnabled(canBake);
            if (_bakeStatus != null)
            {
                _bakeStatus.text = _lastBakeSuccess ?? string.Empty;
                _bakeStatus.EnableInClassList("ss-hidden", string.IsNullOrEmpty(_lastBakeSuccess));
            }
        }

        private void AddPathRowWithBrowse(
            VisualElement host,
            string propPath,
            string label,
            string dialogTitle,
            string ext,
            string currentPath,
            Action<string> assignPath,
            SolidSpriteAuthoring authoring)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            AddBoundField(row, propPath, label);
            if (row.childCount > 0) row[0].style.flexGrow = 1f;
            var btn = new Button(() =>
            {
                string defaultName = string.IsNullOrEmpty(currentPath) ? $"SolidSprite.{ext}" : System.IO.Path.GetFileName(currentPath);
                string chosen = EditorUtility.SaveFilePanelInProject(dialogTitle, System.IO.Path.GetFileNameWithoutExtension(defaultName), ext, dialogTitle);
                if (string.IsNullOrEmpty(chosen)) return;
                Undo.RecordObject(authoring, $"Set {label}");
                assignPath(chosen);
                EditorUtility.SetDirty(authoring);
                serializedObject.Update();
            })
            { text = "..." };
            btn.style.width = 28f;
            btn.style.marginLeft = 4f;
            row.Add(btn);
            host.Add(row);
        }

        private void BrowseForSprite(SolidSpriteAuthoring authoring)
        {
            string picked = EditorUtility.OpenFilePanel("Select PNG / Sprite Image", Application.dataPath, "png,jpg,jpeg,psd,psb");
            if (string.IsNullOrEmpty(picked)) return;
            EditorApplication.delayCall += () =>
            {
                if (!_isEnabled || this == null || authoring == null) return;
                Sprite? imported = ImportOrLoadSpriteFromFile(picked);
                if (imported != null)
                {
                    Undo.RecordObject(authoring, "Assign Source Sprite");
                    authoring.Sprite = imported;
                    _lastBakeSuccess = null;
                    _lastError = null;
                    EditorUtility.SetDirty(authoring);
                    RebuildPreview(authoring);
                    RefreshStatusViews(authoring);
                }
            };
        }
    }
}
#endif
