// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    internal static class ReliefNormalAoPass
    {
        public static Vector3f ComputeSobelNormal(
            float[] heightField,
            int width,
            int height,
            int x,
            int y,
            float strength,
            float zSign)
        {
            float signZ = zSign >= 0f ? 1f : -1f;
            if (width <= 0 || height <= 0 || heightField == null || heightField.Length < width * height || MathF.Abs(strength) <= 1e-6f)
            {
                return new Vector3f(0f, 0f, signZ);
            }

            int xm = Math.Clamp(x - 1, 0, width - 1);
            int xc = Math.Clamp(x, 0, width - 1);
            int xp = Math.Clamp(x + 1, 0, width - 1);
            int ym = Math.Clamp(y - 1, 0, height - 1);
            int yc = Math.Clamp(y, 0, height - 1);
            int yp = Math.Clamp(y + 1, 0, height - 1);

            float tl = heightField[ym * width + xm];
            float tc = heightField[ym * width + xc];
            float tr = heightField[ym * width + xp];
            float ml = heightField[yc * width + xm];
            float mr = heightField[yc * width + xp];
            float bl = heightField[yp * width + xm];
            float bc = heightField[yp * width + xc];
            float br = heightField[yp * width + xp];

            float dx = (tr + 2f * mr + br) - (tl + 2f * ml + bl);
            float dy = (bl + 2f * bc + br) - (tl + 2f * tc + tr);

            float nx = -(dx / 8f) * strength;
            float ny = -(dy / 8f) * strength;
            float nz = signZ;

            float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-6f || float.IsNaN(len))
            {
                return new Vector3f(0f, 0f, signZ);
            }

            return new Vector3f(nx / len, ny / len, nz / len);
        }

        public static Vector3f ComputeScharrNormal(
            float[] heightField,
            int width,
            int height,
            int x,
            int y,
            float strength,
            float zSign)
        {
            float signZ = zSign >= 0f ? 1f : -1f;
            if (width <= 0 || height <= 0 || heightField == null || heightField.Length < width * height || MathF.Abs(strength) <= 1e-6f)
            {
                return new Vector3f(0f, 0f, signZ);
            }

            int xm = Math.Clamp(x - 1, 0, width - 1);
            int xc = Math.Clamp(x, 0, width - 1);
            int xp = Math.Clamp(x + 1, 0, width - 1);
            int ym = Math.Clamp(y - 1, 0, height - 1);
            int yc = Math.Clamp(y, 0, height - 1);
            int yp = Math.Clamp(y + 1, 0, height - 1);

            float tl = heightField[ym * width + xm];
            float tc = heightField[ym * width + xc];
            float tr = heightField[ym * width + xp];
            float ml = heightField[yc * width + xm];
            float mr = heightField[yc * width + xp];
            float bl = heightField[yp * width + xm];
            float bc = heightField[yp * width + xc];
            float br = heightField[yp * width + xp];

            float dx = (3f * tr + 10f * mr + 3f * br) - (3f * tl + 10f * ml + 3f * bl);
            float dy = (3f * bl + 10f * bc + 3f * br) - (3f * tl + 10f * tc + 3f * tr);

            float nx = -(dx / 32f) * strength;
            float ny = -(dy / 32f) * strength;
            float nz = signZ;

            float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-6f || float.IsNaN(len))
            {
                return new Vector3f(0f, 0f, signZ);
            }

            return new Vector3f(nx / len, ny / len, nz / len);
        }

        public static float ComputeCreviceAo(float distancePx, float radiusPx, float normalizedY)
        {
            float r = MathF.Max(1.0f, radiusPx);
            float edgeT = Math.Clamp(distancePx / r, 0f, 1f);
            float edgeAo = 0.55f + (1.0f - 0.55f) * edgeT;

            float baseT = Math.Clamp(normalizedY / 0.15f, 0f, 1f);
            float baseAo = 0.72f + (1.0f - 0.72f) * baseT;

            return edgeAo * baseAo;
        }

        public static float[] SmoothHeightField3x3(float[] heightField, int width, int height)
        {
            if (width <= 0 || height <= 0 || heightField == null || heightField.Length < width * height)
            {
                return heightField ?? Array.Empty<float>();
            }

            var horiz = new float[width * height];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int xm = Math.Clamp(x - 1, 0, width - 1);
                    int xp = Math.Clamp(x + 1, 0, width - 1);
                    horiz[row + x] = (heightField[row + xm] + 2f * heightField[row + x] + heightField[row + xp]) * 0.25f;
                }
            }

            var result = new float[width * height];
            for (int y = 0; y < height; y++)
            {
                int ym = Math.Clamp(y - 1, 0, height - 1) * width;
                int yc = y * width;
                int yp = Math.Clamp(y + 1, 0, height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    result[yc + x] = (horiz[ym + x] + 2f * horiz[yc + x] + horiz[yp + x]) * 0.25f;
                }
            }

            return result;
        }

        public static float[] SmoothHeightField5x5(float[] heightField, int width, int height)
        {
            int n = width * height;
            if (width <= 0 || height <= 0 || heightField == null || heightField.Length < n)
            {
                return Array.Empty<float>();
            }

            var temp = new float[n];
            var result = new float[n];
            const float inv16 = 1f / 16f;

            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float s =
                        heightField[row + Math.Clamp(x - 2, 0, width - 1)] +
                        4f * heightField[row + Math.Clamp(x - 1, 0, width - 1)] +
                        6f * heightField[row + x] +
                        4f * heightField[row + Math.Clamp(x + 1, 0, width - 1)] +
                        heightField[row + Math.Clamp(x + 2, 0, width - 1)];
                    temp[row + x] = s * inv16;
                }
            }

            for (int y = 0; y < height; y++)
            {
                int ym2 = Math.Clamp(y - 2, 0, height - 1) * width;
                int ym1 = Math.Clamp(y - 1, 0, height - 1) * width;
                int yc = y * width;
                int yp1 = Math.Clamp(y + 1, 0, height - 1) * width;
                int yp2 = Math.Clamp(y + 2, 0, height - 1) * width;
                for (int x = 0; x < width; x++)
                {
                    float s =
                        temp[ym2 + x] +
                        4f * temp[ym1 + x] +
                        6f * temp[yc + x] +
                        4f * temp[yp1 + x] +
                        temp[yp2 + x];
                    result[yc + x] = s * inv16;
                }
            }

            return result;
        }

        public static float[] TaubinSmoothHeight(float[] heightField, in PixelMask mask, int iterations, float lambda, float mu)
        {
            int w = mask.Width;
            int h = mask.Height;
            if (w <= 0 || h <= 0 || heightField == null || heightField.Length < w * h)
            {
                return heightField ?? Array.Empty<float>();
            }

            byte[] alpha = mask.Alpha;
            var cur = new float[w * h];
            Array.Copy(heightField, cur, w * h);
            if (iterations <= 0 || alpha == null || alpha.Length < w * h)
            {
                return cur;
            }

            var isInterior = new bool[w * h];
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (alpha[idx] > 0 &&
                        alpha[idx - 1] > 0 &&
                        alpha[idx + 1] > 0 &&
                        alpha[(y - 1) * w + x] > 0 &&
                        alpha[(y + 1) * w + x] > 0)
                    {
                        isInterior[idx] = true;
                    }
                }
            }

            var next = new float[w * h];
            for (int it = 0; it < iterations; it++)
            {
                ApplyTaubinPass(cur, next, isInterior, w, h, lambda);
                ApplyTaubinPass(next, cur, isInterior, w, h, mu);
            }

            return cur;
        }

        private static void ApplyTaubinPass(float[] src, float[] dst, bool[] isInterior, int w, int h, float factor)
        {
            Array.Copy(src, dst, w * h);
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (!isInterior[idx])
                    {
                        continue;
                    }

                    float avg = 0.25f * (src[idx - 1] + src[idx + 1] + src[(y - 1) * w + x] + src[(y + 1) * w + x]);
                    dst[idx] = src[idx] + factor * (avg - src[idx]);
                }
            }
        }
    }
}
