using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using SolidSprite.Core;
using Xunit;

namespace SolidSprite.Tests
{
    public sealed class GoldenMeshHashTests
    {
        private static readonly Dictionary<string, string> LockedBaselines = new Dictionary<string, string>
        {
            ["affine_uv_clamped"] = "e6ef9a209b7774a4487ebdee2974cdf79dc45bb132d2b3891e6e9c46bdf86545",
            ["smooth_contours"] = "280dfa8b76754a409dbe58c77fb15e9648ec3c7461f8321f42392d0972536c3d",
            ["inflated_profile"] = "c61e3d4a00b6ea3774577a4da692b140dc527c3cd698be3f316c188495d7a482",
            ["BackSprite"] = "649b6305984e8bad8f3f494c4cdd9f91212735908ac398e41d1ae5711cab2143",
        };

        public static string ComputeCanonicalMeshHash(in MeshData mesh)
        {
            using IncrementalHash hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] lenBuf = new byte[4];
            byte[] tagBuf = new byte[1];

            void AppendInt32(int value)
            {
                BinaryPrimitives.WriteInt32LittleEndian(lenBuf, value);
                hasher.AppendData(lenBuf);
            }

            void AppendFloat(float value)
            {
                Assert.True(float.IsFinite(value), "MeshData contains non-finite float (NaN or Infinity).");
                int bits = BitConverter.SingleToInt32Bits(value);
                int canonical = (bits & 0x7FFF_FFFF) == 0 ? 0 : bits;
                AppendInt32(canonical);
            }

            void AppendTagAndLength(byte tag, int length)
            {
                tagBuf[0] = tag;
                hasher.AppendData(tagBuf);
                AppendInt32(length);
            }

            Vector3f[] vertices = mesh.Vertices ?? Array.Empty<Vector3f>();
            AppendTagAndLength(0, vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                AppendFloat(vertices[i].X);
                AppendFloat(vertices[i].Y);
                AppendFloat(vertices[i].Z);
            }

            Vector3f[] normals = mesh.Normals ?? Array.Empty<Vector3f>();
            AppendTagAndLength(1, normals.Length);
            for (int i = 0; i < normals.Length; i++)
            {
                AppendFloat(normals[i].X);
                AppendFloat(normals[i].Y);
                AppendFloat(normals[i].Z);
            }

            Vector2f[] uvs = mesh.Uvs ?? Array.Empty<Vector2f>();
            AppendTagAndLength(2, uvs.Length);
            for (int i = 0; i < uvs.Length; i++)
            {
                AppendFloat(uvs[i].X);
                AppendFloat(uvs[i].Y);
            }

            Rgba32[] colors = mesh.Colors ?? Array.Empty<Rgba32>();
            AppendTagAndLength(3, colors.Length);
            byte[] rgba = new byte[4];
            for (int i = 0; i < colors.Length; i++)
            {
                rgba[0] = colors[i].R;
                rgba[1] = colors[i].G;
                rgba[2] = colors[i].B;
                rgba[3] = colors[i].A;
                hasher.AppendData(rgba);
            }

            int[] sub0 = mesh.Submesh0Triangles ?? Array.Empty<int>();
            AppendTagAndLength(4, sub0.Length);
            for (int i = 0; i < sub0.Length; i++)
            {
                AppendInt32(sub0[i]);
            }

            int[] sub1 = mesh.Submesh1Triangles ?? Array.Empty<int>();
            AppendTagAndLength(5, sub1.Length);
            for (int i = 0; i < sub1.Length; i++)
            {
                AppendInt32(sub1[i]);
            }

            int[] sub2 = mesh.Submesh2Triangles ?? Array.Empty<int>();
            AppendTagAndLength(6, sub2.Length);
            for (int i = 0; i < sub2.Length; i++)
            {
                AppendInt32(sub2[i]);
            }

            byte[] digest = hasher.GetHashAndReset();
            return Convert.ToHexString(digest).ToLowerInvariant();
        }

        [Theory]
        [InlineData("affine_uv_clamped")]
        [InlineData("smooth_contours")]
        [InlineData("inflated_profile")]
        [InlineData("BackSprite")]
        public void GoldenMeshBaseline_MatchesLockedSha256(string caseId)
        {
            MeshData mesh = GenerateCaseMesh(caseId);
            string actualHash = ComputeCanonicalMeshHash(in mesh);
            Assert.True(LockedBaselines.TryGetValue(caseId, out string? expectedHash), $"Unknown caseId: {caseId}");
            Assert.Equal(expectedHash, actualHash);
        }

        private static MeshData GenerateCaseMesh(string caseId)
        {
            switch (caseId)
            {
                case "affine_uv_clamped":
                    {
                        PixelMask mask = CreateDiscMask(16, 16, 6.2f);
                        MesherOptions options = MesherOptions.Default;
                        options.ExtrusionDepth = 0.25f;
                        options.FilterMode = UvFilterMode.Bilinear;
                        options.SplitSideSubmesh = true;
                        options.UseEarcutCaps = true;
                        AffineUvTransform atlas = new AffineUvTransform(0.015625f, 0.001f, -0.001f, 0.015625f, 0.25f, 0.50f, 0f);
                        return SolidSpriteMesher.Generate(in mask, in options, in atlas);
                    }
                case "smooth_contours":
                    {
                        PixelMask mask = CreateDiscMask(24, 24, 9.5f);
                        MesherOptions options = MesherOptions.Default;
                        options.ExtrusionDepth = 0.30f;
                        options.SmoothContours = true;
                        options.UseEarcutCaps = true;
                        options.FilterMode = UvFilterMode.Bilinear;
                        return SolidSpriteMesher.Generate(in mask, in options);
                    }
                case "inflated_profile":
                    {
                        PixelMask mask = CreateDiscMask(24, 24, 9.5f);
                        MesherOptions options = MesherOptions.Default;
                        options.ExtrusionDepth = 0.35f;
                        options.Profile = ExtrusionProfile.Inflated;
                        options.ReliefStrength = 0.65f;
                        options.BevelWidth = 0.35f;
                        options.SmoothContours = true;
                        options.TaubinSmoothRelief = true;
                        return SolidSpriteMesher.Generate(in mask, in options);
                    }
                case "BackSprite":
                    {
                        PixelMask mask = CreateDiscMask(16, 16, 6.2f);
                        MesherOptions options = MesherOptions.Default;
                        options.ExtrusionDepth = 0.25f;
                        options.SplitSideSubmesh = true;
                        options.HasBackAtlas = true;
                        options.SameBackTexture = false;
                        options.BackWidth = 16;
                        options.BackHeight = 16;
                        options.BackAtlasTransform = new AffineUvTransform(0.0625f, 0f, 0f, 0.0625f, 0f, 0f, 0f);
                        return SolidSpriteMesher.Generate(in mask, in options);
                    }
                default:
                    throw new ArgumentOutOfRangeException(nameof(caseId), caseId, "Unsupported golden hash case.");
            }
        }

        private static PixelMask CreateDiscMask(int width, int height, float radius)
        {
            byte[] alpha = new byte[width * height];
            float cx = (width - 1) * 0.5f;
            float cy = (height - 1) * 0.5f;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist <= radius)
                    {
                        float edge = Math.Clamp((radius - dist) * 2.0f, 0f, 1f);
                        alpha[y * width + x] = (byte)Math.Round(128f + 127f * edge);
                    }
                }
            }

            return new PixelMask(width, height, alpha);
        }
    }
}
