using System.IO;
using System.Windows.Media.Imaging;

namespace Baps;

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
}
