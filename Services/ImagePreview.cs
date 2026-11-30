using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace FS22ModSorter
{
    /// <summary>
    /// Extracts a mod's shop/icon image straight out of its zip and turns it into an
    /// Avalonia bitmap. DDS is decoded in-process (see <see cref="DdsDecoder"/>), so the
    /// app has no dependency on ImageMagick or any other external tool.
    /// </summary>
    public static class ImagePreview
    {
        public static byte[] ExtractEntry(string zipPath, string entryName)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var entry = zip.GetEntry(entryName);
                    if (entry == null) return null;
                    if (entry.Length <= 0 || entry.Length > 64 * 1024 * 1024) return null;

                    using (var stream = entry.Open())
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        return buffer.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public static Bitmap ToBitmap(byte[] data, string entryName)
        {
            if (data == null || data.Length == 0) return null;

            string ext = Path.GetExtension(entryName ?? string.Empty).ToLowerInvariant();

            if (ext == ".dds")
            {
                byte[] rgba;
                int width, height;
                if (!DdsDecoder.TryDecode(data, out rgba, out width, out height)) return null;

                int max = 512;
                if (width > max || height > max)
                {
                    double scale = Math.Min((double)max / width, (double)max / height);
                    int nw = Math.Max(1, (int)(width * scale));
                    int nh = Math.Max(1, (int)(height * scale));
                    rgba = Downscale(rgba, width, height, nw, nh);
                    width = nw;
                    height = nh;
                }

                return FromRgba(rgba, width, height);
            }

            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".webp")
            {
                try
                {
                    using (var stream = new MemoryStream(data))
                    {
                        return ScaleIfNeeded(new Bitmap(stream), 512);
                    }
                }
                catch
                {
                    return null;
                }
            }

            // Unknown extension: try DDS, then let Avalonia have a go.
            byte[] raw;
            int w, h;
            if (DdsDecoder.TryDecode(data, out raw, out w, out h))
            {
                return FromRgba(raw, w, h);
            }

            try
            {
                using (var stream = new MemoryStream(data))
                {
                    return ScaleIfNeeded(new Bitmap(stream), 512);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap ScaleIfNeeded(Bitmap bitmap, int max)
        {
            int width = bitmap.PixelSize.Width;
            int height = bitmap.PixelSize.Height;

            if (width <= max && height <= max) return bitmap;

            double scale = Math.Min((double)max / width, (double)max / height);
            int newWidth = Math.Max(1, (int)(width * scale));
            int newHeight = Math.Max(1, (int)(height * scale));

            Bitmap scaled = bitmap.CreateScaledBitmap(new PixelSize(newWidth, newHeight),
                                                       BitmapInterpolationMode.HighQuality);
            bitmap.Dispose();
            return scaled;
        }

        private static Bitmap FromRgba(byte[] rgba, int width, int height)
        {
            var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96),
                                              PixelFormat.Bgra8888, AlphaFormat.Unpremul);

            using (var buffer = bitmap.Lock())
            {
                int rowBytes = width * 4;
                var row = new byte[rowBytes];

                for (int y = 0; y < height; y++)
                {
                    int src = y * rowBytes;
                    for (int x = 0; x < width; x++)
                    {
                        row[x * 4] = rgba[src + x * 4 + 2];
                        row[x * 4 + 1] = rgba[src + x * 4 + 1];
                        row[x * 4 + 2] = rgba[src + x * 4];
                        row[x * 4 + 3] = rgba[src + x * 4 + 3];
                    }

                    Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, rowBytes);
                }
            }

            return bitmap;
        }

        public static byte[] Downscale(byte[] src, int sw, int sh, int dw, int dh)
        {
            var dst = new byte[dw * dh * 4];

            double xRatio = (double)sw / dw;
            double yRatio = (double)sh / dh;

            for (int y = 0; y < dh; y++)
            {
                int sy0 = (int)(y * yRatio);
                int sy1 = Math.Max(sy0 + 1, (int)((y + 1) * yRatio));
                if (sy1 > sh) sy1 = sh;

                for (int x = 0; x < dw; x++)
                {
                    int sx0 = (int)(x * xRatio);
                    int sx1 = Math.Max(sx0 + 1, (int)((x + 1) * xRatio));
                    if (sx1 > sw) sx1 = sw;

                    long sumR = 0, sumG = 0, sumB = 0, sumA = 0;
                    int count = 0;

                    for (int sy = sy0; sy < sy1; sy++)
                    {
                        int row = sy * sw;
                        for (int sx = sx0; sx < sx1; sx++)
                        {
                            int si = (row + sx) * 4;
                            int a = src[si + 3];
                            sumR += src[si] * a;
                            sumG += src[si + 1] * a;
                            sumB += src[si + 2] * a;
                            sumA += a;
                            count++;
                        }
                    }

                    int di = (y * dw + x) * 4;
                    if (sumA > 0)
                    {
                        dst[di] = (byte)(sumR / sumA);
                        dst[di + 1] = (byte)(sumG / sumA);
                        dst[di + 2] = (byte)(sumB / sumA);
                    }
                    dst[di + 3] = (byte)(sumA / Math.Max(1, count));
                }
            }

            return dst;
        }
    }
}
