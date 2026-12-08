// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using SolidSprite.Core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace SolidSprite.Editor
{
    public class SolidSpriteStudioWindow : EditorWindow
    {
        private const string WindowUxmlPath = "Packages/com.bluecogwheel.solidsprite/Editor/UI/Layouts/SolidSpriteStudioWindow.uxml";
        private const string EditorUssPath = "Packages/com.bluecogwheel.solidsprite/Editor/UI/Styles/SolidSpriteEditor.uss";
        private const string PackageManifestPath = "Packages/com.bluecogwheel.solidsprite/package.json";
        private const string WindowIconPath = "Packages/com.bluecogwheel.solidsprite/Editor/Icons/solidsprite-editor-64.png";

        [SerializeField] private VisualTreeAsset? windowUxml;
        [SerializeField] private StyleSheet? editorStyles;

        private readonly List<Sprite> _allProjectSprites = new List<Sprite>();
        private readonly List<Sprite> _projectSprites = new List<Sprite>();
        private string _searchQuery = string.Empty;
        private ListView? _spriteListView;
        private Label? _emptyStateLabel;
        private Button? _spawnBtn;
        private Label? _selectedLabel;
        private Image? _previewImage;
        private Sprite? _selectedSprite;

        private float _depth = 0.12f;
        private bool _proportionalDepth = true;
        private int _cutoff = 128;
        private bool _smoothContours;
        private UvFilterMode _filterMode = UvFilterMode.Point;
        private PivotAlignmentMode _pivotMode = PivotAlignmentMode.BottomCenter;
        private ExtrusionProfile _profile = ExtrusionProfile.Flat;
        private float _bevelWidth = 0.35f;
        private float _reliefStrength;

        private Slider? _depthSlider;
        private SliderInt? _cutoffSlider;
        private Toggle? _smoothToggle;
        private EnumField? _pivotField;
        private EnumField? _profileField;
        private Slider? _bevelSlider;
        private Slider? _reliefSlider;
        private Label? _statusLabel;

        [MenuItem("Window/SolidSprite/Studio", false, 50)]
        public static void ShowWindow()
        {
            var window = GetWindow<SolidSpriteStudioWindow>();
            window.titleContent = BuildWindowTitleContent();
            window.minSize = new Vector2(540f, 360f);
            window.Show();
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(PackageManifestPath) == null)
            {
                Debug.LogWarning($"SolidSprite: Missing package manifest at {PackageManifestPath}");
            }
        }

        private void OnEnable()
        {
            if (titleContent.image == null)
            {
                titleContent = BuildWindowTitleContent();
            }
        }

        private static GUIContent BuildWindowTitleContent()
        {
            Texture2D? icon = AssetDatabase.LoadAssetAtPath<Texture2D>(WindowIconPath);
            return icon != null
                ? new GUIContent("SolidSprite Studio", icon)
                : new GUIContent("SolidSprite Studio");
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();

            VisualTreeAsset? tree = windowUxml ?? AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(WindowUxmlPath);
            StyleSheet? uss = editorStyles ?? AssetDatabase.LoadAssetAtPath<StyleSheet>(EditorUssPath);
            if (uss != null) root.styleSheets.Add(uss);
            if (!EditorGUIUtility.isProSkin) root.AddToClassList("ss-light-theme");

            if (tree != null) tree.CloneTree(root);

            var helpBanner = root.Q<HelpBox>("ss-help-banner");
            root.Q<Button>("ss-btn-refresh")?.RegisterCallback<ClickEvent>(_ => RefreshProjectSprites());
            root.Q<Button>("ss-btn-empty")?.RegisterCallback<ClickEvent>(_ => SolidSpriteCreationMenus.CreateFromMenu(new MenuCommand(Selection.activeGameObject)));
            root.Q<Button>("ss-btn-bake")?.RegisterCallback<ClickEvent>(_ => AssetBaker.BakeSelectionBatch());
            root.Q<Button>("ss-btn-help")?.RegisterCallback<ClickEvent>(_ =>
            {
                if (helpBanner != null) helpBanner.ToggleInClassList("ss-hidden");
            });

            BindDropZone(root.Q<VisualElement>("ss-drop-zone"));

            var searchField = root.Q<ToolbarSearchField>("ss-search-field");
            searchField?.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue ?? string.Empty;
                FilterProjectSprites();
            });

            _emptyStateLabel = root.Q<Label>("ss-empty-state");
            _spriteListView = root.Q<ListView>("ss-sprite-list");
            if (_spriteListView != null)
            {
                _spriteListView.itemsSource = _projectSprites;
                _spriteListView.fixedItemHeight = 26f;
                _spriteListView.makeItem = MakeSpriteRow;
                _spriteListView.bindItem = BindSpriteRow;
                _spriteListView.selectionType = SelectionType.Single;
                _spriteListView.selectionChanged += OnSpriteSelectionChanged;
            }

            _selectedLabel = root.Q<Label>("ss-selected-label");
            _previewImage = root.Q<Image>("ss-preview-image");
            if (_previewImage != null) _previewImage.scaleMode = ScaleMode.ScaleToFit;

            root.Q<Button>("ss-preset-voxel")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.PixelVoxel));
            root.Q<Button>("ss-preset-standee")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(new SolidSpritePreset(0.12f, 128, UvFilterMode.Point, false, PivotAlignmentMode.BottomCenter, ExtrusionProfile.Flat)));
            root.Q<Button>("ss-preset-smooth")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.SmoothCutout));
            root.Q<Button>("ss-preset-beveled")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.BeveledCutout, 0.35f, 0.85f));
            root.Q<Button>("ss-preset-inflated")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(SolidSpritePresets.InflatedPillow, 0.65f, 1.0f));
            root.Q<Button>("ss-preset-reset")?.RegisterCallback<ClickEvent>(_ => ApplyPresetSpec(new SolidSpritePreset(
                ExtrusionSettings.Default.extrusionDepth,
                ContourAndReliefSettings.Default.alphaCutoff,
                ContourAndReliefSettings.Default.filterMode,
                ContourAndReliefSettings.Default.smoothContours,
                ExtrusionSettings.Default.pivotAlignment,
                ExtrusionProfile.Flat)));

            BuildLiveControls(root.Q<VisualElement>("ss-controls-host"));

            _spawnBtn = root.Q<Button>("ss-btn-spawn");
            if (_spawnBtn != null)
            {
                _spawnBtn.clicked += SpawnSelectedInScene;
                _spawnBtn.SetEnabled(_selectedSprite != null);
            }
            _statusLabel = root.Q<Label>("ss-status-label");

            RefreshProjectSprites();
        }

        private void BuildLiveControls(VisualElement? host)
        {
            if (host == null) return;
            host.Clear();

            _depthSlider = new Slider("Extrusion Depth", 0.01f, 1.0f) { value = _depth, showInputField = true };
            _depthSlider.RegisterValueChangedCallback(evt => { _depth = evt.newValue; _proportionalDepth = false; SyncToSelectedSceneObject(); });
            host.Add(_depthSlider);

            _cutoffSlider = new SliderInt("Alpha Cutoff", 1, 255) { value = _cutoff, showInputField = true };
            _cutoffSlider.RegisterValueChangedCallback(evt => { _cutoff = evt.newValue; SyncToSelectedSceneObject(); });
            host.Add(_cutoffSlider);

            _pivotField = new EnumField("Pivot Alignment", _pivotMode);
            _pivotField.RegisterValueChangedCallback(evt => { if (evt.newValue is PivotAlignmentMode m) { _pivotMode = m; SyncToSelectedSceneObject(); } });
            host.Add(_pivotField);

            _smoothToggle = new Toggle("Smooth Contours") { value = _smoothContours };
            _smoothToggle.RegisterValueChangedCallback(evt => { _smoothContours = evt.newValue; SyncToSelectedSceneObject(); });
            host.Add(_smoothToggle);

            _profileField = new EnumField("Edge Profile", _profile);
            _profileField.RegisterValueChangedCallback(evt => { if (evt.newValue is ExtrusionProfile p) { _profile = p; UpdateBevelVisibility(); SyncToSelectedSceneObject(); } });
            host.Add(_profileField);

            _bevelSlider = new Slider("Bevel Width", 0.05f, 1.0f) { value = _bevelWidth, showInputField = true };
            _bevelSlider.RegisterValueChangedCallback(evt => { _bevelWidth = evt.newValue; SyncToSelectedSceneObject(); });
            host.Add(_bevelSlider);

            _reliefSlider = new Slider("Relief Normals", 0f, 1.0f) { value = _reliefStrength, showInputField = true };
            _reliefSlider.RegisterValueChangedCallback(evt => { _reliefStrength = evt.newValue; SyncToSelectedSceneObject(); });
            host.Add(_reliefSlider);
            UpdateBevelVisibility();
        }

        private void UpdateBevelVisibility()
        {
            bool hideBevel = _profile == ExtrusionProfile.Flat;
            _bevelSlider?.EnableInClassList("ss-hidden", hideBevel);
            _reliefSlider?.EnableInClassList("ss-hidden", hideBevel);
        }

        private void BindDropZone(VisualElement? box)
        {
            if (box == null) return;
            box.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                if (DragAndDrop.objectReferences.Length > 0 || DragAndDrop.paths.Length > 0)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    box.AddToClassList("ss-drop-zone--active");
                }
            });
            box.RegisterCallback<DragLeaveEvent>(_ => box.RemoveFromClassList("ss-drop-zone--active"));
            box.RegisterCallback<DragPerformEvent>(_ =>
            {
                box.RemoveFromClassList("ss-drop-zone--active");
                DragAndDrop.AcceptDrag();
                var imported = new List<Sprite>();
                var seenTextures = new HashSet<Texture2D>();
                foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
                {
                    if (obj is Sprite s)
                    {
                        if (s.texture != null) seenTextures.Add(s.texture);
                        imported.Add(s);
                    }
                }
                foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
                {
                    if (obj is Texture2D t && seenTextures.Add(t))
                    {
                        string p = AssetDatabase.GetAssetPath(t);
                        Sprite? s = string.IsNullOrEmpty(p) ? null : SolidSpriteAuthoringEditor.EnsureTextureImportedAsSprite(p);
                        if (s != null) imported.Add(s);
                    }
                }
                if (imported.Count == 0 && DragAndDrop.paths.Length > 0)
                {
                    foreach (string p in DragAndDrop.paths)
                    {
                        Sprite? s = SolidSpriteAuthoringEditor.ImportOrLoadSpriteFromFile(p);
                        if (s != null) imported.Add(s);
                    }
                }
                if (imported.Count > 0)
                {
                    RefreshProjectSprites();
                    SelectSprite(imported[0]);
                    if (_statusLabel != null) _statusLabel.text = $"Loaded {imported.Count} dropped sprite(s).";
                }
            });

            var browseBtn = box.Q<Button>("ss-btn-browse-disk");
            if (browseBtn != null)
            {
                browseBtn.clicked += () =>
                {
                    string picked = EditorUtility.OpenFilePanel("Import PNG for SolidSprite", string.Empty, "png");
                    if (string.IsNullOrEmpty(picked)) return;
                    Sprite? imported = SolidSpriteAuthoringEditor.ImportOrLoadSpriteFromFile(picked);
                    if (imported != null)
                    {
                        RefreshProjectSprites();
                        SelectSprite(imported);
                    }
                };
            }
        }

        private VisualElement MakeSpriteRow()
        {
            var row = new VisualElement();
            row.AddToClassList("ss-row");
            var icon = new Image { name = "icon" };
            icon.style.width = 20f;
            icon.style.height = 20f;
            icon.style.marginRight = 6f;
            row.Add(icon);
            row.Add(new Label { name = "name" });
            return row;
        }

        private void BindSpriteRow(VisualElement row, int index)
        {
            if (index < 0 || index >= _projectSprites.Count) return;
            Sprite s = _projectSprites[index];
            if (s == null) return;
            var icon = row.Q<Image>("icon");
            var label = row.Q<Label>("name");
            if (label != null) label.text = s.name;
            if (icon != null) icon.image = AssetPreview.GetAssetPreview(s) ?? s.texture;
        }

        private void OnSpriteSelectionChanged(IEnumerable<object> selection)
        {
            foreach (object item in selection)
            {
                if (item is Sprite s) { SelectSprite(s); break; }
            }
        }

        private void SelectSprite(Sprite s)
        {
            _selectedSprite = s;
            if (_selectedLabel != null) _selectedLabel.text = s.name;
            if (_previewImage != null)
            {
                _previewImage.image = AssetPreview.GetAssetPreview(s) ?? s.texture;
                _previewImage.RemoveFromClassList("ss-hidden");
            }
            _spawnBtn?.SetEnabled(true);
            if (_statusLabel != null) _statusLabel.text = $"Ready: {s.rect.width:0}x{s.rect.height:0} px";
        }

        private void ApplyPresetSpec(SolidSpritePreset p, float bevelWidth = 0.35f, float reliefStrength = 0f)
        {
            _depth = p.ExtrusionDepth;
            _proportionalDepth = true;
            _cutoff = p.AlphaCutoffByte;
            _filterMode = p.FilterMode;
            _smoothContours = p.SmoothContours;
            _pivotMode = p.PivotMode;
            _profile = p.Profile;
            _bevelWidth = bevelWidth;
            _reliefStrength = reliefStrength;
            _depthSlider?.SetValueWithoutNotify(_depth);
            _cutoffSlider?.SetValueWithoutNotify(_cutoff);
            _smoothToggle?.SetValueWithoutNotify(_smoothContours);
            _pivotField?.SetValueWithoutNotify(_pivotMode);
            _profileField?.SetValueWithoutNotify(_profile);
            _bevelSlider?.SetValueWithoutNotify(_bevelWidth);
            _reliefSlider?.SetValueWithoutNotify(_reliefStrength);
            UpdateBevelVisibility();
            SyncToSelectedSceneObject();
        }

        private void SyncToSelectedSceneObject()
        {
            GameObject? active = Selection.activeGameObject;
            SolidSpriteAuthoring? auth = active != null ? active.GetComponent<SolidSpriteAuthoring>() : null;
            if (auth == null) return;

            Undo.RecordObject(auth, "Update SolidSprite From Studio");
            ApplyStudioFields(auth);
            EditorUtility.SetDirty(auth);
            bool ok = SolidSpritePreviewCache.RebuildSingle(auth, out PixelExtractionResult ext, out string? err);
            if (_statusLabel != null)
            {
                if (!ok) _statusLabel.text = err ?? "Preview build failed.";
                else if (ext.RequiresReadWriteEnable) _statusLabel.text = "Texture missing Read/Write: enable Read/Write in Texture Importer.";
            }
        }

        private void SpawnSelectedInScene()
        {
            if (_selectedSprite == null)
            {
                if (_statusLabel != null) _statusLabel.text = "Pick or drop a Sprite first.";
                return;
            }

            SolidSpriteAuthoring auth = SolidSpriteCreationMenus.CreateFromSpriteAsset(_selectedSprite, null);
            ApplyStudioFields(auth);
            bool ok = SolidSpritePreviewCache.RebuildSingle(auth, out PixelExtractionResult ext, out string? err);
            if (_statusLabel != null)
            {
                if (!ok) _statusLabel.text = err ?? $"Spawned '{auth.gameObject.name}', but mesh build failed.";
                else if (ext.RequiresReadWriteEnable) _statusLabel.text = $"Spawned '{auth.gameObject.name}', but texture requires Read/Write enabled.";
                else _statusLabel.text = $"Spawned '{auth.gameObject.name}' in Scene.";
            }
        }

        private void ApplyStudioFields(SolidSpriteAuthoring auth)
        {
            auth.ExtrusionDepth = _depth;
            auth.AlphaCutoffByte = (byte)Mathf.Clamp(_cutoff, 1, 255);
            auth.FilterMode = _filterMode;
            auth.SmoothContours = _smoothContours;
            auth.PivotAlignment = _pivotMode;
            auth.Profile = _profile;
            auth.BevelWidth = _bevelWidth;
            auth.ReliefStrength = _reliefStrength;
            auth.ProportionalDepth = _proportionalDepth;
            auth.DepthRatio = 0.08f;
            auth.DespeckleAlpha = true;
            auth.DehaloBorder = true;
            auth.TaubinSmoothRelief = _profile != ExtrusionProfile.Flat;
        }

        private void RefreshProjectSprites()
        {
            _allProjectSprites.Clear();
            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { "Assets" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;
                Sprite? s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (s != null) _allProjectSprites.Add(s);
            }
            FilterProjectSprites();
        }

        private void FilterProjectSprites()
        {
            _projectSprites.Clear();
            string q = _searchQuery.Trim();
            for (int i = 0; i < _allProjectSprites.Count; i++)
            {
                Sprite s = _allProjectSprites[i];
                if (s == null) continue;
                if (string.IsNullOrEmpty(q) || s.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) _projectSprites.Add(s);
            }
            bool empty = _projectSprites.Count == 0;
            _emptyStateLabel?.EnableInClassList("ss-hidden", !empty);
            _spriteListView?.EnableInClassList("ss-hidden", empty);
            _spriteListView?.RefreshItems();
        }
    }
}
