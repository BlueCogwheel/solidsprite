// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;

namespace SolidSprite.Core
{
    /// <summary>
    /// Pure-C# O(W*H) Felzenszwalb-Huttenlocher exact 2D Euclidean Distance Transform,
    /// profile shaping, Sobel/Scharr relief normal derivation, and SDF crevice/base occlusion.
    /// </summary>
    public static class DistanceField2D
    {
        private const float InfDistSq = 1e12f;

        public static float[] ComputeExactEdt(in PixelMask mask)
        {
            return ComputeExactEdt(in mask, 1);
        }

        public static float[] ComputeExactEdt(in PixelMask mask, byte alphaCutoff)
        {
            int w = mask.Width;
            int h = mask.Height;
            if (w <= 0 || h <= 0 || mask.Alpha == null || mask.Alpha.Length < w * h)
            {
                return Array.Empty<float>();
            }

            int n = w * h;
            var f = new float[n];
            bool anyZero = false;
            for (int i = 0; i < n; i++)
            {
                if (mask.Alpha[i] < alphaCutoff)
                {
                    f[i] = 0f;
                    anyZero = true;
                }
                else
                {
                    f[i] = InfDistSq;
                }
            }

            if (!anyZero)
            {
                return new float[n];
            }

            int maxDim = Math.Max(w, h);
            var v = new int[maxDim];
            var z = new float[maxDim + 1];
            var colIn = new float[h];
            var colOut = new float[h];

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    colIn[y] = f[y * w + x];
                }
                Edt1D(colIn, colOut, h, v, z);
                for (int y = 0; y < h; y++)
                {
                    f[y * w + x] = colOut[y];
                }
            }

            var rowIn = new float[w];
            var rowOut = new float[w];

            for (int y = 0; y < h; y++)
            {
                int rowBase = y * w;
                for (int x = 0; x < w; x++)
                {
                    rowIn[x] = f[rowBase + x];
                }
                Edt1D(rowIn, rowOut, w, v, z);
                for (int x = 0; x < w; x++)
                {
                    float d2 = rowOut[x];
                    f[rowBase + x] = d2 >= InfDistSq * 0.5f ? 0f : MathF.Sqrt(MathF.Max(0f, d2));
                }
            }

            return f;
        }

        private static void Edt1D(float[] f, float[] d, int n, int[] v, float[] z)
        {
            int k = 0;
            v[0] = 0;
            z[0] = float.NegativeInfinity;
            z[1] = float.PositiveInfinity;

            for (int q = 1; q < n; q++)
            {
                float s;
                while (true)
                {
                    int vk = v[k];
                    s = ((f[q] + q * (float)q) - (f[vk] + vk * (float)vk)) / (2f * q - 2f * vk);
                    if (s <= z[k])
                    {
                        k--;
                        if (k < 0)
                        {
                            k = 0;
                            break;
                        }
                    }
                    else
                    {
                        break;
                    }
                }

                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = float.PositiveInfinity;
            }

            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q)
                {
                    k++;
                }
                int vk = v[k];
                float dx = q - vk;
                d[q] = dx * dx + f[vk];
            }
        }

        public static float EvaluateProfileHeight(float distancePx, float radiusPx, ExtrusionProfile profile)
        {
            if (profile == ExtrusionProfile.Flat || distancePx <= 0f)
            {
                return 0f;
            }

            float r = MathF.Max(1e-4f, radiusPx);
            float d = MathF.Min(distancePx, r);

            if (profile == ExtrusionProfile.Beveled)
            {
                return d / r;
            }

            float diff = r - d;
            return MathF.Sqrt(MathF.Max(0f, r * r - diff * diff)) / r;
        }

        public static float[] BuildHybridHeightField(
            float[] edtDistances,
            int width,
            int height,
            float radiusPx,
            ExtrusionProfile profile,
            byte[]? rgbaBytes,
            float microDetailWeight)
        {
            int n = width * height;
            if (width <= 0 || height <= 0 || edtDistances == null || edtDistances.Length < n)
            {
                return Array.Empty<float>();
            }

            var result = new float[n];
            bool hasMicro = rgbaBytes != null && rgbaBytes.Length >= n * 4 && MathF.Abs(microDetailWeight) > 1e-6f;

            float[]? lum = null;
            if (hasMicro)
            {
                lum = new float[n];
                for (int i = 0; i < n; i++)
                {
                    int b = i * 4;
                    lum[i] = (0.2126f * rgbaBytes![b] + 0.7152f * rgbaBytes[b + 1] + 0.0722f * rgbaBytes[b + 2]) / 255f;
                }
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = y * width + x;
                    float macro = EvaluateProfileHeight(edtDistances[idx], radiusPx, profile);

                    if (hasMicro && edtDistances[idx] > 0f)
                    {
                        float yVal = lum![idx];
                        float t = Math.Clamp((yVal - 0.08f) / (0.25f - 0.08f), 0f, 1f);
                        float inkMask = t * t * (3f - 2f * t);

                        if (inkMask > 0f)
                        {
                            float sum = 0f;
                            for (int oy = -1; oy <= 1; oy++)
                            {
                                int sy = Math.Clamp(y + oy, 0, height - 1);
                                for (int ox = -1; ox <= 1; ox++)
                                {
                                    int sx = Math.Clamp(x + ox, 0, width - 1);
                                    sum += lum[sy * width + sx];
                                }
                            }
                            float yHp = yVal - (sum / 9f);
                            macro += microDetailWeight * inkMask * yHp;
                        }
                    }

                    result[idx] = macro;
                }
            }

            return result;
        }

        public static Vector3f ComputeSobelNormal(float[] heightField, int width, int height, int x, int y, float strength, float zSign)
            => ReliefNormalAoPass.ComputeSobelNormal(heightField, width, height, x, y, strength, zSign);

        public static Vector3f ComputeScharrNormal(float[] heightField, int width, int height, int x, int y, float strength, float zSign)
            => ReliefNormalAoPass.ComputeScharrNormal(heightField, width, height, x, y, strength, zSign);

        public static float ComputeCreviceAo(float distancePx, float radiusPx, float normalizedY)
            => ReliefNormalAoPass.ComputeCreviceAo(distancePx, radiusPx, normalizedY);

        public static float[] SmoothHeightField3x3(float[] heightField, int width, int height)
            => ReliefNormalAoPass.SmoothHeightField3x3(heightField, width, height);

        public static float[] SmoothHeightField5x5(float[] heightField, int width, int height)
            => ReliefNormalAoPass.SmoothHeightField5x5(heightField, width, height);

        public static float[] TaubinSmoothHeight(float[] heightField, in PixelMask mask, int iterations, float lambda, float mu)
            => ReliefNormalAoPass.TaubinSmoothHeight(heightField, in mask, iterations, lambda, mu);

        public static byte[] DespeckleMask(in PixelMask mask, byte alphaCutoff)
            => MicroIslandPruner.DespeckleMask(in mask, alphaCutoff);

        public static byte[] DehaloBorderRgb(byte[] rgbaBytes, int width, int height, byte alphaCutoff)
            => MicroIslandPruner.DehaloBorderRgb(rgbaBytes, width, height, alphaCutoff);

        public static byte[] PruneMicroIslands(in PixelMask mask, byte alphaCutoff, int minPixels, float minRatioOfLargest)
            => MicroIslandPruner.PruneMicroIslands(in mask, alphaCutoff, minPixels, minRatioOfLargest);

        public static float EvaluateQuinticDomeHeight(float distancePx, float radiusPx)
        {
            if (distancePx <= 0f)
            {
                return 0f;
            }

            float r = MathF.Max(1e-4f, radiusPx);
            float t = Math.Clamp(distancePx / r, 0f, 1f);
            return t * t * t * (t * (6f * t - 15f) + 10f);
        }
    }
}
