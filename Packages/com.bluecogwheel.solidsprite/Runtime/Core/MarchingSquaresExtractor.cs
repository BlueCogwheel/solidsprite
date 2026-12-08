// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    internal readonly struct DirectedSeg
    {
        public readonly long FromKey;
        public readonly long ToKey;
        public readonly Vector2f FromPt;
        public readonly Vector2f ToPt;

        public DirectedSeg(long fromKey, long toKey, Vector2f fromPt, Vector2f toPt)
        {
            FromKey = fromKey;
            ToKey = toKey;
            FromPt = fromPt;
            ToPt = toPt;
        }
    }

    internal static class MarchingSquaresExtractor
    {
        private const float EpsCross = 1e-4f;
        private const float EpsMinEdgePx = 1e-3f;

        public static List<DirectedSeg> ExtractSegments(ReadOnlySpan<byte> alpha, int w, int h, byte cutoff)
        {
            var segs = new List<DirectedSeg>(w * 4);
            for (int cy = -1; cy < h; cy++)
            {
                for (int cx = -1; cx < w; cx++)
                {
                    byte a00 = SamplePadded(alpha, w, h, cx, cy);
                    byte a10 = SamplePadded(alpha, w, h, cx + 1, cy);
                    byte a11 = SamplePadded(alpha, w, h, cx + 1, cy + 1);
                    byte a01 = SamplePadded(alpha, w, h, cx, cy + 1);

                    int m = (a00 >= cutoff ? 1 : 0)
                          | (a10 >= cutoff ? 2 : 0)
                          | (a11 >= cutoff ? 4 : 0)
                          | (a01 >= cutoff ? 8 : 0);

                    if (m == 0 || m == 15)
                    {
                        continue;
                    }

                    Vector2f pBottom() => new Vector2f(Math.Clamp(cx + 0.5f + EdgeT(a00, a10, cutoff), 0f, w), Math.Clamp(cy + 0.5f, 0f, h));
                    Vector2f pTop() => new Vector2f(Math.Clamp(cx + 0.5f + EdgeT(a01, a11, cutoff), 0f, w), Math.Clamp(cy + 1.5f, 0f, h));
                    Vector2f pLeft() => new Vector2f(Math.Clamp(cx + 0.5f, 0f, w), Math.Clamp(cy + 0.5f + EdgeT(a00, a01, cutoff), 0f, h));
                    Vector2f pRight() => new Vector2f(Math.Clamp(cx + 1.5f, 0f, w), Math.Clamp(cy + 0.5f + EdgeT(a10, a11, cutoff), 0f, h));

                    long kB = EdgeKey(true, cx, cy);
                    long kT = EdgeKey(true, cx, cy + 1);
                    long kL = EdgeKey(false, cx, cy);
                    long kR = EdgeKey(false, cx + 1, cy);

                    void Add(long fk, long tk, Vector2f fp, Vector2f tp)
                    {
                        segs.Add(new DirectedSeg(fk, tk, fp, tp));
                    }

                    switch (m)
                    {
                        case 1: Add(kB, kL, pBottom(), pLeft()); break;
                        case 2: Add(kR, kB, pRight(), pBottom()); break;
                        case 3: Add(kR, kL, pRight(), pLeft()); break;
                        case 4: Add(kT, kR, pTop(), pRight()); break;
                        case 5:
                            {
                                float aCenter = 0.25f * (a00 + a10 + a11 + a01);
                                if (aCenter >= cutoff)
                                {
                                    Add(kT, kL, pTop(), pLeft());
                                    Add(kB, kR, pBottom(), pRight());
                                }
                                else
                                {
                                    Add(kB, kL, pBottom(), pLeft());
                                    Add(kT, kR, pTop(), pRight());
                                }
                                break;
                            }
                        case 6: Add(kT, kB, pTop(), pBottom()); break;
                        case 7: Add(kT, kL, pTop(), pLeft()); break;
                        case 8: Add(kL, kT, pLeft(), pTop()); break;
                        case 9: Add(kB, kT, pBottom(), pTop()); break;
                        case 10:
                            {
                                float aCenter = 0.25f * (a00 + a10 + a11 + a01);
                                if (aCenter >= cutoff)
                                {
                                    Add(kL, kB, pLeft(), pBottom());
                                    Add(kR, kT, pRight(), pTop());
                                }
                                else
                                {
                                    Add(kR, kB, pRight(), pBottom());
                                    Add(kL, kT, pLeft(), pTop());
                                }
                                break;
                            }
                        case 11: Add(kR, kT, pRight(), pTop()); break;
                        case 12: Add(kL, kR, pLeft(), pRight()); break;
                        case 13: Add(kB, kR, pBottom(), pRight()); break;
                        case 14: Add(kL, kB, pLeft(), pBottom()); break;
                    }
                }
            }
            return segs;
        }

        public static List<List<Vector2f>> ChainClosedLoops(List<DirectedSeg> segs)
        {
            var nextMap = new Dictionary<long, DirectedSeg>(segs.Count);
            for (int i = 0; i < segs.Count; i++)
            {
                nextMap[segs[i].FromKey] = segs[i];
            }

            var visited = new HashSet<long>(segs.Count);
            var loops = new List<List<Vector2f>>();
            float minEdgeSq = EpsMinEdgePx * EpsMinEdgePx;

            for (int i = 0; i < segs.Count; i++)
            {
                long startKey = segs[i].FromKey;
                if (visited.Contains(startKey))
                {
                    continue;
                }

                var pts = new List<Vector2f>();
                long cur = startKey;
                bool closed = false;
                while (nextMap.TryGetValue(cur, out DirectedSeg seg))
                {
                    if (!visited.Add(cur))
                    {
                        closed = cur == startKey;
                        break;
                    }

                    if (pts.Count == 0 || DistSq(pts[pts.Count - 1], seg.FromPt) >= minEdgeSq)
                    {
                        pts.Add(seg.FromPt);
                    }
                    cur = seg.ToKey;
                    if (cur == startKey)
                    {
                        closed = true;
                        break;
                    }
                }

                if (closed && pts.Count >= 3 && DistSq(pts[pts.Count - 1], pts[0]) < minEdgeSq)
                {
                    pts.RemoveAt(pts.Count - 1);
                }

                if (closed && pts.Count >= 3)
                {
                    loops.Add(pts);
                }
            }

            return loops;
        }

        private static byte SamplePadded(ReadOnlySpan<byte> alpha, int w, int h, int x, int yBottomUp)
        {
            if (x < 0 || x >= w || yBottomUp < 0 || yBottomUp >= h)
            {
                return 0;
            }
            return alpha[yBottomUp * w + x];
        }

        private static long EdgeKey(bool horizontal, int gx, int gy)
        {
            long typeBit = horizontal ? 0L : 1L;
            return (typeBit << 42) | (((long)(gx + 4) & 0xFFFFFL) << 21) | ((long)(gy + 4) & 0xFFFFFL);
        }

        private static float EdgeT(byte a0, byte a1, byte cutoff)
        {
            float denom = a1 - a0;
            if (MathF.Abs(denom) < 1e-6f)
            {
                return 0.5f;
            }
            float t = (cutoff - a0) / denom;
            return Math.Clamp(t, EpsCross, 1f - EpsCross);
        }

        private static float DistSq(Vector2f a, Vector2f b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            return dx * dx + dy * dy;
        }
    }
}
