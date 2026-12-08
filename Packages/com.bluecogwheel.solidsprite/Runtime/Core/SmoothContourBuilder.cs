// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public readonly struct ContourLoop
    {
        public readonly Vector2f[] Points;
        public readonly bool IsHole;
        public readonly float SignedArea;

        public ContourLoop(Vector2f[] points, bool isHole, float signedArea)
        {
            Points = points ?? Array.Empty<Vector2f>();
            IsHole = isHole;
            SignedArea = signedArea;
        }
    }

    public static class SmoothContourBuilder
    {
        private const float EpsCollinearArea = 1e-5f;
        private const float CreaseCosThreshold = 0.76604444f; // cos(40 deg)

        public static IReadOnlyList<ContourLoop> ExtractSimplifiedLoops(
            ReadOnlySpan<byte> alpha,
            int width,
            int height,
            byte cutoff,
            float rdpEpsilonPx)
        {
            if (width <= 0 || height <= 0 || alpha.Length < width * height)
            {
                return Array.Empty<ContourLoop>();
            }

            List<DirectedSeg> segments = MarchingSquaresExtractor.ExtractSegments(alpha, width, height, cutoff);
            if (segments.Count == 0)
            {
                return Array.Empty<ContourLoop>();
            }

            List<List<Vector2f>> rawLoops = MarchingSquaresExtractor.ChainClosedLoops(segments);
            if (rawLoops.Count == 0)
            {
                return Array.Empty<ContourLoop>();
            }

            var testPoints = new Vector2f[rawLoops.Count];
            for (int i = 0; i < rawLoops.Count; i++)
            {
                testPoints[i] = rawLoops[i][0];
            }

            var result = new List<ContourLoop>(rawLoops.Count);
            float eps = MathF.Max(0f, rdpEpsilonPx);
            for (int i = 0; i < rawLoops.Count; i++)
            {
                List<Vector2f> simplified = eps > 0f
                    ? ContourLoopSimplifier.SimplifyClosedLoopTopologyGuarded(rawLoops[i], eps, rawLoops, i, testPoints)
                    : rawLoops[i];

                if (simplified.Count >= 6 && eps > 0f)
                {
                    simplified = ContourLoopSimplifier.ChaikinSmoothLoopGuarded(simplified);
                }

                if (simplified.Count < 3)
                {
                    continue;
                }

                float area = ContourLoopSimplifier.ComputeSignedArea(simplified);
                if (MathF.Abs(area) < EpsCollinearArea)
                {
                    continue;
                }

                result.Add(new ContourLoop(simplified.ToArray(), area < 0f, area));
            }

            return result;
        }

        public static MeshData GenerateSmooth(
            in PixelMask mask,
            in MesherOptions options,
            in AffineUvTransform atlasTransform)
        {
            if (mask.Width <= 0 || mask.Height <= 0 || mask.Alpha.Length < mask.Width * mask.Height)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            float ppu = options.PixelsPerUnit > 0f ? options.PixelsPerUnit : 16f;
            float invPpu = 1.0f / ppu;
            float halfDepth = options.ExtrusionDepth * 0.5f;
            float uvInset = options.FilterMode == UvFilterMode.Bilinear
                ? 0.75f
                : UvClamper.PointEpsTexels;

            IReadOnlyList<ContourLoop> loops = ExtractSimplifiedLoops(
                mask.Alpha,
                mask.Width,
                mask.Height,
                options.AlphaCutoffByte,
                rdpEpsilonPx: 0.75f);

            if (loops.Count == 0)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            var outers = new List<ContourLoop>();
            var holes = new List<ContourLoop>();
            for (int i = 0; i < loops.Count; i++)
            {
                if (loops[i].IsHole) holes.Add(loops[i]);
                else outers.Add(loops[i]);
            }

            if (outers.Count == 0)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            bool separateBackSubmesh = options.HasBackAtlas && !options.SameBackTexture;
            int submeshCount = separateBackSubmesh
                ? (options.SplitSideSubmesh ? 3 : 2)
                : (options.SplitSideSubmesh ? 2 : 1);

            var vertices = new List<Vector3f>();
            var normals = new List<Vector3f>();
            var uvs = new List<Vector2f>();
            var colors = new List<Rgba32>();
            var sub0 = new List<int>();
            var sub1 = submeshCount >= 2 ? new List<int>() : null;
            var sub2 = submeshCount >= 3 ? new List<int>() : null;
            var sideTarget = options.SplitSideSubmesh ? (sub1 ?? sub0) : sub0;
            var backTarget = separateBackSubmesh
                ? (options.SplitSideSubmesh ? (sub2 ?? sub0) : (sub1 ?? sub0))
                : sub0;

            var capColor = new Rgba32(255, 255, 255, 255);
            var sideColor = new Rgba32(0, 255, 255, 255);

            var outerHoles = new List<ContourLoop>[outers.Count];
            for (int i = 0; i < outers.Count; i++)
            {
                outerHoles[i] = new List<ContourLoop>();
            }

            for (int h = 0; h < holes.Count; h++)
            {
                int bestOuter = ContourLoopSimplifier.FindContainingOuter(holes[h].Points[0], outers);
                if (bestOuter >= 0)
                {
                    outerHoles[bestOuter].Add(holes[h]);
                }
            }

            int capTris = 0;
            int sideTris = 0;
            for (int o = 0; o < outers.Count; o++)
            {
                EmitPolyAndWalls(
                    outers[o],
                    outerHoles[o],
                    mask.Width,
                    mask.Height,
                    invPpu,
                    halfDepth,
                    uvInset,
                    options.FilterMode,
                    in options,
                    in atlasTransform,
                    capColor,
                    sideColor,
                    vertices,
                    normals,
                    uvs,
                    colors,
                    sub0,
                    backTarget,
                    sideTarget,
                    ref capTris,
                    ref sideTris);
            }

            if (vertices.Count == 0 || sub0.Count == 0)
            {
                return MeshData.Empty(options.SplitSideSubmesh);
            }

            int opaqueCount = 0;
            for (int i = 0; i < mask.Width * mask.Height; i++)
            {
                if (mask.Alpha[i] >= options.AlphaCutoffByte) opaqueCount++;
            }

            return new MeshData(
                vertices.ToArray(),
                normals.ToArray(),
                uvs.ToArray(),
                colors.ToArray(),
                sub0.ToArray(),
                sub1 != null ? sub1.ToArray() : Array.Empty<int>(),
                sub2 != null ? sub2.ToArray() : Array.Empty<int>(),
                submeshCount,
                new MeshDiagnostics(vertices.Count, capTris, sideTris, opaqueCount * 12, opaqueCount));
        }

        private static void EmitPolyAndWalls(
            ContourLoop outer,
            List<ContourLoop> holes,
            int width,
            int height,
            float invPpu,
            float halfDepth,
            float uvInset,
            UvFilterMode filterMode,
            in MesherOptions options,
            in AffineUvTransform atlasTransform,
            Rgba32 capColor,
            Rgba32 sideColor,
            List<Vector3f> vertices,
            List<Vector3f> normals,
            List<Vector2f> uvs,
            List<Rgba32> colors,
            List<int> capIndices,
            List<int> backCapIndices,
            List<int> sideIndices,
            ref int capTris,
            ref int sideTris)
        {
            var combined = new List<Vector2f>(outer.Points);
            for (int h = 0; h < holes.Count; h++)
            {
                combined.AddRange(holes[h].Points);
            }

            List<int> tris = ContourLoopSimplifier.TriangulatePolygonWithHoles(outer.Points, holes);
            if (tris.Count == 0)
            {
                return;
            }

            var loopList = new List<ContourLoop>(1 + holes.Count) { outer };
            loopList.AddRange(holes);
            var capUvLocal = new List<Vector2f>(combined.Count);
            for (int l = 0; l < loopList.Count; l++)
            {
                Vector2f[] lPts = loopList[l].Points;
                int ln = lPts.Length;
                for (int k = 0; k < ln; k++)
                {
                    Vector2f pPrev = lPts[(k - 1 + ln) % ln];
                    Vector2f pCur = lPts[k];
                    Vector2f pNext = lPts[(k + 1) % ln];
                    Vector2f n0 = OutwardEdgeNormal(pPrev, pCur);
                    Vector2f n1 = OutwardEdgeNormal(pCur, pNext);
                    Vector2f nAvg = Normalize2D(new Vector2f(n0.X + n1.X, n0.Y + n1.Y));
                    Vector2f biased = new Vector2f(pCur.X - uvInset * nAvg.X, pCur.Y - uvInset * nAvg.Y);
                    capUvLocal.Add(UvClamper.ClampLocalPoint(biased.X, biased.Y, width, height, filterMode));
                }
            }

            int capBase = vertices.Count;
            int nVerts = combined.Count;
            for (int i = 0; i < nVerts; i++)
            {
                Vector2f p = combined[i];
                vertices.Add(new Vector3f(p.X * invPpu, p.Y * invPpu, -halfDepth));
                normals.Add(new Vector3f(0f, 0f, -1f));
                uvs.Add(ApplyAffine(in atlasTransform, capUvLocal[i].X, capUvLocal[i].Y));
                colors.Add(capColor);
            }
            for (int i = 0; i < nVerts; i++)
            {
                Vector2f p = combined[i];
                vertices.Add(new Vector3f(p.X * invPpu, p.Y * invPpu, halfDepth));
                normals.Add(new Vector3f(0f, 0f, 1f));
                Vector2f backUv = options.HasBackAtlas
                    ? UvClamper.ComputeBackUv(capUvLocal[i].X, capUvLocal[i].Y, width, height, in options)
                    : ApplyAffine(in atlasTransform, capUvLocal[i].X, capUvLocal[i].Y);
                uvs.Add(backUv);
                colors.Add(capColor);
            }

            for (int t = 0; t < tris.Count; t += 3)
            {
                capIndices.Add(capBase + tris[t]);
                capIndices.Add(capBase + tris[t + 2]);
                capIndices.Add(capBase + tris[t + 1]);
            }
            for (int t = 0; t < tris.Count; t += 3)
            {
                backCapIndices.Add(capBase + nVerts + tris[t]);
                backCapIndices.Add(capBase + nVerts + tris[t + 1]);
                backCapIndices.Add(capBase + nVerts + tris[t + 2]);
            }
            capTris += (tris.Count / 3) * 2;

            for (int l = 0; l < loopList.Count; l++)
            {
                Vector2f[] lPts = loopList[l].Points;
                int ln = lPts.Length;
                for (int k = 0; k < ln; k++)
                {
                    Vector2f pPrev = lPts[(k - 1 + ln) % ln];
                    Vector2f p0 = lPts[k];
                    Vector2f p1 = lPts[(k + 1) % ln];
                    Vector2f pNext = lPts[(k + 2) % ln];

                    Vector2f nPrev = OutwardEdgeNormal(pPrev, p0);
                    Vector2f nEdge = OutwardEdgeNormal(p0, p1);
                    Vector2f nNext = OutwardEdgeNormal(p1, pNext);

                    // Force hard normals at concave (reflex) corners so normals never pinch across inward notches.
                    bool isReflex0 = (nPrev.X * (p1.X - p0.X) + nPrev.Y * (p1.Y - p0.Y)) > 1e-5f;
                    bool isReflex1 = (nEdge.X * (pNext.X - p1.X) + nEdge.Y * (pNext.Y - p1.Y)) > 1e-5f;

                    Vector2f n0 = !isReflex0 && (nPrev.X * nEdge.X + nPrev.Y * nEdge.Y) >= CreaseCosThreshold
                        ? Normalize2D(new Vector2f(nPrev.X + nEdge.X, nPrev.Y + nEdge.Y))
                        : nEdge;
                    Vector2f n1 = !isReflex1 && (nEdge.X * nNext.X + nEdge.Y * nNext.Y) >= CreaseCosThreshold
                        ? Normalize2D(new Vector2f(nEdge.X + nNext.X, nEdge.Y + nNext.Y))
                        : nEdge;

                    Vector2f uv0Px = UvClamper.ClampLocalPoint(p0.X - uvInset * nEdge.X, p0.Y - uvInset * nEdge.Y, width, height, filterMode);
                    Vector2f uv1Px = UvClamper.ClampLocalPoint(p1.X - uvInset * nEdge.X, p1.Y - uvInset * nEdge.Y, width, height, filterMode);
                    Vector2f uv0 = ApplyAffine(in atlasTransform, uv0Px.X, uv0Px.Y);
                    Vector2f uv1 = ApplyAffine(in atlasTransform, uv1Px.X, uv1Px.Y);

                    int baseIdx = vertices.Count;
                    vertices.Add(new Vector3f(p0.X * invPpu, p0.Y * invPpu, -halfDepth));
                    normals.Add(new Vector3f(n0.X, n0.Y, 0f));
                    uvs.Add(uv0);
                    colors.Add(sideColor);

                    vertices.Add(new Vector3f(p1.X * invPpu, p1.Y * invPpu, -halfDepth));
                    normals.Add(new Vector3f(n1.X, n1.Y, 0f));
                    uvs.Add(uv1);
                    colors.Add(sideColor);

                    vertices.Add(new Vector3f(p1.X * invPpu, p1.Y * invPpu, halfDepth));
                    normals.Add(new Vector3f(n1.X, n1.Y, 0f));
                    uvs.Add(uv1);
                    colors.Add(sideColor);

                    vertices.Add(new Vector3f(p0.X * invPpu, p0.Y * invPpu, halfDepth));
                    normals.Add(new Vector3f(n0.X, n0.Y, 0f));
                    uvs.Add(uv0);
                    colors.Add(sideColor);

                    sideIndices.Add(baseIdx);
                    sideIndices.Add(baseIdx + 1);
                    sideIndices.Add(baseIdx + 2);
                    sideIndices.Add(baseIdx);
                    sideIndices.Add(baseIdx + 2);
                    sideIndices.Add(baseIdx + 3);
                    sideTris += 2;
                }
            }
        }

        private static Vector2f ApplyAffine(in AffineUvTransform t, float x, float y)
            => new Vector2f(t.M00 * x + t.M01 * y + t.Bx, t.M10 * x + t.M11 * y + t.By);

        private static Vector2f OutwardEdgeNormal(Vector2f a, Vector2f b)
            => Normalize2D(new Vector2f(b.Y - a.Y, a.X - b.X));

        private static Vector2f Normalize2D(Vector2f v)
        {
            float len = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
            return len > 1e-6f ? new Vector2f(v.X / len, v.Y / len) : new Vector2f(1f, 0f);
        }
    }
}
