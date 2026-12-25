using System.IO;
using System.Windows.Media.Imaging;

namespace Baps;

public sealed class GifFrameData
{
    public BitmapSource Image;
    /// <summary>该帧显示时长（秒）；解析失败时为 0，由调用方按素材时长均分。</summary>
    public double Delay;
}

public static class MediaUtil
{
    public static BitmapSource LoadImage(string path)
    {
        try
        {
            // 用文件流解码，避免同一路径图片被覆盖后 WPF 仍返回旧缓存（命中绘制图层刷新、素材替换等场景）。
            using var fs = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public static bool TryGetImageSize(string path, out int width, out int height)
    {
        width = 0; height = 0;
        try
        {
            var img = LoadImage(path);
            if (img == null) return false;
            width = img.PixelWidth;
            height = img.PixelHeight;
            return width > 0 && height > 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// 读取 GIF 的全部帧与每帧延时（GIF Graphic Control Extension 中的延时，单位百分之一秒）。
    /// 编辑器实时预览用；失败返回 null。
    /// </summary>
    public static List<GifFrameData> LoadGifFrames(string path)
    {
        try
        {
            var delays = ReadGifDelays(path);
            using var fs = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read);
            var dec = new GifBitmapDecoder(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var list = new List<GifFrameData>();
            for (int i = 0; i < dec.Frames.Count; i++)
            {
                list.Add(new GifFrameData
                {
                    Image = dec.Frames[i],
                    Delay = i < delays.Length ? delays[i] : 0,
                });
            }
            return list.Count > 0 ? list : null;
        }
        catch { return null; }
    }

    private static double[] ReadGifDelays(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            var delays = new List<double>();
            for (int i = 0; i + 7 < bytes.Length; i++)
            {
                if (bytes[i] == 0x21 && bytes[i + 1] == 0xF9 && bytes[i + 2] == 0x04 && bytes[i + 7] == 0x00)
                {
                    int cs = bytes[i + 4] | (bytes[i + 5] << 8);
                    delays.Add(cs / 100.0);
                    i += 7;
                }
            }
            return delays.ToArray();
        }
        catch { return Array.Empty<double>(); }
    }
}
