// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

using System;

namespace SolidSprite.Core
{
    public readonly struct AffineUvTransform
    {
        public readonly float M00;
        public readonly float M01;
        public readonly float M10;
        public readonly float M11;
        public readonly float Bx;
        public readonly float By;
        public readonly float MaxResidual;

        public AffineUvTransform(float m00, float m01, float m10, float m11, float bx, float by, float maxResidual)
        {
            M00 = m00;
            M01 = m01;
            M10 = m10;
            M11 = m11;
            Bx = bx;
            By = by;
            MaxResidual = maxResidual;
        }
    }

    public static class AffineAtlasSolver
    {
        public const double DetAffineMin = 1e-6;

        public static AffineUvTransform Solve(ReadOnlySpan<Vector2f> localPx, ReadOnlySpan<Vector2f> packedUvs)
        {
            if (localPx.Length != packedUvs.Length)
            {
                throw new ArgumentException("localPx and packedUvs spans must have equal length.");
            }
            if (localPx.Length < 3)
            {
                throw new ArgumentException("At least 3 non-collinear points are required for 2D affine solve.");
            }

            int n = localPx.Length;
            int bestI = 0, bestJ = 1, bestK = 2;
            double bestAbsDet = 0.0;
            double bestDet = 0.0;

            int searchLimit = Math.Min(n, 32);
            for (int i = 0; i < searchLimit; i++)
            {
                for (int j = i + 1; j < searchLimit; j++)
                {
                    double p1x = (double)localPx[j].X - localPx[i].X;
                    double p1y = (double)localPx[j].Y - localPx[i].Y;
                    for (int k = j + 1; k < searchLimit; k++)
                    {
                        double p2x = (double)localPx[k].X - localPx[i].X;
                        double p2y = (double)localPx[k].Y - localPx[i].Y;
                        double det = p1x * p2y - p2x * p1y;
                        double absDet = Math.Abs(det);
                        if (absDet > bestAbsDet)
                        {
                            bestAbsDet = absDet;
                            bestDet = det;
                            bestI = i;
                            bestJ = j;
                            bestK = k;
                        }
                    }
                }
            }

            if (bestAbsDet <= DetAffineMin && n > searchLimit)
            {
                // Fallback: pick extreme points across full span when first 32 vertices are collinear
                int minXi = 0, maxXi = 0, minYi = 0, maxYi = 0;
                for (int i = 1; i < n; i++)
                {
                    if (localPx[i].X < localPx[minXi].X) minXi = i;
                    if (localPx[i].X > localPx[maxXi].X) maxXi = i;
                    if (localPx[i].Y < localPx[minYi].Y) minYi = i;
                    if (localPx[i].Y > localPx[maxYi].Y) maxYi = i;
                }
                int[] anchors = { 0, minXi, maxXi, minYi, maxYi };
                for (int a = 0; a < anchors.Length; a++)
                {
                    int i = anchors[a];
                    for (int b = a + 1; b < anchors.Length; b++)
                    {
                        int j = anchors[b];
                        double p1x = (double)localPx[j].X - localPx[i].X;
                        double p1y = (double)localPx[j].Y - localPx[i].Y;
                        for (int k = 0; k < n; k++)
                        {
                            double p2x = (double)localPx[k].X - localPx[i].X;
                            double p2y = (double)localPx[k].Y - localPx[i].Y;
                            double det = p1x * p2y - p2x * p1y;
                            double absDet = Math.Abs(det);
                            if (absDet > bestAbsDet)
                            {
                                bestAbsDet = absDet;
                                bestDet = det;
                                bestI = i;
                                bestJ = j;
                                bestK = k;
                            }
                        }
                    }
                }
            }

            if (bestAbsDet <= DetAffineMin)
            {
                throw new ArgumentException($"Collinear or degenerate sprite basis (|det| = {bestAbsDet:E3} <= {DetAffineMin:E1}).");
            }

            double dpx1 = (double)localPx[bestJ].X - localPx[bestI].X;
            double dpy1 = (double)localPx[bestJ].Y - localPx[bestI].Y;
            double dpx2 = (double)localPx[bestK].X - localPx[bestI].X;
            double dpy2 = (double)localPx[bestK].Y - localPx[bestI].Y;

            double invDet = 1.0 / bestDet;
            double inv00 = dpy2 * invDet;
            double inv01 = -dpy1 * invDet;
            double inv10 = -dpx2 * invDet;
            double inv11 = dpx1 * invDet;

            double dqx1 = (double)packedUvs[bestJ].X - packedUvs[bestI].X;
            double dqy1 = (double)packedUvs[bestJ].Y - packedUvs[bestI].Y;
            double dqx2 = (double)packedUvs[bestK].X - packedUvs[bestI].X;
            double dqy2 = (double)packedUvs[bestK].Y - packedUvs[bestI].Y;

            double m00 = dqx1 * inv00 + dqx2 * inv01;
            double m01 = dqx1 * inv10 + dqx2 * inv11;
            double m10 = dqy1 * inv00 + dqy2 * inv01;
            double m11 = dqy1 * inv10 + dqy2 * inv11;

            double p0x = localPx[bestI].X;
            double p0y = localPx[bestI].Y;
            double q0x = packedUvs[bestI].X;
            double q0y = packedUvs[bestI].Y;

            double bx = q0x - (m00 * p0x + m01 * p0y);
            double by = q0y - (m10 * p0x + m11 * p0y);

            double maxResidual = 0.0;
            for (int m = 0; m < n; m++)
            {
                double rx = Math.Abs((m00 * localPx[m].X + m01 * localPx[m].Y + bx) - packedUvs[m].X);
                double ry = Math.Abs((m10 * localPx[m].X + m11 * localPx[m].Y + by) - packedUvs[m].Y);
                if (rx > maxResidual) maxResidual = rx;
                if (ry > maxResidual) maxResidual = ry;
            }

            return new AffineUvTransform(
                (float)m00, (float)m01,
                (float)m10, (float)m11,
                (float)bx, (float)by,
                (float)maxResidual);
        }

        public static AffineUvTransform FromSubRect(int rectX, int rectY, int texW, int texH)
        {
            if (texW <= 0 || texH <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(texW), "Texture dimensions must be positive.");
            }
            float invW = 1.0f / texW;
            float invH = 1.0f / texH;
            return new AffineUvTransform(
                invW, 0f,
                0f, invH,
                rectX * invW, rectY * invH,
                0f);
        }

        public static Vector2f Transform(in AffineUvTransform t, float localPx, float localPy)
        {
            return new Vector2f(
                t.M00 * localPx + t.M01 * localPy + t.Bx,
                t.M10 * localPx + t.M11 * localPy + t.By);
        }
    }
}
