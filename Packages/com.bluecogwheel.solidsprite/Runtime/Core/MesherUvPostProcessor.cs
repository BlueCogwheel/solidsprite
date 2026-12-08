// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    internal static class MesherUvPostProcessor
    {
        public static void ApplyCapAndWallUvs(
            in BitmaskGrid grid,
            in StitchedCapMesh caps,
            IReadOnlyList<WallRun> walls,
            int width,
            int height,
            in MesherOptions options,
            in AffineUvTransform transform,
            Vector2f[] uvs)
        {
            // Non-commutative ordering: clamp & OPC-inset in sprite-local pixel space [0, W] x [0, H]
            // BEFORE applying the 2D affine SpriteAtlas transform.
            int halfCapVerts = caps.Vertices2D.Length;
            int capVertTotal = halfCapVerts * 2;
            bool isBilinear = options.FilterMode == UvFilterMode.Bilinear;
            for (int i = 0; i < capVertTotal && i < uvs.Length; i++)
            {
                float px = uvs[i].X;
                float py = uvs[i].Y;
                if (isBilinear)
                {
                    int ix = (int)MathF.Round(px);
                    int iy = (int)MathF.Round(py);
                    if (MathF.Abs(px - ix) < 1e-4f && MathF.Abs(py - iy) < 1e-4f)
                    {
                        bool tr = grid.IsOpaque(ix, iy);
                        bool tl = grid.IsOpaque(ix - 1, iy);
                        bool bl = grid.IsOpaque(ix - 1, iy - 1);
                        bool br = grid.IsOpaque(ix, iy - 1);
                        if (!(tl || bl) && (tr || br)) px += 0.5f;
                        else if (!(tr || br) && (tl || bl)) px -= 0.5f;
                        if (!(bl || br) && (tl || tr)) py += 0.5f;
                        else if (!(tl || tr) && (bl || br)) py -= 0.5f;
                    }
                }
                if (i >= halfCapVerts && options.HasBackAtlas)
                {
                    uvs[i] = UvClamper.ComputeBackUv(px, py, width, height, in options);
                }
                else
                {
                    Vector2f clampedLocal = UvClamper.ClampLocalPoint(px, py, width, height, options.FilterMode);
                    uvs[i] = AffineAtlasSolver.Transform(in transform, clampedLocal.X, clampedLocal.Y);
                }
            }

            int wallBase = capVertTotal;
            for (int wi = 0; wi < walls.Count && wallBase + 3 < uvs.Length; wi++)
            {
                WallRun w = walls[wi];
                UvClamper.ComputeWallLocalEndpoints(in w, width, height, options.FilterMode, out Vector2f pxStart, out Vector2f pxEnd);
                Vector2f uvStart = AffineAtlasSolver.Transform(in transform, pxStart.X, pxStart.Y);
                Vector2f uvEnd = AffineAtlasSolver.Transform(in transform, pxEnd.X, pxEnd.Y);
                if (w.Normal == CardinalNormal.Left || w.Normal == CardinalNormal.Right)
                {
                    uvs[wallBase] = uvStart;
                    uvs[wallBase + 1] = uvEnd;
                    uvs[wallBase + 2] = uvEnd;
                    uvs[wallBase + 3] = uvStart;
                }
                else
                {
                    uvs[wallBase] = uvStart;
                    uvs[wallBase + 1] = uvStart;
                    uvs[wallBase + 2] = uvEnd;
                    uvs[wallBase + 3] = uvEnd;
                }
                wallBase += 4;
            }
        }

        public static void ApplyNormalReliefAndAo(in MeshData mesh, in PixelMask mask, in MesherOptions options, float[] edt)
        {
            int w = mask.Width;
            int h = mask.Height;
            if (w <= 0 || h <= 0 || mesh.Vertices.Length == 0)
            {
                return;
            }

            float radiusPx = ComputeProfileRadiusPx(w, h, options.BevelWidth);
            ExtrusionProfile normalProfile = options.Profile == ExtrusionProfile.Flat ? ExtrusionProfile.Inflated : options.Profile;
            float[] heightField = BuildProfiledHeightField(edt, w, h, radiusPx, normalProfile, options.RgbaBytes, options.MicroDetailWeight);
            heightField = DistanceField2D.SmoothHeightField5x5(heightField, w, h);
            if (options.TaubinSmoothRelief)
            {
                heightField = DistanceField2D.TaubinSmoothHeight(heightField, in mask, 2, 0.33f, -0.34f);
            }

            float ppu = MathF.Max(1e-4f, options.PixelsPerUnit);
            float strength = MathF.Max(0f, options.ReliefStrength) * 3.0f;

            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                Vector3f n = mesh.Normals[i];
                if (MathF.Abs(n.Z) <= 0.5f)
                {
                    continue;
                }

                Vector3f v = mesh.Vertices[i];
                int px = Math.Clamp((int)MathF.Floor(v.X * ppu), 0, w - 1);
                int py = Math.Clamp((int)MathF.Floor(v.Y * ppu), 0, h - 1);
                float zSign = n.Z >= 0f ? 1f : -1f;
                mesh.Normals[i] = DistanceField2D.ComputeScharrNormal(heightField, w, h, px, py, strength, zSign);

                float ao = DistanceField2D.ComputeCreviceAo(edt[py * w + px], radiusPx, h > 1 ? py / (float)(h - 1) : 1f);
                Rgba32 c = mesh.Colors[i];
                byte aoByte = (byte)Math.Clamp((int)MathF.Round(c.G * ao), 0, 255);
                mesh.Colors[i] = new Rgba32(c.R, aoByte, c.B, c.A);
            }
        }

        public static MeshData BuildDisplacedCapsWithWalls(
            in MeshData baseMesh,
            in PixelMask mask,
            in BitmaskGrid grid,
            in MesherOptions options,
            in AffineUvTransform transform,
            int oldCapVertCount,
            int oldCapTriIndexCount,
            int naiveTris,
            int opaqueCount)
        {
            int w = mask.Width;
            int h = mask.Height;
            float ppu = MathF.Max(1e-4f, options.PixelsPerUnit);
            float halfDepth = options.ExtrusionDepth * 0.5f;
            float bulgeDepth = halfDepth;
            float radiusPx = ComputeProfileRadiusPx(w, h, options.BevelWidth);

            float[] edt = DistanceField2D.ComputeExactEdt(in mask, options.AlphaCutoffByte);
            float[] heightField = BuildProfiledHeightField(edt, w, h, radiusPx, options.Profile, options.RgbaBytes, options.MicroDetailWeight);
            heightField = DistanceField2D.SmoothHeightField5x5(heightField, w, h);
            if (options.TaubinSmoothRelief)
            {
                heightField = DistanceField2D.TaubinSmoothHeight(heightField, in mask, 2, 0.33f, -0.34f);
            }

            int wallVertCount = Math.Max(0, baseMesh.Vertices.Length - oldCapVertCount);
            int maxStep = Math.Max(1, Math.Max(w, h));
            int step = 1;
            while (step < maxStep && ((w / step + 2) * (h / step + 2) * 2 + wallVertCount) > 28000)
            {
                step++;
            }

            int gw = (w + step - 1) / step;
            int gh = (h + step - 1) / step;
            int cornerCols = gw + 1;
            int cornerRows = gh + 1;

            var frontIdx = new int[cornerCols * cornerRows];
            var backIdx = new int[cornerCols * cornerRows];
            Array.Fill(frontIdx, -1);
            Array.Fill(backIdx, -1);

            var cellOpaque = new bool[gw * gh];
            for (int cy = 0; cy < gh; cy++)
            {
                int pyStart = cy * step;
                int pyEnd = Math.Min(h, pyStart + step);
                for (int cx = 0; cx < gw; cx++)
                {
                    int pxStart = cx * step;
                    int pxEnd = Math.Min(w, pxStart + step);
                    bool anyOpaque = false;
                    for (int py = pyStart; py < pyEnd && !anyOpaque; py++)
                    {
                        for (int px = pxStart; px < pxEnd; px++)
                        {
                            if (grid.IsOpaque(px, py)) { anyOpaque = true; break; }
                        }
                    }
                    cellOpaque[cy * gw + cx] = anyOpaque;
                }
            }

            var verts = new List<Vector3f>(gw * gh + wallVertCount);
            var norms = new List<Vector3f>(gw * gh + wallVertCount);
            var uvs = new List<Vector2f>(gw * gh + wallVertCount);
            var cols = new List<Rgba32>(gw * gh + wallVertCount);
            var frontCapTris = new List<int>(gw * gh * 6);
            var backCapTris = new List<int>(gw * gh * 6);
            float normalStrength = MathF.Max(1.0f, options.ReliefStrength * 2.5f);

            for (int gy = 0; gy < cornerRows; gy++)
            {
                int py = Math.Min(h, gy * step);
                int sy = Math.Clamp(py, 0, h - 1);
                float worldY = py / ppu;
                float normY = h > 1 ? sy / (float)(h - 1) : 1f;

                for (int gx = 0; gx < cornerCols; gx++)
                {
                    bool tl = gx > 0 && gy < gh && cellOpaque[gy * gw + (gx - 1)];
                    bool tr = gx < gw && gy < gh && cellOpaque[gy * gw + gx];
                    bool bl = gx > 0 && gy > 0 && cellOpaque[(gy - 1) * gw + (gx - 1)];
                    bool br = gx < gw && gy > 0 && cellOpaque[(gy - 1) * gw + gx];
                    if (!(tl || tr || bl || br)) continue;

                    int px = Math.Min(w, gx * step);
                    int sx = Math.Clamp(px, 0, w - 1);
                    float worldX = px / ppu;
                    bool isBoundary = !(tl && tr && bl && br);
                    int sIdx = sy * w + sx;
                    float hVal = isBoundary
                        ? DistanceField2D.EvaluateProfileHeight(0f, radiusPx, options.Profile)
                        : heightField[sIdx];
                    float zOffset = halfDepth + bulgeDepth * hVal;

                    Vector3f nFront = isBoundary ? new Vector3f(0f, 0f, -1f) : DistanceField2D.ComputeScharrNormal(heightField, w, h, sx, sy, normalStrength, -1f);
                    Vector3f nBack = isBoundary ? new Vector3f(0f, 0f, 1f) : DistanceField2D.ComputeScharrNormal(heightField, w, h, sx, sy, normalStrength, 1f);
                    float ao = DistanceField2D.ComputeCreviceAo(isBoundary ? 0f : edt[sIdx], radiusPx, normY);
                    var col = new Rgba32(255, (byte)Math.Clamp((int)MathF.Round(255f * ao), 0, 255), 255, 255);

                    Vector2f clamped = UvClamper.ClampLocalPoint(px, py, w, h, options.FilterMode);
                    Vector2f frontUv = AffineAtlasSolver.Transform(in transform, clamped.X, clamped.Y);
                    Vector2f backUv = options.HasBackAtlas ? UvClamper.ComputeBackUv(px, py, w, h, in options) : frontUv;

                    int k = gy * cornerCols + gx;
                    frontIdx[k] = verts.Count;
                    verts.Add(new Vector3f(worldX, worldY, -zOffset));
                    norms.Add(nFront);
                    uvs.Add(frontUv);
                    cols.Add(col);

                    backIdx[k] = verts.Count;
                    verts.Add(new Vector3f(worldX, worldY, zOffset));
                    norms.Add(nBack);
                    uvs.Add(backUv);
                    cols.Add(col);
                }
            }

            for (int cy = 0; cy < gh; cy++)
            {
                for (int cx = 0; cx < gw; cx++)
                {
                    if (!cellOpaque[cy * gw + cx]) continue;
                    int k00 = cy * cornerCols + cx;
                    int k10 = cy * cornerCols + (cx + 1);
                    int k01 = (cy + 1) * cornerCols + cx;
                    int k11 = (cy + 1) * cornerCols + (cx + 1);

                    int sx0 = Math.Clamp(cx * step, 0, w - 1);
                    int sx1 = Math.Clamp((cx + 1) * step, 0, w - 1);
                    int sy0 = Math.Clamp(cy * step, 0, h - 1);
                    int sy1 = Math.Clamp((cy + 1) * step, 0, h - 1);
                    float d0011 = MathF.Abs(heightField[sy0 * w + sx0] - heightField[sy1 * w + sx1]);
                    float d1001 = MathF.Abs(heightField[sy0 * w + sx1] - heightField[sy1 * w + sx0]);
                    bool splitDiag0011 = d0011 < d1001 - 1e-5f || (MathF.Abs(d0011 - d1001) <= 1e-5f && ((cx + cy) & 1) == 0);

                    if (splitDiag0011)
                    {
                        frontCapTris.Add(frontIdx[k00]); frontCapTris.Add(frontIdx[k01]); frontCapTris.Add(frontIdx[k11]);
                        frontCapTris.Add(frontIdx[k00]); frontCapTris.Add(frontIdx[k11]); frontCapTris.Add(frontIdx[k10]);
                        backCapTris.Add(backIdx[k00]); backCapTris.Add(backIdx[k11]); backCapTris.Add(backIdx[k01]);
                        backCapTris.Add(backIdx[k00]); backCapTris.Add(backIdx[k10]); backCapTris.Add(backIdx[k11]);
                    }
                    else
                    {
                        frontCapTris.Add(frontIdx[k00]); frontCapTris.Add(frontIdx[k01]); frontCapTris.Add(frontIdx[k10]);
                        frontCapTris.Add(frontIdx[k10]); frontCapTris.Add(frontIdx[k01]); frontCapTris.Add(frontIdx[k11]);
                        backCapTris.Add(backIdx[k00]); backCapTris.Add(backIdx[k10]); backCapTris.Add(backIdx[k01]);
                        backCapTris.Add(backIdx[k10]); backCapTris.Add(backIdx[k11]); backCapTris.Add(backIdx[k01]);
                    }
                }
            }

            int newWallBase = verts.Count;
            for (int i = oldCapVertCount; i < baseMesh.Vertices.Length; i++)
            {
                verts.Add(baseMesh.Vertices[i]);
                norms.Add(baseMesh.Normals[i]);
                uvs.Add(baseMesh.Uvs[i]);
                cols.Add(baseMesh.Colors[i]);
            }

            int vertShift = newWallBase - oldCapVertCount;
            bool separateBackSubmesh = options.HasBackAtlas && !options.SameBackTexture;
            int[] sub0;
            int[] sub1;
            int[] sub2 = Array.Empty<int>();
            if (options.SplitSideSubmesh)
            {
                if (separateBackSubmesh) { sub0 = frontCapTris.ToArray(); sub2 = backCapTris.ToArray(); }
                else
                {
                    sub0 = new int[frontCapTris.Count + backCapTris.Count];
                    frontCapTris.CopyTo(sub0, 0);
                    backCapTris.CopyTo(sub0, frontCapTris.Count);
                }
                sub1 = new int[baseMesh.Submesh1Triangles.Length];
                for (int i = 0; i < sub1.Length; i++) sub1[i] = baseMesh.Submesh1Triangles[i] + vertShift;
            }
            else
            {
                int wallTriLen = Math.Max(0, baseMesh.Submesh0Triangles.Length - oldCapTriIndexCount);
                if (separateBackSubmesh)
                {
                    sub0 = new int[frontCapTris.Count + wallTriLen];
                    frontCapTris.CopyTo(sub0, 0);
                    for (int i = 0; i < wallTriLen; i++) sub0[frontCapTris.Count + i] = baseMesh.Submesh0Triangles[oldCapTriIndexCount + i] + vertShift;
                    sub1 = backCapTris.ToArray();
                }
                else
                {
                    int totalCapTris = frontCapTris.Count + backCapTris.Count;
                    sub0 = new int[totalCapTris + wallTriLen];
                    frontCapTris.CopyTo(sub0, 0);
                    backCapTris.CopyTo(sub0, frontCapTris.Count);
                    for (int i = 0; i < wallTriLen; i++) sub0[totalCapTris + i] = baseMesh.Submesh0Triangles[oldCapTriIndexCount + i] + vertShift;
                    sub1 = Array.Empty<int>();
                }
            }

            var diag = new MeshDiagnostics(verts.Count, (frontCapTris.Count + backCapTris.Count) / 3, baseMesh.Diagnostics.SideTriangleCount, naiveTris, opaqueCount);
            return new MeshData(verts.ToArray(), norms.ToArray(), uvs.ToArray(), cols.ToArray(), sub0, sub1, sub2, baseMesh.SubmeshCount, diag);
        }

        public static void ApplyPivotAlignment(Vector3f[] vertices, PivotAlignmentMode mode)
        {
            if (mode == PivotAlignmentMode.SpritePivot || vertices.Length == 0)
            {
                return;
            }

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3f v = vertices[i];
                if (v.X < minX) minX = v.X;
                if (v.X > maxX) maxX = v.X;
                if (v.Y < minY) minY = v.Y;
                if (v.Y > maxY) maxY = v.Y;
            }

            float dx = -0.5f * (minX + maxX);
            float dy = mode == PivotAlignmentMode.Center ? -0.5f * (minY + maxY) : (mode == PivotAlignmentMode.BottomCenter ? -minY : 0f);
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3f v = vertices[i];
                vertices[i] = new Vector3f(v.X + dx, v.Y + dy, v.Z);
            }
        }

        private static float[] BuildProfiledHeightField(float[] edt, int w, int h, float radiusPx, ExtrusionProfile profile, byte[]? rgbaBytes, float microDetailWeight)
        {
            if (profile != ExtrusionProfile.Inflated)
            {
                return DistanceField2D.BuildHybridHeightField(edt, w, h, radiusPx, profile, rgbaBytes, microDetailWeight);
            }

            float maxEdt = 0f;
            for (int i = 0; i < edt.Length; i++)
            {
                if (edt[i] > maxEdt) maxEdt = edt[i];
            }

            float effectiveRadius = MathF.Min(radiusPx, MathF.Max(1f, 0.90f * maxEdt));
            float[] heightField = DistanceField2D.BuildHybridHeightField(edt, w, h, effectiveRadius, ExtrusionProfile.Flat, rgbaBytes, microDetailWeight);
            for (int i = 0; i < heightField.Length; i++)
            {
                heightField[i] += DistanceField2D.EvaluateQuinticDomeHeight(edt[i], effectiveRadius);
            }
            return heightField;
        }

        private static float ComputeProfileRadiusPx(int width, int height, float bevelWidth)
        {
            float maxR = MathF.Max(1f, MathF.Min(width, height) * 0.5f);
            float bw = Math.Clamp(bevelWidth, 0.05f, 1.0f);
            return MathF.Max(1f, maxR * bw);
        }
    }
}
