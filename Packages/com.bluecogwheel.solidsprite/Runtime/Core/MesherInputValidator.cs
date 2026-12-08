// Copyright (c) 2026 BlueCogwheel
// SPDX-License-Identifier: MPL-2.0

#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace SolidSprite.Core
{
    internal static class MesherInputValidator
    {
        public static void ValidateInputs(in PixelMask mask, in MesherOptions options)
        {
            if (float.IsNaN(options.ExtrusionDepth) || float.IsInfinity(options.ExtrusionDepth) || options.ExtrusionDepth <= 1e-6f)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ExtrusionDepth must be finite and > 1e-6f.");
            }
            if (float.IsNaN(options.PixelsPerUnit) || float.IsInfinity(options.PixelsPerUnit) || options.PixelsPerUnit <= 1e-6f)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "PixelsPerUnit must be finite and > 1e-6f.");
            }
            if (options.AlphaCutoffByte < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "AlphaCutoffByte must be in [1, 255].");
            }
            if (mask.Width < 0 || mask.Height < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(mask), "Mask dimensions must be non-negative.");
            }
            if (mask.Width > 0 && mask.Height > 0)
            {
                long required = (long)mask.Width * mask.Height;
                if (mask.Alpha == null || mask.Alpha.Length < required)
                {
                    throw new ArgumentException("Mask alpha buffer is smaller than Width * Height.", nameof(mask));
                }
            }
        }

        public static float ComputeProportionalDepth(int widthPx, int heightPx, float ppu, float depthRatio)
        {
            if (widthPx <= 0 || heightPx <= 0 || ppu <= 0f)
            {
                return 0.008f;
            }

            float w = widthPx / ppu;
            float h = heightPx / ppu;
            float maxDim = MathF.Max(w, h);
            float minDim = MathF.Min(w, h);
            float refDim = MathF.Min(maxDim, 2.0f * minDim);
            return Math.Clamp(refDim * depthRatio, 0.008f, 0.40f);
        }

        public static bool VerifyWatertightness(in MeshData mesh)
        {
            if (mesh.Vertices.Length == 0)
            {
                return mesh.Submesh0Triangles.Length == 0
                    && mesh.Submesh1Triangles.Length == 0
                    && (mesh.Submesh2Triangles == null || mesh.Submesh2Triangles.Length == 0);
            }

            var edgeCounts = new Dictionary<((long, long, long), (long, long, long)), int>();
            AccumulateEdges(mesh.Vertices, mesh.Submesh0Triangles, edgeCounts);
            AccumulateEdges(mesh.Vertices, mesh.Submesh1Triangles, edgeCounts);
            if (mesh.Submesh2Triangles != null && mesh.Submesh2Triangles.Length > 0)
            {
                AccumulateEdges(mesh.Vertices, mesh.Submesh2Triangles, edgeCounts);
            }

            if (edgeCounts.Count == 0)
            {
                return false;
            }

            foreach (var kv in edgeCounts)
            {
                var revKey = (kv.Key.Item2, kv.Key.Item1);
                if (!edgeCounts.TryGetValue(revKey, out int revCount) || revCount != kv.Value)
                {
                    return false;
                }
            }

            return true;
        }

        public static string ComputeDeterministicHash(in MeshData mesh)
        {
            using (var sha = SHA256.Create())
            using (var stream = new System.IO.MemoryStream())
            {
                Span<byte> buf = stackalloc byte[16];
                BinaryPrimitives.WriteInt32LittleEndian(buf, mesh.SubmeshCount);
                stream.Write(buf.Slice(0, 4));

                WriteInt32(stream, buf, mesh.Vertices.Length);
                for (int i = 0; i < mesh.Vertices.Length; i++)
                {
                    WriteSingle(stream, buf, mesh.Vertices[i].X);
                    WriteSingle(stream, buf, mesh.Vertices[i].Y);
                    WriteSingle(stream, buf, mesh.Vertices[i].Z);
                }

                WriteInt32(stream, buf, mesh.Normals.Length);
                for (int i = 0; i < mesh.Normals.Length; i++)
                {
                    WriteSingle(stream, buf, mesh.Normals[i].X);
                    WriteSingle(stream, buf, mesh.Normals[i].Y);
                    WriteSingle(stream, buf, mesh.Normals[i].Z);
                }

                WriteInt32(stream, buf, mesh.Uvs.Length);
                for (int i = 0; i < mesh.Uvs.Length; i++)
                {
                    WriteSingle(stream, buf, mesh.Uvs[i].X);
                    WriteSingle(stream, buf, mesh.Uvs[i].Y);
                }

                WriteInt32(stream, buf, mesh.Colors.Length);
                for (int i = 0; i < mesh.Colors.Length; i++)
                {
                    stream.WriteByte(mesh.Colors[i].R);
                    stream.WriteByte(mesh.Colors[i].G);
                    stream.WriteByte(mesh.Colors[i].B);
                    stream.WriteByte(mesh.Colors[i].A);
                }

                WriteIntArray(stream, buf, mesh.Submesh0Triangles);
                WriteIntArray(stream, buf, mesh.Submesh1Triangles);
                if (mesh.Submesh2Triangles != null && mesh.Submesh2Triangles.Length > 0)
                {
                    WriteIntArray(stream, buf, mesh.Submesh2Triangles);
                }

                stream.Position = 0;
                byte[] hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static void AccumulateEdges(
            Vector3f[] vertices,
            int[] tris,
            Dictionary<((long, long, long), (long, long, long)), int> counts)
        {
            for (int i = 0; i < tris.Length; i += 3)
            {
                var a = Quantize(vertices[tris[i]]);
                var b = Quantize(vertices[tris[i + 1]]);
                var c = Quantize(vertices[tris[i + 2]]);
                AddDirEdge(counts, a, b);
                AddDirEdge(counts, b, c);
                AddDirEdge(counts, c, a);
            }
        }

        private static void AddDirEdge(
            Dictionary<((long, long, long), (long, long, long)), int> counts,
            (long, long, long) a,
            (long, long, long) b)
        {
            var key = (a, b);
            counts.TryGetValue(key, out int prev);
            counts[key] = prev + 1;
        }

        private static (long, long, long) Quantize(Vector3f v)
        {
            return (
                (long)Math.Round(v.X * 10000.0),
                (long)Math.Round(v.Y * 10000.0),
                (long)Math.Round(v.Z * 10000.0));
        }

        private static void WriteInt32(System.IO.Stream stream, Span<byte> buf, int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buf, value);
            stream.Write(buf.Slice(0, 4));
        }

        private static void WriteSingle(System.IO.Stream stream, Span<byte> buf, float value)
        {
            int bits = BitConverter.SingleToInt32Bits(value);
            BinaryPrimitives.WriteInt32LittleEndian(buf, bits);
            stream.Write(buf.Slice(0, 4));
        }

        private static void WriteIntArray(System.IO.Stream stream, Span<byte> buf, int[] values)
        {
            WriteInt32(stream, buf, values.Length);
            for (int i = 0; i < values.Length; i++)
            {
                WriteInt32(stream, buf, values[i]);
            }
        }
    }
}
