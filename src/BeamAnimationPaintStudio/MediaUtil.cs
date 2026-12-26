using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace Baps;

public class GifFrameData
{
    public ImageSource Image;
    public double Delay;
}

public static class MediaUtil
{
    /// <summary>
    /// 从文件流异步解码图片（避免按路径缓存旧图，供素材替换）。
    /// 返回的 BitmapImage 可立即赋给 Image.Source，解码完成后自动显示；失败时保持空白。
    /// </summary>
    public static ImageSource LoadImage(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            var bmp = new BitmapImage();
            _ = LoadIntoAsync(bmp, path);
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 异步解码图片，把像素完整解码成 SoftwareBitmapSource 后再返回；失败返回 null。
    /// BitmapImage.SetSourceAsync 完成时像素未必已经解码，赋给 Image 后仍可能在显示时
    /// 异步解码而闪一帧空白；SoftwareBitmapSource 是已解好的位图，可直接显示。
    /// 供逐帧预览使用。
    /// </summary>
    public static async Task<ImageSource> LoadImageAsync(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            var sb = await Task.Run(async () =>
            {
                byte[] bytes = await File.ReadAllBytesAsync(path);
                var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                using (var writer = new Windows.Storage.Streams.DataWriter(ms.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(bytes);
                    await writer.StoreAsync();
                    await writer.FlushAsync();
                }
                ms.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(ms);
                return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            });
            if (sb == null) return null;
            var src = new SoftwareBitmapSource();
            await src.SetBitmapAsync(sb);
            return src;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> LoadIntoAsync(BitmapImage bmp, string path)
    {
        try
        {
            byte[] bytes = await File.ReadAllBytesAsync(path);
            var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(ms.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
            }
            ms.Seek(0);
            await bmp.SetSourceAsync(ms);
            return true;
        }
        catch { return false; }
    }

    public static bool TryGetImageSize(string path, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] head = new byte[64];
            int n = fs.Read(head, 0, head.Length);
            if (n < 10) return false;

            // PNG
            if (head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47)
            {
                if (n < 24) return false;
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(16, 4));
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(20, 4));
                return width > 0 && height > 0;
            }
            // GIF
            if (head[0] == 'G' && head[1] == 'I' && head[2] == 'F')
            {
                width = head[6] | (head[7] << 8);
                height = head[8] | (head[9] << 8);
                return width > 0 && height > 0;
            }
            // BMP
            if (head[0] == 'B' && head[1] == 'M')
            {
                fs.Seek(18, SeekOrigin.Begin);
                byte[] b = new byte[8];
                if (fs.Read(b, 0, 8) < 8) return false;
                width = BitConverter.ToInt32(b, 0);
                height = Math.Abs(BitConverter.ToInt32(b, 4));
                return width > 0 && height > 0;
            }
            // JPEG
            if (head[0] == 0xFF && head[1] == 0xD8)
            {
                fs.Seek(2, SeekOrigin.Begin);
                while (true)
                {
                    int b0 = fs.ReadByte();
                    if (b0 < 0) return false;
                    if (b0 != 0xFF) continue;
                    int marker;
                    do { marker = fs.ReadByte(); } while (marker == 0xFF);
                    if (marker < 0) return false;
                    if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;
                    int hi = fs.ReadByte(), lo = fs.ReadByte();
                    if (lo < 0) return false;
                    int len = (hi << 8) | lo;
                    if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                    {
                        byte[] seg = new byte[5];
                        if (fs.Read(seg, 0, 5) < 5) return false;
                        height = (seg[1] << 8) | seg[2];
                        width = (seg[3] << 8) | seg[4];
                        return width > 0 && height > 0;
                    }
                    if (len < 2) return false;
                    fs.Seek(len - 2, SeekOrigin.Current);
                }
            }
            // WebP
            if (head[0] == 'R' && head[1] == 'I' && head[2] == 'F' && head[3] == 'F'
                && head[8] == 'W' && head[9] == 'E' && head[10] == 'B' && head[11] == 'P')
            {
                if (n >= 30 && head[12] == 'V' && head[13] == 'P' && head[14] == '8' && head[15] == 'X')
                {
                    width = 1 + (head[24] | (head[25] << 8) | (head[26] << 16));
                    height = 1 + (head[27] | (head[28] << 8) | (head[29] << 16));
                    return width > 0 && height > 0;
                }
                if (n >= 25 && head[12] == 'V' && head[13] == 'P' && head[14] == '8' && head[15] == ' ')
                {
                    width = (head[26] | (head[27] << 8)) & 0x3FFF;
                    height = (head[28] | (head[29] << 8)) & 0x3FFF;
                    return width > 0 && height > 0;
                }
                if (n >= 25 && head[12] == 'V' && head[13] == 'P' && head[14] == '8' && head[15] == 'L')
                {
                    int b0 = head[21], b1 = head[22], b2 = head[23], b3 = head[24];
                    int bits = b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
                    width = (bits & 0x3FFF) + 1;
                    height = ((bits >> 14) & 0x3FFF) + 1;
                    return width > 0 && height > 0;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>生成纯黑 PNG 画布（手写 PNG 编码，不依赖图像库）。</summary>
    public static bool CreateBlackCanvasPng(int width, int height, string path)
    {
        try
        {
            if (width <= 0 || height <= 0) return false;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            byte[] raw = new byte[(1 + width * 3) * height];
            // 每行第一字节为过滤器类型 0，其余像素为黑色 (0,0,0)，缓冲区默认 0 即可。
            using var ms = new MemoryStream();
            ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            WriteChunk(ms, "IHDR", Ihdr(width, height));
            using (var idat = new MemoryStream())
            {
                idat.WriteByte(0x78);
                idat.WriteByte(0x01);
                using (var deflate = new DeflateStream(idat, CompressionLevel.Optimal, leaveOpen: true))
                {
                    deflate.Write(raw, 0, raw.Length);
                }
                byte[] adler = new byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(adler, Adler32(raw));
                idat.Write(adler, 0, 4);
                WriteChunk(ms, "IDAT", idat.ToArray());
            }
            WriteChunk(ms, "IEND", Array.Empty<byte>());
            File.WriteAllBytes(path, ms.ToArray());
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] Ihdr(int w, int h)
    {
        byte[] d = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(0, 4), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(4, 4), (uint)h);
        d[8] = 8;  // bit depth
        d[9] = 2;  // color type RGB
        return d;
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        byte[] len = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len, 0, 4);
        byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes, 0, 4);
        s.Write(data, 0, data.Length);
        uint crc = Crc32(typeBytes, data);
        byte[] cb = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(cb, crc);
        s.Write(cb, 0, 4);
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        for (int i = 0; i < type.Length; i++) crc = UpdateCrc(crc, type[i]);
        for (int i = 0; i < data.Length; i++) crc = UpdateCrc(crc, data[i]);
        return crc ^ 0xFFFFFFFF;
    }

    private static uint Adler32(byte[] data)
    {
        uint a = 1, b = 0;
        for (int i = 0; i < data.Length; i++)
        {
            a = (a + data[i]) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }

    private static uint UpdateCrc(uint crc, byte b)
    {
        crc ^= b;
        for (int k = 0; k < 8; k++)
            crc = (crc & 1) != 0 ? (0xEDB88320 ^ (crc >> 1)) : (crc >> 1);
        return crc;
    }
}
