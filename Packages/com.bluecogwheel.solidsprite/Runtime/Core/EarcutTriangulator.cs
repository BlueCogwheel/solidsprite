// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    internal readonly struct GridInt2
    {
        public readonly int X;
        public readonly int Y;

        public GridInt2(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    internal sealed class GridLoop
    {
        public readonly List<GridInt2> Points;
        public readonly long SignedArea2;

        public GridLoop(List<GridInt2> points, long signedArea2)
        {
            Points = points;
            SignedArea2 = signedArea2;
        }
    }

    internal static class EarcutTriangulator
    {
        private const int MortonHashThreshold = 80;
        private const int RadixSortThreshold = 32;
        private const int MortonQuantMax = 32767;
        private const int HoleAabbBlockSize = 16;

        private readonly struct MortonEntry
        {
            public readonly uint Code;
            public readonly GridInt2 Point;
            public readonly int Order;

            public MortonEntry(uint code, GridInt2 point, int order)
            {
                Code = code;
                Point = point;
                Order = order;
            }
        }

        private readonly struct BlockAabb
        {
            public readonly int MinX;
            public readonly int MinY;
            public readonly int MaxX;
            public readonly int MaxY;

            public BlockAabb(int minX, int minY, int maxX, int maxY)
            {
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
            }
        }

        public static bool PointInPolygon(GridInt2 p, List<GridInt2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                GridInt2 a = poly[i];
                GridInt2 b = poly[j];
                if (((a.Y > p.Y) != (b.Y > p.Y)) &&
                    (p.X < (b.X - a.X) * (double)(p.Y - a.Y) / (b.Y - a.Y) + a.X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        public static void BridgeHole(List<GridInt2> outer, List<GridInt2> hole)
        {
            int holeIdx = 0;
            for (int i = 1; i < hole.Count; i++)
            {
                if (hole[i].X < hole[holeIdx].X || (hole[i].X == hole[holeIdx].X && hole[i].Y < hole[holeIdx].Y))
                {
                    holeIdx = i;
                }
            }

            BlockAabb[] outerBlocks = BuildBlockAabbs(outer);
            BlockAabb[] holeBlocks = BuildBlockAabbs(hole);

            GridInt2 hPt = hole[holeIdx];
            int bestOuterIdx = 0;
            double bestDist2 = double.MaxValue;

            for (int i = 0; i < outer.Count; i++)
            {
                GridInt2 oPt = outer[i];
                double dx = oPt.X - hPt.X;
                double dy = oPt.Y - hPt.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestDist2 && IsVisibleBridge(hPt, oPt, outer, outerBlocks, hole, holeBlocks))
                {
                    bestDist2 = d2;
                    bestOuterIdx = i;
                }
            }

            var merged = new List<GridInt2>(outer.Count + hole.Count + 2);
            for (int i = 0; i <= bestOuterIdx; i++) merged.Add(outer[i]);
            for (int i = 0; i < hole.Count; i++) merged.Add(hole[(holeIdx + i) % hole.Count]);
            merged.Add(hole[holeIdx]);
            for (int i = bestOuterIdx; i < outer.Count; i++) merged.Add(outer[i]);

            outer.Clear();
            outer.AddRange(merged);
        }

        public static void EarClipPolygon(
            List<GridInt2> poly,
            int gridW,
            int gridH,
            Dictionary<(int, int), int> shared,
            List<Vector2f> vertices,
            List<int> triangles)
        {
            int n0 = poly.Count;
            if (n0 < 3) return;

            var pts = poly.ToArray();
            var prevArr = new int[n0];
            var nextArr = new int[n0];
            var alive = new bool[n0];
            for (int i = 0; i < n0; i++)
            {
                prevArr[i] = (i - 1 + n0) % n0;
                nextArr[i] = (i + 1) % n0;
                alive[i] = true;
            }

            bool useMorton = n0 > MortonHashThreshold;
            MortonEntry[]? mortonSorted = useMorton ? BuildMortonIndex(poly, gridW, gridH) : null;

            int remaining = n0;
            int ear = 0;
            int stop = 0;

            while (remaining > 2)
            {
                int pIdx = prevArr[ear];
                int nIdx = nextArr[ear];
                GridInt2 prev = pts[pIdx];
                GridInt2 curr = pts[ear];
                GridInt2 next = pts[nIdx];

                long area = Cross(prev, curr, next);
                if (area == 0 && prev.X == next.X && prev.Y == next.Y)
                {
                    alive[ear] = false;
                    nextArr[pIdx] = nIdx;
                    prevArr[nIdx] = pIdx;
                    remaining--;
                    ear = nIdx;
                    stop = ear;
                    continue;
                }

                bool isValidEar = area > 0 && !(mortonSorted != null
                    ? ContainsVertexMorton(mortonSorted, alive, prev, curr, next, gridW, gridH)
                    : ContainsVertexLinear(pts, nextArr, pIdx, ear, nIdx, prev, curr, next));

                if (isValidEar)
                {
                    triangles.Add(GetOrAddVertex(prev, shared, vertices));
                    triangles.Add(GetOrAddVertex(curr, shared, vertices));
                    triangles.Add(GetOrAddVertex(next, shared, vertices));

                    alive[ear] = false;
                    nextArr[pIdx] = nIdx;
                    prevArr[nIdx] = pIdx;
                    remaining--;
                    ear = nIdx;
                    stop = ear;
                }
                else
                {
                    ear = nIdx;
                    if (ear == stop) break;
                }
            }
        }

        public static long Cross(GridInt2 a, GridInt2 b, GridInt2 c)
        {
            return (long)(b.X - a.X) * (c.Y - a.Y) - (long)(b.Y - a.Y) * (c.X - a.X);
        }

        private static BlockAabb[] BuildBlockAabbs(List<GridInt2> poly)
        {
            int blockCount = (poly.Count + HoleAabbBlockSize - 1) / HoleAabbBlockSize;
            var blocks = new BlockAabb[blockCount];
            for (int b = 0; b < blockCount; b++)
            {
                int start = b * HoleAabbBlockSize;
                int end = Math.Min(poly.Count, start + HoleAabbBlockSize);
                int minX = int.MaxValue, minY = int.MaxValue;
                int maxX = int.MinValue, maxY = int.MinValue;
                for (int i = start; i < end; i++)
                {
                    GridInt2 p = poly[i];
                    GridInt2 q = poly[(i + 1) % poly.Count];
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                    if (q.X < minX) minX = q.X;
                    if (q.Y < minY) minY = q.Y;
                    if (q.X > maxX) maxX = q.X;
                    if (q.Y > maxY) maxY = q.Y;
                }
                blocks[b] = new BlockAabb(minX, minY, maxX, maxY);
            }
            return blocks;
        }

        private static bool IsVisibleBridge(
            GridInt2 a, GridInt2 b,
            List<GridInt2> outer, BlockAabb[] outerBlocks,
            List<GridInt2> hole, BlockAabb[] holeBlocks)
        {
            return !IntersectsAnyEdge(a, b, outer, outerBlocks) && !IntersectsAnyEdge(a, b, hole, holeBlocks);
        }

        private static bool IntersectsAnyEdge(GridInt2 a, GridInt2 b, List<GridInt2> poly, BlockAabb[] blocks)
        {
            int segMinX = Math.Min(a.X, b.X);
            int segMaxX = Math.Max(a.X, b.X);
            int segMinY = Math.Min(a.Y, b.Y);
            int segMaxY = Math.Max(a.Y, b.Y);

            for (int blk = 0; blk < blocks.Length; blk++)
            {
                BlockAabb box = blocks[blk];
                if (segMaxX < box.MinX || segMinX > box.MaxX || segMaxY < box.MinY || segMinY > box.MaxY)
                {
                    continue;
                }
                int start = blk * HoleAabbBlockSize;
                int end = Math.Min(poly.Count, start + HoleAabbBlockSize);
                for (int i = start; i < end; i++)
                {
                    GridInt2 c = poly[i];
                    GridInt2 d = poly[(i + 1) % poly.Count];
                    if ((c.X == a.X && c.Y == a.Y) || (d.X == a.X && d.Y == a.Y) ||
                        (c.X == b.X && c.Y == b.Y) || (d.X == b.X && d.Y == b.Y))
                    {
                        continue;
                    }
                    if (SegmentsProperlyIntersect(a, b, c, d)) return true;
                }
            }
            return false;
        }

        private static bool SegmentsProperlyIntersect(GridInt2 a, GridInt2 b, GridInt2 c, GridInt2 d)
        {
            long c1 = Cross(a, b, c);
            long c2 = Cross(a, b, d);
            long c3 = Cross(c, d, a);
            long c4 = Cross(c, d, b);
            return ((c1 > 0 && c2 < 0) || (c1 < 0 && c2 > 0)) &&
                   ((c3 > 0 && c4 < 0) || (c3 < 0 && c4 > 0));
        }

        private static bool ContainsVertexLinear(
            GridInt2[] pts, int[] nextArr, int prevIdx, int earIdx, int nextIdx,
            GridInt2 prev, GridInt2 curr, GridInt2 next)
        {
            int j = nextArr[nextIdx];
            while (j != prevIdx)
            {
                if (j != earIdx)
                {
                    GridInt2 p = pts[j];
                    if ((p.X != prev.X || p.Y != prev.Y) &&
                        (p.X != curr.X || p.Y != curr.Y) &&
                        (p.X != next.X || p.Y != next.Y) &&
                        PointInOrOnTriangle(p, prev, curr, next))
                    {
                        return true;
                    }
                }
                j = nextArr[j];
            }
            return false;
        }

        private static bool ContainsVertexMorton(
            MortonEntry[] sorted, bool[] alive,
            GridInt2 prev, GridInt2 curr, GridInt2 next, int gridW, int gridH)
        {
            int minX = Math.Min(prev.X, Math.Min(curr.X, next.X));
            int maxX = Math.Max(prev.X, Math.Max(curr.X, next.X));
            int minY = Math.Min(prev.Y, Math.Min(curr.Y, next.Y));
            int maxY = Math.Max(prev.Y, Math.Max(curr.Y, next.Y));

            uint minZ = EncodeMorton(minX, minY, gridW, gridH);
            uint maxZ = EncodeMorton(maxX, maxY, gridW, gridH);

            int lo = LowerBound(sorted, minZ);
            for (int k = lo; k < sorted.Length && sorted[k].Code <= maxZ; k++)
            {
                if (!alive[sorted[k].Order]) continue;
                GridInt2 p = sorted[k].Point;
                if (p.X < minX || p.X > maxX || p.Y < minY || p.Y > maxY) continue;
                if ((p.X == prev.X && p.Y == prev.Y) ||
                    (p.X == curr.X && p.Y == curr.Y) ||
                    (p.X == next.X && p.Y == next.Y))
                {
                    continue;
                }
                if (PointInOrOnTriangle(p, prev, curr, next)) return true;
            }
            return false;
        }

        private static MortonEntry[] BuildMortonIndex(List<GridInt2> ring, int gridW, int gridH)
        {
            int n = ring.Count;
            var entries = new MortonEntry[n];
            for (int i = 0; i < n; i++)
            {
                entries[i] = new MortonEntry(EncodeMorton(ring[i].X, ring[i].Y, gridW, gridH), ring[i], i);
            }

            if (n <= RadixSortThreshold)
            {
                for (int i = 1; i < n; i++)
                {
                    MortonEntry key = entries[i];
                    int j = i - 1;
                    while (j >= 0 && entries[j].Code > key.Code)
                    {
                        entries[j + 1] = entries[j];
                        j--;
                    }
                    entries[j + 1] = key;
                }
                return entries;
            }

            var temp = new MortonEntry[n];
            var counts = new int[256];
            for (int shift = 0; shift < 32; shift += 8)
            {
                Array.Clear(counts, 0, 256);
                for (int i = 0; i < n; i++) counts[(entries[i].Code >> shift) & 0xFF]++;
                int sum = 0;
                for (int b = 0; b < 256; b++) { int c = counts[b]; counts[b] = sum; sum += c; }
                for (int i = 0; i < n; i++)
                {
                    int bucket = (int)((entries[i].Code >> shift) & 0xFF);
                    temp[counts[bucket]++] = entries[i];
                }
                Array.Copy(temp, entries, n);
            }
            return entries;
        }

        private static uint EncodeMorton(int x, int y, int gridW, int gridH)
        {
            uint qx = (uint)Math.Clamp((long)x * MortonQuantMax / Math.Max(1, gridW), 0, MortonQuantMax);
            uint qy = (uint)Math.Clamp((long)y * MortonQuantMax / Math.Max(1, gridH), 0, MortonQuantMax);
            return Part1By1(qx) | (Part1By1(qy) << 1);
        }

        private static uint Part1By1(uint n)
        {
            n &= 0x00007FFF;
            n = (n | (n << 8)) & 0x00FF00FF;
            n = (n | (n << 4)) & 0x0F0F0F0F;
            n = (n | (n << 2)) & 0x33333333;
            n = (n | (n << 1)) & 0x55555555;
            return n;
        }

        private static int LowerBound(MortonEntry[] sorted, uint target)
        {
            int lo = 0, hi = sorted.Length;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (sorted[mid].Code < target) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static int GetOrAddVertex(GridInt2 p, Dictionary<(int, int), int> shared, List<Vector2f> vertices)
        {
            var key = (p.X, p.Y);
            if (!shared.TryGetValue(key, out int idx))
            {
                idx = vertices.Count;
                vertices.Add(new Vector2f(p.X, p.Y));
                shared[key] = idx;
            }
            return idx;
        }

        private static bool PointInOrOnTriangle(GridInt2 p, GridInt2 a, GridInt2 b, GridInt2 c)
        {
            return Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 && Cross(c, a, p) >= 0;
        }
    }
}
