using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Baps;

public class SetupPanel : UserControl
{
    private readonly MainWindow _main;
    private readonly TextBox _name = UiKit.Input("", 380);
    private readonly TextBox _parent = UiKit.Input("", 380);
    private readonly ComboBox _vehicleCombo = UiKit.Combo(440);
    private readonly ComboBox _variantCombo = UiKit.Combo(440);
    private readonly StackPanel _variantBlock = new();
    private readonly TextBlock _vehicleInfo = UiKit.Hint("");
    private readonly TextBlock _scanStatus = UiKit.Hint("正在扫描游戏车型…");
    private readonly Button _create;
    private readonly Button _rescan;
    private List<ScannedVehicle> _vehicles = new();
    private bool _ready;
    private bool _scanning;

    public SetupPanel(MainWindow main)
    {
        _main = main;

        var title = UiKit.H1("新建工程");
        var desc = UiKit.Hint(
            "先在“车辆”中选择大体车型；如果该车型有多个 UV（车身/变体/附件），下方会出现第二个下拉框供选择变体。\n" +
            "工程信息确认并点击创建后，程序才会从游戏车辆包中读取所选 UV 并复制到工程文件夹（仅读取路径的阶段不会读取贴图）。");
        desc.Margin = new Thickness(0, 6, 0, 12);

        _vehicleCombo.SelectionChanged += (_, __) => OnVehicleChanged();
        _variantCombo.SelectionChanged += (_, __) => UpdateVariantInfo();

        var browse = UiKit.Btn("浏览…", false, OnBrowseParent);
        browse.Margin = new Thickness(8, 0, 0, 0);
        var parentRow = new StackPanel { Orientation = Orientation.Horizontal };
        parentRow.Children.Add(_parent);
        parentRow.Children.Add(browse);

        var form = new StackPanel();
        form.Children.Add(UiKit.FormRow("工程名称", _name));
        form.Children.Add(UiKit.FormRow("保存位置", parentRow));
        form.Children.Add(UiKit.FormRow("车辆", _vehicleCombo));

        var lblVariant = UiKit.Text("变体 / UV", 13);
        lblVariant.Margin = new Thickness(0, 0, 0, 6);
        _variantBlock.Children.Add(lblVariant);
        _variantBlock.Children.Add(_variantCombo);
        _variantBlock.Margin = new Thickness(0, 0, 0, 10);
        _variantBlock.Visibility = Visibility.Collapsed;
        form.Children.Add(_variantBlock);

        form.Children.Add(UiKit.FormRow("UV 信息", _vehicleInfo));
        _scanStatus.Margin = new Thickness(0, 4, 0, 0);
        form.Children.Add(_scanStatus);

        _create = UiKit.Btn("创建工程并复制 UV", true, OnCreate);
        _create.IsEnabled = false;
        _rescan = UiKit.Btn("重新扫描", false, () => { if (!_scanning) _ = ScanAsync(); });
        var back = UiKit.Btn("返回首页", false, () =>
        {
            _main.SaveQuietly();
            _main.ShowStart();
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _create.Margin = new Thickness(0, 0, 8, 0);
        _rescan.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(_create);
        actions.Children.Add(_rescan);
        actions.Children.Add(back);

        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(desc);
        panel.Children.Add(UiKit.Card(form, 18));
        panel.Children.Add(actions);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Padding = new Thickness(4), Child = panel },
        };

        _parent.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BeamAnimationPaintStudio");
        _name.Text = "我的动画涂装";
        Loaded += (_, __) => { if (!_ready && !_scanning) _ = ScanAsync(); };
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        _ready = false;
        _create.IsEnabled = false;
        _rescan.IsEnabled = false;
        _scanStatus.Foreground = UiKit.Muted;
        _scanStatus.Text = "正在扫描游戏车型（读取游戏压缩包，可能需要几秒）…";

        string game = _main.GameDir;
        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(Path.Combine(game, "content", "vehicles")))
        {
            _scanStatus.Text = "游戏目录无效，无法扫描车型。请先通过右上角“切换游戏目录”设置。";
            _scanStatus.Foreground = UiKit.Red;
            _scanning = false;
            _rescan.IsEnabled = true;
            return;
        }

        try
        {
            string error = "";
            var list = await Task.Run(() =>
            {
                string e;
                var r = VehicleScanner.Scan(game, out e);
                error = e;
                return r;
            });
            _vehicles = list ?? new List<ScannedVehicle>();
            if (!string.IsNullOrEmpty(error))
            {
                _scanStatus.Text = error;
                _scanStatus.Foreground = UiKit.Red;
            }
            else
            {
                _scanStatus.Text = "扫描完成：找到 " + _vehicles.Count + " 款可驾驶车辆。";
                _scanStatus.Foreground = UiKit.Muted;
            }
            _vehicleCombo.ItemsSource = _vehicles;
            _vehicleCombo.SelectedIndex = _vehicles.Count > 0 ? 0 : -1;
            if (_vehicles.Count == 0)
            {
                _vehicleInfo.Text = "";
                _variantBlock.Visibility = Visibility.Collapsed;
            }
            _ready = _vehicles.Count > 0;
            _create.IsEnabled = _ready;
        }
        catch (Exception ex)
        {
            _scanStatus.Text = "扫描失败：" + ex.Message;
            _scanStatus.Foreground = UiKit.Red;
        }
        finally
        {
            _scanning = false;
            _rescan.IsEnabled = true;
        }
    }

    private void OnVehicleChanged()
    {
        var v = _vehicleCombo.SelectedItem as ScannedVehicle;
        if (v == null)
        {
            _vehicleInfo.Text = "";
            _variantBlock.Visibility = Visibility.Collapsed;
            return;
        }
        _variantCombo.ItemsSource = v.Variants;
        _variantCombo.SelectedIndex = v.Variants.Count > 0 ? 0 : -1;
        // Second level only appears when the vehicle has more than one UV.
        _variantBlock.Visibility = v.Variants.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateVariantInfo();
    }

    private void UpdateVariantInfo()
    {
        var v = _vehicleCombo.SelectedItem as ScannedVehicle;
        if (v == null) { _vehicleInfo.Text = ""; return; }
        var sv = _variantCombo.SelectedItem as ScannedVariant;
        if (sv == null && v.Variants.Count == 1) sv = v.Variants[0];
        if (sv == null) { _vehicleInfo.Text = ""; return; }

        if (string.IsNullOrEmpty(sv.UvEntry))
        {
            _vehicleInfo.Text = "未在该车辆包中找到可用 UV，无法创建工程。";
            _vehicleInfo.Foreground = UiKit.Red;
            return;
        }
        _vehicleInfo.Foreground = UiKit.Muted;
        _vehicleInfo.Text =
            "UV 条目：" + sv.UvEntry + "\n" +
            "变体类型：" + (string.Equals(sv.Kind, "attachment", StringComparison.OrdinalIgnoreCase) ? "附件（如货箱）" : "车身") +
            (v.Known ? "" : "  ·  未收录车型（从车辆包动态发现）");
    }

    private void OnBrowseParent()
    {
        var folder = DialogUtil.PickFolder(_main, "选择工程保存位置", _parent.Text);
        if (!string.IsNullOrWhiteSpace(folder)) _parent.Text = folder;
    }

    private void OnCreate()
    {
        var v = _vehicleCombo.SelectedItem as ScannedVehicle;
        var sv = _variantCombo.SelectedItem as ScannedVariant;
        if (!_ready || v == null || sv == null)
        {
            UiKit.ShowError(_main, "无法创建工程", "请先选择有效的车辆和变体（等待扫描完成）。");
            return;
        }
        if (string.IsNullOrEmpty(sv.UvEntry))
        {
            UiKit.ShowError(_main, "缺少 UV", "该车辆没有找到可用的 UV 贴图，无法创建工程。");
            return;
        }

        string name = (_name.Text ?? "").Trim();
        if (name.Length == 0)
        {
            UiKit.ShowError(_main, "工程名称", "请填写工程名称。");
            return;
        }
        if (name == "." || name == ".." || name.EndsWith(".") || name.EndsWith(" "))
        {
            UiKit.ShowError(_main, "工程名称", "工程名称不能以点或空格结尾。");
            return;
        }
        var invalid = Path.GetInvalidFileNameChars();
        if (name.IndexOfAny(invalid) >= 0)
        {
            UiKit.ShowError(_main, "工程名称", "工程名称不能包含下列字符：\\ / : * ? \" < > |");
            return;
        }

        string parent = (_parent.Text ?? "").Trim();
        if (parent.Length == 0)
        {
            UiKit.ShowError(_main, "保存位置", "请选择工程保存位置。");
            return;
        }
        string target;
        try
        {
            parent = Path.GetFullPath(parent);
            Directory.CreateDirectory(parent);
            target = Path.GetFullPath(Path.Combine(parent, name));
            if (!target.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                UiKit.ShowError(_main, "保存位置", "工程保存路径无效。");
                return;
            }
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "保存位置", "无法创建保存目录：\n" + ex.Message);
            return;
        }
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            UiKit.ShowError(_main, "保存位置", "目标文件夹已存在且不为空：\n" + target + "\n请更换工程名称或保存位置。");
            return;
        }

        string game = _main.GameDir;
        string uvExt = Path.GetExtension(sv.UvEntry);
        if (string.IsNullOrEmpty(uvExt)) uvExt = ".png";
        string uvRel = "uv/uv" + uvExt.ToLowerInvariant();
        string uvFull = Path.Combine(target, uvRel);
        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "保存位置", "无法创建工程文件夹：\n" + ex.Message);
            return;
        }

        string error;
        if (!VehicleScanner.ExtractUv(game, v.Id, sv.UvEntry, uvFull, out error))
        {
            UiKit.ShowError(_main, "复制 UV 失败", error);
            return;
        }

        int cw = 1024, ch = 1024;
        if (!MediaUtil.TryGetImageSize(uvFull, out cw, out ch) || cw <= 0 || ch <= 0)
        {
            cw = 1024; ch = 1024;
        }

        string build = SteamLocator.GetGameVersion(game);
        if (string.IsNullOrWhiteSpace(build)) build = AppState.Config.BuildId ?? "";

        var project = new Project
        {
            Name = name,
            VehicleId = v.Id,
            VariantId = sv.Id,
            VehicleName = v.Name,
            VariantLabel = sv.Label,
            Kind = string.IsNullOrEmpty(sv.Kind) ? "body" : sv.Kind,
            UvFile = uvRel,
            CanvasWidth = cw,
            CanvasHeight = ch,
            GameVersion = build,
            UvSourceZip = Path.Combine(game, "content", "vehicles", v.Id + ".zip"),
            UvSourceEntry = sv.UvEntry,
            ModId = "baps_" + Guid.NewGuid().ToString("N").Substring(0, 10),
            SkinName = "",
            Layers = new List<Layer>(),
            Export = new ExportSettings(),
        };
        project.SkinName = project.ModId;

        try
        {
            ProjectService.Save(project, target);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "保存工程失败", ex.Message);
            return;
        }

        AppState.Project = project;
        AppState.ProjectDir = target;
        AppState.ProjectFile = Path.Combine(target, ProjectService.ProjectFileName);
        AppState.Config.LastProject = AppState.ProjectFile;
        ConfigService.Save(AppState.Config);

        _main.ShowEditor();
        _main.SetStatus("已创建工程：" + project.Name + "（" + project.VehicleName + " / " + project.VariantLabel + "）");
    }
}
