using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Baps;

/// <summary>
/// 主页工程封面：保存工程时把 UV 与所有可见图层（含对称映射、动图首帧）按卡片缩略图的构图合成成一张小的静态 PNG（cover.png）。
/// 主页卡片直接加载这张小图，避免每次进主页都解码整张 UV 与大图素材。
/// </summary>
public static class CoverService
{
    public const string FileName = "cover.png";

    // 与主页卡片缩略图内部区域一致的 2 倍尺寸（卡片 326×180 DIP，内部 324×178 DIP）。
    public const int Width = 648;
    public const int Height = 356;

    private const int MaxLayerDecodeSide = 1024;

    public static string PathFor(string projectDir) =>
        string.IsNullOrWhiteSpace(projectDir) ? "" : Path.Combine(projectDir, FileName);

    /// <summary>
    /// 生成 cover.png（同步等待；解码与合成在后台线程执行，避免阻塞 UI 线程的异步续体，
    /// 同时在关闭窗口保存时也保证文件写完）。失败时静默忽略并保留旧封面。
    /// </summary>
    public static void Generate(Project project, string projectDir)
    {
        try
        {
            if (project == null || string.IsNullOrWhiteSpace(projectDir)) return;
            if (project.CanvasWidth <= 0 || project.CanvasHeight <= 0) return;
            if (!Directory.Exists(projectDir)) return;
            Task.Run(async () => await RenderAsync(project, projectDir)).GetAwaiter().GetResult();
        }
        catch { }
    }

    private sealed class Pixels
    {
        public int W;
        public int H;
        public byte[] Data;
    }

    private sealed class LayerJob
    {
        public string SourcePath;
        public double X, Y, W, H;
        public double Rotation;
        public double Opacity;
        public bool FlipH, FlipV;
    }

    private static async Task RenderAsync(Project project, string projectDir)
    {
        double cw = project.CanvasWidth, ch = project.CanvasHeight;
        double scale = Math.Min(Width / cw, Height / ch);
        int sw = Math.Max(1, (int)Math.Round(cw * scale));
        int sh = Math.Max(1, (int)Math.Round(ch * scale));

        // 背景（与卡片缩略图底色一致）。
        byte[] cover = new byte[Width * Height * 4];
        for (int i = 0; i < cover.Length; i += 4)
        {
            cover[i] = 0x11;      // B
            cover[i + 1] = 0x0F;  // G
            cover[i + 2] = 0x0E;  // R
            cover[i + 3] = 0xFF;  // A
        }

        // 画布区域：黑底。
        byte[] stage = new byte[sw * sh * 4];
        for (int i = 0; i < stage.Length; i += 4) stage[i + 3] = 0xFF;

        string uvPath = Path.Combine(projectDir, project.UvFile ?? "");
        if (File.Exists(uvPath))
        {
            var uv = await DecodeAsync(uvPath, sw, sh, 0);
            if (uv != null) DrawStretch(stage, sw, sh, uv, 0, 0, sw, sh, 1.0);
        }

        var jobs = new List<LayerJob>();
        foreach (var l in project.Layers ?? new List<Layer>())
        {
            if (l == null || !l.Visible) continue;
            AddJob(jobs, l, sw, sh, projectDir);
            if (SymmetryUtil.IsMapActive(l))
            {
                var mirrored = SymmetryUtil.MirroredLayer(l, keepId: true);
                if (mirrored != null) AddJob(jobs, mirrored, sw, sh, projectDir);
            }
        }

        foreach (var job in jobs)
        {
            if (string.IsNullOrWhiteSpace(job.SourcePath)) continue;
            double dw = Math.Max(2, job.W), dh = Math.Max(2, job.H);
            int decW = Math.Max(1, (int)Math.Ceiling(dw));
            int decH = Math.Max(1, (int)Math.Ceiling(dh));
            if (Math.Max(decW, decH) > MaxLayerDecodeSide)
            {
                double k = (double)MaxLayerDecodeSide / Math.Max(decW, decH);
                decW = Math.Max(1, (int)Math.Round(decW * k));
                decH = Math.Max(1, (int)Math.Round(decH * k));
            }
            var px = await DecodeAsync(job.SourcePath, decW, decH, 0);
            if (px == null) continue;
            DrawLayer(stage, sw, sh, px, job.X, job.Y, dw, dh, job.Rotation, job.FlipH, job.FlipV, job.Opacity);
        }

        int ox = (Width - sw) / 2;
        int oy = (Height - sh) / 2;
        for (int y = 0; y < sh; y++)
        {
            int sy = oy + y;
            if (sy < 0 || sy >= Height) continue;
            System.Buffer.BlockCopy(stage, y * sw * 4, cover, (sy * Width + ox) * 4, sw * 4);
        }

        await WritePngAsync(PathFor(projectDir), cover, Width, Height);
    }

    private static void AddJob(List<LayerJob> jobs, Layer l, int sw, int sh, string projectDir)
    {
        string src = ThumbSourcePath(l, projectDir);
        if (string.IsNullOrWhiteSpace(src)) return;
        jobs.Add(new LayerJob
        {
            SourcePath = src,
            X = l.X * sw,
            Y = l.Y * sh,
            W = l.Width * sw,
            H = l.Height * sh,
            Rotation = l.Rotation,
            Opacity = Math.Clamp(l.Opacity, 0, 1),
            FlipH = l.FlipH,
            FlipV = l.FlipV,
        });
    }

    private static string ThumbSourcePath(Layer l, string projectDir)
    {
        if (l == null) return "";
        if (!string.IsNullOrWhiteSpace(l.PreviewPath) && File.Exists(l.PreviewPath)) return l.PreviewPath;
        string src = l.SourcePath ?? "";
        if (string.IsNullOrWhiteSpace(src) || !File.Exists(src)) return "";
        string ext = Path.GetExtension(src);
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
            return src;
        // 动图/视频：优先复用已抽出的首帧预览，没有则解码源文件首帧。
        string frame = FirstPreviewFrame(l.Id, projectDir);
        return string.IsNullOrWhiteSpace(frame) ? src : frame;
    }

    private static string FirstPreviewFrame(string layerId, string projectDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(layerId) || string.IsNullOrWhiteSpace(projectDir)) return "";
            string dir = Path.Combine(projectDir, "preview_frames", layerId);
            if (!Directory.Exists(dir)) return "";
            string first = null;
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                string e = Path.GetExtension(f);
                if (!e.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !e.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) &&
                    !e.Equals(".png", StringComparison.OrdinalIgnoreCase)) continue;
                if (first == null || string.CompareOrdinal(Path.GetFileName(f), Path.GetFileName(first)) < 0) first = f;
            }
            return first ?? "";
        }
        catch { return ""; }
    }

    private static async Task<Pixels> DecodeAsync(string path, int scaledW, int scaledH, int frameIndex)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            byte[] bytes = await File.ReadAllBytesAsync(path);
            var ms = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ms.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
            }
            ms.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ms);
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(1, scaledW),
                ScaledHeight = (uint)Math.Max(1, scaledH),
                InterpolationMode = BitmapInterpolationMode.Linear,
            };
            SoftwareBitmap sb;
            if (decoder.FrameCount > 1 && frameIndex >= 0)
            {
                var frame = await decoder.GetFrameAsync(0);
                sb = await frame.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            }
            else
            {
                sb = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            }
            int w = sb.PixelWidth, h = sb.PixelHeight;
            if (w <= 0 || h <= 0) return null;
            byte[] data = new byte[w * h * 4];
            var buffer = new Windows.Storage.Streams.Buffer((uint)data.Length);
            sb.CopyToBuffer(buffer);
            using (var reader = DataReader.FromBuffer(buffer))
            {
                reader.ReadBytes(data);
            }
            return new Pixels { W = w, H = h, Data = data };
        }
        catch
        {
            return null;
        }
    }

    private static void DrawStretch(byte[] dst, int dstW, int dstH, Pixels src, double ox, double oy, double w, double h, double opacity)
    {
        if (src == null || w <= 0 || h <= 0) return;
        int x0 = Math.Max(0, (int)Math.Floor(ox));
        int y0 = Math.Max(0, (int)Math.Floor(oy));
        int x1 = Math.Min(dstW, (int)Math.Ceiling(ox + w));
        int y1 = Math.Min(dstH, (int)Math.Ceiling(oy + h));
        float op = (float)Math.Clamp(opacity, 0, 1);
        for (int y = y0; y < y1; y++)
        {
            double v = (y + 0.5 - oy) / h;
            if (v < 0 || v >= 1) continue;
            double syf = v * src.H - 0.5;
            for (int x = x0; x < x1; x++)
            {
                double u = (x + 0.5 - ox) / w;
                if (u < 0 || u >= 1) continue;
                double sxf = u * src.W - 0.5;
                SampleBilinear(src, sxf, syf, out float b, out float g, out float r, out float a);
                int di = (y * dstW + x) * 4;
                float sa = a * op;
                float inv = 1 - sa;
                dst[di] = (byte)Math.Clamp(b * op + dst[di] * inv, 0, 255);
                dst[di + 1] = (byte)Math.Clamp(g * op + dst[di + 1] * inv, 0, 255);
                dst[di + 2] = (byte)Math.Clamp(r * op + dst[di + 2] * inv, 0, 255);
            }
        }
    }

    private static void DrawLayer(byte[] stage, int sw, int sh, Pixels src, double ox, double oy, double w, double h,
        double rotation, bool flipH, bool flipV, double opacity)
    {
        if (src == null || opacity <= 0 || w <= 0 || h <= 0) return;
        double rad = rotation * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        double cx = ox + w / 2.0, cy = oy + h / 2.0;
        double ex = Math.Abs(w / 2 * cos) + Math.Abs(h / 2 * sin);
        double ey = Math.Abs(w / 2 * sin) + Math.Abs(h / 2 * cos);
        int x0 = Math.Max(0, (int)Math.Floor(cx - ex - 1));
        int x1 = Math.Min(sw, (int)Math.Ceiling(cx + ex + 1));
        int y0 = Math.Max(0, (int)Math.Floor(cy - ey - 1));
        int y1 = Math.Min(sh, (int)Math.Ceiling(cy + ey + 1));
        float op = (float)Math.Clamp(opacity, 0, 1);
        for (int py = y0; py < y1; py++)
        {
            double dy = py + 0.5 - cy;
            for (int px = x0; px < x1; px++)
            {
                double dx = px + 0.5 - cx;
                // RotateTransform 顺时针为正：屏幕坐标 y 向下，正向矩阵 [cos,-sin; sin,cos]，取逆变换。
                double u = dx * cos + dy * sin;
                double v = -dx * sin + dy * cos;
                double lx = u + w / 2.0, ly = v + h / 2.0;
                if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
                if (flipH) lx = w - lx;
                if (flipV) ly = h - ly;
                if (lx >= w) lx = w - 1e-6;
                if (ly >= h) ly = h - 1e-6;
                if (lx < 0) lx = 0;
                if (ly < 0) ly = 0;
                double sxf = lx / w * src.W - 0.5;
                double syf = ly / h * src.H - 0.5;
                SampleBilinear(src, sxf, syf, out float b, out float g, out float r, out float a);
                int di = (py * sw + px) * 4;
                float sa = a * op;
                float inv = 1 - sa;
                stage[di] = (byte)Math.Clamp(b * op + stage[di] * inv, 0, 255);
                stage[di + 1] = (byte)Math.Clamp(g * op + stage[di + 1] * inv, 0, 255);
                stage[di + 2] = (byte)Math.Clamp(r * op + stage[di + 2] * inv, 0, 255);
            }
        }
    }

    private static void SampleBilinear(Pixels src, double x, double y, out float b, out float g, out float r, out float a)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        int cx0 = Math.Min(src.W - 1, Math.Max(0, x0));
        int cy0 = Math.Min(src.H - 1, Math.Max(0, y0));
        int cx1 = Math.Min(src.W - 1, Math.Max(0, x0 + 1));
        int cy1 = Math.Min(src.H - 1, Math.Max(0, y0 + 1));
        float w00 = (float)((1 - fx) * (1 - fy));
        float w10 = (float)(fx * (1 - fy));
        float w01 = (float)((1 - fx) * fy);
        float w11 = (float)(fx * fy);
        byte[] d = src.Data;
        int i00 = (cy0 * src.W + cx0) * 4;
        int i10 = (cy0 * src.W + cx1) * 4;
        int i01 = (cy1 * src.W + cx0) * 4;
        int i11 = (cy1 * src.W + cx1) * 4;
        b = d[i00] * w00 + d[i10] * w10 + d[i01] * w01 + d[i11] * w11;
        g = d[i00 + 1] * w00 + d[i10 + 1] * w10 + d[i01 + 1] * w01 + d[i11 + 1] * w11;
        r = d[i00 + 2] * w00 + d[i10 + 2] * w10 + d[i01 + 2] * w01 + d[i11 + 2] * w11;
        a = (d[i00 + 3] * w00 + d[i10 + 3] * w10 + d[i01 + 3] * w01 + d[i11 + 3] * w11) / 255f;
    }

    private static async Task WritePngAsync(string path, byte[] pixels, int w, int h)
    {
        var ms = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ms);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)w, (uint)h, 96, 96, pixels);
        await encoder.FlushAsync();
        ms.Seek(0);
        uint size = (uint)ms.Size;
        byte[] bytes = new byte[size];
        using (var reader = new DataReader(ms.GetInputStreamAt(0)))
        {
            await reader.LoadAsync(size);
            reader.ReadBytes(bytes);
        }
        string dir = Path.GetDirectoryName(path) ?? "";
        string temp = Path.Combine(dir, "cover." + Guid.NewGuid().ToString("N") + ".tmp");
        await File.WriteAllBytesAsync(temp, bytes);
        try
        {
            File.Move(temp, path, true);
        }
        catch
        {
            try { File.Delete(temp); } catch { }
            throw;
        }
    }
}
