<p align="center">
  <img src="docs/images/icon.png" width="128" alt="Beam PaintMotion 图标">
</p>

<h1 align="center">Beam PaintMotion</h1>

<p align="center">
  <strong>为 BeamNG.drive 制作动态涂装</strong><br>
  在车辆 UV 画布上叠加图片、GIF 和视频，实时预览并一键打包成游戏模组
</p>

<p align="center">
  <a href="https://github.com/Agua993666/BeamPaintMotion/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/Agua993666/BeamPaintMotion"></a>
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%201809%2B%20x64-0078D6">
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
</p>

<p align="center">
  简体中文 | <a href="README.en.md">English</a>
</p>

## 简介

**Beam PaintMotion** 是一个 Windows 桌面工具，用来给 [BeamNG.drive](https://www.beamng.com/) 制作**动画涂装**。你可以在车辆的 UV 画布上摆放图片、GIF 或视频图层，调整位置、大小、时间轴和动画效果，然后导出为可直接安装的 BeamNG 模组。

界面使用 **WinUI 3 + Fluent Design**，支持中文 / English、浅色 / 深色 / 跟随系统主题与 Mica 背景。

## ✨ 主要功能

- **动画图层**：支持图片、GIF、WebM / MP4 视频，多图层叠加
- **图层编辑**：位置、大小、旋转、裁剪、镜像、不透明度、速度与显隐
- **时间轴**：开始时间、显示时长、逐帧控制、循环或停在末帧
- **对称选项**：图层支持水平 / 垂直对称（映射 / 一次性克隆）
- **实时预览**：画布即时显示动画效果，支持撤销 / 重做
- **车辆支持**：读取 BeamNG.drive 官方车辆与变体，也支持自定义 mod 车辆或空白黑色画布
- **导出打包**：生成 VP9 WebM 视频、HTML 动态贴图、Lua 扩展、材质与 JBeam，并打包为模组 zip
- **自动处理 FFmpeg**：优先使用本机已安装的 FFmpeg，缺失时自动从 GitHub 下载
- **自动更新**：启动时可自动检查 GitHub Releases（可在设置中关闭），新版本在后台静默下载，下载完成后可选择现在重启更新或关闭程序后更新
- **安装包**：提供 Windows 安装程序，按用户安装，无需管理员权限

## 📷 界面预览

![设计界面](docs/images/design.png)

*设计界面：UV 画布、图层属性与时间轴*

| 主页 | 新建工程 |
| :---: | :---: |
| ![主页](docs/images/home.png) | ![新建工程](docs/images/setup.png) |
| 新建工程与最近项目 | 工程信息、模组信息与车辆 UV 选择 |

| 导出并打包 | 个性化 |
| :---: | :---: |
| ![导出并打包](docs/images/export.png) | ![个性化](docs/images/personalization.png) |
| 输出参数、导出日志与一键打包 | 主题与窗口行为 |

| 关于 |
| :---: |
| ![关于](docs/images/about.png) |
| 版本信息与开源组件 |

## 🧭 使用流程

1. **新建工程** — 选择“官方车辆（从游戏目录读取）”或“自定义 mod 车辆”，填写工程名称、作者、版本等信息（带 `*` 为必填），选择车辆与 UV。
2. **设计** — 点击“导入素材…”添加图片、GIF 或视频，在图层面板调整位置、大小、裁剪、倍速、不透明度、旋转、镜像、动画播放方式与对称选项，用时间轴控制出现时间与时长。
3. **导出并打包** — 进入“导出”，设置皮肤名称、帧率、码率、分辨率与输出目录，点击“开始导出”。程序会渲染视频、生成模组文件并打包为 `<工程名>.zip`。
4. **安装到游戏** — 把导出文件夹（或 zip）复制到 BeamNG 用户目录的 `mods` 文件夹（例如 `mods\unpacked\`），然后在车辆的涂装选项中选择对应皮肤。

> [!NOTE]
> 导出的皮肤名称、模组 ID 等会写入生成的 `mod_info.json`，工程信息也可以在新建工程时一次填好。

## 🔄 自动更新

- 默认在启动后于后台检查 GitHub Releases 的最新正式版本。
- 在 **设置 → 更新** 中可以关闭“启动时自动检查更新”，也可以手动点击“立即检查更新”。
- 发现新版本后会静默下载安装包并校验 SHA-256；下载完成后由你选择 **现在重启更新** 或 **关闭程序后更新**。
- “关闭程序后更新”会先运行当前程序直到正常退出，再由隐藏的安装助手静默安装并退出；下次启动即可使用新版本。

## 🧩 BeamNG.drive 中的实现方法

Beam PaintMotion 导出的模组通过 BeamNG.drive 的 **`htmlTexture`** 机制，把一个网页作为车辆动态贴图使用：

```
图层（图片 / GIF / 视频）
        │  FFmpeg 逐帧合成到 UV 画布
        ▼
<模组ID>.webm（VP9，无声，循环）
        │  <皮肤名>.html（<video> → <canvas>）
        ▼
htmlTexture 动态贴图 @<皮肤名>_livery
        ▲  <皮肤名>.lua（车辆扩展，自动注册）
        │
<皮肤名>.materials.json（Stage 1 baseColorMap）
        │
<车辆ID>_skin_<皮肤名>.jbeam（paint_design 皮肤部件）
```

### 1. 视频渲染

导出时，FFmpeg 以所选 UV 图为背景，按输出分辨率和帧率把可见图层逐帧合成为一个静音的 VP9 WebM 视频。每个图层的位置、缩放、旋转、裁剪、透明度、时间区间、速度和镜像都会进入滤镜图；对称图层会按映射或一次性克隆规则绘制。

### 2. HTML 动态纹理

程序为每个皮肤生成 `<皮肤名>.html`。页面中的 `<video>` 静音循环播放 WebM 视频，并把每一帧绘制到 `<canvas>` 上：

- 优先使用 `requestVideoFrameCallback` 跟随视频帧绘制；
- 不支持时退回到 `requestAnimationFrame` 循环；
- 视频加载失败或调试模式开启时会显示相应信息。

BeamNG.drive 的 `htmlTexture` 把这个页面作为贴图来源，车身漆面就会实时显示视频内容。

### 3. Lua 自动注册

生成的 `lua/vehicle/extensions/auto/<皮肤名>.lua` 会在车辆扩展加载时检查当前配置的 `paint_design` 部件。当玩家选择了对应皮肤时，脚本调用：

```lua
htmlTexture.create("@<皮肤名>_livery", "local://local/vehicles/<车辆ID>/<皮肤名>.html", 宽度, 高度, 帧率, "automatic")
```

把 HTML 页面注册为名为 `@<皮肤名>_livery` 的动态贴图。未选择该皮肤时不会注册。

### 4. 材质克隆

程序会生成 `<皮肤名>.materials.json`：

- **官方车辆**：读取游戏 `content\vehicles\<车辆ID>.zip` 中的材质 JSON，根据内置的 `data/vehicle_materials.json` 规则找到车身材质前缀；
- **自定义 mod 车辆**：扫描车辆包内的 `.materials.json`，自动探测符合涂装命名规则的材质前缀（最多 6 个）。

程序克隆匹配到的材质，生成新的材质键 `<前缀>.<皮肤名>`，并对动态材质将 Stage 1 的 `baseColorMap` 指向 `@<皮肤名>_livery`（同时开启 `diffuseMapUseUV`、清理原动态占位属性、保证 `activeLayers` 不少于 2）。材质其余结构沿用游戏原车材质，因此光照、反射等表现与官方涂装一致。

### 5. 皮肤部件

`<车辆ID>_skin_<皮肤名>.jbeam` 定义了一个 `slotType` 为 `paint_design` 的皮肤部件，`globalSkin` 为皮肤名。在车辆的涂装配置中选中它后，Lua 扩展会注册动态贴图，材质也会引用该贴图作为车身颜色来源。

### 6. 模组文件结构

```
<工程名>/
├─ mod_info.json                 名称、作者、版本、描述、标签、下载信息
├─ README.txt                    模组说明
├─ vehicles/
│  └─ <车辆ID>/
│     ├─ <模组ID>.webm           动态涂装视频
│     ├─ <皮肤名>.html           video → canvas 页面
│     ├─ <皮肤名>.jbeam          paint_design 皮肤部件
│     └─ <皮肤名>.materials.json 克隆生成的材质
└─ lua/
   └─ vehicle/
      └─ extensions/
         └─ auto/
            └─ <皮肤名>.lua      htmlTexture 自动注册扩展
```

导出同时会生成同名 `<工程名>.zip`，方便直接分享或安装。

### 说明与限制

- 生成的模组只包含动态涂装相关文件，不复制游戏原有车辆模型与 UV。
- 官方车辆 UV 不随本软件分发；软件只在本机读取游戏的 `content\vehicles` 数据。
- 自定义 mod 车辆依赖皮肤部件命名与材质前缀约定；如果游戏内没有出现涂装，请根据车辆 mod 的材质文件与游戏日志核对。
- 不同车型的车身材质数量不同，官方车辆使用内置对应关系，未收录车辆依靠自动探测。

## 🎨 界面设计

界面基于 **WinUI 3 + Fluent Design**，提供中文 / English 切换、浅色 / 深色 / 跟随系统主题以及页面切换动画。窗口启用了 **Mica 材质**：在 Windows 11 上会透出桌面壁纸的模糊色彩，系统不支持时自动回退为纯色背景。

## 🚀 安装

### 安装包

从 [Releases](https://github.com/Agua993666/BeamPaintMotion/releases) 下载最新版 `BeamPaintMotion-Setup-0.2.1.exe` 并运行。

| 项目 | 说明 |
| --- | --- |
| 系统要求 | Windows 10 1809（17763）或更高版本，x64 |
| 安装位置 | `%LOCALAPPDATA%\Programs\BeamPaintMotion`，按用户安装，无需管理员权限 |
| 首次启动 | 自动查找已安装的 BeamNG.drive（Steam AppID 284160）；找不到时可手动选择游戏目录 |
| 游戏要求 | BeamNG.drive 0.41（Steam 版）；自定义 mod 车辆工程可不依赖游戏目录 |
| FFmpeg | 优先使用本机已有的 `ffmpeg.exe`；未找到时自动从 GitHub 下载到程序目录的 `ffmpeg` 文件夹 |

> [!TIP]
> FFmpeg 只检查固定候选位置与 `PATH`，不会递归扫描整个磁盘。

### 从源码运行

需要 [.NET 10 SDK](https://dotnet.microsoft.com/)（已验证 10.0.405）：

```powershell
dotnet build src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64
.\src\BeamAnimationPaintStudio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\BeamPaintMotion.exe
```

### 数据位置

| 内容 | 位置 |
| --- | --- |
| 工程目录 | `文档\BeamPaintMotion\<工程名>\`，包含 `project.baps` 与封面 `cover.png` |
| 导出目录 | `文档\BeamPaintMotion\exports\`（可在导出页修改） |
| 配置文件 | `%LOCALAPPDATA%\BeamPaintMotion\config.json` |
| 下载的 FFmpeg | 程序目录 `ffmpeg\`；不可写时使用 `%LOCALAPPDATA%\BeamPaintMotion\ffmpeg\` |

## ⌨️ 常用快捷键

| 操作 | 快捷键 |
| --- | --- |
| 新建 / 打开工程 | `Ctrl+N` / `Ctrl+O` |
| 保存工程 | `Ctrl+S` |
| 撤销 / 重做 | `Ctrl+Z` / `Ctrl+Y` 或 `Ctrl+Shift+Z` |
| 复制 / 删除图层 | `Ctrl+D` / `Delete` |
| 图层上移 / 下移 | `Ctrl+↑` / `Ctrl+↓` |
| 播放 / 暂停 | `空格` |
| 上一帧 / 下一帧 | `Ctrl+←` / `Ctrl+→` |
| 跳到时间轴开头 / 结尾 | `Home` / `End` |
| 适应窗口 / 缩放 100% | `Ctrl+0` / `Ctrl+1` |
| 放大 / 缩小画布 | `Ctrl+加号` / `Ctrl+减号`，或 `Ctrl+滚轮` |
| 微调选中图层位置 | 点击画布后使用方向键；按住 `Shift` 更精细 |
| 按原比例缩放图层 | 按住 `Shift` 拖动右下角手柄 |
| 导出并打包 | `Ctrl+E` |
| 快捷键帮助 | `F1` |

## 🛠️ 构建与打包

### 环境

- Windows 10 1809（17763）及以上，x64
- .NET SDK 10.0.405 或更新
- 打包安装包需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)（已验证 6.7.3）

### 发布应用

```powershell
dotnet publish src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64 -o dist\publish
```

应用为自包含发布（无需安装 .NET 或 Windows App SDK 运行时），只引用实际使用的 Windows App SDK 组件，并裁剪了未使用的语言资源。发布目录约 294 个文件、164 MB。

### 编译安装包

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\BeamPaintMotion.iss
```

输出 `dist\BeamPaintMotion-Setup-0.2.1.exe`（约 43 MB）。重新构建前请先关闭正在运行的 Beam Paint Motion。

发版时也可以传入版本号：

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DMyAppVersion=0.2.1 /DMyAppVersionQuad=0.2.1.0 installer\BeamPaintMotion.iss
```

### 自动发布

把版本号写入 tag（格式必须为 `vX.Y.Z`，例如 `v0.2.1`）并推送后，`.github/workflows/release.yml` 会使用 .NET 10 和 Inno Setup 自动构建安装包、生成 `SHA256SUMS.txt`，并创建一个 GitHub Release。用户端自动更新器读取的就是该 Release 中名为 `BeamPaintMotion-Setup-X.Y.Z.exe` 的资产。

更新检查通过 GitHub Releases 的 Atom 源（`releases.atom`）读取最新稳定版本，不占用 GitHub REST API 的匿名请求配额；版本、安装包和 `SHA256SUMS.txt` 仍直接从 Release 资产获取。

## 📁 仓库结构

```
src/BeamAnimationPaintStudio/    应用源码（WinUI 3 / C#）
  ├─ data/                       模板、车辆与材质数据
  ├─ Assets/                     应用图标
  └─ *.cs                        界面、服务与导出逻辑
official-uv/                     官方车辆 UV 提取脚本与目录清单（不含 UV 图片）
docs/                            README 截图、需求与交接文档
installer/                       Inno Setup 安装包脚本与语言文件
LICENSE                          GPL-3.0-only
```

> 应用显示名和可执行文件名为 **BeamPaintMotion**；仓库目录与源码子目录仍沿用早期名称 `BeamAnimationPaintStudio`。

更多需求与实现记录见 [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) 和 [docs/HANDOFF.md](docs/HANDOFF.md)。

## 🙏 致谢

- [WinUI 3 / Windows App SDK](https://learn.microsoft.com/windows/apps/winui/winui3/)
- [.NET 10](https://dotnet.microsoft.com/)
- [FFmpeg](https://ffmpeg.org/)（`libvpx-vp9` 编码）
- [Inno Setup](https://jrsoftware.org/isinfo.php)

## 📄 许可证

本项目基于 [GPL-3.0-only](LICENSE) 许可发布。Copyright (c) 2026 Agua123。

BeamNG.drive 及其官方车辆资产、UV 贴图归 BeamNG GmbH 所有，不随本项目分发。
