using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Baps;

public class ExportPanel : UserControl
{
    private const string NumberFormat = "0.###";

    private readonly MainWindow _main;
    private readonly Project _p;
    private readonly TextBox _fpsBox = UiKit.Input("", 90);
    private readonly TextBox _bitrateBox = UiKit.Input("", 100);
    private readonly TextBox _resWBox = UiKit.Input("", 100);
    private readonly TextBox _resHBox = UiKit.Input("", 100);
    private readonly CheckBox _debugCheck = new();
    private readonly TextBox _outDirBox = UiKit.Input("", 560);
    private readonly TextBox _logBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
        FontSize = 12,
        Background = UiKit.Brush("#FAFBFC"),
        BorderBrush = UiKit.Line,
        Foreground = UiKit.Ink,
        TextWrapping = TextWrapping.NoWrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        MinHeight = 220,
        MaxHeight = 300,
        Padding = new Thickness(8),
    };
    private readonly TextBlock _resultText = UiKit.Text("", 12, false, UiKit.Muted, true);
    private readonly Button _btnExport;
    private readonly Button _btnBack;
    private readonly Button _btnOpenOutput;
    private readonly Button _btnBrowse;
    private bool _busy;
    private string _lastFolder = "";
    private string _lastZip = "";

    public ExportPanel(MainWindow main)
    {
        _main = main;
        _p = AppState.Project;
        if (_p == null)
        {
            Content = UiKit.Text("没有打开的工程。", 14);
            return;
        }
        if (_p.Export == null) _p.Export = new ExportSettings();

        _btnExport = UiKit.Btn("开始导出", true, OnExport);
        _btnBack = UiKit.Btn("返回编辑器", false, OnBack);
        _btnOpenOutput = UiKit.Btn("打开输出文件夹", false, OnOpenOutput);
        _btnBrowse = UiKit.Btn("浏览…", false, OnBrowse);
        _btnOpenOutput.IsEnabled = false;

        var title = UiKit.H1("导出并打包 BeamNG 模组");
        var subtitle = UiKit.Hint("程序会把 UV 底图与所有图层合成为一段 VP9 WebM 视频，并自动生成 HTML、Lua、jbeam、materials.json，打包成一个可直接放进 mods 文件夹的模组。视频永远静音（-an）。");

        // Project summary
        string summaryText =
            "工程：" + _p.Name + "\n" +
            "车型：" + _p.VehicleName + "（" + _p.VehicleId + "）  ·  变体：" + (_p.VariantLabel ?? "") + "\n" +
            "UV 画布：" + _p.CanvasWidth + " × " + _p.CanvasHeight + "  ·  图层数：" + (_p.Layers?.Count ?? 0) + "\n" +
            "Skin：" + _p.SkinName + "  ·  Mod ID：" + _p.ModId;
        var summary = UiKit.Card(UiKit.VStack(UiKit.Text(summaryText, 13, false, UiKit.Ink, true)), 12);
        summary.Margin = new Thickness(0, 12, 0, 12);

        // Settings
        _fpsBox.Text = (_p.Export.Fps > 0 ? _p.Export.Fps : 30).ToString(CultureInfo.InvariantCulture);
        _bitrateBox.Text = FormatNumber(_p.Export.BitrateMbps > 0 ? _p.Export.BitrateMbps : 4.0);
        _resWBox.Text = _p.Export.ResolutionWidth.ToString(CultureInfo.InvariantCulture);
        _resHBox.Text = _p.Export.ResolutionHeight.ToString(CultureInfo.InvariantCulture);
        _debugCheck.Content = "在生成的 HTML 中启用调试叠加与 [VTStats] 控制台日志";
        _debugCheck.IsChecked = _p.Export.Debug;
        _debugCheck.FontSize = 13;
        _debugCheck.VerticalContentAlignment = VerticalAlignment.Center;

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(docs)) docs = AppState.ProjectDir;
        _outDirBox.Text = Path.Combine(docs, "BeamAnimationPaintStudio", "exports");

        var resRow = new StackPanel { Orientation = Orientation.Horizontal };
        resRow.Children.Add(UiKit.Text("宽", 13, false, UiKit.Muted));
        resRow.Children.Add(new Border { Width = 6 });
        resRow.Children.Add(_resWBox);
        resRow.Children.Add(new Border { Width = 12 });
        resRow.Children.Add(UiKit.Text("高", 13, false, UiKit.Muted));
        resRow.Children.Add(new Border { Width = 6 });
        resRow.Children.Add(_resHBox);
        resRow.Children.Add(new Border { Width = 12 });
        resRow.Children.Add(UiKit.Hint("填 0 表示自动：两者都为 0 用 UV 画布尺寸；只填一个按画布比例算另一个。"));

        var outRow = new StackPanel { Orientation = Orientation.Horizontal };
        outRow.Children.Add(_outDirBox);
        _btnBrowse.Margin = new Thickness(8, 0, 0, 0);
        outRow.Children.Add(_btnBrowse);

        var settingsStack = new StackPanel();
        settingsStack.Children.Add(UiKit.H2("导出设置"));
        settingsStack.Children.Add(new Border { Height = 8 });
        settingsStack.Children.Add(UiKit.FormRow("帧率 (FPS)", _fpsBox, 130));
        settingsStack.Children.Add(UiKit.FormRow("码率 (Mbps)", _bitrateBox, 130));
        settingsStack.Children.Add(UiKit.FormRow("分辨率", resRow, 130));
        settingsStack.Children.Add(UiKit.FormRow("调试日志", _debugCheck, 130));
        settingsStack.Children.Add(UiKit.FormRow("输出目录", outRow, 130));
        var settingsCard = UiKit.Card(settingsStack, 14);
        settingsCard.Margin = new Thickness(0, 0, 0, 12);

        // Buttons
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in new[] { _btnExport, _btnBack, _btnOpenOutput })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(b);
        }
        var actionsCard = UiKit.Card(actions, 12);
        actionsCard.Margin = new Thickness(0, 0, 0, 12);

        // Log
        var logStack = new StackPanel();
        logStack.Children.Add(UiKit.H2("导出日志"));
        logStack.Children.Add(new Border { Height = 8 });
        logStack.Children.Add(_logBox);
        logStack.Children.Add(new Border { Height = 8 });
        logStack.Children.Add(_resultText);
        var logCard = UiKit.Card(logStack, 14);

        var body = new StackPanel();
        body.Children.Add(title);
        body.Children.Add(new Border { Height = 4 });
        body.Children.Add(subtitle);
        body.Children.Add(summary);
        body.Children.Add(settingsCard);
        body.Children.Add(actionsCard);
        body.Children.Add(logCard);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = body,
        };
    }

    private static string FormatNumber(double v) => v.ToString(NumberFormat, CultureInfo.InvariantCulture);

    private static bool TryNum(string s, out double v)
    {
        v = 0;
        string t = (s ?? "").Trim();
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out v);
    }

    private void RunOnUi(Action action)
    {
        if (Dispatcher.CheckAccess()) action();
        else Dispatcher.BeginInvoke(action);
    }

    private void AppendLog(string line)
    {
        if (line == null) return;
        RunOnUi(() =>
        {
            _logBox.AppendText(line + "\n");
            _logBox.ScrollToEnd();
        });
    }

    private void SetStatus(string text)
    {
        _resultText.Text = text ?? "";
        _main.SetStatus(text ?? "");
    }

    private bool TryReadSettings(bool showError)
    {
        string err = null;
        int fps = 0, rw = 0, rh = 0;
        double mbps = 0;

        if (!int.TryParse((_fpsBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out fps) || fps < 1 || fps > 120)
            err = "帧率必须是 1 到 120 之间的整数。";
        else if (!TryNum(_bitrateBox.Text, out mbps) || mbps < 0.2 || mbps > 200)
            err = "码率必须在 0.2 到 200 Mbps 之间。";
        else if (!int.TryParse((_resWBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rw) || rw < 0 || rw > 4096)
            err = "分辨率宽度必须是 0（自动）到 4096 之间的整数。";
        else if (!int.TryParse((_resHBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rh) || rh < 0 || rh > 4096)
            err = "分辨率高度必须是 0（自动）到 4096 之间的整数。";
        if (err == null && string.IsNullOrWhiteSpace(_outDirBox.Text))
            err = "请选择输出目录。";

        if (err != null)
        {
            if (showError) UiKit.ShowError(_main, "导出设置无效", err);
            return false;
        }

        _p.Export.Fps = fps;
        _p.Export.BitrateMbps = mbps;
        _p.Export.ResolutionWidth = rw;
        _p.Export.ResolutionHeight = rh;
        _p.Export.Debug = _debugCheck.IsChecked == true;
        return true;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _btnExport.IsEnabled = !busy;
        _btnBack.IsEnabled = !busy;
        _btnBrowse.IsEnabled = !busy;
        _btnOpenOutput.IsEnabled = !busy && !string.IsNullOrEmpty(_lastFolder);
    }

    private void OnBrowse()
    {
        if (_busy) return;
        string dir = DialogUtil.PickFolder(_main, "选择导出文件夹", _outDirBox.Text);
        if (!string.IsNullOrWhiteSpace(dir)) _outDirBox.Text = dir;
    }

    private async void OnExport()
    {
        if (_busy) return;
        if (!TryReadSettings(true)) return;
        string outDir = (_outDirBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(outDir)) return;
        try { Directory.CreateDirectory(outDir); }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "导出目录无效", ex.Message);
            return;
        }
        if (!_main.SaveQuietly()) return;

        _lastFolder = outDir;
        _lastZip = "";
        _btnOpenOutput.IsEnabled = false;
        SetBusy(true);
        _logBox.Clear();
        _resultText.Text = "";
        AppendLog("开始导出：" + _p.Name + "（" + _p.VehicleId + " / " + _p.VariantLabel + "）");
        AppendLog("输出目录：" + outDir);
        _main.SetStatus("正在导出并打包，请稍候…");

        var project = _p;
        string projectDir = AppState.ProjectDir;
        string gameDir = _main.GameDir;

        ExportResult res = null;
        try
        {
            res = await Task.Run(() => ModBuilder.Export(project, projectDir, gameDir, outDir,
                s => Dispatcher.BeginInvoke((Action)(() => AppendLog(s)))));
        }
        catch (Exception ex)
        {
            AppendLog("异常：" + ex.Message);
            _main.SetStatus("导出失败。");
            UiKit.ShowError(_main, "导出失败", ex.Message);
            SetBusy(false);
            return;
        }

        if (res != null && res.Warnings != null)
        {
            foreach (var w in res.Warnings) AppendLog("警告：" + w);
        }

        if (res != null && res.Ok)
        {
            AppendLog("导出完成。");
            _lastZip = res.ZipPath ?? "";
            _lastFolder = !string.IsNullOrWhiteSpace(res.ModDir)
                ? Path.GetDirectoryName(res.ModDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? outDir
                : outDir;
            _resultText.Text =
                "导出成功。\n模组文件夹：" + res.ModDir + "\n压缩包：" + res.ZipPath + "\n视频：" + res.VideoPath;
            _main.SetStatus("导出完成：" + res.ZipPath);
            try { _main.SaveQuietly(); } catch { }
            _btnOpenOutput.IsEnabled = true;
            UiKit.ShowInfo(_main, "导出完成", "模组已生成：\n\n" + res.ZipPath + "\n\n把压缩包（或模组文件夹）放进 BeamNG 的 mods 文件夹即可加载。");
        }
        else
        {
            string error = res?.Error ?? "未知错误";
            AppendLog("导出失败：" + error);
            _main.SetStatus("导出失败。");
            UiKit.ShowError(_main, "导出失败", error);
        }
        SetBusy(false);
    }

    private void OnBack()
    {
        if (_busy) return;
        TryReadSettings(false);
        _main.SaveQuietly();
        _main.ShowEditor();
    }

    private void OnOpenOutput()
    {
        string folder = _lastFolder;
        if (string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            if (!string.IsNullOrWhiteSpace(_lastZip) && File.Exists(_lastZip))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "/select,\"" + _lastZip + "\"",
                    UseShellExecute = true,
                });
            }
            else
            {
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + folder + "\"",
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "打开失败", ex.Message);
        }
    }
}
