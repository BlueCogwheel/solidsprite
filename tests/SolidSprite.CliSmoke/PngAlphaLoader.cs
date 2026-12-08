using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using SolidSprite.Core;

namespace SolidSprite.CliSmoke
{
    internal static class PngAlphaLoader
    {
        public static PixelMask CropBottomUp(in PixelMask full, int rectX, int rectY, int spriteW, int spriteH)
        {
            byte[] cropped = new byte[spriteW * spriteH];
            for (int y = 0; y < spriteH; y++)
            {
                Buffer.BlockCopy(full.Alpha, (rectY + y) * full.Width + rectX, cropped, y * spriteW, spriteW);
            }
            return new PixelMask(spriteW, spriteH, cropped);
        }

        public static PixelMask LoadBottomUpAlpha(string pngPath)
        {
            byte[] bytes = File.ReadAllBytes(pngPath);
            if (bytes.Length < 8 ||
                bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
            {
                throw new InvalidDataException($"Not a valid PNG file: {pngPath}");
            }

            int width = 0;
            int height = 0;
            byte bitDepth = 0;
            byte colorType = 0;
            byte[]? plte = null;
            byte[]? trns = null;
            using var idat = new MemoryStream();

            int pos = 8;
            while (pos + 8 <= bytes.Length)
            {
                int len = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(pos, 4));
                string chunkType = System.Text.Encoding.ASCII.GetString(bytes, pos + 4, 4);
                int dataStart = pos + 8;

                if (chunkType == "IHDR")
                {
                    width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(dataStart, 4));
                    height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(dataStart + 4, 4));
                    bitDepth = bytes[dataStart + 8];
                    colorType = bytes[dataStart + 9];
                    if (bitDepth != 8 && !(colorType == 3 && (bitDepth == 1 || bitDepth == 2 || bitDepth == 4)))
                    {
                        throw new NotSupportedException($"Unsupported PNG bitDepth={bitDepth}, colorType={colorType} in {pngPath}.");
                    }
                }
                else if (chunkType == "PLTE")
                {
                    plte = bytes.AsSpan(dataStart, len).ToArray();
                }
                else if (chunkType == "tRNS")
                {
                    trns = bytes.AsSpan(dataStart, len).ToArray();
                }
                else if (chunkType == "IDAT")
                {
                    idat.Write(bytes, dataStart, len);
                }
                else if (chunkType == "IEND")
                {
                    break;
                }

                pos = dataStart + len + 4;
            }

            int channels = colorType switch
            {
                0 => 1,
                2 => 3,
                3 => 1,
                4 => 2,
                6 => 4,
                _ => throw new NotSupportedException($"Unsupported PNG colorType {colorType} in {pngPath}")
            };

            idat.Position = 2; // Skip 2-byte zlib CMF/FLG header for DeflateStream
            byte[] raw;
            using (var deflate = new DeflateStream(idat, CompressionMode.Decompress))
            using (var ms = new MemoryStream())
            {
                deflate.CopyTo(ms);
                raw = ms.ToArray();
            }

            int bitsPerPixel = bitDepth * channels;
            int bpp = Math.Max(1, (bitsPerPixel + 7) >> 3);
            int stride = (width * bitsPerPixel + 7) >> 3;
            byte[] prevRow = new byte[stride];
            byte[] currRow = new byte[stride];
            byte[] alphaBottomUp = new byte[width * height];

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * (stride + 1);
                byte filter = raw[rowOffset];
                for (int i = 0; i < stride; i++)
                {
                    byte x = raw[rowOffset + 1 + i];
                    byte a = i >= bpp ? currRow[i - bpp] : (byte)0;
                    byte b = prevRow[i];
                    byte c = i >= bpp ? prevRow[i - bpp] : (byte)0;

                    currRow[i] = filter switch
                    {
                        0 => x,
                        1 => (byte)(x + a),
                        2 => (byte)(x + b),
                        3 => (byte)(x + ((a + b) >> 1)),
                        4 => (byte)(x + Paeth(a, b, c)),
                        _ => throw new InvalidDataException($"Invalid PNG filter {filter}")
                    };
                }

                int dstY = height - 1 - y;
                int dstRow = dstY * width;
                for (int x = 0; x < width; x++)
                {
                    byte alpha;
                    if (colorType == 6)
                    {
                        alpha = currRow[x * 4 + 3];
                    }
                    else if (colorType == 4)
                    {
                        alpha = currRow[x * 2 + 1];
                    }
                    else if (colorType == 3)
                    {
                        int palIdx = ReadPaletteIndex(currRow, x, bitDepth);
                        alpha = (trns != null && palIdx < trns.Length) ? trns[palIdx] : (byte)255;
                    }
                    else
                    {
                        alpha = 255;
                    }
                    alphaBottomUp[dstRow + x] = alpha;
                }

                Buffer.BlockCopy(currRow, 0, prevRow, 0, stride);
            }

            return new PixelMask(width, height, alphaBottomUp);
        }

        private static int ReadPaletteIndex(byte[] row, int x, byte bitDepth)
        {
            return bitDepth switch
            {
                8 => row[x],
                4 => (row[x >> 1] >> (4 * (1 - (x & 1)))) & 0x0F,
                2 => (row[x >> 2] >> (2 * (3 - (x & 3)))) & 0x03,
                1 => (row[x >> 3] >> (7 - (x & 7))) & 0x01,
                _ => 0
            };
        }

        private static byte Paeth(byte a, byte b, byte c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a);
            int pb = Math.Abs(p - b);
            int pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc) return a;
            if (pb <= pc) return b;
            return c;
        }
    }
}
