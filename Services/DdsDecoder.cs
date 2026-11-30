using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;

namespace FS22ModSorter
{
    /// <summary>
    /// Minimal DDS decoder for FS22 mod icons and shop images. BC1/BC2/BC3/BC4/BC5/BC6/BC7
    /// blocks are decoded through the managed BCnEncoder library; uncompressed formats are
    /// handled here. No external tools or codecs are required.
    /// </summary>
    public static class DdsDecoder
    {
        public static bool TryDecode(byte[] data, out byte[] rgba, out int width, out int height)
        {
            rgba = null;
            width = 0;
            height = 0;

            if (data == null || data.Length < 128) return false;
            if (data[0] != 'D' || data[1] != 'D' || data[2] != 'S' || data[3] != ' ') return false;

            height = BitConverter.ToInt32(data, 12);
            width = BitConverter.ToInt32(data, 16);
            if (width <= 0 || height <= 0 || width > 8192 || height > 8192) return false;

            string fourCC = Encoding.ASCII.GetString(data, 84, 4);
            int pfFlags = BitConverter.ToInt32(data, 80);
            int rgbBits = BitConverter.ToInt32(data, 88);
            uint rMask = BitConverter.ToUInt32(data, 92);
            uint gMask = BitConverter.ToUInt32(data, 96);
            uint bMask = BitConverter.ToUInt32(data, 100);
            uint aMask = BitConverter.ToUInt32(data, 104);

            int offset = 128;

            if (fourCC == "DX10")
            {
                if (data.Length < 148) return false;
                int dxgi = BitConverter.ToInt32(data, 128);
                offset = 148;

                switch (dxgi)
                {
                    case 70: case 71: case 72: fourCC = "DXT1"; break;
                    case 73: case 74: case 75: fourCC = "DXT3"; break;
                    case 76: case 77: case 78: fourCC = "DXT5"; break;
                    case 79: case 80: fourCC = "BC4U"; break;
                    case 82: case 83: fourCC = "BC5U"; break;
                    case 94: case 95: fourCC = "BC6H"; break;
                    case 96: case 97: case 98: case 99: fourCC = "BC7"; break;
                    case 28: case 29: fourCC = "RGBA"; break;
                    case 87: case 88: fourCC = "BGRA"; break;
                    default: return false;
                }
            }

            CompressionFormat? format = null;
            switch (fourCC)
            {
                case "DXT1": format = (pfFlags == 1 || aMask != 0) ? CompressionFormat.Bc1WithAlpha : CompressionFormat.Bc1; break;
                case "DXT3": format = CompressionFormat.Bc2; break;
                case "DXT5": format = CompressionFormat.Bc3; break;
                case "ATI1":
                case "BC4U": format = CompressionFormat.Bc4; break;
                case "ATI2":
                case "BC5U": format = CompressionFormat.Bc5; break;
                case "BC6H": format = CompressionFormat.Bc6U; break;
                case "BC7": format = CompressionFormat.Bc7; break;
            }

            if (format.HasValue && TryDecodeBlocks(data, offset, width, height, format.Value, out rgba))
            {
                return true;
            }

            rgba = new byte[width * height * 4];

            if (fourCC == "DXT1")
            {
                return DecodeBc1(data, offset, rgba, width, height);
            }
            if (fourCC == "DXT3")
            {
                return DecodeBc2(data, offset, rgba, width, height);
            }
            if (fourCC == "DXT5")
            {
                return DecodeBc3(data, offset, rgba, width, height);
            }
            if (fourCC == "RGBA" || fourCC == "BGRA" || fourCC == "\0\0\0" || fourCC == "    ")
            {
                return DecodeUncompressed(data, offset, rgba, width, height, rgbBits, rMask, gMask, bMask, aMask,
                                          fourCC == "BGRA");
            }

            return false;
        }

        private static bool TryDecodeBlocks(byte[] data, int offset, int width, int height,
                                            CompressionFormat format, out byte[] rgba)
        {
            rgba = null;

            try
            {
                var decoder = new BcDecoder();
                using (var stream = new MemoryStream(data, offset, data.Length - offset))
                {
                    var pixels = decoder.DecodeRaw(stream, width, height, format);
                    if (pixels == null || pixels.Length < width * height) return false;

                    rgba = new byte[width * height * 4];
                    for (int i = 0; i < width * height; i++)
                    {
                        var pixel = pixels[i];
                        rgba[i * 4] = pixel.r;
                        rgba[i * 4 + 1] = pixel.g;
                        rgba[i * 4 + 2] = pixel.b;
                        rgba[i * 4 + 3] = pixel.a;
                    }

                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool DecodeBc1(byte[] src, int offset, byte[] dst, int width, int height)
        {
            int blocksX = (width + 3) / 4;
            int blocksY = (height + 3) / 4;
            if (src.Length < offset + blocksX * blocksY * 8) return false;

            int pos = offset;
            for (int by = 0; by < blocksY; by++)
            {
                for (int bx = 0; bx < blocksX; bx++)
                {
                    ushort c0 = BitConverter.ToUInt16(src, pos);
                    ushort c1 = BitConverter.ToUInt16(src, pos + 2);
                    uint bits = BitConverter.ToUInt32(src, pos + 4);
                    pos += 8;

                    byte[] colors = new byte[16];
                    Colors565(c0, colors, 0);
                    Colors565(c1, colors, 4);

                    if (c0 > c1)
                    {
                        colors[8] = (byte)((2 * colors[0] + colors[4]) / 3);
                        colors[9] = (byte)((2 * colors[1] + colors[5]) / 3);
                        colors[10] = (byte)((2 * colors[2] + colors[6]) / 3);
                        colors[11] = 255;
                        colors[12] = (byte)((colors[0] + 2 * colors[4]) / 3);
                        colors[13] = (byte)((colors[1] + 2 * colors[5]) / 3);
                        colors[14] = (byte)((colors[2] + 2 * colors[6]) / 3);
                        colors[15] = 255;
                    }
                    else
                    {
                        colors[8] = (byte)((colors[0] + colors[4]) / 2);
                        colors[9] = (byte)((colors[1] + colors[5]) / 2);
                        colors[10] = (byte)((colors[2] + colors[6]) / 2);
                        colors[11] = 255;
                        colors[12] = 0;
                        colors[13] = 0;
                        colors[14] = 0;
                        colors[15] = 0;
                    }

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int index = (int)((bits >> (2 * (py * 4 + px))) & 3);
                            int x = bx * 4 + px;
                            int y = by * 4 + py;
                            if (x >= width || y >= height) continue;

                            int di = (y * width + x) * 4;
                            dst[di] = colors[index * 4];
                            dst[di + 1] = colors[index * 4 + 1];
                            dst[di + 2] = colors[index * 4 + 2];
                            dst[di + 3] = colors[index * 4 + 3];
                        }
                    }
                }
            }

            return true;
        }

        private static bool DecodeBc2(byte[] src, int offset, byte[] dst, int width, int height)
        {
            int blocksX = (width + 3) / 4;
            int blocksY = (height + 3) / 4;
            if (src.Length < offset + blocksX * blocksY * 16) return false;

            int pos = offset;
            for (int by = 0; by < blocksY; by++)
            {
                for (int bx = 0; bx < blocksX; bx++)
                {
                    int alphaPos = pos;
                    int colorPos = pos + 8;
                    pos += 16;

                    ushort c0 = BitConverter.ToUInt16(src, colorPos);
                    ushort c1 = BitConverter.ToUInt16(src, colorPos + 2);
                    uint bits = BitConverter.ToUInt32(src, colorPos + 4);

                    byte[] colors = new byte[16];
                    Colors565(c0, colors, 0);
                    Colors565(c1, colors, 4);
                    for (int i = 0; i < 3; i++)
                    {
                        colors[8 + i] = (byte)((2 * colors[i] + colors[4 + i]) / 3);
                        colors[12 + i] = (byte)((colors[i] + 2 * colors[4 + i]) / 3);
                    }
                    colors[11] = 255;
                    colors[15] = 255;

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int index = (int)((bits >> (2 * (py * 4 + px))) & 3);
                            int x = bx * 4 + px;
                            int y = by * 4 + py;
                            if (x >= width || y >= height) continue;

                            int p = py * 4 + px;
                            int nibble = src[alphaPos + p / 2];
                            int alpha = ((p % 2) == 0) ? (nibble & 0x0F) : (nibble >> 4);
                            alpha *= 17;

                            int di = (y * width + x) * 4;
                            dst[di] = colors[index * 4];
                            dst[di + 1] = colors[index * 4 + 1];
                            dst[di + 2] = colors[index * 4 + 2];
                            dst[di + 3] = (byte)alpha;
                        }
                    }
                }
            }

            return true;
        }

        private static bool DecodeBc3(byte[] src, int offset, byte[] dst, int width, int height)
        {
            int blocksX = (width + 3) / 4;
            int blocksY = (height + 3) / 4;
            if (src.Length < offset + blocksX * blocksY * 16) return false;

            int pos = offset;
            for (int by = 0; by < blocksY; by++)
            {
                for (int bx = 0; bx < blocksX; bx++)
                {
                    int alphaPos = pos;
                    int colorPos = pos + 8;
                    pos += 16;

                    byte a0 = src[alphaPos];
                    byte a1 = src[alphaPos + 1];
                    ulong alphaBits = 0;
                    for (int i = 0; i < 6; i++) alphaBits |= (ulong)src[alphaPos + 2 + i] << (8 * i);

                    byte[] alphas = new byte[8];
                    alphas[0] = a0;
                    alphas[1] = a1;
                    if (a0 > a1)
                    {
                        for (int i = 1; i <= 6; i++)
                            alphas[i + 1] = (byte)(((7 - i) * a0 + i * a1) / 7);
                    }
                    else
                    {
                        for (int i = 1; i <= 4; i++)
                            alphas[i + 1] = (byte)(((5 - i) * a0 + i * a1) / 5);
                        alphas[6] = 0;
                        alphas[7] = 255;
                    }

                    ushort c0 = BitConverter.ToUInt16(src, colorPos);
                    ushort c1 = BitConverter.ToUInt16(src, colorPos + 2);
                    uint bits = BitConverter.ToUInt32(src, colorPos + 4);

                    byte[] colors = new byte[16];
                    Colors565(c0, colors, 0);
                    Colors565(c1, colors, 4);
                    for (int i = 0; i < 3; i++)
                    {
                        colors[8 + i] = (byte)((2 * colors[i] + colors[4 + i]) / 3);
                        colors[12 + i] = (byte)((colors[i] + 2 * colors[4 + i]) / 3);
                    }
                    colors[11] = 255;
                    colors[15] = 255;

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int p = py * 4 + px;
                            int index = (int)((bits >> (2 * p)) & 3);
                            int alphaIndex = (int)((alphaBits >> (3 * p)) & 7);

                            int x = bx * 4 + px;
                            int y = by * 4 + py;
                            if (x >= width || y >= height) continue;

                            int di = (y * width + x) * 4;
                            dst[di] = colors[index * 4];
                            dst[di + 1] = colors[index * 4 + 1];
                            dst[di + 2] = colors[index * 4 + 2];
                            dst[di + 3] = alphas[alphaIndex];
                        }
                    }
                }
            }

            return true;
        }

        private static bool DecodeUncompressed(byte[] src, int offset, byte[] dst, int width, int height,
                                               int rgbBits, uint rMask, uint gMask, uint bMask, uint aMask, bool forceBgra)
        {
            int bytesPerPixel = rgbBits / 8;
            if (bytesPerPixel < 3) bytesPerPixel = (forceBgra ? 4 : 3);

            long needed = (long)offset + (long)width * height * bytesPerPixel;
            if (src.Length < needed) return false;

            if (rMask == 0 && gMask == 0 && bMask == 0)
            {
                if (bytesPerPixel == 4)
                {
                    rMask = forceBgra ? 0x00FF0000u : 0x000000FFu;
                    gMask = 0x0000FF00u;
                    bMask = forceBgra ? 0x000000FFu : 0x00FF0000u;
                    aMask = 0xFF000000u;
                }
                else
                {
                    rMask = 0x00FF0000u;
                    gMask = 0x0000FF00u;
                    bMask = 0x000000FFu;
                }
            }

            int p = offset;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    uint pixel = 0;
                    for (int b = 0; b < bytesPerPixel; b++) pixel |= (uint)src[p++] << (8 * b);

                    int di = (y * width + x) * 4;
                    dst[di] = Extract(pixel, rMask);
                    dst[di + 1] = Extract(pixel, gMask);
                    dst[di + 2] = Extract(pixel, bMask);
                    dst[di + 3] = aMask == 0 ? (byte)255 : Extract(pixel, aMask);
                }
            }

            return true;
        }

        private static byte Extract(uint pixel, uint mask)
        {
            if (mask == 0) return 255;

            int shift = 0;
            while (((mask >> shift) & 1) == 0) shift++;

            uint max = mask >> shift;
            uint value = (pixel & mask) >> shift;
            return (byte)(value * 255 / max);
        }

        private static void Colors565(ushort color, byte[] dst, int index)
        {
            int r = (color >> 11) & 0x1F;
            int g = (color >> 5) & 0x3F;
            int b = color & 0x1F;

            dst[index] = (byte)(r * 255 / 31);
            dst[index + 1] = (byte)(g * 255 / 63);
            dst[index + 2] = (byte)(b * 255 / 31);
            dst[index + 3] = 255;
        }

        public static void WriteBmp(string path, byte[] rgba, int width, int height)
        {
            int rowSize = width * 4;
            int dataSize = rowSize * height;

            using (var stream = File.Create(path))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)'B');
                writer.Write((byte)'M');
                writer.Write(54 + dataSize);
                writer.Write(0);
                writer.Write(54);
                writer.Write(40);
                writer.Write(width);
                writer.Write(height);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(0);
                writer.Write(dataSize);
                writer.Write(2835);
                writer.Write(2835);
                writer.Write(0);
                writer.Write(0);

                for (int y = height - 1; y >= 0; y--)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int i = (y * width + x) * 4;
                        writer.Write(rgba[i + 2]);
                        writer.Write(rgba[i + 1]);
                        writer.Write(rgba[i]);
                        writer.Write(rgba[i + 3]);
                    }
                }
            }
        }
    }
}
