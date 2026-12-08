// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

using System;
using System.Collections.Generic;

namespace SolidSprite.Core
{
    public enum CardinalNormal
    {
        Left = 0,
        Right = 1,
        Bottom = 2,
        Top = 3
    }

    public readonly struct GridRect
    {
        public readonly int X0;
        public readonly int Y0;
        public readonly int X1;
        public readonly int Y1;

        public GridRect(int x0, int y0, int x1, int y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }
    }

    public readonly struct WallRun
    {
        public readonly int X0;
        public readonly int Y0;
        public readonly int X1;
        public readonly int Y1;
        public readonly CardinalNormal Normal;

        public WallRun(int x0, int y0, int x1, int y1, CardinalNormal normal)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            Normal = normal;
        }
    }

    public readonly struct BitmaskGrid
    {
        public readonly int Width;
        public readonly int Height;
        public readonly int WordsPerRow;
        public readonly ulong LastWordMask;
        public readonly ulong[] Words;

        public BitmaskGrid(int width, int height, int wordsPerRow, ulong lastWordMask, ulong[] words)
        {
            Width = width;
            Height = height;
            WordsPerRow = wordsPerRow;
            LastWordMask = lastWordMask;
            Words = words;
        }

        public bool IsOpaque(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                return false;
            }
            ulong word = Words[y * WordsPerRow + (x >> 6)];
            return (word & (1UL << (x & 63))) != 0UL;
        }

        public static BitmaskGrid PackBottomUp(ReadOnlySpan<byte> alpha, int width, int height, byte cutoff)
        {
            if (width < 0 || height < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Grid dimensions must be non-negative.");
            }
            if (width == 0 || height == 0)
            {
                return new BitmaskGrid(width, height, 0, 0UL, Array.Empty<ulong>());
            }
            long total = (long)width * height;
            if (total > int.MaxValue || alpha.Length < total)
            {
                throw new ArgumentException("Alpha span is smaller than width * height.", nameof(alpha));
            }

            int wordsPerRow = (width + 63) >> 6;
            ulong lastWordMask = (width & 63) == 0 ? ~0UL : (1UL << (width & 63)) - 1UL;
            ulong[] words = new ulong[height * wordsPerRow];

            for (int y = 0; y < height; y++)
            {
                int srcRow = y * width;
                int dstRow = y * wordsPerRow;
                for (int x = 0; x < width; x++)
                {
                    if (alpha[srcRow + x] >= cutoff)
                    {
                        words[dstRow + (x >> 6)] |= 1UL << (x & 63);
                    }
                }
                words[dstRow + (wordsPerRow - 1)] &= lastWordMask;
            }

            return new BitmaskGrid(width, height, wordsPerRow, lastWordMask, words);
        }
    }

    public static class BitOps
    {
        private static readonly int[] DeBruijn64 =
        {
            0, 1, 48, 2, 57, 49, 28, 3,
            61, 58, 50, 42, 38, 29, 17, 4,
            62, 55, 59, 36, 53, 51, 43, 22,
            45, 39, 33, 30, 24, 18, 12, 5,
            63, 47, 56, 27, 60, 41, 37, 16,
            54, 35, 52, 21, 44, 32, 23, 11,
            46, 26, 40, 15, 34, 20, 31, 10,
            25, 14, 19, 9, 13, 8, 7, 6
        };

        public static int TrailingZeroCount(ulong value)
        {
            if (value == 0UL)
            {
                return 64;
            }
            ulong isolated = value & (0UL - value);
            return DeBruijn64[(isolated * 0x03F79D71B4CB0A89UL) >> 58];
        }
    }

    public static class DualAxisGreedyMesher
    {
        public static IReadOnlyList<GridRect> Partition(in BitmaskGrid grid)
        {
            if (grid.Width == 0 || grid.Height == 0 || grid.Words.Length == 0)
            {
                return Array.Empty<GridRect>();
            }

            List<GridRect> horizontal = SweepHorizontal(grid.Width, grid.Height, grid.WordsPerRow, grid.Words);
            BitmaskGrid transposed = Transpose(in grid);
            List<GridRect> verticalTransposed = SweepHorizontal(transposed.Width, transposed.Height, transposed.WordsPerRow, transposed.Words);

            if (horizontal.Count <= verticalTransposed.Count)
            {
                return horizontal;
            }

            var vertical = new List<GridRect>(verticalTransposed.Count);
            for (int i = 0; i < verticalTransposed.Count; i++)
            {
                GridRect r = verticalTransposed[i];
                vertical.Add(new GridRect(r.Y0, r.X0, r.Y1, r.X1));
            }
            return vertical;
        }

        private static List<GridRect> SweepHorizontal(int width, int height, int wordsPerRow, ulong[] sourceWords)
        {
            ulong[] words = new ulong[sourceWords.Length];
            Buffer.BlockCopy(sourceWords, 0, words, 0, sourceWords.Length * sizeof(ulong));

            var rects = new List<GridRect>();
            for (int y = 0; y < height; y++)
            {
                int rowBase = y * wordsPerRow;
                int x = 0;
                while (x < width)
                {
                    int wordIdx = x >> 6;
                    ulong word = words[rowBase + wordIdx] >> (x & 63);
                    if (word == 0UL)
                    {
                        x = (wordIdx + 1) << 6;
                        continue;
                    }

                    int tz = BitOps.TrailingZeroCount(word);
                    int x0 = x + tz;
                    if (x0 >= width)
                    {
                        break;
                    }

                    int x1 = FindRunEnd(words, rowBase, wordsPerRow, width, x0);
                    int y1 = y + 1;
                    while (y1 < height && IsRowRangeSet(words, y1 * wordsPerRow, x0, x1))
                    {
                        y1++;
                    }

                    for (int ry = y; ry < y1; ry++)
                    {
                        ClearRowRange(words, ry * wordsPerRow, x0, x1);
                    }

                    rects.Add(new GridRect(x0, y, x1, y1));
                    x = x1;
                }
            }
            return rects;
        }

        private static int FindRunEnd(ulong[] words, int rowBase, int wordsPerRow, int width, int x0)
        {
            int x = x0;
            while (x < width)
            {
                int w = x >> 6;
                int bit = x & 63;
                ulong inv = ~(words[rowBase + w] >> bit);
                int ones = BitOps.TrailingZeroCount(inv);
                int limit = 64 - bit;
                if (ones < limit)
                {
                    return Math.Min(width, x + ones);
                }
                x = (w + 1) << 6;
                if (w + 1 >= wordsPerRow)
                {
                    break;
                }
            }
            return Math.Min(width, x);
        }

        private static bool IsRowRangeSet(ulong[] words, int rowBase, int x0, int x1)
        {
            int w0 = x0 >> 6;
            int w1 = (x1 - 1) >> 6;
            int b0 = x0 & 63;
            int b1 = ((x1 - 1) & 63) + 1;

            ulong startMask = ~((1UL << b0) - 1UL);
            ulong endMask = b1 == 64 ? ~0UL : (1UL << b1) - 1UL;

            if (w0 == w1)
            {
                ulong mask = startMask & endMask;
                return (words[rowBase + w0] & mask) == mask;
            }

            if ((words[rowBase + w0] & startMask) != startMask)
            {
                return false;
            }
            for (int w = w0 + 1; w < w1; w++)
            {
                if (words[rowBase + w] != ~0UL)
                {
                    return false;
                }
            }
            return (words[rowBase + w1] & endMask) == endMask;
        }

        private static void ClearRowRange(ulong[] words, int rowBase, int x0, int x1)
        {
            int w0 = x0 >> 6;
            int w1 = (x1 - 1) >> 6;
            int b0 = x0 & 63;
            int b1 = ((x1 - 1) & 63) + 1;

            ulong startMask = ~((1UL << b0) - 1UL);
            ulong endMask = b1 == 64 ? ~0UL : (1UL << b1) - 1UL;

            if (w0 == w1)
            {
                words[rowBase + w0] &= ~(startMask & endMask);
                return;
            }

            words[rowBase + w0] &= ~startMask;
            for (int w = w0 + 1; w < w1; w++)
            {
                words[rowBase + w] = 0UL;
            }
            words[rowBase + w1] &= ~endMask;
        }

        private static BitmaskGrid Transpose(in BitmaskGrid grid)
        {
            int tw = grid.Height;
            int th = grid.Width;
            int tWordsPerRow = (tw + 63) >> 6;
            ulong tLastMask = (tw & 63) == 0 ? ~0UL : (1UL << (tw & 63)) - 1UL;
            ulong[] tWords = new ulong[th * tWordsPerRow];

            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    if (grid.IsOpaque(x, y))
                    {
                        tWords[x * tWordsPerRow + (y >> 6)] |= 1UL << (y & 63);
                    }
                }
            }

            return new BitmaskGrid(tw, th, tWordsPerRow, tLastMask, tWords);
        }
    }

    public static class WallExtractor
    {
        public static IReadOnlyList<WallRun> ExtractMergedWalls(in BitmaskGrid grid)
        {
            if (grid.Width == 0 || grid.Height == 0)
            {
                return Array.Empty<WallRun>();
            }

            var walls = new List<WallRun>();
            int w = grid.Width;
            int h = grid.Height;

            for (int y = 0; y < h; y++)
            {
                ExtractHorizontalRun(in grid, y, -1, y, CardinalNormal.Bottom, walls);
                ExtractHorizontalRun(in grid, y, 1, y + 1, CardinalNormal.Top, walls);
            }

            for (int x = 0; x < w; x++)
            {
                ExtractVerticalRun(in grid, x, -1, x, CardinalNormal.Left, walls);
                ExtractVerticalRun(in grid, x, 1, x + 1, CardinalNormal.Right, walls);
            }

            return walls;
        }

        private static void ExtractHorizontalRun(
            in BitmaskGrid grid,
            int y,
            int dy,
            int edgeY,
            CardinalNormal normal,
            List<WallRun> walls)
        {
            int x = 0;
            while (x < grid.Width)
            {
                if (!grid.IsOpaque(x, y) || grid.IsOpaque(x, y + dy))
                {
                    x++;
                    continue;
                }
                int x0 = x;
                x++;
                while (x < grid.Width && grid.IsOpaque(x, y) && !grid.IsOpaque(x, y + dy))
                {
                    x++;
                }
                walls.Add(new WallRun(x0, edgeY, x, edgeY, normal));
            }
        }

        private static void ExtractVerticalRun(
            in BitmaskGrid grid,
            int x,
            int dx,
            int edgeX,
            CardinalNormal normal,
            List<WallRun> walls)
        {
            int y = 0;
            while (y < grid.Height)
            {
                if (!grid.IsOpaque(x, y) || grid.IsOpaque(x + dx, y))
                {
                    y++;
                    continue;
                }
                int y0 = y;
                y++;
                while (y < grid.Height && grid.IsOpaque(x, y) && !grid.IsOpaque(x + dx, y))
                {
                    y++;
                }
                walls.Add(new WallRun(edgeX, y0, edgeX, y, normal));
            }
        }
    }
}
