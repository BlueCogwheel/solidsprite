// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public static class EarcutCaps
    {
        public static StitchedCapMesh Triangulate(in BitmaskGrid grid)
        {
            return Triangulate(in grid, Array.Empty<WallRun>());
        }

        public static StitchedCapMesh Triangulate(in BitmaskGrid grid, IReadOnlyList<WallRun> walls)
        {
            if (grid.Width == 0 || grid.Height == 0)
            {
                return new StitchedCapMesh(Array.Empty<Vector2f>(), Array.Empty<int>());
            }

            List<GridLoop> loops = ExtractLoops(in grid, walls);
            if (loops.Count == 0)
            {
                return new StitchedCapMesh(Array.Empty<Vector2f>(), Array.Empty<int>());
            }

            var outers = new List<GridLoop>();
            var holes = new List<GridLoop>();
            for (int i = 0; i < loops.Count; i++)
            {
                if (loops[i].SignedArea2 > 0)
                {
                    outers.Add(loops[i]);
                }
                else if (loops[i].SignedArea2 < 0)
                {
                    holes.Add(loops[i]);
                }
            }

            var vertices = new List<Vector2f>();
            var triangles = new List<int>();
            var shared = new Dictionary<(int, int), int>();

            // Assign each hole to its smallest-area enclosing outer polygon to prevent double-bridging on nested islands.
            var holesByOuter = new List<(int minX, GridLoop hole)>[outers.Count];
            for (int oi = 0; oi < outers.Count; oi++)
            {
                holesByOuter[oi] = new List<(int minX, GridLoop hole)>();
            }

            for (int hi = 0; hi < holes.Count; hi++)
            {
                GridLoop h = holes[hi];
                int bestOuter = -1;
                long bestArea = long.MaxValue;
                for (int oi = 0; oi < outers.Count; oi++)
                {
                    if (outers[oi].SignedArea2 < bestArea && EarcutTriangulator.PointInPolygon(h.Points[0], outers[oi].Points))
                    {
                        bestArea = outers[oi].SignedArea2;
                        bestOuter = oi;
                    }
                }
                if (bestOuter >= 0)
                {
                    int minX = int.MaxValue;
                    for (int k = 0; k < h.Points.Count; k++)
                    {
                        if (h.Points[k].X < minX) minX = h.Points[k].X;
                    }
                    holesByOuter[bestOuter].Add((minX, h));
                }
            }

            for (int oi = 0; oi < outers.Count; oi++)
            {
                GridLoop outer = outers[oi];
                var poly = new List<GridInt2>(outer.Points);
                var myHoles = holesByOuter[oi];
                myHoles.Sort((a, b) => a.minX.CompareTo(b.minX));
                for (int hi = 0; hi < myHoles.Count; hi++)
                {
                    EarcutTriangulator.BridgeHole(poly, myHoles[hi].hole.Points);
                }

                EarcutTriangulator.EarClipPolygon(poly, grid.Width, grid.Height, shared, vertices, triangles);
            }

            return new StitchedCapMesh(vertices.ToArray(), triangles.ToArray());
        }

        private static List<GridLoop> ExtractLoops(in BitmaskGrid grid, IReadOnlyList<WallRun> walls)
        {
            var outgoing = new Dictionary<(int x, int y), List<(int x, int y)>>();
            int w = grid.Width;
            int h = grid.Height;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!grid.IsOpaque(x, y))
                    {
                        continue;
                    }
                    if (!grid.IsOpaque(x, y - 1)) AddEdge(outgoing, x, y, x + 1, y);
                    if (!grid.IsOpaque(x + 1, y)) AddEdge(outgoing, x + 1, y, x + 1, y + 1);
                    if (!grid.IsOpaque(x, y + 1)) AddEdge(outgoing, x + 1, y + 1, x, y + 1);
                    if (!grid.IsOpaque(x - 1, y)) AddEdge(outgoing, x, y + 1, x, y);
                }
            }

            BuildWallEndpointMaps(walls, out var xsByY, out var ysByX);

            var loops = new List<GridLoop>();
            while (outgoing.Count > 0)
            {
                var en = outgoing.GetEnumerator();
                en.MoveNext();
                var start = en.Current.Key;
                var firstNext = en.Current.Value[0];
                RemoveEdge(outgoing, start, firstNext);

                var rawPts = new List<GridInt2> { new GridInt2(start.x, start.y) };
                var prev = start;
                var curr = firstNext;

                while (curr != start)
                {
                    rawPts.Add(new GridInt2(curr.x, curr.y));
                    var candidates = outgoing[curr];
                    var next = PickLeftmostTurn(prev, curr, candidates);
                    RemoveEdge(outgoing, curr, next);
                    prev = curr;
                    curr = next;
                }

                List<GridInt2> simplified = SimplifyCollinear(rawPts);
                List<GridInt2> stitched = (walls != null && walls.Count > 0)
                    ? SplitAtWallEndpoints(simplified, xsByY, ysByX)
                    : rawPts;

                long area2 = ComputeSignedArea2(stitched);
                loops.Add(new GridLoop(stitched, area2));
            }

            return loops;
        }

        private static List<GridInt2> SimplifyCollinear(List<GridInt2> pts)
        {
            int n = pts.Count;
            if (n <= 3)
            {
                return pts;
            }
            var result = new List<GridInt2>(n);
            for (int i = 0; i < n; i++)
            {
                GridInt2 prev = pts[(i - 1 + n) % n];
                GridInt2 curr = pts[i];
                GridInt2 next = pts[(i + 1) % n];
                if (EarcutTriangulator.Cross(prev, curr, next) != 0)
                {
                    result.Add(curr);
                }
            }
            return result.Count >= 3 ? result : pts;
        }

        private static void BuildWallEndpointMaps(
            IReadOnlyList<WallRun> walls,
            out Dictionary<int, List<int>> xsByY,
            out Dictionary<int, List<int>> ysByX)
        {
            var xSets = new Dictionary<int, SortedSet<int>>();
            var ySets = new Dictionary<int, SortedSet<int>>();
            if (walls != null)
            {
                for (int i = 0; i < walls.Count; i++)
                {
                    WallRun w = walls[i];
                    AddCoord(xSets, ySets, w.X0, w.Y0);
                    AddCoord(xSets, ySets, w.X1, w.Y1);
                }
            }

            xsByY = new Dictionary<int, List<int>>(xSets.Count);
            foreach (var kv in xSets) xsByY[kv.Key] = new List<int>(kv.Value);
            ysByX = new Dictionary<int, List<int>>(ySets.Count);
            foreach (var kv in ySets) ysByX[kv.Key] = new List<int>(kv.Value);
        }

        private static void AddCoord(Dictionary<int, SortedSet<int>> xSets, Dictionary<int, SortedSet<int>> ySets, int x, int y)
        {
            if (!xSets.TryGetValue(y, out var xs)) { xs = new SortedSet<int>(); xSets[y] = xs; }
            xs.Add(x);
            if (!ySets.TryGetValue(x, out var ys)) { ys = new SortedSet<int>(); ySets[x] = ys; }
            ys.Add(y);
        }

        private static List<GridInt2> SplitAtWallEndpoints(
            List<GridInt2> pts,
            Dictionary<int, List<int>> xsByY,
            Dictionary<int, List<int>> ysByX)
        {
            var result = new List<GridInt2>(pts.Count);
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                GridInt2 a = pts[i];
                GridInt2 b = pts[(i + 1) % n];
                result.Add(a);

                if (a.Y == b.Y && xsByY.TryGetValue(a.Y, out var xs))
                {
                    if (a.X < b.X)
                    {
                        for (int k = 0; k < xs.Count; k++)
                        {
                            int x = xs[k];
                            if (x > a.X && x < b.X) result.Add(new GridInt2(x, a.Y));
                        }
                    }
                    else
                    {
                        for (int k = xs.Count - 1; k >= 0; k--)
                        {
                            int x = xs[k];
                            if (x > b.X && x < a.X) result.Add(new GridInt2(x, a.Y));
                        }
                    }
                }
                else if (a.X == b.X && ysByX.TryGetValue(a.X, out var ys))
                {
                    if (a.Y < b.Y)
                    {
                        for (int k = 0; k < ys.Count; k++)
                        {
                            int y = ys[k];
                            if (y > a.Y && y < b.Y) result.Add(new GridInt2(a.X, y));
                        }
                    }
                    else
                    {
                        for (int k = ys.Count - 1; k >= 0; k--)
                        {
                            int y = ys[k];
                            if (y > b.Y && y < a.Y) result.Add(new GridInt2(a.X, y));
                        }
                    }
                }
            }
            return result;
        }

        private static void AddEdge(Dictionary<(int, int), List<(int, int)>> map, int x0, int y0, int x1, int y1)
        {
            var key = (x0, y0);
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<(int, int)>(2);
                map[key] = list;
            }
            list.Add((x1, y1));
        }

        private static void RemoveEdge(Dictionary<(int, int), List<(int, int)>> map, (int, int) from, (int, int) to)
        {
            var list = map[from];
            list.Remove(to);
            if (list.Count == 0) map.Remove(from);
        }

        private static (int, int) PickLeftmostTurn((int x, int y) prev, (int x, int y) curr, List<(int x, int y)> candidates)
        {
            if (candidates.Count == 1) return candidates[0];
            int dx = curr.x - prev.x;
            int dy = curr.y - prev.y;
            var left = (curr.x - dy, curr.y + dx);
            for (int i = 0; i < candidates.Count; i++) if (candidates[i] == left) return left;
            var straight = (curr.x + dx, curr.y + dy);
            for (int i = 0; i < candidates.Count; i++) if (candidates[i] == straight) return straight;
            return candidates[0];
        }

        private static long ComputeSignedArea2(List<GridInt2> pts)
        {
            long area = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                GridInt2 a = pts[i];
                GridInt2 b = pts[(i + 1) % pts.Count];
                area += (long)a.X * b.Y - (long)b.X * a.Y;
            }
            return area;
        }
    }
}
