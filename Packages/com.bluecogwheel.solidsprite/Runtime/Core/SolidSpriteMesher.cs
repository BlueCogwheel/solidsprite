// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public static class SolidSpriteMesher
    {
        public static MeshData Generate(in PixelMask mask, in MesherOptions options)
        {
            return GenerateInternal(in mask, in options, null);
        }

        public static MeshData Generate(in PixelMask mask, in MesherOptions options, in AffineUvTransform atlasTransform)
        {
            return GenerateInternal(in mask, in options, atlasTransform);
        }

        public static void PrepareAlphaBleed(
            Span<Rgba32> pixels,
            int width,
            int height,
            int bleedRadiusPx = 4,
            byte alphaMinByte = 16)
        {
            AlphaBleedDilation.DilateEdgeColors(pixels, width, height, bleedRadiusPx, alphaMinByte);
        }

        public static float ComputeProportionalDepth(int widthPx, int heightPx, float ppu, float depthRatio)
            => MesherInputValidator.ComputeProportionalDepth(widthPx, heightPx, ppu, depthRatio);

        public static bool VerifyWatertightness(in MeshData mesh)
            => MesherInputValidator.VerifyWatertightness(in mesh);

        public static string ComputeDeterministicHash(in MeshData mesh)
            => MesherInputValidator.ComputeDeterministicHash(in mesh);

        private static MeshData GenerateInternal(in PixelMask mask, in MesherOptions options, AffineUvTransform? atlasTransform)
        {
            MesherInputValidator.ValidateInputs(in mask, in options);

            int width = mask.Width;
            int height = mask.Height;
            if (width == 0 || height == 0)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            byte cutoff = options.AlphaCutoffByte;
            MesherOptions effectiveOptions = options;
            if (effectiveOptions.ProportionalDepth)
            {
                float ratio = effectiveOptions.DepthRatio > 0f ? effectiveOptions.DepthRatio : 0.08f;
                effectiveOptions.ExtrusionDepth = ComputeProportionalDepth(width, height, effectiveOptions.PixelsPerUnit, ratio);
            }

            PixelMask effectiveMask = mask;
            if (effectiveOptions.DespeckleAlpha)
            {
                byte[] cleaned = DistanceField2D.DespeckleMask(in mask, cutoff);
                var despeckledMask = new PixelMask(width, height, cleaned);
                cleaned = DistanceField2D.PruneMicroIslands(in despeckledMask, cutoff, 4, 0.05f);
                effectiveMask = new PixelMask(width, height, cleaned);
            }

            if (effectiveOptions.DehaloBorder && effectiveOptions.RgbaBytes != null)
            {
                effectiveOptions.RgbaBytes = DistanceField2D.DehaloBorderRgb(effectiveOptions.RgbaBytes, width, height, cutoff);
            }

            byte[] alpha = effectiveMask.Alpha;
            int opaqueCount = 0;
            for (int i = 0; i < width * height; i++)
            {
                if (alpha[i] >= cutoff) opaqueCount++;
            }

            if (opaqueCount == 0)
            {
                return MeshData.Empty(effectiveOptions.SplitSideSubmesh);
            }

            AffineUvTransform transform = atlasTransform ?? AffineAtlasSolver.FromSubRect(0, 0, width, height);
            if (effectiveOptions.SmoothContours)
            {
                MeshData smooth = SmoothContourBuilder.GenerateSmooth(in effectiveMask, in effectiveOptions, in transform);
                if (effectiveOptions.ReliefStrength > 0f || effectiveOptions.Profile != ExtrusionProfile.Flat)
                {
                    ApplyNormalReliefAndAo(in smooth, in effectiveMask, in effectiveOptions);
                }
                MesherUvPostProcessor.ApplyPivotAlignment(smooth.Vertices, effectiveOptions.PivotAlignment);
                return smooth;
            }

            BitmaskGrid grid = BitmaskGrid.PackBottomUp(alpha, width, height, cutoff);
            IReadOnlyList<WallRun> rawWalls = WallExtractor.ExtractMergedWalls(in grid);

            StitchedCapMesh caps;
            IReadOnlyList<WallRun> walls;

            if (options.UseEarcutCaps)
            {
                caps = EarcutCaps.Triangulate(in grid, rawWalls);
                walls = rawWalls;
            }
            else
            {
                IReadOnlyList<GridRect> rects = DualAxisGreedyMesher.Partition(in grid);
                caps = TJunctionStitcher.StitchAndTriangulate(rects, rawWalls);
                walls = TJunctionStitcher.SplitWallsAtCapVertices(rawWalls, rects);
            }

            MeshData built = MeshBuilder.Build(in caps, walls, in effectiveOptions);
            MesherUvPostProcessor.ApplyCapAndWallUvs(in grid, in caps, walls, width, height, in effectiveOptions, in transform, built.Uvs);

            int naiveTris = ComputeNaiveVoxelTriangleCount(in grid);
            var diagnostics = new MeshDiagnostics(
                built.Vertices.Length,
                built.Diagnostics.CapTriangleCount,
                built.Diagnostics.SideTriangleCount,
                naiveTris,
                opaqueCount);

            MeshData resultMesh = new MeshData(
                built.Vertices,
                built.Normals,
                built.Uvs,
                built.Colors,
                built.Submesh0Triangles,
                built.Submesh1Triangles,
                built.Submesh2Triangles,
                built.SubmeshCount,
                diagnostics);

            int capVertTotal = caps.Vertices2D.Length * 2;
            if (effectiveOptions.Profile != ExtrusionProfile.Flat)
            {
                bool separateBackSubmesh = effectiveOptions.HasBackAtlas && !effectiveOptions.SameBackTexture;
                int oldSub0CapTriIndexCount = separateBackSubmesh ? caps.Triangles.Length : caps.Triangles.Length * 2;
                resultMesh = MesherUvPostProcessor.BuildDisplacedCapsWithWalls(
                    in resultMesh,
                    in effectiveMask,
                    in grid,
                    in effectiveOptions,
                    in transform,
                    capVertTotal,
                    oldSub0CapTriIndexCount,
                    naiveTris,
                    opaqueCount);
            }
            else if (effectiveOptions.ReliefStrength > 0f)
            {
                ApplyNormalReliefAndAo(in resultMesh, in effectiveMask, in effectiveOptions);
            }

            MesherUvPostProcessor.ApplyPivotAlignment(resultMesh.Vertices, effectiveOptions.PivotAlignment);
            return resultMesh;
        }

        private static void ApplyNormalReliefAndAo(in MeshData mesh, in PixelMask mask, in MesherOptions options)
        {
            int w = mask.Width;
            int h = mask.Height;
            if (w <= 0 || h <= 0 || mesh.Vertices.Length == 0)
            {
                return;
            }

            float[] edt = DistanceField2D.ComputeExactEdt(in mask, options.AlphaCutoffByte);
            MesherUvPostProcessor.ApplyNormalReliefAndAo(in mesh, in mask, in options, edt);
        }

        private static int ComputeNaiveVoxelTriangleCount(in BitmaskGrid grid)
        {
            int tris = 0;
            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    if (!grid.IsOpaque(x, y)) continue;
                    tris += 4;
                    if (!grid.IsOpaque(x - 1, y)) tris += 2;
                    if (!grid.IsOpaque(x + 1, y)) tris += 2;
                    if (!grid.IsOpaque(x, y - 1)) tris += 2;
                    if (!grid.IsOpaque(x, y + 1)) tris += 2;
                }
            }
            return tris;
        }
    }
}
