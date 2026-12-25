using System.Windows;

namespace Baps;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        try
        {
            var app = new BapsApp();
            app.Run();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), L.T("BeamAnimationPaintStudio 启动失败"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
