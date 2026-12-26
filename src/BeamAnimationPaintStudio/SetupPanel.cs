using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Baps;

public class SetupPanel : UserControl
{
    private readonly MainWindow _main;
    private readonly TextBox _name = UiKit.Input("");
    private readonly TextBox _author = UiKit.Input("");
    private readonly TextBox _version = UiKit.Input("0.1.0");
    private readonly TextBox _desc = new TextBox
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 13,
        MinHeight = 72,
        MaxHeight = 140,
        PlaceholderText = L.T("模组描述（留空时自动生成）"),
    };
    private readonly TextBox _tags = UiKit.Input("");
    private readonly CheckBox _direct = new CheckBox
    {
        Content = L.T("允许直接下载（directDownload）"),
        FontSize = 13,
        VerticalContentAlignment = VerticalAlignment.Center,
    };
    private readonly TextBox _downloadUrl = UiKit.Input("");
    private readonly TextBox _skin = UiKit.Input("");
    private readonly TextBox _parent = UiKit.Input("");
    private readonly ComboBox _vehicleCombo = UiKit.Combo();
    private readonly ComboBox _variantCombo = UiKit.Combo();
    private readonly StackPanel _variantBlock = new();
    private readonly StackPanel _officialBlock = new();
    private readonly StackPanel _customBlock = new();
    private readonly RadioButton _modeOfficial = new() { Content = L.T("官方车辆（从游戏目录读取）"), IsChecked = true, Margin = new Thickness(0, 0, 18, 0), VerticalContentAlignment = VerticalAlignment.Center, GroupName = "setupMode" };
    private readonly RadioButton _modeCustom = new() { Content = L.T("自定义 mod 车辆"), VerticalContentAlignment = VerticalAlignment.Center, GroupName = "setupMode" };
    private readonly TextBox _customId = UiKit.Input("");
    private readonly TextBox _customName = UiKit.Input("");
    private readonly TextBox _customPackage = UiKit.Input("");
    private readonly TextBox _customUv = UiKit.Input("");
    private readonly TextBlock _customInfo = UiKit.Hint("");
    private readonly TextBlock _vehicleInfo = UiKit.Hint("");
    private readonly TextBlock _scanStatus = UiKit.Hint("");
    private readonly Button _create;
    private readonly Button _rescan;
    private List<ScannedVehicle> _vehicles = new();
    private bool _ready;
    private bool _scanning;

    public SetupPanel(MainWindow main)
    {
        _main = main;

        var header = UiKit.PageHeader(L.T("新建工程"), L.T(
            "先在“车辆”中选择大体车型；如果该车型有多个 UV（车身/变体/附件），下方会出现第二个下拉框供选择变体。\n" +
            "工程信息确认并点击创建后，程序才会从游戏车辆包中读取所选 UV 并复制到工程文件夹（仅读取路径的阶段不会读取贴图）。\n" +
            "也可以创建自定义 mod 车辆工程：手动填写车辆 ID，并提供 UV 底图（不提供则使用黑色画布）。自定义车辆不要求官方游戏目录。"));

        _vehicleCombo.SelectionChanged += (_, __) => OnVehicleChanged();
        _variantCombo.SelectionChanged += (_, __) => UpdateVariantInfo();
        _modeOfficial.Checked += (_, __) => ApplyMode();
        _modeCustom.Checked += (_, __) => ApplyMode();

        var browse = UiKit.Btn(L.T("浏览…"), false, OnBrowseParent);
        var parentRow = new Grid { ColumnSpacing = 8 };
        parentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        parentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        parentRow.Children.Add(_parent);
        Grid.SetColumn(browse, 1);
        parentRow.Children.Add(browse);

        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        modeRow.Children.Add(_modeOfficial);
        modeRow.Children.Add(_modeCustom);

        // Project card
        var projectCard = new StackPanel();
        projectCard.Children.Add(UiKit.H3(L.T("工程信息")));
        var projectForm = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        projectForm.Children.Add(UiKit.FormRow(L.T("来源"), modeRow, 140, true));
        projectForm.Children.Add(UiKit.FormRow(L.T("工程名称"), _name, 140, true, 13, null, true));
        projectForm.Children.Add(UiKit.FormRow(L.T("保存位置"), parentRow, 140, true));
        projectCard.Children.Add(projectForm);

        // Mod info card (same fields as the Edit Project Info dialog)
        _tags.PlaceholderText = L.T("用逗号分隔，例如：Paint, Livery");
        _skin.PlaceholderText = L.T("留空自动生成 baps_<模组ID>");
        var modCard = new StackPanel();
        modCard.Children.Add(UiKit.H3(L.T("模组信息")));
        var modNote = UiKit.Hint(L.T("这些内容会写入导出模组的 mod_info.json；工程名称、涂装名称同时用于导出文件命名。") + "\n" + L.T("带 * 的为必填项。"));
        modNote.Margin = new Thickness(0, 2, 0, 10);
        modCard.Children.Add(modNote);
        var modForm = new StackPanel();
        modForm.Children.Add(UiKit.FormRow(L.T("作者"), _author, 140, true, 13, null, true));
        modForm.Children.Add(UiKit.FormRow(L.T("版本"), _version, 140, true, 13, null, true));
        modForm.Children.Add(UiKit.FormRow(L.T("描述") + L.T("（选填）"), _desc, 140, true));
        modForm.Children.Add(UiKit.FormRow(L.T("标签") + L.T("（选填）"), _tags, 140, true));
        modForm.Children.Add(UiKit.FormRow(L.T("直接下载") + L.T("（选填）"), _direct, 140, true));
        modForm.Children.Add(UiKit.FormRow(L.T("下载链接") + L.T("（选填）"), _downloadUrl, 140, true));
        modForm.Children.Add(UiKit.FormRow(L.T("涂装名称") + L.T("（选填）"), _skin, 140, true));
        modCard.Children.Add(modForm);

        // Vehicle & UV card
        var vehicleCard = new StackPanel();
        vehicleCard.Children.Add(UiKit.H3(L.T("车辆与 UV")));

        // Official vehicle block
        _officialBlock.Children.Add(UiKit.FormRow(L.T("车辆"), _vehicleCombo, 140, true));
        _variantBlock.Children.Add(UiKit.FormRow(L.T("变体 / UV"), _variantCombo, 140, true));
        _variantBlock.Visibility = Visibility.Collapsed;
        _officialBlock.Children.Add(_variantBlock);
        _officialBlock.Children.Add(UiKit.FormRow(L.T("UV 信息"), _vehicleInfo, 140, true));
        _scanStatus.Margin = new Thickness(0, 4, 0, 0);
        _officialBlock.Children.Add(_scanStatus);
        _officialBlock.Margin = new Thickness(0, 10, 0, 0);
        vehicleCard.Children.Add(_officialBlock);

        // Custom vehicle block
        var pkgRow = new Grid { ColumnSpacing = 8 };
        pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pkgRow.Children.Add(_customPackage);
        var btnPkgZip = UiKit.Btn(L.T("选择 zip…"), false, PickPackageZip);
        Grid.SetColumn(btnPkgZip, 1);
        pkgRow.Children.Add(btnPkgZip);
        var btnPkgDir = UiKit.Btn(L.T("选择文件夹…"), false, PickPackageDir);
        Grid.SetColumn(btnPkgDir, 2);
        pkgRow.Children.Add(btnPkgDir);

        var uvRow = new Grid { ColumnSpacing = 8 };
        uvRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        uvRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        uvRow.Children.Add(_customUv);
        var btnUv = UiKit.Btn(L.T("选择 UV 图片…"), false, PickCustomUv);
        Grid.SetColumn(btnUv, 1);
        uvRow.Children.Add(btnUv);

        _customBlock.Children.Add(UiKit.FormRow(L.T("车辆 ID"), _customId, 140, true));
        _customBlock.Children.Add(UiKit.FormRow(L.T("显示名称"), _customName, 140, true));
        _customBlock.Children.Add(UiKit.FormRow(L.T("车辆包"), pkgRow, 140, true));
        _customBlock.Children.Add(UiKit.FormRow(L.T("UV 底图"), uvRow, 140, true));
        _customBlock.Children.Add(UiKit.FormRow(L.T("说明"), _customInfo, 140, true));
        _customBlock.Visibility = Visibility.Collapsed;
        _customBlock.Margin = new Thickness(0, 10, 0, 0);
        vehicleCard.Children.Add(_customBlock);

        _create = UiKit.Btn(L.T("创建工程并复制 UV"), true, OnCreate);
        _create.IsEnabled = false;
        _rescan = UiKit.Btn(L.T("重新扫描"), false, () => { if (!_scanning) _ = ScanAsync(); });
        var actions = UiKit.HStack(8, _create, _rescan);
        actions.Margin = new Thickness(0, 4, 0, 0);

        var panel = UiKit.PageStack();
        panel.Children.Add(header);
        panel.Children.Add(UiKit.Card(projectCard, 20));
        panel.Children.Add(UiKit.Card(modCard, 20));
        panel.Children.Add(UiKit.Card(vehicleCard, 20));
        panel.Children.Add(actions);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };

        _parent.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BeamAnimationPaintStudio");
        _name.Text = L.T("我的动画涂装");
        _customInfo.Text = L.T("车辆包用于生成材质模板：可填 .zip 或解包后的车辆文件夹；留空时程序会优先在游戏目录 content\\vehicles\\<车辆ID>.zip 查找，其次在 BeamNG 用户目录的 mods\\unpacked\\<车辆ID> 查找。\nUV 底图留空时使用黑色画布（2048×2048）。车辆 ID 只允许字母、数字和下划线。");
        ApplyMode();
        Loaded += (_, __) => { if (_modeOfficial.IsChecked == true && !_ready && !_scanning) _ = ScanAsync(); };
    }

    private bool IsCustom => _modeCustom.IsChecked == true;

    private void ApplyMode()
    {
        bool custom = IsCustom;
        _officialBlock.Visibility = custom ? Visibility.Collapsed : Visibility.Visible;
        _customBlock.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        _rescan.IsEnabled = !custom && !_scanning;
        if (custom)
        {
            _create.IsEnabled = true;
        }
        else
        {
            _create.IsEnabled = _ready;
            if (!_ready && !_scanning) _ = ScanAsync();
        }
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        _ready = false;
        _create.IsEnabled = false;
        _rescan.IsEnabled = false;
        _scanStatus.Foreground = UiKit.Muted;
        _scanStatus.Text = L.T("正在扫描游戏车型（读取游戏压缩包，可能需要几秒）…");

        string game = _main.GameDir;
        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(Path.Combine(game, "content", "vehicles")))
        {
            _scanStatus.Text = L.T("游戏目录无效，无法扫描官方车型。请通过右上角“切换游戏目录”设置，或改用自定义 mod 车辆。");
            _scanStatus.Foreground = UiKit.Red;
            _scanning = false;
            _rescan.IsEnabled = !IsCustom;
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
                _scanStatus.Text = L.F("扫描完成：找到 {0} 款可驾驶车辆。", _vehicles.Count);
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
            if (!IsCustom) _create.IsEnabled = _ready;
        }
        catch (Exception ex)
        {
            _scanStatus.Text = L.T("扫描失败：") + ex.Message;
            _scanStatus.Foreground = UiKit.Red;
        }
        finally
        {
            _scanning = false;
            _rescan.IsEnabled = !IsCustom;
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
            _vehicleInfo.Text = L.T("未在该车辆包中找到可用 UV，无法创建工程。");
            _vehicleInfo.Foreground = UiKit.Red;
            return;
        }
        _vehicleInfo.Foreground = UiKit.Muted;
        _vehicleInfo.Text =
            L.T("UV 条目：") + sv.UvEntry + "\n" +
            L.T("变体类型：") + (string.Equals(sv.Kind, "attachment", StringComparison.OrdinalIgnoreCase) ? L.T("附件（如货箱）") : L.T("车身")) +
            (v.Known ? "" : "  ·  " + L.T("未收录车型（从车辆包动态发现）"));
    }

    private void OnBrowseParent()
    {
        var folder = DialogUtil.PickFolder(_main, L.T("选择工程保存位置"), _parent.Text);
        if (!string.IsNullOrWhiteSpace(folder)) _parent.Text = folder;
    }

    private void PickPackageZip()
    {
        string f = DialogUtil.PickFile(_main, L.T("选择车辆包 zip"), "ZIP (*.zip)|*.zip|" + L.T("所有文件 (*.*)") + "|*.*");
        if (!string.IsNullOrWhiteSpace(f)) _customPackage.Text = f;
    }

    private void PickPackageDir()
    {
        string d = DialogUtil.PickFolder(_main, L.T("选择解包的车辆文件夹"), _customPackage.Text);
        if (!string.IsNullOrWhiteSpace(d)) _customPackage.Text = d;
    }

    private void PickCustomUv()
    {
        string f = DialogUtil.PickFile(_main, L.T("选择 UV 底图（PNG/JPG）"),
            "Image (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|" + L.T("所有文件 (*.*)") + "|*.*");
        if (!string.IsNullOrWhiteSpace(f)) _customUv.Text = f;
    }

    private void OnCreate()
    {
        if (IsCustom)
        {
            CreateCustom();
            return;
        }
        var v = _vehicleCombo.SelectedItem as ScannedVehicle;
        var sv = _variantCombo.SelectedItem as ScannedVariant;
        if (!_ready || v == null || sv == null)
        {
            UiKit.ShowError(_main, L.T("无法创建工程"), L.T("请先选择有效的车辆和变体（等待扫描完成）。"));
            return;
        }
        if (string.IsNullOrEmpty(sv.UvEntry))
        {
            UiKit.ShowError(_main, L.T("缺少 UV"), L.T("该车辆没有找到可用的 UV 贴图，无法创建工程。"));
            return;
        }

        string name = (_name.Text ?? "").Trim();
        if (name.Length == 0)
        {
            UiKit.ShowError(_main, L.T("工程名称"), L.T("请填写工程名称。"));
            return;
        }
        if (!ReadModInfo(out string author, out string modVersion, out string description, out string tags,
                out bool directDownload, out string downloadUrl, out string skinName)) return;
        if (!ValidateProjectNameAndParent(name, out string parent, out string target)) return;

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
            UiKit.ShowError(_main, L.T("保存位置"), L.T("无法创建工程文件夹：") + "\n" + ex.Message);
            return;
        }

        string error;
        if (!VehicleScanner.ExtractUv(game, v.Id, sv.UvEntry, uvFull, out error))
        {
            UiKit.ShowError(_main, L.T("复制 UV 失败"), error);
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
            VehicleSource = "",
            TimelineDuration = 5.0,
            Author = author,
            ModVersion = modVersion,
            Description = description,
            Tags = tags,
            DirectDownload = directDownload,
            DownloadUrl = downloadUrl,
            ModId = "baps_" + Guid.NewGuid().ToString("N").Substring(0, 10),
            SkinName = "",
            Layers = new List<Layer>(),
            Export = new ExportSettings(),
        };
        project.SkinName = string.IsNullOrWhiteSpace(skinName) ? project.ModId : skinName;
        FinishCreate(project, target);
    }

    /// <summary>读取并校验模组信息（作者、版本为 mod_info.json 必需项，其余为选填）。</summary>
    private bool ReadModInfo(out string author, out string version, out string description, out string tags,
        out bool directDownload, out string downloadUrl, out string skinName)
    {
        author = (_author.Text ?? "").Trim();
        version = (_version.Text ?? "").Trim();
        description = (_desc.Text ?? "").Trim();
        tags = (_tags.Text ?? "").Trim();
        directDownload = _direct.IsChecked == true;
        downloadUrl = (_downloadUrl.Text ?? "").Trim();
        skinName = (_skin.Text ?? "").Trim();
        if (author.Length == 0)
        {
            UiKit.ShowError(_main, L.T("模组信息无效"), L.T("请填写作者。"));
            return false;
        }
        if (version.Length == 0)
        {
            UiKit.ShowError(_main, L.T("模组信息无效"), L.T("请填写版本。"));
            return false;
        }
        return true;
    }

    private bool ValidateProjectNameAndParent(string name, out string parent, out string target)
    {
        parent = ""; target = "";
        if (name.Length == 0)
        {
            UiKit.ShowError(_main, L.T("工程名称"), L.T("请填写工程名称。"));
            return false;
        }
        if (name == "." || name == ".." || name.EndsWith(".") || name.EndsWith(" "))
        {
            UiKit.ShowError(_main, L.T("工程名称"), L.T("工程名称不能以点或空格结尾。"));
            return false;
        }
        var invalid = Path.GetInvalidFileNameChars();
        if (name.IndexOfAny(invalid) >= 0)
        {
            UiKit.ShowError(_main, L.T("工程名称"), L.T("工程名称不能包含下列字符：\\ / : * ? \" < > |"));
            return false;
        }
        parent = (_parent.Text ?? "").Trim();
        if (parent.Length == 0)
        {
            UiKit.ShowError(_main, L.T("保存位置"), L.T("请选择工程保存位置。"));
            return false;
        }
        try
        {
            parent = Path.GetFullPath(parent);
            Directory.CreateDirectory(parent);
            target = Path.GetFullPath(Path.Combine(parent, name));
            if (!target.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                UiKit.ShowError(_main, L.T("保存位置"), L.T("工程保存路径无效。"));
                return false;
            }
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("保存位置"), L.T("无法创建保存目录：") + "\n" + ex.Message);
            return false;
        }
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            UiKit.ShowError(_main, L.T("保存位置"), L.T("目标文件夹已存在且不为空：") + "\n" + target + "\n" + L.T("请更换工程名称或保存位置。"));
            return false;
        }
        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("保存位置"), L.T("无法创建工程文件夹：") + "\n" + ex.Message);
            return false;
        }
        return true;
    }

    private void CreateCustom()
    {
        string id = (_customId.Text ?? "").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z][A-Za-z0-9_]*$"))
        {
            UiKit.ShowError(_main, L.T("车辆 ID"), L.T("车辆 ID 必须以字母开头，只包含字母、数字和下划线（例如 my_car）。"));
            return;
        }
        string name = (_name.Text ?? "").Trim();
        if (name.Length == 0)
        {
            UiKit.ShowError(_main, L.T("工程名称"), L.T("请填写工程名称。"));
            return;
        }
        if (!ReadModInfo(out string author, out string modVersion, out string description, out string tags,
                out bool directDownload, out string downloadUrl, out string skinName)) return;
        if (!ValidateProjectNameAndParent(name, out string parent, out string target)) return;

        string uvSrc = (_customUv.Text ?? "").Trim().Trim('"');
        string uvRel;
        int cw, ch;
        string uvFull;
        if (uvSrc.Length > 0)
        {
            if (!File.Exists(uvSrc))
            {
                UiKit.ShowError(_main, L.T("UV 底图"), L.T("指定的 UV 图片不存在：") + "\n" + uvSrc);
                return;
            }
            string ext = Path.GetExtension(uvSrc).ToLowerInvariant();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp")
            {
                UiKit.ShowError(_main, L.T("UV 底图"), L.T("UV 底图只支持 PNG、JPG 或 BMP 图片。"));
                return;
            }
            uvRel = "uv/uv" + ext;
            uvFull = Path.Combine(target, uvRel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(uvFull)!);
                File.Copy(uvSrc, uvFull, true);
            }
            catch (Exception ex)
            {
                UiKit.ShowError(_main, L.T("UV 底图"), ex.Message);
                return;
            }
            if (!MediaUtil.TryGetImageSize(uvFull, out cw, out ch) || cw <= 0 || ch <= 0)
            {
                cw = 1024; ch = 1024;
            }
        }
        else
        {
            cw = 2048; ch = 2048;
            uvRel = "uv/uv.png";
            uvFull = Path.Combine(target, uvRel);
            if (!MediaUtil.CreateBlackCanvasPng(cw, ch, uvFull))
            {
                UiKit.ShowError(_main, L.T("UV 底图"), L.T("无法创建黑色 UV 画布。"));
                return;
            }
        }

        string pkg = (_customPackage.Text ?? "").Trim().Trim('"');
        if (pkg.Length > 0 && !File.Exists(pkg) && !Directory.Exists(pkg))
        {
            UiKit.ShowError(_main, L.T("车辆包"), L.T("指定的车辆包不存在（应为 zip 或解包后的车辆文件夹）：") + "\n" + pkg);
            return;
        }
        string display = (_customName.Text ?? "").Trim();
        if (display.Length == 0) display = id;

        var project = new Project
        {
            Name = name,
            VehicleId = id,
            VariantId = "base",
            VehicleName = display,
            VariantLabel = L.T("自定义"),
            Kind = "custom",
            UvFile = uvRel,
            CanvasWidth = cw,
            CanvasHeight = ch,
            GameVersion = AppState.Config.BuildId ?? "",
            UvSourceZip = uvSrc,
            UvSourceEntry = "",
            VehicleSource = pkg,
            TimelineDuration = 5.0,
            Author = author,
            ModVersion = modVersion,
            Description = description,
            Tags = tags,
            DirectDownload = directDownload,
            DownloadUrl = downloadUrl,
            ModId = "baps_" + Guid.NewGuid().ToString("N").Substring(0, 10),
            SkinName = "",
            Layers = new List<Layer>(),
            Export = new ExportSettings(),
        };
        project.SkinName = string.IsNullOrWhiteSpace(skinName) ? project.ModId : skinName;
        FinishCreate(project, target);
    }

    private void FinishCreate(Project project, string target)
    {
        try
        {
            ProjectService.Save(project, target);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("保存工程失败"), ex.Message);
            return;
        }

        AppState.Project = project;
        AppState.ProjectDir = target;
        AppState.ProjectFile = Path.Combine(target, ProjectService.ProjectFileName);
        ConfigService.RememberProject(project, AppState.ProjectFile);

        _main.ShowEditor();
        _main.SetStatus(L.T("已创建工程：") + project.Name + "（" + project.VehicleName + " / " + project.VariantLabel + "）");
    }
}
