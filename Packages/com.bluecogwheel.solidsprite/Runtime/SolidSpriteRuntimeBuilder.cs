// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using SolidSprite.Core;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
using UnityEngine.Rendering;

namespace SolidSprite
{
    public static class SolidSpriteRuntimeBuilder
    {
        /// <summary>
        /// Builds a 3D SolidSprite Mesh at runtime from a readable Sprite and optional BackSprite.
        /// </summary>
        public static Mesh BuildMesh(Sprite sprite, in MesherOptions? options = null, Sprite? backSprite = null)
        {
            if (sprite == null)
            {
                throw new ArgumentNullException(nameof(sprite));
            }

            Texture2D tex = sprite.texture;
            if (tex == null)
            {
                throw new InvalidOperationException($"Sprite '{sprite.name}' has no backing Texture2D.");
            }

            if (!tex.isReadable)
            {
                throw new InvalidOperationException(
                    $"Texture '{tex.name}' is not readable. Enable Read/Write in Texture Import Settings to call SolidSpriteRuntimeBuilder.BuildMesh at runtime.");
            }

            ComputeUvBounds(sprite, out float uMin, out float uMax, out float vMin, out float vMax);
            int texW = Math.Max(1, tex.width);
            int texH = Math.Max(1, tex.height);

            int rectX = Mathf.Clamp(Mathf.RoundToInt(uMin * texW), 0, texW - 1);
            int rectY = Mathf.Clamp(Mathf.RoundToInt(vMin * texH), 0, texH - 1);
            int width = Mathf.Clamp(Mathf.RoundToInt((uMax - uMin) * texW), 1, texW - rectX);
            int height = Mathf.Clamp(Mathf.RoundToInt((vMax - vMin) * texH), 1, texH - rectY);

            Color32[] allPixels = tex.GetPixels32();
            var alpha = new byte[width * height];
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                int srcRow = (rectY + y) * texW + rectX;
                int dstRow = y * width;
                for (int x = 0; x < width; x++)
                {
                    Color32 c = allPixels[srcRow + x];
                    int dstIdx = dstRow + x;
                    alpha[dstIdx] = c.a;
                    rgba[dstIdx * 4 + 0] = c.r;
                    rgba[dstIdx * 4 + 1] = c.g;
                    rgba[dstIdx * 4 + 2] = c.b;
                    rgba[dstIdx * 4 + 3] = c.a;
                }
            }

            MesherOptions effective = options ?? MesherOptions.Default;
            if (effective.PixelsPerUnit <= 0f)
            {
                effective.PixelsPerUnit = sprite.pixelsPerUnit > 0f ? sprite.pixelsPerUnit : 16f;
            }
            effective.RgbaBytes = rgba;

            AffineUvTransform frontAtlas = SolveRectAtlasTransform(width, height, uMin, uMax, vMin, vMax);
            if (backSprite != null && backSprite.texture != null)
            {
                ComputeUvBounds(backSprite, out float buMin, out float buMax, out float bvMin, out float bvMax);
                int bTexW = Math.Max(1, backSprite.texture.width);
                int bTexH = Math.Max(1, backSprite.texture.height);
                int backW = Mathf.Clamp(Mathf.RoundToInt((buMax - buMin) * bTexW), 1, bTexW);
                int backH = Mathf.Clamp(Mathf.RoundToInt((bvMax - bvMin) * bTexH), 1, bTexH);
                effective.HasBackAtlas = true;
                effective.SameBackTexture = backSprite.texture == tex;
                effective.BackWidth = backW;
                effective.BackHeight = backH;
                effective.BackAtlasTransform = SolveRectAtlasTransform(backW, backH, buMin, buMax, bvMin, bvMax);
            }

            var mask = new PixelMask(width, height, alpha);
            MeshData data = SolidSpriteMesher.Generate(in mask, in effective, in frontAtlas);

            var mesh = new Mesh
            {
                name = $"{sprite.name}_SolidSprite",
                indexFormat = data.Vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            SolidSpriteAuthoring.ApplyToUnityMesh(in data, mesh);
            return mesh;
        }

        private static void ComputeUvBounds(Sprite sprite, out float uMin, out float uMax, out float vMin, out float vMax)
        {
            Vector2[] uvs = sprite.uv;
            if (uvs != null && uvs.Length > 0)
            {
                uMin = float.MaxValue;
                uMax = float.MinValue;
                vMin = float.MaxValue;
                vMax = float.MinValue;
                for (int i = 0; i < uvs.Length; i++)
                {
                    Vector2 uv = uvs[i];
                    if (uv.x < uMin) uMin = uv.x;
                    if (uv.x > uMax) uMax = uv.x;
                    if (uv.y < vMin) vMin = uv.y;
                    if (uv.y > vMax) vMax = uv.y;
                }
                return;
            }

            Texture2D tex = sprite.texture;
            Rect r = sprite.rect;
            float invW = 1f / Math.Max(1, tex.width);
            float invH = 1f / Math.Max(1, tex.height);
            uMin = r.xMin * invW;
            uMax = r.xMax * invW;
            vMin = r.yMin * invH;
            vMax = r.yMax * invH;
        }

        private static AffineUvTransform SolveRectAtlasTransform(
            int width, int height, float uMin, float uMax, float vMin, float vMax)
        {
            Span<Vector2f> localPts = stackalloc Vector2f[3]
            {
                new Vector2f(0f, 0f),
                new Vector2f(width, 0f),
                new Vector2f(0f, height)
            };
            Span<Vector2f> packedUvs = stackalloc Vector2f[3]
            {
                new Vector2f(uMin, vMin),
                new Vector2f(uMax, vMin),
                new Vector2f(uMin, vMax)
            };
            return AffineAtlasSolver.Solve(localPts, packedUvs);
        }
    }
}
#endif
