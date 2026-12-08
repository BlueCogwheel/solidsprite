// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    public enum UvFilterMode
    {
        Point = 0,
        Bilinear = 1
    }

    public readonly struct Vector2f
    {
        public readonly float X;
        public readonly float Y;

        public Vector2f(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct Vector3f
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public Vector3f(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    public readonly struct Rgba32
    {
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;
        public readonly byte A;

        public Rgba32(byte r, byte g, byte b, byte a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }

    public enum PivotAlignmentMode
    {
        SpritePivot = 0,
        Center = 1,
        BottomCenter = 2
    }

    public enum ExtrusionProfile
    {
        Flat = 0,
        Beveled = 1,
        Inflated = 2
    }

    public enum BakeColliderMode
    {
        None = 0,
        Box = 1,
        MeshConvex = 2,
        MeshNonConvex = 3
    }

    public struct MesherOptions
    {
        public float ExtrusionDepth;
        public byte AlphaCutoffByte;
        public UvFilterMode FilterMode;
        public bool UseEarcutCaps;
        public bool SplitSideSubmesh;
        public bool SmoothContours;
        public PivotAlignmentMode PivotAlignment;
        public float PixelsPerUnit;
        public ExtrusionProfile Profile;
        public float BevelWidth;
        public float ReliefStrength;
        public float MicroDetailWeight;
        public byte[]? RgbaBytes;
        public bool ProportionalDepth;
        public float DepthRatio;
        public bool DespeckleAlpha;
        public bool DehaloBorder;
        public bool TaubinSmoothRelief;
        public bool HasBackAtlas;
        public bool SameBackTexture;
        public AffineUvTransform BackAtlasTransform;
        public int BackWidth;
        public int BackHeight;

        public static MesherOptions Default
        {
            get
            {
                return new MesherOptions
                {
                    ExtrusionDepth = 0.25f,
                    AlphaCutoffByte = 128,
                    FilterMode = UvFilterMode.Point,
                    UseEarcutCaps = false,
                    SplitSideSubmesh = false,
                    SmoothContours = false,
                    PivotAlignment = PivotAlignmentMode.SpritePivot,
                    PixelsPerUnit = 16f,
                    Profile = ExtrusionProfile.Flat,
                    BevelWidth = 0.35f,
                    ReliefStrength = 0f,
                    MicroDetailWeight = 0f,
                    RgbaBytes = null,
                    ProportionalDepth = false,
                    DepthRatio = 0.08f,
                    DespeckleAlpha = false,
                    DehaloBorder = false,
                    TaubinSmoothRelief = false,
                    HasBackAtlas = false,
                    SameBackTexture = false,
                    BackAtlasTransform = default,
                    BackWidth = 0,
                    BackHeight = 0
                };
            }
        }
    }

    public readonly struct PixelMask
    {
        public readonly int Width;
        public readonly int Height;
        public readonly byte[] Alpha;

        public PixelMask(int width, int height, byte[] alpha)
        {
            Width = width;
            Height = height;
            Alpha = alpha ?? Array.Empty<byte>();
        }
    }

    public readonly struct MeshDiagnostics
    {
        public readonly int VertexCount;
        public readonly int CapTriangleCount;
        public readonly int SideTriangleCount;
        public readonly int NaiveVoxelTriangleCount;
        public readonly int OpaquePixelCount;

        public MeshDiagnostics(
            int vertexCount,
            int capTriangleCount,
            int sideTriangleCount,
            int naiveVoxelTriangleCount,
            int opaquePixelCount)
        {
            VertexCount = vertexCount;
            CapTriangleCount = capTriangleCount;
            SideTriangleCount = sideTriangleCount;
            NaiveVoxelTriangleCount = naiveVoxelTriangleCount;
            OpaquePixelCount = opaquePixelCount;
        }
    }

    public readonly struct MeshData
    {
        public readonly Vector3f[] Vertices;
        public readonly Vector3f[] Normals;
        public readonly Vector2f[] Uvs;
        public readonly Rgba32[] Colors;
        public readonly int[] Submesh0Triangles;
        public readonly int[] Submesh1Triangles;
        public readonly int[] Submesh2Triangles;
        public readonly int SubmeshCount;
        public readonly MeshDiagnostics Diagnostics;

        public MeshData(
            Vector3f[] vertices,
            Vector3f[] normals,
            Vector2f[] uvs,
            Rgba32[] colors,
            int[] submesh0Triangles,
            int[] submesh1Triangles,
            int submeshCount,
            MeshDiagnostics diagnostics)
            : this(
                vertices,
                normals,
                uvs,
                colors,
                submesh0Triangles,
                submesh1Triangles,
                Array.Empty<int>(),
                submeshCount,
                diagnostics)
        {
        }

        public MeshData(
            Vector3f[] vertices,
            Vector3f[] normals,
            Vector2f[] uvs,
            Rgba32[] colors,
            int[] submesh0Triangles,
            int[] submesh1Triangles,
            int[] submesh2Triangles,
            int submeshCount,
            MeshDiagnostics diagnostics)
        {
            Vertices = vertices;
            Normals = normals;
            Uvs = uvs;
            Colors = colors;
            Submesh0Triangles = submesh0Triangles;
            Submesh1Triangles = submesh1Triangles;
            Submesh2Triangles = submesh2Triangles ?? Array.Empty<int>();
            SubmeshCount = submeshCount;
            Diagnostics = diagnostics;
        }

        public static MeshData Empty(bool splitSideSubmesh)
        {
            return new MeshData(
                Array.Empty<Vector3f>(),
                Array.Empty<Vector3f>(),
                Array.Empty<Vector2f>(),
                Array.Empty<Rgba32>(),
                Array.Empty<int>(),
                Array.Empty<int>(),
                splitSideSubmesh ? 2 : 1,
                new MeshDiagnostics(0, 0, 0, 0, 0));
        }
    }

    public readonly struct SolidSpritePreset
    {
        public readonly float ExtrusionDepth;
        public readonly byte AlphaCutoffByte;
        public readonly UvFilterMode FilterMode;
        public readonly bool SmoothContours;
        public readonly PivotAlignmentMode PivotMode;
        public readonly ExtrusionProfile Profile;

        public SolidSpritePreset(
            float extrusionDepth,
            byte alphaCutoffByte,
            UvFilterMode filterMode,
            bool smoothContours,
            PivotAlignmentMode pivotMode,
            ExtrusionProfile profile)
        {
            ExtrusionDepth = extrusionDepth;
            AlphaCutoffByte = alphaCutoffByte;
            FilterMode = filterMode;
            SmoothContours = smoothContours;
            PivotMode = pivotMode;
            Profile = profile;
        }
    }

    public static class SolidSpritePresets
    {
        public static SolidSpritePreset PixelVoxel =>
            new SolidSpritePreset(0.16f, 128, UvFilterMode.Point, false, PivotAlignmentMode.SpritePivot, ExtrusionProfile.Flat);

        public static SolidSpritePreset SmoothCutout =>
            new SolidSpritePreset(0.14f, 128, UvFilterMode.Bilinear, true, PivotAlignmentMode.SpritePivot, ExtrusionProfile.Flat);

        public static SolidSpritePreset BeveledCutout =>
            new SolidSpritePreset(0.16f, 128, UvFilterMode.Bilinear, false, PivotAlignmentMode.BottomCenter, ExtrusionProfile.Beveled);

        public static SolidSpritePreset InflatedPillow =>
            new SolidSpritePreset(0.18f, 128, UvFilterMode.Bilinear, false, PivotAlignmentMode.Center, ExtrusionProfile.Inflated);
    }
}
