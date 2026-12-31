using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Baps;

public class ExportPanel : UserControl
{
    private const string NumberFormat = "0.###";
    // 导出设置里所有数值/名称输入框统一宽度，保证左右边缘与分辨率 "宽 × 高" 输入块对齐。
    private const double FieldWidth = 224;

    private readonly MainWindow _main;
    private readonly Project _p;
    private readonly TextBox _skinNameBox = UiKit.Input("", FieldWidth);
    private readonly TextBox _fpsBox = UiKit.Input("", FieldWidth);
    private readonly TextBox _bitrateBox = UiKit.Input("", FieldWidth);
    private readonly TextBox _resWBox = UiKit.Input("");
    private readonly TextBox _resHBox = UiKit.Input("");
    private readonly CheckBox _debugCheck = new();
    private readonly TextBox _outDirBox = UiKit.Input("");
    private readonly TextBox _logBox;
    private readonly TextBlock _adviceText = UiKit.Text("", 12, false, UiKit.Muted, true);
    private readonly TextBlock _warnText = UiKit.Text("", 12, false, UiKit.Amber, true);
    private readonly TextBlock _resultText = UiKit.Text("", 12, false, UiKit.Muted, true);
    private readonly Button _btnExport;
    private readonly Button _btnOpenOutput;
    private readonly Button _btnBrowse;
    private bool _busy;
    private string _lastFolder = "";
    private string _lastZip = "";
    private ContentDialog _progressDialog;
    private Task _progressDialogTask;
    private ProgressBar _progressBar;
    private TextBlock _progressStage;
    private TextBlock _progressPercent;
    private TextBlock _ffmpegStats;
    private DispatcherTimer _ffmpegTimer;
    private bool _allowProgressClose;
    private int _ffmpegPid;
    private int _cpuPid;
    private TimeSpan _cpuTime;
    private DateTime _cpuSampleAt;

    public ExportPanel(MainWindow main)
    {
        _main = main;
        _p = AppState.Project;
        if (_p == null)
        {
            Content = UiKit.Text(L.T("没有打开的工程。"), 14);
            return;
        }
        if (_p.Export == null) _p.Export = new ExportSettings();

        _logBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = UiKit.MonoFont,
            FontSize = 12,
            Background = UiKit.LayerBg,
            BorderBrush = UiKit.Line,
            Foreground = UiKit.Ink,
            CornerRadius = new CornerRadius(6),
            TextWrapping = TextWrapping.NoWrap,
            MinHeight = 200,
            MaxHeight = 300,
            Padding = new Thickness(10),
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_logBox, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(_logBox, ScrollBarVisibility.Auto);

        _btnExport = UiKit.Btn(L.T("开始导出"), true, OnExport);
        _btnOpenOutput = UiKit.Btn(L.T("打开输出文件夹"), false, OnOpenOutput);
        _btnBrowse = UiKit.Btn(L.T("浏览…"), false, OnBrowse);
        _btnOpenOutput.IsEnabled = false;

        var header = UiKit.PageHeader(L.T("导出并打包 BeamNG 模组"), L.T("程序会把 UV 底图与所有可见图层合成为一段 VP9 WebM 视频，并自动生成 HTML、Lua、jbeam、materials.json，打包成一个可直接放进 mods 文件夹的模组。视频永远静音（-an）。") + "\n" + L.T("勾选了“动态发光”的图层还会额外导出黑底原色发光纹理（保留素材颜色，明暗由各层发光亮度决定）。"));

        // Project summary
        int lw, lh;
        ModBuilder.ResolveOutputSize(_p, out lw, out lh);
        double total = Timing.Total(_p);
        int glowLayers = 0;
        foreach (var gl in _p.Layers ?? new List<Layer>())
            if (gl != null && gl.Visible && gl.Emissive) glowLayers++;
        string summaryText =
            L.T("工程：") + _p.Name + "\n" +
            L.T("车型：") + _p.VehicleName + "（" + _p.VehicleId + "）  ·  " + L.T("变体：") + (_p.VariantLabel ?? "") + "\n" +
            L.T("UV 画布：") + _p.CanvasWidth + " × " + _p.CanvasHeight + "  ·  " + L.T("图层数：") + (_p.Layers?.Count ?? 0) + "  ·  " + L.T("总时长：") + total.ToString("0.###", CultureInfo.InvariantCulture) + " s\n" +
            L.T("输出分辨率：") + lw + " × " + lh + "\n" +
            (glowLayers > 0 ? L.F("动态发光：{0} 个可见图层（将额外导出 _glow 发光视频）", glowLayers) + "\n" : "") +
            L.T("导出文件名：") + ModBuilder.ResolveExportBaseName(_p) + ".zip\n" +
            "Skin：" + _p.SkinName + "  ·  Mod ID：" + _p.ModId;
        var summary = UiKit.Card(UiKit.VStack(UiKit.Text(summaryText, 13, false, UiKit.Ink, true)), 12);
        summary.Margin = new Thickness(0, 12, 0, 12);

        // Settings
        _skinNameBox.Text = _p.SkinName ?? "";
        _fpsBox.Text = (_p.Export.Fps > 0 ? _p.Export.Fps : 30).ToString(CultureInfo.InvariantCulture);
        _bitrateBox.Text = FormatNumber(_p.Export.BitrateMbps > 0 ? _p.Export.BitrateMbps : 4.0);
        _resWBox.Text = _p.Export.ResolutionWidth.ToString(CultureInfo.InvariantCulture);
        _resHBox.Text = _p.Export.ResolutionHeight.ToString(CultureInfo.InvariantCulture);
        _debugCheck.Content = L.T("在生成的 HTML 中启用调试叠加与 [VTStats] 控制台日志");
        _debugCheck.IsChecked = _p.Export.Debug;
        _debugCheck.FontSize = 13;
        _debugCheck.VerticalContentAlignment = VerticalAlignment.Center;

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(docs)) docs = AppState.ProjectDir;
        _outDirBox.Text = Path.Combine(docs, "BeamPaintMotion", "exports");

        _fpsBox.TextChanged += (_, __) => UpdateAdvice();
        _bitrateBox.TextChanged += (_, __) => UpdateAdvice();
        _resWBox.TextChanged += (_, __) => UpdateAdvice();
        _resHBox.TextChanged += (_, __) => UpdateAdvice();

        var resRow = new Grid { Width = FieldWidth, ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Left };
        resRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        resRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        resRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        resRow.Children.Add(_resWBox);
        var resTimes = UiKit.Text("×", 13, false, UiKit.Muted);
        resTimes.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(resTimes, 1);
        resRow.Children.Add(resTimes);
        Grid.SetColumn(_resHBox, 2);
        resRow.Children.Add(_resHBox);
        var resStack = new StackPanel { Spacing = 4 };
        resStack.Children.Add(resRow);
        resStack.Children.Add(UiKit.Hint(L.T("填 0 表示自动：两者都为 0 用 UV 画布尺寸；只填一个按画布比例算另一个。")));

        var outRow = new Grid { ColumnSpacing = 8 };
        outRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outRow.Children.Add(_outDirBox);
        Grid.SetColumn(_btnBrowse, 1);
        outRow.Children.Add(_btnBrowse);

        var skinHelp = UiKit.HelpIcon(L.T("导出模组的皮肤/部件名；留空自动生成 baps_<模组ID>，只保留字母、数字、下划线。"));

        var settingsStack = new StackPanel();
        settingsStack.Children.Add(UiKit.H2(L.T("导出设置")));
        var settingsForm = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        settingsForm.Children.Add(UiKit.FormRow(L.T("涂装名称"), _skinNameBox, 130, false, 13, skinHelp));
        settingsForm.Children.Add(UiKit.FormRow(L.T("帧率 (FPS)"), _fpsBox, 130));
        settingsForm.Children.Add(UiKit.FormRow(L.T("码率 (Mbps)"), _bitrateBox, 130));
        settingsForm.Children.Add(UiKit.FormRow(L.T("分辨率"), resStack, 130));
        settingsForm.Children.Add(UiKit.FormRow(L.T("调试日志"), _debugCheck, 130));
        settingsForm.Children.Add(UiKit.FormRow(L.T("输出目录"), outRow, 130, true));
        settingsStack.Children.Add(settingsForm);
        settingsStack.Children.Add(_adviceText);
        _adviceText.Margin = new Thickness(0, 2, 0, 0);
        settingsStack.Children.Add(_warnText);
        _warnText.Margin = new Thickness(0, 4, 0, 0);
        var settingsCard = UiKit.Card(settingsStack, 20);

        // Buttons
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        actions.Children.Add(_btnExport);
        actions.Children.Add(_btnOpenOutput);

        // Log
        var logStack = new StackPanel();
        logStack.Children.Add(UiKit.H2(L.T("导出日志")));
        _logBox.Margin = new Thickness(0, 10, 0, 0);
        logStack.Children.Add(_logBox);
        _resultText.Margin = new Thickness(0, 8, 0, 0);
        logStack.Children.Add(_resultText);
        var logCard = UiKit.Card(logStack, 20);

        summary.Margin = new Thickness(0);

        var body = UiKit.PageStack();
        body.Children.Add(header);
        body.Children.Add(summary);
        body.Children.Add(settingsCard);
        body.Children.Add(actions);
        body.Children.Add(logCard);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
        };

        UpdateAdvice();
    }

    private static string FormatNumber(double v) => v.ToString(NumberFormat, CultureInfo.InvariantCulture);

    private static bool TryNum(string s, out double v)
    {
        v = 0;
        string t = (s ?? "").Trim();
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return true;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out v);
    }

    private void UpdateAdvice()
    {
        if (_p == null || _adviceText == null) return;
        int fps = 30;
        if (int.TryParse((_fpsBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int f) && f > 0) fps = f;
        double mbps = 4.0;
        if (TryNum(_bitrateBox.Text, out double b) && b > 0) mbps = b;
        int rw = 0, rh = 0;
        int.TryParse((_resWBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rw);
        int.TryParse((_resHBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rh);
        int cw = _p.CanvasWidth > 0 ? _p.CanvasWidth : 1024;
        int ch = _p.CanvasHeight > 0 ? _p.CanvasHeight : 1024;
        int ew, eh;
        if (rw <= 0 && rh <= 0) { ew = cw; eh = ch; }
        else if (rw <= 0) { eh = Math.Clamp(rh, 64, 4096); ew = (int)Math.Round(eh * (double)cw / Math.Max(1, ch)); }
        else if (rh <= 0) { ew = Math.Clamp(rw, 64, 4096); eh = (int)Math.Round(ew * (double)ch / Math.Max(1, cw)); }
        else { ew = Math.Clamp(rw, 64, 4096); eh = Math.Clamp(rh, 64, 4096); }
        double recFps = fps > 45 ? 60 : 30;
        double rec = ModBuilder.RecommendedMbps(ew, eh, (int)recFps);
        double total = Timing.Total(_p);
        double sizeMb = total * mbps / 8.0;

        var advise = new List<string>();
        advise.Add(L.F("推荐：{0} fps，{1} Mbps（输出 {2}×{3}）。", FormatNumber(recFps), FormatNumber(rec), ew, eh));
        advise.Add(L.F("预计视频大小：约 {0} MB（时长 {1} 秒）。", FormatNumber(sizeMb), FormatNumber(total)));
        _adviceText.Text = string.Join("\n", advise);

        var warns = new List<string>();
        if (fps < 1 || fps > 120) warns.Add(L.T("帧率必须在 1 到 120 之间。"));
        else if (fps < 15) warns.Add(L.T("帧率较低，动画可能明显卡顿（推荐 30 或 60）。"));
        else if (fps > 60) warns.Add(L.T("帧率高于 60，会明显增加文件大小和游戏加载压力。"));
        if (Math.Abs(mbps - rec) > rec * 0.25 && mbps < rec)
            warns.Add(L.F("码率低于推荐值（当前 {0} Mbps，推荐约 {1} Mbps），高动态素材可能变模糊。", FormatNumber(mbps), FormatNumber(rec)));
        if (mbps < 0.5)
            warns.Add(L.T("码率过低（低于 0.5 Mbps），画面可能模糊。"));
        if (ew * eh > cw * ch * 1.5)
            warns.Add(L.F("输出分辨率高于 UV 画布（{0}×{1}），画面会被放大，可能变模糊。", cw, ch));
        if (sizeMb > 150)
            warns.Add(L.T("预计视频文件较大（超过 150 MB），游戏加载和内存占用可能明显增加。"));
        _warnText.Text = warns.Count > 0 ? "⚠ " + string.Join("\n⚠ ", warns) : "";
        _warnText.Visibility = warns.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RunOnUi(Action action)
    {
        if (DispatcherQueue.HasThreadAccess) action();
        else DispatcherQueue.TryEnqueue(() => action());
    }

    private void AppendLog(string line)
    {
        if (line == null) return;
        RunOnUi(() =>
        {
            _logBox.Text += line + "\n";
            UiKit.ScrollToEnd(_logBox);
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
            err = L.T("帧率必须是 1 到 120 之间的整数。");
        else if (!TryNum(_bitrateBox.Text, out mbps) || mbps < 0.2 || mbps > 200)
            err = L.T("码率必须在 0.2 到 200 Mbps 之间。");
        else if (!int.TryParse((_resWBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rw) || rw < 0 || rw > 4096)
            err = L.T("分辨率宽度必须是 0（自动）到 4096 之间的整数。");
        else if (!int.TryParse((_resHBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out rh) || rh < 0 || rh > 4096)
            err = L.T("分辨率高度必须是 0（自动）到 4096 之间的整数。");
        if (err == null && string.IsNullOrWhiteSpace(_outDirBox.Text))
            err = L.T("请选择输出目录。");

        if (err != null)
        {
            if (showError) UiKit.ShowError(_main, L.T("导出设置无效"), err);
            return false;
        }

        _p.Export.Fps = fps;
        _p.Export.BitrateMbps = mbps;
        _p.Export.ResolutionWidth = rw;
        _p.Export.ResolutionHeight = rh;
        _p.Export.Debug = _debugCheck.IsChecked == true;
        _p.SkinName = (_skinNameBox.Text ?? "").Trim();
        return true;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _btnExport.IsEnabled = !busy;
        _btnBrowse.IsEnabled = !busy;
        _btnOpenOutput.IsEnabled = !busy && !string.IsNullOrEmpty(_lastFolder);
    }

    private void OnBrowse()
    {
        if (_busy) return;
        string dir = DialogUtil.PickFolder(_main, L.T("选择导出文件夹"), _outDirBox.Text);
        if (!string.IsNullOrWhiteSpace(dir)) _outDirBox.Text = dir;
    }

    private async Task<bool> ShowExportProgressDialogAsync()
    {
        var xroot = this.XamlRoot ?? _main.ShellRoot.XamlRoot;
        if (xroot == null) return false;

        _progressStage = UiKit.Text(L.T("准备导出…"), 14, true, UiKit.Ink, true);
        _progressPercent = UiKit.Text("0%", 12, false, UiKit.Muted);
        _progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Height = 6,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _ffmpegStats = UiKit.Text(L.F("FFmpeg CPU：{0}  ·  内存：{1}", "—", "—"), 12, false, UiKit.Muted, true);
        _ffmpegPid = 0;
        _cpuPid = 0;
        _cpuSampleAt = default;
        _cpuTime = default;

        var progressRow = new Grid { ColumnSpacing = 10 };
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        progressRow.Children.Add(_progressBar);
        Grid.SetColumn(_progressPercent, 1);
        progressRow.Children.Add(_progressPercent);

        var panel = new StackPanel { Spacing = 10, Width = 460 };
        panel.Children.Add(_progressStage);
        panel.Children.Add(progressRow);
        panel.Children.Add(_ffmpegStats);
        panel.Children.Add(UiKit.Text(L.T("导出完成前不能操作软件，请稍候…"), 12, false, UiKit.Muted, true));

        var dialog = new ContentDialog
        {
            Title = L.T("正在导出"),
            Content = panel,
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = xroot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        _allowProgressClose = false;
        dialog.Closing += (s, e) => { if (!_allowProgressClose) e.Cancel = true; };
        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Opened += (_, __) => opened.TrySetResult(true);
        _progressDialog = dialog;
        var showTask = ShowDialogAsync(dialog);
        var completed = await Task.WhenAny(opened.Task, showTask, Task.Delay(2000));
        if (!ReferenceEquals(completed, opened.Task))
        {
            _allowProgressClose = true;
            try { dialog.Hide(); } catch { }
            try { await showTask; } catch { }
            _progressDialog = null;
            _progressBar = null;
            _progressStage = null;
            _progressPercent = null;
            _ffmpegStats = null;
            return false;
        }
        _progressDialogTask = showTask;
        StartFfmpegMonitor();
        return true;
    }

    private static async Task ShowDialogAsync(ContentDialog dialog)
    {
        try { await dialog.ShowAsync(); } catch { }
    }

    private async Task CloseExportProgressDialogAsync()
    {
        StopFfmpegMonitor();
        var dialog = _progressDialog;
        var showTask = _progressDialogTask;
        _progressDialog = null;
        _progressDialogTask = null;
        _allowProgressClose = true;
        _progressBar = null;
        _progressStage = null;
        _progressPercent = null;
        _ffmpegStats = null;
        _ffmpegPid = 0;
        _cpuPid = 0;
        if (dialog != null)
        {
            try { dialog.Hide(); } catch { }
            if (showTask != null)
            {
                try { await showTask; } catch { }
            }
        }
    }

    private void ApplyExportProgress(ExportProgress p)
    {
        if (p == null || _progressBar == null) return;
        _progressBar.Value = Math.Clamp(p.Percent, 0.0, 100.0);
        _progressPercent.Text = ((int)Math.Round(_progressBar.Value)).ToString(CultureInfo.InvariantCulture) + "%";
        if (!string.IsNullOrWhiteSpace(p.Stage)) _progressStage.Text = p.Stage;
        if (p.FfmpegPid != _ffmpegPid)
        {
            _ffmpegPid = p.FfmpegPid;
            _cpuPid = 0;
            _cpuSampleAt = default;
        }
        UpdateFfmpegStats();
    }

    private void StartFfmpegMonitor()
    {
        StopFfmpegMonitor();
        _ffmpegTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _ffmpegTimer.Tick += OnFfmpegTimerTick;
        _ffmpegTimer.Start();
        UpdateFfmpegStats();
    }

    private void StopFfmpegMonitor()
    {
        if (_ffmpegTimer == null) return;
        _ffmpegTimer.Stop();
        _ffmpegTimer.Tick -= OnFfmpegTimerTick;
        _ffmpegTimer = null;
    }

    private void OnFfmpegTimerTick(object sender, object e) => UpdateFfmpegStats();

    private void UpdateFfmpegStats()
    {
        if (_ffmpegStats == null) return;
        string cpu = "—";
        string memory = "—";
        int pid = _ffmpegPid;
        if (pid > 0)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                proc.Refresh();
                TimeSpan cpuTime = proc.TotalProcessorTime;
                DateTime now = DateTime.UtcNow;
                if (pid == _cpuPid && _cpuSampleAt != default)
                {
                    double elapsed = (now - _cpuSampleAt).TotalSeconds;
                    if (elapsed > 0.05)
                    {
                        double used = (cpuTime - _cpuTime).TotalSeconds;
                        double pct = Math.Max(0.0, used) / elapsed / Math.Max(1, Environment.ProcessorCount) * 100.0;
                        cpu = pct.ToString("0.0", CultureInfo.InvariantCulture) + "%";
                    }
                }
                _cpuPid = pid;
                _cpuTime = cpuTime;
                _cpuSampleAt = now;
                memory = (proc.WorkingSet64 / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            }
            catch
            {
                _cpuPid = 0;
                _cpuSampleAt = default;
            }
        }
        _ffmpegStats.Text = L.F("FFmpeg CPU：{0}  ·  内存：{1}", cpu, memory);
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
            UiKit.ShowError(_main, L.T("导出目录无效"), ex.Message);
            return;
        }
        if (!_main.SaveQuietly()) return;

        _lastFolder = outDir;
        _lastZip = "";
        _btnOpenOutput.IsEnabled = false;
        SetBusy(true);
        _logBox.Text = "";
        _resultText.Text = "";
        AppendLog(L.T("开始导出：") + _p.Name + "（" + _p.VehicleId + " / " + _p.VariantLabel + "）");
        AppendLog(L.T("输出目录：") + outDir);
        _main.SetStatus(L.T("正在导出并打包，请稍候…"));

        var project = _p;
        string projectDir = AppState.ProjectDir;
        string gameDir = _main.GameDir;

        _main.SetExportInProgress(true);
        if (!await ShowExportProgressDialogAsync())
        {
            _main.SetExportInProgress(false);
            SetBusy(false);
            _main.SetStatus(L.T("导出失败。"));
            UiKit.ShowError(_main, L.T("导出失败"), L.T("无法显示导出进度窗口。"));
            return;
        }

        ExportResult res = null;
        string exceptionMessage = null;
        try
        {
            res = await Task.Run(() => ModBuilder.Export(project, projectDir, gameDir, outDir,
                s => DispatcherQueue.TryEnqueue(() => AppendLog(s)),
                p => DispatcherQueue.TryEnqueue(() => ApplyExportProgress(p))));
        }
        catch (Exception ex)
        {
            exceptionMessage = ex.Message;
            AppendLog(L.T("异常：") + ex.Message);
        }
        finally
        {
            await CloseExportProgressDialogAsync();
            _main.SetExportInProgress(false);
            SetBusy(false);
        }

        if (res != null && res.Warnings != null)
        {
            foreach (var w in res.Warnings) AppendLog(L.T("警告：") + w);
        }

        if (res != null && res.Ok)
        {
            AppendLog(L.T("导出完成。"));
            _lastZip = res.ZipPath ?? "";
            _lastFolder = !string.IsNullOrWhiteSpace(res.ModDir)
                ? Path.GetDirectoryName(res.ModDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? outDir
                : outDir;
            _resultText.Text =
                L.T("导出成功。") + "\n" + L.T("模组文件夹：") + res.ModDir + "\n" + L.T("压缩包：") + res.ZipPath + "\n" + L.T("视频：") + res.VideoPath;
            _main.SetStatus(L.T("导出完成：") + res.ZipPath);
            try { _main.SaveQuietly(); } catch { }
            _btnOpenOutput.IsEnabled = true;
            UiKit.ShowInfo(_main, L.T("导出完成"), L.T("模组已生成：") + "\n\n" + res.ZipPath + "\n\n" + L.T("把压缩包（或模组文件夹）放进 BeamNG 的 mods 文件夹即可加载。"));
            NotificationService.Notify(L.T("导出完成"), L.T("模组已生成：") + "\n" + res.ZipPath);
        }
        else
        {
            string error = exceptionMessage ?? res?.Error ?? L.T("未知错误");
            if (string.IsNullOrWhiteSpace(error)) error = L.T("未知错误");
            AppendLog(L.T("导出失败：") + error);
            _main.SetStatus(L.T("导出失败。"));
            UiKit.ShowError(_main, L.T("导出失败"), error);
            NotificationService.Notify(L.T("导出失败"), error);
        }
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
            UiKit.ShowError(_main, L.T("打开失败"), ex.Message);
        }
    }
}
