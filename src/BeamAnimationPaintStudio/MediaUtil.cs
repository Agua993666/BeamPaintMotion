using System.IO;
using System.Windows.Media.Imaging;

namespace Baps;

public static class MediaUtil
{
    public static BitmapSource LoadImage(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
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
