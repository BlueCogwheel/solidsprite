// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    internal static class ContourLoopSimplifier
    {
        private const float EpsCollinearArea = 1e-5f;
        private const float EpsMinEdgePx = 1e-3f;

        public static List<Vector2f> ChaikinSmoothLoopGuarded(List<Vector2f> loop)
        {
            int n = loop.Count;
            if (n < 6) return loop;

            float origArea = ComputeSignedArea(loop);
            var smoothed = new List<Vector2f>(n * 2);
            for (int i = 0; i < n; i++)
            {
                Vector2f p0 = loop[i];
                Vector2f p1 = loop[(i + 1) % n];
                float dx = p1.X - p0.X;
                float dy = p1.Y - p0.Y;
                if (dx * dx + dy * dy < EpsMinEdgePx * EpsMinEdgePx)
                {
                    continue;
                }
                smoothed.Add(new Vector2f(0.75f * p0.X + 0.25f * p1.X, 0.75f * p0.Y + 0.25f * p1.Y));
                smoothed.Add(new Vector2f(0.25f * p0.X + 0.75f * p1.X, 0.25f * p0.Y + 0.75f * p1.Y));
            }

            if (smoothed.Count < 3) return loop;
            float newArea = ComputeSignedArea(smoothed);
            if (MathF.Abs(newArea) < EpsCollinearArea || (origArea > 0f) != (newArea > 0f))
            {
                return loop;
            }
            if (HasSelfIntersection(smoothed))
            {
                return loop;
            }
            return smoothed;
        }

        public static List<Vector2f> SimplifyClosedLoopTopologyGuarded(
            List<Vector2f> pts,
            float eps,
            List<List<Vector2f>> allLoops,
            int selfIdx,
            Vector2f[] testPoints)
        {
            int n = pts.Count;
            if (n <= 4)
            {
                return new List<Vector2f>(pts);
            }

            int split = 1;
            float maxD2 = -1f;
            for (int i = 1; i < n; i++)
            {
                float d2 = DistSq(pts[0], pts[i]);
                if (d2 > maxD2)
                {
                    maxD2 = d2;
                    split = i;
                }
            }

            var dropped = new bool[n];
            RdpRange(pts, 0, split, eps, dropped, allLoops, selfIdx, testPoints);
            RdpRange(pts, split, n, eps, dropped, allLoops, selfIdx, testPoints);

            var outPts = new List<Vector2f>(n);
            for (int i = 0; i < n; i++)
            {
                if (!dropped[i])
                {
                    outPts.Add(pts[i]);
                }
            }

            return outPts.Count >= 3 ? outPts : new List<Vector2f>(pts);
        }

        public static float ComputeSignedArea(IReadOnlyList<Vector2f> pts)
        {
            double sum = 0.0;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2f a = pts[i];
                Vector2f b = pts[(i + 1) % n];
                sum += (double)a.X * b.Y - (double)b.X * a.Y;
            }
            return (float)(sum * 0.5);
        }

        public static bool PointInPolygon(Vector2f p, IReadOnlyList<Vector2f> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2f a = poly[i];
                Vector2f b = poly[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) &&
                    p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static void RdpRange(
            List<Vector2f> pts,
            int start,
            int end,
            float eps,
            bool[] dropped,
            List<List<Vector2f>> allLoops,
            int selfIdx,
            Vector2f[] testPoints)
        {
            int count = end - start;
            if (count <= 1)
            {
                return;
            }

            Vector2f a = pts[start];
            Vector2f b = pts[end % pts.Count];
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float chordLen = MathF.Sqrt(dx * dx + dy * dy);

            int maxIdx = -1;
            float maxDist = -1f;
            for (int i = start + 1; i < end; i++)
            {
                Vector2f p = pts[i];
                float d = chordLen > 1e-6f
                    ? MathF.Abs(dy * p.X - dx * p.Y + b.X * a.Y - b.Y * a.X) / chordLen
                    : MathF.Sqrt(DistSq(a, p));
                if (d > maxDist)
                {
                    maxDist = d;
                    maxIdx = i;
                }
            }

            if (maxDist <= eps && maxIdx >= 0)
            {
                for (int i = start + 1; i < end; i++) dropped[i] = true;
                var candidate = BuildCandidate(pts, dropped);
                if (candidate.Count >= 3 && !HasSelfIntersection(candidate) && ContainmentPreserved(pts, candidate, allLoops, selfIdx, testPoints))
                {
                    return;
                }
                for (int i = start + 1; i < end; i++) dropped[i] = false;
            }

            if (maxIdx > start && maxIdx < end)
            {
                RdpRange(pts, start, maxIdx, eps, dropped, allLoops, selfIdx, testPoints);
                RdpRange(pts, maxIdx, end, eps, dropped, allLoops, selfIdx, testPoints);
            }
        }

        private static List<Vector2f> BuildCandidate(List<Vector2f> pts, bool[] dropped)
        {
            var cand = new List<Vector2f>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                if (!dropped[i])
                {
                    cand.Add(pts[i]);
                }
            }
            return cand;
        }

        private static bool ContainmentPreserved(
            List<Vector2f> original,
            List<Vector2f> candidate,
            List<List<Vector2f>> allLoops,
            int selfIdx,
            Vector2f[] testPoints)
        {
            for (int i = 0; i < allLoops.Count; i++)
            {
                if (i == selfIdx)
                {
                    continue;
                }
                if (PointInPolygon(testPoints[i], original) != PointInPolygon(testPoints[i], candidate))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool HasSelfIntersection(List<Vector2f> pts)
        {
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2f a = pts[i];
                Vector2f b = pts[(i + 1) % n];
                float minX1 = MathF.Min(a.X, b.X), maxX1 = MathF.Max(a.X, b.X);
                float minY1 = MathF.Min(a.Y, b.Y), maxY1 = MathF.Max(a.Y, b.Y);
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    Vector2f c = pts[j];
                    Vector2f d = pts[(j + 1) % n];
                    if (MathF.Max(c.X, d.X) < minX1 || MathF.Min(c.X, d.X) > maxX1 ||
                        MathF.Max(c.Y, d.Y) < minY1 || MathF.Min(c.Y, d.Y) > maxY1) continue;
                    if (SegmentsIntersect(a, b, c, d)) return true;
                }
            }
            return false;
        }

        private static bool SegmentsIntersect(Vector2f a, Vector2f b, Vector2f c, Vector2f d)
        {
            float d1 = Cross2D(c, d, a);
            float d2 = Cross2D(c, d, b);
            float d3 = Cross2D(a, b, c);
            float d4 = Cross2D(a, b, d);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
                   ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        private static float Cross2D(Vector2f a, Vector2f b, Vector2f c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private static float DistSq(Vector2f a, Vector2f b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            return dx * dx + dy * dy;
        }

        public static List<int> TriangulatePolygonWithHoles(Vector2f[] outer, List<ContourLoop> holes)
        {
            var ring = new List<int>(outer.Length);
            var pts = new List<Vector2f>(outer);
            for (int i = 0; i < outer.Length; i++) ring.Add(i);

            if (holes.Count > 0)
            {
                var ordered = new List<(int OrigOffset, Vector2f[] Pts, float MaxX)>(holes.Count);
                int offset = outer.Length;
                for (int h = 0; h < holes.Count; h++)
                {
                    Vector2f[] hp = holes[h].Points;
                    float mx = float.MinValue;
                    for (int k = 0; k < hp.Length; k++)
                    {
                        if (hp[k].X > mx) mx = hp[k].X;
                    }
                    ordered.Add((offset, hp, mx));
                    pts.AddRange(hp);
                    offset += hp.Length;
                }

                ordered.Sort((a, b) => b.MaxX.CompareTo(a.MaxX));
                for (int h = 0; h < ordered.Count; h++)
                {
                    var hole = ordered[h];
                    int holeMaxLocal = 0;
                    for (int k = 1; k < hole.Pts.Length; k++)
                    {
                        if (hole.Pts[k].X > hole.Pts[holeMaxLocal].X) holeMaxLocal = k;
                    }
                    int bridgeIdx = FindBridgeVertex(hole.Pts[holeMaxLocal], ring, pts);
                    if (bridgeIdx < 0) continue;

                    var merged = new List<int>(ring.Count + hole.Pts.Length + 2);
                    for (int i = 0; i <= bridgeIdx; i++) merged.Add(ring[i]);
                    for (int k = 0; k < hole.Pts.Length; k++) merged.Add(hole.OrigOffset + ((holeMaxLocal + k) % hole.Pts.Length));
                    merged.Add(hole.OrigOffset + holeMaxLocal);
                    for (int i = bridgeIdx; i < ring.Count; i++) merged.Add(ring[i]);
                    ring = merged;
                }
            }

            return EarClipRing(ring, pts);
        }

        public static int FindContainingOuter(Vector2f pt, List<ContourLoop> outers)
        {
            int best = -1;
            float bestArea = float.MaxValue;
            for (int i = 0; i < outers.Count; i++)
            {
                if (PointInPolygon(pt, outers[i].Points) && outers[i].SignedArea < bestArea)
                {
                    bestArea = outers[i].SignedArea;
                    best = i;
                }
            }
            return best;
        }

        private static int FindBridgeVertex(Vector2f mPt, List<int> ring, List<Vector2f> pts)
        {
            float bestX = float.MaxValue;
            int hitEdge = -1;
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2f a = pts[ring[i]];
                Vector2f b = pts[ring[(i + 1) % n]];
                if ((a.Y <= mPt.Y && b.Y > mPt.Y) || (b.Y <= mPt.Y && a.Y > mPt.Y))
                {
                    float ix = a.X + (mPt.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    if (ix >= mPt.X && ix < bestX)
                    {
                        bestX = ix;
                        hitEdge = i;
                    }
                }
            }
            if (hitEdge < 0)
            {
                int fallback = 0;
                float bestD = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    float d = DistSq(mPt, pts[ring[i]]);
                    if (d < bestD) { bestD = d; fallback = i; }
                }
                return fallback;
            }
            Vector2f ea = pts[ring[hitEdge]];
            Vector2f eb = pts[ring[(hitEdge + 1) % n]];
            int pIdx = ea.X >= eb.X ? hitEdge : (hitEdge + 1) % n;
            Vector2f pPt = pts[ring[pIdx]];
            Vector2f iPt = new Vector2f(bestX, mPt.Y);

            int bestIdx = pIdx;
            float minTan = float.MaxValue;
            float minDist = DistSq(mPt, pPt);
            for (int i = 0; i < n; i++)
            {
                if (i == pIdx) continue;
                Vector2f v = pts[ring[i]];
                if (v.X < mPt.X || v.X > pPt.X) continue;
                bool inTri = Cross2D(mPt, iPt, v) * Cross2D(mPt, iPt, pPt) >= 0f
                    && PointInTriUnordered(mPt, iPt, pPt, v);
                if (!inTri) continue;
                float dx = v.X - mPt.X;
                float tan = dx > 1e-6f ? MathF.Abs(v.Y - mPt.Y) / dx : float.MaxValue;
                float d2 = DistSq(mPt, v);
                if (tan < minTan - 1e-5f || (MathF.Abs(tan - minTan) <= 1e-5f && d2 < minDist))
                {
                    minTan = tan;
                    minDist = d2;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private static bool PointInTriUnordered(Vector2f a, Vector2f b, Vector2f c, Vector2f p)
        {
            float c1 = Cross2D(a, b, p);
            float c2 = Cross2D(b, c, p);
            float c3 = Cross2D(c, a, p);
            return !(((c1 < 0f) || (c2 < 0f) || (c3 < 0f)) && ((c1 > 0f) || (c2 > 0f) || (c3 > 0f)));
        }

        private static List<int> EarClipRing(List<int> ring, List<Vector2f> pts)
        {
            var tris = new List<int>(Math.Max(0, (ring.Count - 2) * 3));
            var work = new List<int>(ring);
            int guard = work.Count * work.Count + 16;
            int i = 0;

            while (work.Count > 2 && guard-- > 0)
            {
                int n = work.Count;
                int prev = (i - 1 + n) % n;
                int curr = i % n;
                int next = (i + 1) % n;

                Vector2f a = pts[work[prev]];
                Vector2f b = pts[work[curr]];
                Vector2f c = pts[work[next]];

                if (Cross2D(a, b, c) > 1e-7f && !AnyPointInTriangle(a, b, c, work, prev, curr, next, pts))
                {
                    tris.Add(work[prev]);
                    tris.Add(work[curr]);
                    tris.Add(work[next]);
                    work.RemoveAt(curr);
                    i = curr >= work.Count ? 0 : curr;
                }
                else
                {
                    i = (curr + 1) % work.Count;
                }
            }
            while (work.Count > 2)
            {
                tris.Add(work[0]);
                tris.Add(work[1]);
                tris.Add(work[2]);
                work.RemoveAt(1);
            }
            return tris;
        }

        private static bool AnyPointInTriangle(Vector2f a, Vector2f b, Vector2f c, List<int> work, int prev, int curr, int next, List<Vector2f> pts)
        {
            for (int k = 0; k < work.Count; k++)
            {
                if (k == prev || k == curr || k == next) continue;
                int idx = work[k];
                if (idx == work[prev] || idx == work[curr] || idx == work[next]) continue;
                Vector2f p = pts[idx];
                if (DistSq(p, a) < 1e-10f || DistSq(p, b) < 1e-10f || DistSq(p, c) < 1e-10f) continue;
                if (Cross2D(a, b, p) >= 0f && Cross2D(b, c, p) >= 0f && Cross2D(c, a, p) >= 0f) return true;
            }
            return false;
        }
    }
}
