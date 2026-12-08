// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using SolidSprite.Core;
#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace SolidSprite
{
    [Serializable]
    public struct MaterialAndBakeSettings
    {
        public bool splitSideSubmesh;
        public Material? sideMaterial;
        public Sprite? backSprite;
        public Material? backMaterial;
        public Color rimTint;
        public bool syncSortingGroup;
        public BakeColliderMode colliderMode;
        public string meshOutputPath;
        public string prefabOutputPath;

        public static readonly MaterialAndBakeSettings Default = new MaterialAndBakeSettings
        {
            splitSideSubmesh = false,
            sideMaterial = null,
            backSprite = null,
            backMaterial = null,
            rimTint = new Color(0.72f, 0.72f, 0.78f, 1f),
            syncSortingGroup = false,
            colliderMode = BakeColliderMode.None,
            meshOutputPath = "Assets/SolidSprite_Baked/BakedSprite_Mesh.asset",
            prefabOutputPath = "Assets/SolidSprite_Baked/BakedSprite.prefab"
        };
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("SolidSprite/Solid Sprite (3D Cutout)")]
    [HelpURL("https://github.com/BlueCogwheel/solidsprite#readme")]
    [Icon("Packages/com.bluecogwheel.solidsprite/Editor/Icons/solidsprite-editor-64.png")]
    public class SolidSpriteAuthoring : MonoBehaviour, ISerializationCallbackReceiver
    {
        [SerializeField] private Sprite? sprite;
        [SerializeField] private ExtrusionSettings extrusion = ExtrusionSettings.Default;
        [SerializeField] private ContourAndReliefSettings contour = ContourAndReliefSettings.Default;
        [SerializeField] private MaterialAndBakeSettings materialAndBake = MaterialAndBakeSettings.Default;
        [SerializeField, HideInInspector] private bool m_MigratedToGroupedConfig;

// Legacy serialized fields retained for Unity YAML migration
#pragma warning disable CS0618
        [SerializeField, HideInInspector, Obsolete("Migrated to extrusion.extrusionDepth")] private float extrusionDepth = 0.25f;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.alphaCutoff")] private byte alphaCutoff = 128;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.filterMode")] private UvFilterMode filterMode = UvFilterMode.Point;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.smoothContours")] private bool smoothContours;
        [SerializeField, HideInInspector, Obsolete("Migrated to extrusion.useEarcutCaps")] private bool useEarcutCaps;
        [SerializeField, HideInInspector, Obsolete("Migrated to extrusion.pivotAlignment")] private PivotAlignmentMode pivotAlignment = PivotAlignmentMode.SpritePivot;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.profile")] private ExtrusionProfile profile = ExtrusionProfile.Flat;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.bevelWidth")] private float bevelWidth = 0.35f;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.reliefStrength")] private float reliefStrength;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.microDetailWeight")] private float microDetailWeight;
        [SerializeField, HideInInspector, Obsolete("Migrated to extrusion.proportionalDepth")] private bool proportionalDepth;
        [SerializeField, HideInInspector, Obsolete("Migrated to extrusion.depthRatio")] private float depthRatio = 0.08f;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.despeckleAlpha")] private bool despeckleAlpha;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.dehaloBorder")] private bool dehaloBorder;
        [SerializeField, HideInInspector, Obsolete("Migrated to contour.taubinSmoothRelief")] private bool taubinSmoothRelief;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.splitSideSubmesh")] private bool splitSideSubmesh;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.sideMaterial")] private Material? sideMaterial;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.backSprite")] private Sprite? backSprite;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.backMaterial")] private Material? backMaterial;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.colliderMode")] private BakeColliderMode colliderMode = BakeColliderMode.None;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.rimTint")] private Color rimTint = new Color(0.72f, 0.72f, 0.78f, 1f);
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.syncSortingGroup")] private bool syncSortingGroup;
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.meshOutputPath")] private string meshOutputPath = "Assets/SolidSprite_Baked/BakedSprite_Mesh.asset";
        [SerializeField, HideInInspector, Obsolete("Migrated to materialAndBake.prefabOutputPath")] private string prefabOutputPath = "Assets/SolidSprite_Baked/BakedSprite.prefab";
#pragma warning restore CS0618

        public void Reset()
        {
            extrusion = ExtrusionSettings.Default;
            contour = ContourAndReliefSettings.Default;
            materialAndBake = MaterialAndBakeSettings.Default;
            m_MigratedToGroupedConfig = true;
        }

        public void OnBeforeSerialize()
        {
            m_MigratedToGroupedConfig = true;
        }

        public void OnAfterDeserialize()
        {
            if (m_MigratedToGroupedConfig)
            {
                return;
            }

// Legacy serialized fields retained for Unity YAML migration
#pragma warning disable CS0618
            var data = MaterialAndBakeSettingsData.Default;
            AuthoringSettingsMigrator.MigrateIfNeeded(
                ref m_MigratedToGroupedConfig,
                ref extrusion,
                ref contour,
                ref data,
                extrusionDepth,
                proportionalDepth,
                depthRatio,
                pivotAlignment,
                useEarcutCaps,
                alphaCutoff,
                filterMode,
                smoothContours,
                despeckleAlpha,
                dehaloBorder,
                profile,
                bevelWidth,
                reliefStrength,
                microDetailWeight,
                taubinSmoothRelief,
                splitSideSubmesh,
                rimTint.r,
                rimTint.g,
                rimTint.b,
                rimTint.a,
                syncSortingGroup,
                colliderMode,
                meshOutputPath,
                prefabOutputPath);

            materialAndBake = new MaterialAndBakeSettings
            {
                splitSideSubmesh = data.splitSideSubmesh,
                sideMaterial = sideMaterial,
                backSprite = backSprite,
                backMaterial = backMaterial,
                rimTint = new Color(data.rimTintR, data.rimTintG, data.rimTintB, data.rimTintA),
                syncSortingGroup = data.syncSortingGroup,
                colliderMode = data.colliderMode,
                meshOutputPath = data.meshOutputPath,
                prefabOutputPath = data.prefabOutputPath
            };
#pragma warning restore CS0618
        }

        public Sprite? Sprite { get => sprite; set => sprite = value; }
        public float ExtrusionDepth { get => extrusion.extrusionDepth; set => extrusion.extrusionDepth = Mathf.Max(0.001f, value); }
        public byte AlphaCutoffByte { get => contour.alphaCutoff; set => contour.alphaCutoff = value < 1 ? (byte)1 : value; }
        public UvFilterMode FilterMode { get => contour.filterMode; set => contour.filterMode = value; }
        public bool UseEarcutCaps { get => extrusion.useEarcutCaps; set => extrusion.useEarcutCaps = value; }
        public bool SplitSideSubmesh { get => materialAndBake.splitSideSubmesh; set => materialAndBake.splitSideSubmesh = value; }
        public Material? SideMaterial { get => materialAndBake.sideMaterial; set => materialAndBake.sideMaterial = value; }
        public Sprite? BackSprite { get => materialAndBake.backSprite; set => materialAndBake.backSprite = value; }
        public Material? BackMaterial { get => materialAndBake.backMaterial; set => materialAndBake.backMaterial = value; }
        public BakeColliderMode ColliderMode { get => materialAndBake.colliderMode; set => materialAndBake.colliderMode = value; }
        public string MeshOutputPath { get => materialAndBake.meshOutputPath; set => materialAndBake.meshOutputPath = value; }
        public string PrefabOutputPath { get => materialAndBake.prefabOutputPath; set => materialAndBake.prefabOutputPath = value; }
        public Color RimTint { get => materialAndBake.rimTint; set => materialAndBake.rimTint = value; }
        public bool SyncSortingGroup { get => materialAndBake.syncSortingGroup; set => materialAndBake.syncSortingGroup = value; }
        public bool SmoothContours { get => contour.smoothContours; set => contour.smoothContours = value; }
        public PivotAlignmentMode PivotAlignment { get => extrusion.pivotAlignment; set => extrusion.pivotAlignment = value; }
        public ExtrusionProfile Profile { get => contour.profile; set => contour.profile = value; }
        public float BevelWidth { get => contour.bevelWidth; set => contour.bevelWidth = Mathf.Clamp(value, 0.05f, 1f); }
        public float ReliefStrength { get => contour.reliefStrength; set => contour.reliefStrength = Mathf.Clamp01(value); }
        public float MicroDetailWeight { get => contour.microDetailWeight; set => contour.microDetailWeight = Mathf.Clamp(value, 0f, 0.5f); }
        public bool ProportionalDepth { get => extrusion.proportionalDepth; set => extrusion.proportionalDepth = value; }
        public float DepthRatio { get => extrusion.depthRatio; set => extrusion.depthRatio = Mathf.Clamp(value, 0.01f, 0.25f); }
        public bool DespeckleAlpha { get => contour.despeckleAlpha; set => contour.despeckleAlpha = value; }
        public bool DehaloBorder { get => contour.dehaloBorder; set => contour.dehaloBorder = value; }
        public bool TaubinSmoothRelief { get => contour.taubinSmoothRelief; set => contour.taubinSmoothRelief = value; }

        public MesherOptions BuildOptions(int extractedPixelWidth = 0)
        {
            float ppu = ResolveEffectivePpu(extractedPixelWidth);
            return new MesherOptions
            {
                ExtrusionDepth = Mathf.Max(0.001f, extrusion.extrusionDepth),
                AlphaCutoffByte = contour.alphaCutoff < 1 ? (byte)1 : contour.alphaCutoff,
                FilterMode = contour.filterMode,
                UseEarcutCaps = extrusion.useEarcutCaps,
                SplitSideSubmesh = materialAndBake.splitSideSubmesh,
                SmoothContours = contour.smoothContours,
                PivotAlignment = extrusion.pivotAlignment,
                PixelsPerUnit = ppu,
                Profile = contour.profile,
                BevelWidth = Mathf.Clamp(contour.bevelWidth, 0.05f, 1f),
                ReliefStrength = Mathf.Clamp01(contour.reliefStrength),
                MicroDetailWeight = Mathf.Clamp(contour.microDetailWeight, 0f, 0.5f),
                ProportionalDepth = extrusion.proportionalDepth,
                DepthRatio = Mathf.Clamp(extrusion.depthRatio, 0.01f, 0.25f),
                DespeckleAlpha = contour.despeckleAlpha,
                DehaloBorder = contour.dehaloBorder,
                TaubinSmoothRelief = contour.taubinSmoothRelief
            };
        }

        private float ResolveEffectivePpu(int extractedPixelWidth)
        {
            float ppu = sprite != null && sprite.pixelsPerUnit > 0f ? sprite.pixelsPerUnit : 16f;
            if (sprite != null && extractedPixelWidth > 0)
            {
                float rectW = sprite.rect.width;
                if (rectW > 0.5f && Mathf.Abs(extractedPixelWidth - rectW) > 0.5f)
                {
                    ppu *= extractedPixelWidth / rectW;
                }
            }
            return ppu;
        }

        public static Func<Sprite, MesherOptions, MeshData>? EditorMeshBridge { get; set; }

        public MeshData? BuildMeshInEditor()
        {
            if (sprite == null) return null;
            if (EditorMeshBridge != null) return EditorMeshBridge(sprite, BuildOptions());
#if SOLIDSPRITE_HAS_EDITOR_REF
            var extracted = SolidSprite.Editor.CpuPixelSource.Extract(sprite);
            if (extracted.RequiresReadWriteEnable) return null;
            MesherOptions opts = BuildOptions(extracted.Width);
            opts.RgbaBytes = extracted.RgbaBytes;
            var atlas = SolidSprite.Editor.CpuPixelSource.ResolveAtlasTransform(sprite);
            if (BackSprite != null && BackSprite.texture != null)
            {
                opts.BackAtlas = SolidSprite.Editor.CpuPixelSource.ResolveAtlasTransform(BackSprite);
                opts.FlipBackFaceU = true;
            }
            return SolidSpriteMesher.Generate(new PixelMask(extracted.Width, extracted.Height, extracted.AlphaBytes), opts, in atlas);
#else
            return null;
#endif
        }

        public void EnsureManagedComponentsLocked()
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf != null) mf.hideFlags |= HideFlags.NotEditable;
        }

        public static void ApplyToUnityMesh(in MeshData data, Mesh targetMesh)
        {
            targetMesh.Clear();
            int vCount = data.Vertices.Length;
            if (vCount == 0) return;

            var verts = new Vector3[vCount];
            var norms = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            var cols = new Color32[vCount];

            for (int i = 0; i < vCount; i++)
            {
                Vector3f v = data.Vertices[i];
                Vector3f n = data.Normals[i];
                Vector2f uv = data.Uvs[i];
                Rgba32 c = data.Colors[i];

                verts[i] = new Vector3(v.X, v.Y, v.Z);
                norms[i] = new Vector3(n.X, n.Y, n.Z);
                uvs[i] = new Vector2(uv.X, uv.Y);
                cols[i] = new Color32(c.R, c.G, c.B, c.A);
            }

            targetMesh.indexFormat = vCount > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            targetMesh.vertices = verts;
            targetMesh.normals = norms;
            targetMesh.uv = uvs;
            targetMesh.colors32 = cols;
            targetMesh.subMeshCount = data.SubmeshCount;
            targetMesh.SetTriangles(data.Submesh0Triangles, 0);
            if (data.SubmeshCount > 1 && data.Submesh1Triangles.Length > 0) targetMesh.SetTriangles(data.Submesh1Triangles, 1);
            if (data.SubmeshCount > 2 && data.Submesh2Triangles != null && data.Submesh2Triangles.Length > 0) targetMesh.SetTriangles(data.Submesh2Triangles, 2);
            targetMesh.RecalculateBounds();
        }
    }
}
#endif
