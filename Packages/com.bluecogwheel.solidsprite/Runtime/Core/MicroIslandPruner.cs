// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    internal static class MicroIslandPruner
    {
        public static byte[] DespeckleMask(in PixelMask mask, byte alphaCutoff)
        {
            int w = mask.Width;
            int h = mask.Height;
            byte[] src = mask.Alpha;
            if (w <= 0 || h <= 0 || src == null || src.Length < w * h)
            {
                return Array.Empty<byte>();
            }

            var dst = new byte[w * h];
            Array.Copy(src, dst, w * h);
            byte cutoff = alphaCutoff < 1 ? (byte)1 : alphaCutoff;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (src[idx] < cutoff)
                    {
                        continue;
                    }

                    int ortho = 0;
                    if (x > 0 && src[idx - 1] >= cutoff) ortho++;
                    if (x + 1 < w && src[idx + 1] >= cutoff) ortho++;
                    if (y > 0 && src[(y - 1) * w + x] >= cutoff) ortho++;
                    if (y + 1 < h && src[(y + 1) * w + x] >= cutoff) ortho++;

                    int diag = 0;
                    if (x > 0 && y > 0 && src[(y - 1) * w + (x - 1)] >= cutoff) diag++;
                    if (x + 1 < w && y > 0 && src[(y - 1) * w + (x + 1)] >= cutoff) diag++;
                    if (x > 0 && y + 1 < h && src[(y + 1) * w + (x - 1)] >= cutoff) diag++;
                    if (x + 1 < w && y + 1 < h && src[(y + 1) * w + (x + 1)] >= cutoff) diag++;

                    if (ortho == 0 && diag == 0)
                    {
                        dst[idx] = 0;
                    }
                }
            }

            return dst;
        }

        public static byte[] DehaloBorderRgb(byte[] rgbaBytes, int width, int height, byte alphaCutoff)
        {
            if (width <= 0 || height <= 0 || rgbaBytes == null || rgbaBytes.Length < width * height * 4)
            {
                return rgbaBytes ?? Array.Empty<byte>();
            }

            var dst = new byte[rgbaBytes.Length];
            Array.Copy(rgbaBytes, dst, rgbaBytes.Length);
            byte cutoff = alphaCutoff < 1 ? (byte)1 : alphaCutoff;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int p = (y * width + x) * 4;
                    if (rgbaBytes[p + 3] < cutoff)
                    {
                        continue;
                    }

                    bool hasTransparentNeighbor =
                        x == 0 || x == width - 1 || y == 0 || y == height - 1 ||
                        rgbaBytes[(y * width + (x - 1)) * 4 + 3] < cutoff ||
                        rgbaBytes[(y * width + (x + 1)) * 4 + 3] < cutoff ||
                        rgbaBytes[((y - 1) * width + x) * 4 + 3] < cutoff ||
                        rgbaBytes[((y + 1) * width + x) * 4 + 3] < cutoff;
                    if (!hasTransparentNeighbor)
                    {
                        continue;
                    }

                    float rf = rgbaBytes[p + 0] / 255f;
                    float gf = rgbaBytes[p + 1] / 255f;
                    float bf = rgbaBytes[p + 2] / 255f;
                    float maxC = MathF.Max(rf, MathF.Max(gf, bf));
                    float minC = MathF.Min(rf, MathF.Min(gf, bf));
                    float sat = maxC > 1e-6f ? (maxC - minC) / maxC : 0f;
                    if (sat > 0.10f || maxC < 0.15f || maxC > 0.85f)
                    {
                        continue;
                    }

                    int sumR = 0, sumG = 0, sumB = 0, count = 0;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = dir == 0 ? x - 1 : dir == 1 ? x + 1 : x;
                        int ny = dir == 2 ? y - 1 : dir == 3 ? y + 1 : y;
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                        {
                            continue;
                        }
                        int np = (ny * width + nx) * 4;
                        if (rgbaBytes[np + 3] >= cutoff)
                        {
                            sumR += rgbaBytes[np + 0];
                            sumG += rgbaBytes[np + 1];
                            sumB += rgbaBytes[np + 2];
                            count++;
                        }
                    }

                    if (count > 0)
                    {
                        dst[p + 0] = (byte)Math.Clamp((int)MathF.Round(sumR / (float)count), 0, 255);
                        dst[p + 1] = (byte)Math.Clamp((int)MathF.Round(sumG / (float)count), 0, 255);
                        dst[p + 2] = (byte)Math.Clamp((int)MathF.Round(sumB / (float)count), 0, 255);
                    }
                }
            }

            return dst;
        }

        public static byte[] PruneMicroIslands(in PixelMask mask, byte alphaCutoff, int minPixels, float minRatioOfLargest)
        {
            int w = mask.Width;
            int h = mask.Height;
            int n = w * h;
            if (w <= 0 || h <= 0 || mask.Alpha == null || mask.Alpha.Length < n)
            {
                return Array.Empty<byte>();
            }

            var result = new byte[n];
            Array.Copy(mask.Alpha, result, n);

            var labels = new int[n];
            var parent = new int[n + 1];
            int nextLabel = 1;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int a, int b)
            {
                int ra = Find(a);
                int rb = Find(b);
                if (ra != rb)
                {
                    if (ra < rb) parent[rb] = ra;
                    else parent[ra] = rb;
                }
            }

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    if (result[idx] < alphaCutoff)
                    {
                        continue;
                    }

                    int minRoot = int.MaxValue;
                    if (x > 0 && labels[idx - 1] > 0)
                    {
                        int r = Find(labels[idx - 1]);
                        if (r < minRoot) minRoot = r;
                    }
                    if (y > 0)
                    {
                        int up = (y - 1) * w + x;
                        if (x > 0 && labels[up - 1] > 0)
                        {
                            int r = Find(labels[up - 1]);
                            if (r < minRoot) minRoot = r;
                        }
                        if (labels[up] > 0)
                        {
                            int r = Find(labels[up]);
                            if (r < minRoot) minRoot = r;
                        }
                        if (x + 1 < w && labels[up + 1] > 0)
                        {
                            int r = Find(labels[up + 1]);
                            if (r < minRoot) minRoot = r;
                        }
                    }

                    if (minRoot == int.MaxValue)
                    {
                        int lbl = nextLabel++;
                        parent[lbl] = lbl;
                        labels[idx] = lbl;
                    }
                    else
                    {
                        labels[idx] = minRoot;
                        if (x > 0 && labels[idx - 1] > 0) Union(minRoot, labels[idx - 1]);
                        if (y > 0)
                        {
                            int up = (y - 1) * w + x;
                            if (x > 0 && labels[up - 1] > 0) Union(minRoot, labels[up - 1]);
                            if (labels[up] > 0) Union(minRoot, labels[up]);
                            if (x + 1 < w && labels[up + 1] > 0) Union(minRoot, labels[up + 1]);
                        }
                    }
                }
            }

            if (nextLabel == 1)
            {
                return result;
            }

            var area = new int[nextLabel];
            int maxArea = 0;
            for (int i = 0; i < n; i++)
            {
                if (labels[i] > 0)
                {
                    int root = Find(labels[i]);
                    labels[i] = root;
                    int a = ++area[root];
                    if (a > maxArea) maxArea = a;
                }
            }

            int ratioThreshold = (int)Math.Ceiling(maxArea * Math.Max(0f, minRatioOfLargest));
            for (int i = 0; i < n; i++)
            {
                int root = labels[i];
                if (root > 0)
                {
                    int compArea = area[root];
                    if (compArea < maxArea && compArea < minPixels && compArea < ratioThreshold)
                    {
                        result[i] = 0;
                    }
                }
            }

            return result;
        }
    }
}
