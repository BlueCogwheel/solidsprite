// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using SolidSprite.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Sprites;
using UnityEngine;
#endif

namespace SolidSprite.Editor
{
    public readonly struct ScaledRect
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;

        public ScaledRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    public struct PixelExtractionResult
    {
        public byte[] AlphaBytes { get; set; }
        public byte[]? RgbaBytes { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public float FringePixelRatio { get; set; }
        public bool MipmapBleedRisk { get; set; }
        public bool RequiresReadWriteEnable { get; set; }

        public PixelExtractionResult(
            byte[] alphaBytes,
            int width,
            int height,
            float fringePixelRatio,
            bool mipmapBleedRisk,
            bool requiresReadWriteEnable,
            byte[]? rgbaBytes = null)
        {
            AlphaBytes = alphaBytes ?? Array.Empty<byte>();
            RgbaBytes = rgbaBytes;
            Width = width;
            Height = height;
            FringePixelRatio = fringePixelRatio;
            MipmapBleedRisk = mipmapBleedRisk;
            RequiresReadWriteEnable = requiresReadWriteEnable;
        }
    }

    public static class CpuPixelSource
    {
        public const float AlphaFringeWarnThreshold = 0.05f;

        public static ScaledRect ComputeScaledSubRect(
            int rectX, int rectY, int rectW, int rectH,
            int impW, int impH, int srcW, int srcH)
        {
            if (impW <= 0) throw new ArgumentOutOfRangeException(nameof(impW), "impW must be > 0.");
            if (impH <= 0) throw new ArgumentOutOfRangeException(nameof(impH), "impH must be > 0.");
            if (srcW <= 0) throw new ArgumentOutOfRangeException(nameof(srcW), "srcW must be > 0.");
            if (srcH <= 0) throw new ArgumentOutOfRangeException(nameof(srcH), "srcH must be > 0.");

            double scaleX = srcW / (double)impW;
            double scaleY = srcH / (double)impH;

            int x0 = Math.Clamp((int)Math.Round(rectX * scaleX), 0, srcW);
            int y0 = Math.Clamp((int)Math.Round(rectY * scaleY), 0, srcH);
            int x1 = Math.Clamp((int)Math.Round((rectX + rectW) * scaleX), x0, srcW);
            int y1 = Math.Clamp((int)Math.Round((rectY + rectH) * scaleY), y0, srcH);

            return new ScaledRect(x0, y0, x1 - x0, y1 - y0);
        }

        public static AffineUvTransform ScaleAtlasTransformForSourcePixels(
            in AffineUvTransform raw,
            int impW,
            int impH,
            int srcW,
            int srcH)
        {
            if (impW <= 0 || impH <= 0 || srcW <= 0 || srcH <= 0) return raw;
            if (impW == srcW && impH == srcH) return raw;

            float sx = impW / (float)srcW;
            float sy = impH / (float)srcH;
            return new AffineUvTransform(
                raw.M00 * sx,
                raw.M01 * sy,
                raw.M10 * sx,
                raw.M11 * sy,
                raw.Bx,
                raw.By,
                raw.MaxResidual);
        }

        public static (float fringeRatio, bool mipmapBleedRisk) AnalyzeDiagnostics(
            ReadOnlySpan<byte> alpha,
            bool hasMipmaps,
            int gutterPx)
        {
            int fringeCount = 0;
            int nonZeroCount = 0;

            for (int i = 0; i < alpha.Length; i++)
            {
                byte a = alpha[i];
                if (a > 0)
                {
                    nonZeroCount++;
                    double norm = a / 255.0;
                    if (norm > 0.05 && norm < 0.95)
                    {
                        fringeCount++;
                    }
                }
            }

            float fringeRatio = nonZeroCount > 0 ? (float)fringeCount / nonZeroCount : 0f;
            bool mipmapBleedRisk = hasMipmaps && gutterPx < 2;
            return (fringeRatio, mipmapBleedRisk);
        }

#if UNITY_EDITOR
        private static readonly Dictionary<string, PixelExtractionResult> MaskCache =
            new Dictionary<string, PixelExtractionResult>(StringComparer.Ordinal);

        public static PixelExtractionResult Extract(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null)
            {
                throw new ArgumentNullException(nameof(sprite), "Sprite and its backing texture must be non-null.");
            }

            Texture2D tex = sprite.texture;
            string assetPath = AssetDatabase.GetAssetPath(tex);
            Rect rect = sprite.rect;
            int rectX = Mathf.Clamp(Mathf.RoundToInt(rect.x), 0, Math.Max(0, tex.width - 1));
            int rectY = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, Math.Max(0, tex.height - 1));
            int rectW = Mathf.Clamp(Mathf.RoundToInt(rect.width), 0, tex.width - rectX);
            int rectH = Mathf.Clamp(Mathf.RoundToInt(rect.height), 0, tex.height - rectY);
            if (rectW <= 0 || rectH <= 0)
            {
                throw new ArgumentException("Sprite rect resolves to zero pixels inside its texture.", nameof(sprite));
            }

            string depHash = !string.IsNullOrEmpty(assetPath)
                ? AssetDatabase.GetAssetDependencyHash(assetPath).ToString()
#if UNITY_6000_3_OR_NEWER
                : tex.GetEntityId().ToString();
#else
                : tex.GetInstanceID().ToString();
#endif
            string cacheKey = $"{depHash}:{rectX},{rectY},{rectW},{rectH}";

            if (MaskCache.TryGetValue(cacheKey, out PixelExtractionResult cached))
            {
                return cached;
            }

            bool hasMipmaps = tex.mipmapCount > 1;
            bool isSubRect = rectW < tex.width || rectH < tex.height;
            int gutterPx = isSubRect
                ? Mathf.Min(
                    Mathf.Min(rectX, tex.width - (rectX + rectW)),
                    Mathf.Min(rectY, tex.height - (rectY + rectH)))
                : 2;

            if (tex.isReadable)
            {
                Color32[] pixels = tex.GetPixels32();
                ExtractSubRect(pixels, tex.width, rectX, rectY, rectW, rectH, out byte[] alpha, out byte[] rgba);
                var (fringe, mipRisk) = AnalyzeDiagnostics(alpha, hasMipmaps, gutterPx);
                var result = new PixelExtractionResult(alpha, rectW, rectH, fringe, mipRisk, false, rgba);
                MaskCache[cacheKey] = result;
                return result;
            }

            string ext = Path.GetExtension(assetPath).ToLowerInvariant();
            if ((ext == ".png" || ext == ".jpg" || ext == ".jpeg") && File.Exists(assetPath))
            {
                Texture2D? tempTex = null;
                try
                {
                    byte[] rawBytes = File.ReadAllBytes(assetPath);
                    tempTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    if (!ImageConversion.LoadImage(tempTex, rawBytes, false))
                    {
                        return new PixelExtractionResult(Array.Empty<byte>(), 0, 0, 0f, hasMipmaps && gutterPx < 2, true);
                    }

                    int srcW = tempTex.width;
                    int srcH = tempTex.height;

                    ScaledRect scaled = ComputeScaledSubRect(rectX, rectY, rectW, rectH, tex.width, tex.height, srcW, srcH);
                    Color32[] srcPixels = tempTex.GetPixels32();
                    ExtractSubRect(srcPixels, tempTex.width, scaled.X, scaled.Y, scaled.Width, scaled.Height, out byte[] alpha, out byte[] rgba);
                    var (fringe, mipRisk) = AnalyzeDiagnostics(alpha, hasMipmaps, gutterPx);
                    var result = new PixelExtractionResult(alpha, scaled.Width, scaled.Height, fringe, mipRisk, false, rgba);
                    MaskCache[cacheKey] = result;
                    return result;
                }
                finally
                {
                    if (tempTex != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempTex);
                    }
                }
            }

            return new PixelExtractionResult(Array.Empty<byte>(), 0, 0, 0f, hasMipmaps && gutterPx < 2, true);
        }

        public static AffineUvTransform ResolveAtlasTransform(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null)
            {
                throw new ArgumentNullException(nameof(sprite));
            }

            AffineUvTransform transform;
            Vector2[] verts = sprite.vertices;
            Vector2[] uvs = sprite.packed ? SpriteUtility.GetSpriteUVs(sprite, true) : sprite.uv;
            if (verts != null && uvs != null && verts.Length == uvs.Length && verts.Length >= 3)
            {
                var localPx = new Vector2f[verts.Length];
                var packedUvs = new Vector2f[uvs.Length];
                float ppu = sprite.pixelsPerUnit;
                Vector2 pivot = sprite.pivot;

                for (int i = 0; i < verts.Length; i++)
                {
                    localPx[i] = new Vector2f(verts[i].x * ppu + pivot.x, verts[i].y * ppu + pivot.y);
                    packedUvs[i] = new Vector2f(uvs[i].x, uvs[i].y);
                }

                try
                {
                    transform = AffineAtlasSolver.Solve(localPx, packedUvs);
                    goto ApplySourceScale;
                }
                catch (ArgumentException)
                {
                    // Explicit fallback when Sprite.vertices has fewer than 3 non-collinear points
                }
            }

            Rect r = sprite.rect;
            transform = AffineAtlasSolver.FromSubRect(
                Mathf.RoundToInt(r.x),
                Mathf.RoundToInt(r.y),
                sprite.texture.width,
                sprite.texture.height);

        ApplySourceScale:
            if (!sprite.texture.isReadable)
            {
                string assetPath = AssetDatabase.GetAssetPath(sprite.texture);
                if (!string.IsNullOrEmpty(assetPath) && AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
                {
                    importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                    transform = ScaleAtlasTransformForSourcePixels(in transform, sprite.texture.width, sprite.texture.height, srcW, srcH);
                }
            }
            return transform;
        }

        private static void ExtractSubRect(Color32[] pixels, int texWidth, int rx, int ry, int rw, int rh, out byte[] alpha, out byte[] rgba)
        {
            alpha = new byte[rw * rh];
            rgba = new byte[rw * rh * 4];
            for (int y = 0; y < rh; y++)
            {
                int srcRow = (ry + y) * texWidth + rx;
                int dstRow = y * rw;
                for (int x = 0; x < rw; x++)
                {
                    Color32 c = pixels[srcRow + x];
                    int dstIdx = dstRow + x;
                    alpha[dstIdx] = c.a;
                    int b = dstIdx * 4;
                    rgba[b] = c.r;
                    rgba[b + 1] = c.g;
                    rgba[b + 2] = c.b;
                    rgba[b + 3] = c.a;
                }
            }
        }
#endif
    }
}
