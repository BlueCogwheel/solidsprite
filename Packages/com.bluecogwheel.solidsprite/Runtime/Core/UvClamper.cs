// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

using System;

namespace SolidSprite.Core
{
    [Flags]
    public enum BoundaryMask
    {
        None = 0,
        Left = 1,
        Right = 2,
        Bottom = 4,
        Top = 8
    }

    public static class UvClamper
    {
        public const float PointEpsTexels = 0.01f;
        public const float BilinearEpsTexels = 0.5f;
        public const float OpcInwardInsetTexels = 0.5f;

        public static Vector2f ClampLocalPoint(float px, float py, int w, int h, UvFilterMode mode)
        {
            float eps = mode == UvFilterMode.Point ? PointEpsTexels : BilinearEpsTexels;
            float cx = ClampAxis(px, w, eps);
            float cy = ClampAxis(py, h, eps);
            return new Vector2f(cx, cy);
        }

        public static Vector2f ComputeCapUv(
            float localPx,
            float localPy,
            int spriteW,
            int spriteH,
            UvFilterMode mode,
            BoundaryMask exposedEdges)
        {
            float eps = mode == UvFilterMode.Point ? PointEpsTexels : BilinearEpsTexels;
            float px = localPx;
            float py = localPy;

            if ((exposedEdges & BoundaryMask.Left) != 0)
            {
                px = MathF.Max(px, eps);
            }
            if ((exposedEdges & BoundaryMask.Right) != 0)
            {
                px = MathF.Min(px, spriteW - eps);
            }
            if ((exposedEdges & BoundaryMask.Bottom) != 0)
            {
                py = MathF.Max(py, eps);
            }
            if ((exposedEdges & BoundaryMask.Top) != 0)
            {
                py = MathF.Min(py, spriteH - eps);
            }

            px = ClampAxis(px, spriteW, eps);
            py = ClampAxis(py, spriteH, eps);

            return new Vector2f(px / spriteW, py / spriteH);
        }

        public static void ComputeWallLocalEndpoints(
            in WallRun wall,
            int w,
            int h,
            UvFilterMode mode,
            out Vector2f pxStart,
            out Vector2f pxEnd)
        {
            float longEps = mode == UvFilterMode.Point ? PointEpsTexels : BilinearEpsTexels;

            if (wall.Normal == CardinalNormal.Bottom || wall.Normal == CardinalNormal.Top)
            {
                float py = wall.Normal == CardinalNormal.Bottom
                    ? wall.Y0 + OpcInwardInsetTexels
                    : wall.Y0 - OpcInwardInsetTexels;
                py = Math.Clamp(py, OpcInwardInsetTexels, Math.Max(OpcInwardInsetTexels, h - OpcInwardInsetTexels));

                float x0 = wall.X0 + longEps;
                float x1 = wall.X1 - longEps;
                if (x0 > x1)
                {
                    float mid = 0.5f * (wall.X0 + wall.X1);
                    x0 = mid;
                    x1 = mid;
                }

                pxStart = new Vector2f(x0, py);
                pxEnd = new Vector2f(x1, py);
            }
            else
            {
                float px = wall.Normal == CardinalNormal.Left
                    ? wall.X0 + OpcInwardInsetTexels
                    : wall.X0 - OpcInwardInsetTexels;
                px = Math.Clamp(px, OpcInwardInsetTexels, Math.Max(OpcInwardInsetTexels, w - OpcInwardInsetTexels));

                float y0 = wall.Y0 + longEps;
                float y1 = wall.Y1 - longEps;
                if (y0 > y1)
                {
                    float mid = 0.5f * (wall.Y0 + wall.Y1);
                    y0 = mid;
                    y1 = mid;
                }

                pxStart = new Vector2f(px, y0);
                pxEnd = new Vector2f(px, y1);
            }
        }

        public static void ComputeWallUvEndpoints(
            in WallRun wall,
            int w,
            int h,
            UvFilterMode mode,
            out Vector2f uvStart,
            out Vector2f uvEnd)
        {
            ComputeWallLocalEndpoints(in wall, w, h, mode, out Vector2f pxStart, out Vector2f pxEnd);
            float invW = 1.0f / w;
            float invH = 1.0f / h;
            uvStart = new Vector2f(pxStart.X * invW, pxStart.Y * invH);
            uvEnd = new Vector2f(pxEnd.X * invW, pxEnd.Y * invH);
        }

        public static (Vector2f uvStart, Vector2f uvEnd) ComputeSideWallUvs(
            in WallRun wall,
            int spriteW,
            int spriteH,
            UvFilterMode mode)
        {
            ComputeWallUvEndpoints(in wall, spriteW, spriteH, mode, out Vector2f start, out Vector2f end);
            return (start, end);
        }

        internal static Vector2f ComputeBackUv(float px, float py, int width, int height, in MesherOptions options)
        {
            int backW = Math.Max(1, options.BackWidth > 0 ? options.BackWidth : width);
            int backH = Math.Max(1, options.BackHeight > 0 ? options.BackHeight : height);
            float pxBack = (width - px) * (backW / MathF.Max(1f, width));
            float pyBack = py * (backH / MathF.Max(1f, height));
            Vector2f clampedBack = ClampLocalPoint(pxBack, pyBack, backW, backH, options.FilterMode);
            return AffineAtlasSolver.Transform(in options.BackAtlasTransform, clampedBack.X, clampedBack.Y);
        }

        private static float ClampAxis(float coord, int size, float eps)
        {
            if (size <= 0)
            {
                return coord;
            }
            float min = eps;
            float max = size - eps;
            if (min > max)
            {
                return 0.5f * size;
            }
            return Math.Clamp(coord, min, max);
        }
    }
}
