// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    public static class AlphaBleedDilation
    {
        public static void DilateEdgeColors(
            Span<Rgba32> pixels,
            int width,
            int height,
            int bleedRadiusPx,
            byte alphaMinByte)
        {
            if (width < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Width must be non-negative.");
            }
            if (height < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Height must be non-negative.");
            }
            if (bleedRadiusPx < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bleedRadiusPx), "Bleed radius must be non-negative.");
            }

            long total = (long)width * height;
            if (total == 0 || bleedRadiusPx == 0)
            {
                return;
            }
            if (total > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "width * height exceeds int.MaxValue.");
            }
            int count = (int)total;
            if (pixels.Length < count)
            {
                throw new ArgumentException("Pixel span is smaller than width * height.", nameof(pixels));
            }

            bool[] known = new bool[count];
            bool anyOpaque = false;
            for (int i = 0; i < count; i++)
            {
                if (pixels[i].A >= alphaMinByte)
                {
                    known[i] = true;
                    anyOpaque = true;
                }
            }

            if (!anyOpaque)
            {
                return;
            }

            Rgba32[] scratch = new Rgba32[count];
            bool[] nextKnown = new bool[count];

            for (int pass = 0; pass < bleedRadiusPx; pass++)
            {
                pixels.Slice(0, count).CopyTo(scratch);
                Array.Copy(known, nextKnown, count);
                bool anyUpdated = false;

                for (int y = 0; y < height; y++)
                {
                    int rowOffset = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        int idx = rowOffset + x;
                        if (known[idx])
                        {
                            continue;
                        }

                        int sumR = 0;
                        int sumG = 0;
                        int sumB = 0;
                        int nCount = 0;

                        int y0 = y > 0 ? y - 1 : 0;
                        int y1 = y + 1 < height ? y + 1 : height - 1;
                        int x0 = x > 0 ? x - 1 : 0;
                        int x1 = x + 1 < width ? x + 1 : width - 1;

                        for (int ny = y0; ny <= y1; ny++)
                        {
                            int nRow = ny * width;
                            for (int nx = x0; nx <= x1; nx++)
                            {
                                if (nx == x && ny == y)
                                {
                                    continue;
                                }

                                int nIdx = nRow + nx;
                                if (!known[nIdx])
                                {
                                    continue;
                                }

                                Rgba32 np = pixels[nIdx];
                                sumR += np.R;
                                sumG += np.G;
                                sumB += np.B;
                                nCount++;
                            }
                        }

                        if (nCount > 0)
                        {
                            scratch[idx] = new Rgba32(
                                (byte)(sumR / nCount),
                                (byte)(sumG / nCount),
                                (byte)(sumB / nCount),
                                pixels[idx].A);
                            nextKnown[idx] = true;
                            anyUpdated = true;
                        }
                    }
                }

                scratch.CopyTo(pixels);
                Array.Copy(nextKnown, known, count);

                if (!anyUpdated)
                {
                    break;
                }
            }
        }
    }
}
