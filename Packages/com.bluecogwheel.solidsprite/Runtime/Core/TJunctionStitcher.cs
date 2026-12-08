// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public readonly struct StitchedCapMesh
    {
        public readonly Vector2f[] Vertices2D;
        public readonly int[] Triangles;

        public StitchedCapMesh(Vector2f[] vertices2D, int[] triangles)
        {
            Vertices2D = vertices2D;
            Triangles = triangles;
        }
    }

    public static class TJunctionStitcher
    {
        public static StitchedCapMesh StitchCaps(IReadOnlyList<GridRect> caps, IReadOnlyList<WallRun> walls)
        {
            return StitchAndTriangulate(caps, walls);
        }

        public static StitchedCapMesh StitchAndTriangulate(IReadOnlyList<GridRect> caps, IReadOnlyList<WallRun> walls)
        {
            if (caps == null || caps.Count == 0)
            {
                return new StitchedCapMesh(Array.Empty<Vector2f>(), Array.Empty<int>());
            }

            CollectGridlines(caps, walls, out var xsByY, out var ysByX);

            var vertices = new List<Vector2f>(caps.Count * 5);
            var triangles = new List<int>(caps.Count * 12);
            var perimeter = new List<int>(16);
            var sharedVertices = new Dictionary<(int, int), int>();

            for (int i = 0; i < caps.Count; i++)
            {
                GridRect r = caps[i];
                perimeter.Clear();

                // Bottom: (x0, y0) -> (x1, y0)
                AddEdgeVertices(r.X0, r.X1, r.Y0, true, true, xsByY, sharedVertices, vertices, perimeter);
                // Right: (x1, y0) -> (x1, y1)
                AddEdgeVertices(r.Y0, r.Y1, r.X1, false, true, ysByX, sharedVertices, vertices, perimeter);
                // Top: (x1, y1) -> (x0, y1)
                AddEdgeVertices(r.X0, r.X1, r.Y1, true, false, xsByY, sharedVertices, vertices, perimeter);
                // Left: (x0, y1) -> (x0, y0)
                AddEdgeVertices(r.Y0, r.Y1, r.X0, false, false, ysByX, sharedVertices, vertices, perimeter);

                int k = perimeter.Count;
                if (k == 4)
                {
                    triangles.Add(perimeter[0]);
                    triangles.Add(perimeter[1]);
                    triangles.Add(perimeter[2]);
                    triangles.Add(perimeter[0]);
                    triangles.Add(perimeter[2]);
                    triangles.Add(perimeter[3]);
                }
                else
                {
                    int centerIdx = vertices.Count;
                    vertices.Add(new Vector2f(0.5f * (r.X0 + r.X1), 0.5f * (r.Y0 + r.Y1)));

                    for (int p = 0; p < k; p++)
                    {
                        int vA = perimeter[p];
                        int vB = perimeter[(p + 1) % k];
                        triangles.Add(centerIdx);
                        triangles.Add(vA);
                        triangles.Add(vB);
                    }
                }
            }

            return new StitchedCapMesh(vertices.ToArray(), triangles.ToArray());
        }

        public static IReadOnlyList<WallRun> SplitWallsAtCapVertices(IReadOnlyList<WallRun> walls, IReadOnlyList<GridRect> caps)
        {
            if (walls == null || walls.Count == 0)
            {
                return Array.Empty<WallRun>();
            }

            CollectGridlines(caps, walls, out var xsByY, out var ysByX);
            var result = new List<WallRun>(walls.Count);

            for (int i = 0; i < walls.Count; i++)
            {
                WallRun w = walls[i];
                if (w.Normal == CardinalNormal.Bottom || w.Normal == CardinalNormal.Top)
                {
                    int y = w.Y0;
                    if (!xsByY.TryGetValue(y, out var xs))
                    {
                        result.Add(w);
                        continue;
                    }
                    int prev = w.X0;
                    for (int k = 0; k < xs.Count; k++)
                    {
                        int x = xs[k];
                        if (x > prev && x < w.X1)
                        {
                            result.Add(new WallRun(prev, y, x, y, w.Normal));
                            prev = x;
                        }
                    }
                    result.Add(new WallRun(prev, y, w.X1, y, w.Normal));
                }
                else
                {
                    int x = w.X0;
                    if (!ysByX.TryGetValue(x, out var ys))
                    {
                        result.Add(w);
                        continue;
                    }
                    int prev = w.Y0;
                    for (int k = 0; k < ys.Count; k++)
                    {
                        int y = ys[k];
                        if (y > prev && y < w.Y1)
                        {
                            result.Add(new WallRun(x, prev, x, y, w.Normal));
                            prev = y;
                        }
                    }
                    result.Add(new WallRun(x, prev, x, w.Y1, w.Normal));
                }
            }

            return result;
        }

        private static void CollectGridlines(
            IReadOnlyList<GridRect>? caps,
            IReadOnlyList<WallRun>? walls,
            out Dictionary<int, List<int>> xsByY,
            out Dictionary<int, List<int>> ysByX)
        {
            var xSets = new Dictionary<int, SortedSet<int>>();
            var ySets = new Dictionary<int, SortedSet<int>>();

            if (caps != null)
            {
                for (int i = 0; i < caps.Count; i++)
                {
                    GridRect r = caps[i];
                    AddGridPoint(xSets, ySets, r.X0, r.Y0);
                    AddGridPoint(xSets, ySets, r.X1, r.Y0);
                    AddGridPoint(xSets, ySets, r.X1, r.Y1);
                    AddGridPoint(xSets, ySets, r.X0, r.Y1);
                }
            }

            if (walls != null)
            {
                for (int i = 0; i < walls.Count; i++)
                {
                    WallRun w = walls[i];
                    AddGridPoint(xSets, ySets, w.X0, w.Y0);
                    AddGridPoint(xSets, ySets, w.X1, w.Y1);
                }
            }

            xsByY = new Dictionary<int, List<int>>(xSets.Count);
            foreach (var kv in xSets)
            {
                xsByY[kv.Key] = new List<int>(kv.Value);
            }

            ysByX = new Dictionary<int, List<int>>(ySets.Count);
            foreach (var kv in ySets)
            {
                ysByX[kv.Key] = new List<int>(kv.Value);
            }
        }

        private static void AddGridPoint(Dictionary<int, SortedSet<int>> xSets, Dictionary<int, SortedSet<int>> ySets, int x, int y)
        {
            if (!xSets.TryGetValue(y, out var xs))
            {
                xs = new SortedSet<int>();
                xSets[y] = xs;
            }
            xs.Add(x);

            if (!ySets.TryGetValue(x, out var ys))
            {
                ys = new SortedSet<int>();
                ySets[x] = ys;
            }
            ys.Add(y);
        }

        private static void AddEdgeVertices(
            int minCoord,
            int maxCoord,
            int fixedCoord,
            bool isHorizontal,
            bool ascending,
            Dictionary<int, List<int>> coordMap,
            Dictionary<(int, int), int> sharedVertices,
            List<Vector2f> vertices,
            List<int> perimeter)
        {
            int start = ascending ? minCoord : maxCoord;
            AddPerimeterVertex(isHorizontal ? start : fixedCoord, isHorizontal ? fixedCoord : start, sharedVertices, vertices, perimeter);

            if (coordMap.TryGetValue(fixedCoord, out var list))
            {
                if (ascending)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        int c = list[i];
                        if (c > minCoord && c < maxCoord)
                        {
                            AddPerimeterVertex(isHorizontal ? c : fixedCoord, isHorizontal ? fixedCoord : c, sharedVertices, vertices, perimeter);
                        }
                    }
                }
                else
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        int c = list[i];
                        if (c > minCoord && c < maxCoord)
                        {
                            AddPerimeterVertex(isHorizontal ? c : fixedCoord, isHorizontal ? fixedCoord : c, sharedVertices, vertices, perimeter);
                        }
                    }
                }
            }
        }

        private static void AddPerimeterVertex(
            int x,
            int y,
            Dictionary<(int, int), int> sharedVertices,
            List<Vector2f> vertices,
            List<int> perimeter)
        {
            var key = (x, y);
            if (!sharedVertices.TryGetValue(key, out int idx))
            {
                idx = vertices.Count;
                vertices.Add(new Vector2f(x, y));
                sharedVertices[key] = idx;
            }
            perimeter.Add(idx);
        }
    }
}
