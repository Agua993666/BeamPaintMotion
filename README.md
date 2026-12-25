# BeamAnimationPaintStudio（基础功能版）

BeamNG.drive 动画涂装制作工具：把图片或视频作为涂装图层，贴到官方车辆 UV 上，导出为
VP9 WebM 视频，并自动打包成可安装的 BeamNG 模组。

本版本是需求文档 [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) 中“MVP 基础版”的可运行实现，界面目前只有中文。

## 运行环境

- Windows 10 / 11。
- .NET 6 Desktop Runtime（开发机使用 .NET SDK 6.0.428 构建）。
- BeamNG.drive 0.41（Steam 版；首次启动会自动定位游戏并校验 Steam 库与 appmanifest）。
- ffmpeg（仅 `ffmpeg.exe` 即可，不需要 ffprobe；程序依次查找 `BAPS_FFMPEG` 环境变量、
  程序目录、`C:\Program Files\TRCCCAP\`、`C:\Program Files (x86)\TRCCCAP\`、
  `C:\ffmpeg\bin\`、`C:\Program Files\ffmpeg\bin\` 和 PATH）。
  本机实际路径为 `C:\Program Files\TRCCCAP\ffmpeg.exe`，需要 libvpx-vp9 编码器。

## 构建

```powershell
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1"
$env:MSBUILDDISABLENODEREUSE="1"
dotnet build .\src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -m:1 -nodeReuse:false
```

不依赖 NuGet 网络包，全部为 WPF（.NET 6）自带组件。**构建前先关闭正在运行的程序**，
否则会因 `bin\Release\net6.0-windows\BeamAnimationPaintStudio.dll` 被占用而构建失败。

## 运行

```powershell
dotnet .\src\BeamAnimationPaintStudio\bin\Release\net6.0-windows\BeamAnimationPaintStudio.dll
```

直接运行 `BeamAnimationPaintStudio.exe` 也等价；exe 未签名，首次可能遇到 SmartScreen
提示，选择“更多信息 → 仍要运行”即可。

## 使用流程

1. **首次启动**：自动从 Steam 库定位 `BeamNG.drive` 并校验，只把游戏目录路径保存到
   `%LOCALAPPDATA%\BeamAnimationPaintStudio\config.json`。找不到时可在“首次启动”窗口里
   手动选择目录，或退出后重新启动再试。
2. **新建工程**：填写工程名和保存位置后，程序扫描游戏 `content\vehicles\*.zip`，列出
   可驾驶车辆（Car / Truck / Heavy Machinery）以及内置目录中的变体。多 UV 车辆会出现
   第二级“变体”下拉框；单 UV 车辆不会出现。创建时把所选 UV 复制到工程的 `uv\` 目录。
3. **编辑**：导入图片或视频素材（可多选），每个素材成为一个图层；在画布上拖动移动、
   拖右下角手柄缩放，或在右侧直接输入名称、X/Y、宽/高（按 UV 画布百分比）、开始时间
   （秒）、速度（倍）。可保存、移除、重新指定来源文件。
4. **导出**：设置 FPS、码率（Mbps）、分辨率（宽/高，0 表示自动）、是否在 HTML 中开启
   调试叠加与 `[VTStats]` 日志，以及输出目录。程序调用 ffmpeg 生成 VP9 WebM，并按车辆
   和所选变体从游戏官方材质中克隆车身材质，生成 HTML + Lua 扩展 + jbeam + materials.json，
   打包为 `<模组名>.zip` 和同名文件夹。
5. **安装模组**：把生成的 `<模组名>.zip` 放入 BeamNG 用户数据的 `mods` 目录（或通过游戏内
   模组管理器安装），启动游戏后在涂装/喷漆设计里选择生成的皮肤。基础版未在游戏内做自动
   实车测试。

## 输出与工程文件

- 工程文件：`<工程目录>\project.baps`（UTF-8 JSON）。请整体保留工程目录，尤其是 `uv\`
  和 `preview\` 子目录。
- 导出结果默认位于 `我的文档\BeamAnimationPaintStudio\exports\`。
- 模组内容：`mod_info.json`、`README.txt`、`vehicles\<车辆>\<皮肤>.webm / .html / .jbeam /
  .materials.json`、`lua\vehicle\extensions\auto\<皮肤>.lua`。

## 本版范围与已知差异

对照 [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md)，基础版已实现：

- 首次启动定位游戏目录并校验 Steam 库（仅保存路径，不复制游戏资源）；
- 新建工程时动态扫描官方可驾驶车辆与 UV，两级车型/变体选择，UV 复制到工程目录；
- 多图层导入、位置/大小调整、缩放/移动、保存与打开工程（来源文件缺失时有占位提示）；
- 调试图层、`[VTStats]` 日志、VP9 WebM 视频导出（始终静音）；
- 自动生成并打包 BeamNG 模组；支持官方车身材质，以及 H-Series 货箱的可涂装变体。

尚未实现 / 与需求文档有差异的部分：

- 界面使用 **WPF（.NET 6）** 实现，而非需求中期望的 WinUI 3。构建环境没有 Windows SDK、
  Windows App SDK、NuGet 源且无网络，无法离线安装 WinUI 3 所需包；WPF 是可离线构建的
  可行替代。
- 目前界面为中文，尚未提供中英双语切换。
- 素材导入/移动/缩放已可用，但完整图层系统、时间轴编辑、撤销/重做和绘制工具属于后续版本。
- 官方车体之外的材质（玻璃、内饰、灯光、轮胎等）不生成；自定义模组车辆的材质映射尚未
  在界面中完整开放。
- 未进行游戏内自动化测试与真实 GPU 性能测量；调试日志中提供简化帧率统计用于排查。
- 没有提供 exe 签名，首次运行可能有 SmartScreen 提示。

## 数据与测试资料

- `src\BeamAnimationPaintStudio\data\vehicle_catalog.json`：42 款官方可驾驶车辆与 52 个 UV
  变体的目录（名称来自游戏 en-US 翻译文件）。
- `src\BeamAnimationPaintStudio\data\vehicle_materials.json`：各车型/变体的车身材质前缀与
  是否动态替换的映射。
- `src\BeamAnimationPaintStudio\data\templates\`：生成的涂装 HTML 与 Lua 扩展模板。
- `official-uv\`：仅用于开发阶段核对官方 UV，不随应用分发；其中提取出的官方 UV 图片
  已在 `.gitignore` 中排除，不会进入 Git 仓库。运行时不从这里取 UV。
- `_probe\`：构建与导出验证脚本（例如 `ExportTest` 无头导出测试），不属于发行内容，
  已整体被 `.gitignore` 忽略。
- [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md)：完整需求与已经确认的决策记录；
  [docs/HANDOFF.md](docs/HANDOFF.md)：前期技术调研记录。

## 仓库结构

```text
BeamAnimationPaintStudio/
├─ src/BeamAnimationPaintStudio/             应用源码与工程文件（WPF .NET 6）
│  ├─ *.cs / BeamAnimationPaintStudio.csproj
│  └─ data/                                  运行期数据（车型目录、材质映射、HTML/Lua 模板）
├─ official-uv/                              UV 提取脚本与元数据（图片不入库）
├─ docs/                                     需求与技术调研文档
├─ README.md / .gitignore / .gitattributes
└─ （本地但不入库）_probe/ sessions/ .dotnet/ .nuget/ .dsh-vision-router/
```

克隆仓库后可直接用上面的构建命令生成程序；`_probe/`、`sessions/` 等本地目录
按需重新准备。
