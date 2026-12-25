using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Baps;

/// <summary>
/// 绘制图层像素引擎：在整张画布尺寸的 PNG 上操作（BGRA32 内存），
/// 实现笔刷/橡皮/直线/矩形/椭圆/文字/油漆桶填充。
/// </summary>
public static class PaintEngine
{
    public static byte[] NewCanvas(int width, int height, bool black = false)
    {
        var px = new byte[width * height * 4];
        if (black)
        {
            for (int i = 0; i < px.Length; i += 4)
            {
                px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 255;
            }
        }
        return px;
    }

    public static bool CreateCanvasFile(int width, int height, string path, bool black = false)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            SavePng(NewCanvas(width, height, black), width, height, path);
            return true;
        }
        catch { return false; }
    }

    public static byte[] LoadPng(string path, out int width, out int height)
    {
        width = 0; height = 0;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            // 从文件流解码：避免 WPF 按 URI 缓存图片，导致同一路径文件被改写后仍读回旧像素。
            using var fs = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var frame = dec.Frames[0];
            var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var px = new byte[w * h * 4];
            conv.CopyPixels(px, w * 4, 0);
            width = w; height = h;
            return px;
        }
        catch { return null; }
    }

    public static void SavePng(byte[] px, int width, int height, string path)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, px, width * 4)));
        enc.Save(fs);
    }

    private static void BlendPixel(byte[] px, int w, int h, int x, int y, Color c, double coverage)
    {
        if (x < 0 || y < 0 || x >= w || y >= h || coverage <= 0) return;
        coverage = Math.Min(1, coverage);
        int i = (y * w + x) * 4;
        double sa = (c.A / 255.0) * coverage;
        double srcA = sa;
        double dstA = px[i + 3] / 255.0;
        double outA = srcA + dstA * (1 - srcA);
        if (outA <= 1e-6) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0; return; }
        px[i] = (byte)Math.Round((c.B * srcA + px[i] * dstA * (1 - srcA)) / outA);
        px[i + 1] = (byte)Math.Round((c.G * srcA + px[i + 1] * dstA * (1 - srcA)) / outA);
        px[i + 2] = (byte)Math.Round((c.R * srcA + px[i + 2] * dstA * (1 - srcA)) / outA);
        px[i + 3] = (byte)Math.Round(outA * 255);
    }

    private static void ErasePixel(byte[] px, int w, int h, int x, int y, double strength)
    {
        if (x < 0 || y < 0 || x >= w || y >= h || strength <= 0) return;
        int i = (y * w + x) * 4;
        int a = (int)Math.Round(px[i + 3] * (1 - Math.Min(1, strength)));
        px[i + 3] = (byte)Math.Max(0, a);
        if (px[i + 3] == 0) { px[i] = px[i + 1] = px[i + 2] = 0; }
    }

    private static void DrawDisk(byte[] px, int w, int h, double cx, double cy, double radius, Color c, bool erase)
    {
        int x0 = (int)Math.Floor(cx - radius - 1), x1 = (int)Math.Ceiling(cx + radius + 1);
        int y0 = (int)Math.Floor(cy - radius - 1), y1 = (int)Math.Ceiling(cy + radius + 1);
        for (int y = Math.Max(0, y0); y <= Math.Min(h - 1, y1); y++)
            for (int x = Math.Max(0, x0); x <= Math.Min(w - 1, x1); x++)
            {
                double d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
                double cov = Math.Clamp(radius + 0.5 - d, 0, 1);
                if (cov <= 0) continue;
                if (erase) ErasePixel(px, w, h, x, y, cov); else BlendPixel(px, w, h, x, y, c, cov);
            }
    }

    public static bool StrokeFile(string path, int w, int h, Color color, double thickness, IReadOnlyList<Point> points, bool erase)
    {
        var px = LoadPng(path, out int lw, out int lh);
        if (px == null || lw != w || lh != h)
        {
            px = NewCanvas(w, h);
            lw = w; lh = h;
        }
        if (points == null || points.Count == 0) { SavePng(px, w, h, path); return true; }
        double radius = Math.Max(0.5, thickness / 2.0);
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            if (i == 0) { DrawDisk(px, w, h, a.X, a.Y, radius, color, erase); continue; }
            var b = points[i - 1];
            double dx = a.X - b.X, dy = a.Y - b.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int steps = Math.Max(1, (int)Math.Ceiling(dist / Math.Max(0.35, radius / 2.5)));
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                DrawDisk(px, w, h, b.X + dx * t, b.Y + dy * t, radius, color, erase);
            }
        }
        SavePng(px, w, h, path);
        return true;
    }

    private static byte[] RenderOverlay(int w, int h, byte[] basePx, Action<DrawingContext> draw)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (basePx != null)
            {
                var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, basePx, w * 4);
                bmp.Freeze();
                dc.DrawImage(bmp, new Rect(0, 0, w, h));
            }
            draw(dc);
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var conv = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        return px;
    }

    private static Brush BrushFor(Color c) => new SolidColorBrush(c);

    public static bool LineFile(string path, int w, int h, Color color, double thickness, Point a, Point b)
    {
        var px = LoadPng(path, out int lw, out int lh) ?? NewCanvas(w, h);
        var outPx = RenderOverlay(w, h, px, dc =>
        {
            var pen = new Pen(BrushFor(color), Math.Max(1, thickness)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(pen, a, b);
        });
        SavePng(outPx, w, h, path);
        return true;
    }

    public static bool RectFile(string path, int w, int h, Color color, double thickness, Point a, Point b)
    {
        var px = LoadPng(path, out int lw, out int lh) ?? NewCanvas(w, h);
        var rect = new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        var outPx = RenderOverlay(w, h, px, dc =>
        {
            var pen = new Pen(BrushFor(color), Math.Max(1, thickness));
            dc.DrawRectangle(BrushFor(color), pen, rect);
        });
        SavePng(outPx, w, h, path);
        return true;
    }

    public static bool EllipseFile(string path, int w, int h, Color color, double thickness, Point a, Point b)
    {
        var px = LoadPng(path, out int lw, out int lh) ?? NewCanvas(w, h);
        var rect = new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        var outPx = RenderOverlay(w, h, px, dc =>
        {
            var pen = new Pen(BrushFor(color), Math.Max(1, thickness));
            dc.DrawEllipse(BrushFor(color), pen, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2), rect.Width / 2, rect.Height / 2);
        });
        SavePng(outPx, w, h, path);
        return true;
    }

    public static bool TextFile(string path, int w, int h, Color color, double fontSize, Point at, string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var px = LoadPng(path, out int lw, out int lh) ?? NewCanvas(w, h);
        var outPx = RenderOverlay(w, h, px, dc =>
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                Math.Max(4, fontSize), BrushFor(color), 1.0);
            dc.DrawText(ft, at);
        });
        SavePng(outPx, w, h, path);
        return true;
    }

    public static bool FillFile(string path, int w, int h, Color color, double sx, double sy, int tolerance = 32)
    {
        var px = LoadPng(path, out int lw, out int lh);
        if (px == null || lw != w || lh != h) px = NewCanvas(w, h);
        int x = (int)Math.Clamp(Math.Floor(sx), 0, w - 1), y = (int)Math.Clamp(Math.Floor(sy), 0, h - 1);
        int idx = (y * w + x) * 4;
        byte sb = px[idx], sg = px[idx + 1], sr = px[idx + 2], sa = px[idx + 3];
        var visited = new bool[w * h];
        var stack = new Stack<int>();
        stack.Push(y * w + x);
        while (stack.Count > 0)
        {
            int p = stack.Pop();
            if (visited[p]) continue;
            visited[p] = true;
            int pi = p * 4;
            if (Math.Abs(px[pi] - sb) > tolerance || Math.Abs(px[pi + 1] - sg) > tolerance ||
                Math.Abs(px[pi + 2] - sr) > tolerance || Math.Abs(px[pi + 3] - sa) > tolerance) continue;
            px[pi] = color.B; px[pi + 1] = color.G; px[pi + 2] = color.R; px[pi + 3] = color.A;
            int q = p % w;
            if (q > 0) stack.Push(p - 1);
            if (q < w - 1) stack.Push(p + 1);
            if (p >= w) stack.Push(p - w);
            if (p < w * (h - 1)) stack.Push(p + w);
        }
        SavePng(px, w, h, path);
        return true;
    }
}
