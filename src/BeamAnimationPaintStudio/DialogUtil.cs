using System.Windows;
using Microsoft.Win32;

namespace Baps;

public static class DialogUtil
{
    public static string PickFolder(Window owner, string title, string initial)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog();
        dlg.Description = title;
        dlg.UseDescriptionForTitle = true;
        dlg.ShowNewFolderButton = false;
        if (!string.IsNullOrWhiteSpace(initial) && System.IO.Directory.Exists(initial))
            dlg.SelectedPath = initial;
        var ok = dlg.ShowDialog();
        return ok == System.Windows.Forms.DialogResult.OK ? dlg.SelectedPath : null;
    }

    public static string[] PickFiles(Window owner, string title, string filter)
    {
        var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = true,
            CheckFileExists = true,
        };
        return dlg.ShowDialog(owner) == true ? dlg.FileNames : Array.Empty<string>();
    }

    public static string PickFile(Window owner, string title, string filter)
    {
        var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = false,
            CheckFileExists = true,
        };
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }
}
