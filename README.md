# Beam PaintMotion

> 应用显示名为 **Beam PaintMotion**（exe 文件 `BeamPaintMotion.exe`）；仓库目录与 `src` 源码子目录仍沿用旧名 `BeamAnimationPaintStudio`。

BeamNG.drive 动画涂装制作工具：在类似 paint.net 的编辑器里，把图片、GIF、视频和手绘内容
贴到车辆 UV 上，导出为 VP9 WebM 视频，并自动打包成可安装的 BeamNG 模组。
窗口标题、关于页、状态栏品牌与任务栏图标均使用 Beam PaintMotion 名称和蓝紫色油漆滴 + 播放三角图标
（`src\BeamAnimationPaintStudio\Assets\app.ico` 与 `app.png`，由 csproj 的 `ApplicationIcon` 嵌入 exe 并在运行时设为窗口图标）。

界面采用 **Fluent Design**（WinUI 3 官方 `TitleBar` 控件：标题栏高 48 DIP（`PreferredHeightOption = Tall`，系统最小化/最大化/关闭按钮为大号款式），内置返回按钮、应用标题，最小化/最大化/关闭由系统标题栏处理；支持浅色 / 深色主题）并支持
**中文 / English** 实时切换（左侧导航栏最下方“设置”入口 → 设置弹窗 → 语言），选择保存在本地配置中。程序按 Per-Monitor V2 DPI 感知，
窗口与控件使用设备无关像素，不同缩放比例下文字与布局保持清晰；窗口可自由缩放，最小尺寸 900×600（DIP）。
启动时窗口默认取主显示器工作区（不含任务栏）宽高的 80%，并在工作区内居中（低于最小尺寸时取最小尺寸、但不超过工作区）；
设置弹窗「个性化」页的「窗口行为」区可选择「每次启动居中（显示器工作区的 80%）」或「恢复上次窗口大小与位置」：后者在正常关闭窗口时记住位置和大小（窗口最大化/最小化时不更新记录），下次启动恢复并在超出显示器工作区或小于最小尺寸时自动夹回合法范围。
主页顶部是整块“新建工程”按钮（16 DIP 圆角白底卡片，带与工程卡片同款的 1 DIP 描边和 `ThemeShadow` 轻微投影），
“已保存的工程”以 Flutter/Material 风格卡片列表展示：每张卡片 360 DIP 宽、16 DIP 圆角、
1 DIP 细边框并带轻微投影；上半部是 326×180 DIP、8 DIP 圆角的设计图缩略图（黑底上按工程画布比例合成 UV 图与所有可见图层，
含不透明度、旋转、水平/垂直翻转与镜像预览，素材不可用时显示占位图标；GIF/WebP/视频图层封面取静态首帧
——优先复用已抽出的预览帧或图层预览图，没有时只解码动图第一帧，卡片上不会播放动画）；保存工程时还会在工程目录生成
一张 648×356 的静态封面 `cover.png`，主页优先异步加载该封面（先显示占位图标，加载完成替换，不阻塞页面），
没有封面时回退到上述即时合成并异步解码 UV 与图层图像。下半部依次是项目名称（16 号粗体）、
车型（“车辆：品牌 / 车型”）、路径（单行省略，悬停显示完整路径）、修改时间（`yyyy-MM-dd HH:mm:ss`）；
标题行右侧是圆形删除按钮（点击从列表移除，不删除磁盘上的工程文件）；整卡其余区域点击打开工程，悬停时背景变为浅灰蓝
（#F7F9FC）；工程文件不存在时卡片置灰并在名称后显示“（文件不存在）”。左侧导航栏最下方的“设置”入口打开
一个设置弹窗（左侧分类列表、右侧内容面板），分类包含 路径调整 / 语言 / 个性化 /
关于。
「个性化」页上半部分为主题设置，下半部分为「窗口行为」区；「关于」页顶部居中显示应用图标（`Assets/app.png`）、名称「Beam PaintMotion」与「版本 0.1.0 · 由 WinUI 3 驱动」「By Agua123 · 使用 DeepSeek Harness 制作」署名，下面是版本说明与「使用的开源项目」列表。
个性化：设置弹窗「个性化」页提供 浅色 / 深色 / 跟随系统 三个单选，选择后立即应用到标题栏、主页、设计、导出与各弹窗并写入配置
（`AppConfig.Theme`，默认跟随系统），下次启动沿用；「跟随系统」通过 Windows `UISettings` 读取当前深色/浅色应用模式，并监听
`ColorValuesChanged` 在系统切换明暗时自动更新界面。深色主题采用 WinUI Fluent 深色调色板（页面底 #202020、
卡片/面板 #2B2B2B、画布宿主 #16181C、强调色 #60CDFF 等），画布、时间轴、图层列表与卡片随主题同步切换。
窗口启用 WinUI Mica 材质（Windows 11，`MicaController.IsSupported()` 为真时设置 `MicaBackdrop`，窗口根背景改为透明并让标题栏、卡片、面板与导航栏以 Fluent 半透明填充/笔触透出糊化的桌面背景；不支持时自动回退为纯色主题背景）。
错误与完成提示统一使用 WinUI `ContentDialog`（带图标标题、可选中文本与“确定”按钮，随主题切换），不再使用 Win32 `MessageBox`；弹窗会自动回到窗口 UI 线程并从主窗口或首次启动的游戏目录窗口（`App.ActiveWindow`）取 XamlRoot，后台线程或未指定窗口的未处理异常同样以 WinUI 弹窗显示；设置弹窗内“选择游戏目录…”校验失败时在页面内以红字提示，避免与已打开的对话框冲突。
所有页面（主页、新建工程、设计、导出）共用 WinUI `NavigationView` 左侧栏：导航项为 主页 / 设计 / 导出，栏底为 设置（齿轮 FontIcon 16 号，含文本“设置”，折叠时仅显示齿轮图标）；
栏顶是控件自带的展开/折叠开关（展开 260 DIP / 折叠为 48 DIP 图标窄栏，悬停显示名称提示），折叠状态保存在配置中。
页面切换使用 `UIElement` 隐式过渡（`OpacityTransition` / `TranslationTransition`，240ms）：前进时新页面自右侧 40 DIP 淡入平移、旧页面淡出并向左退场，点击标题栏返回按钮时方向相反；同一页面原地刷新不播放动画。设置弹窗左侧分类切换也使用同一过渡：向后一类（列表下方）从右侧滑入、向前一类从左侧滑入，原内容向左/向右淡出，重复点击当前分类或弹窗重建（切换语言/主题）不播动画。
未新建或打开工程时，设计 / 导出 两项置灰不可进入，只有新建或打开工程后才可用；打开主页时侧栏仍在左侧显示。
所有页面采用统一的「大标题 + 问号帮助 + 内容」版式：标题为 28 号粗体（Bold，中英文均实心加粗），
标题右侧是 16 DIP 的小问号图标，鼠标悬停弹出该页的说明文字；
所有页面均左对齐并占满工作区，大标题的起始位置与页边距完全一致（顶部留白 12 DIP、块间距 14 DIP，与编辑界面相同）；左右边距 40 DIP（计及 28 号标题行高在上方的视觉留白后，明显大于顶部留白）；编辑界面也在画布上方显示大标题与问号帮助。
新建工程页不再提供“返回首页”按钮，统一通过左侧栏的 主页 导航项返回；标题栏使用 WinUI `TitleBar` 控件的返回按钮（`IsBackButtonVisible` / `IsBackButtonEnabled` + `BackRequested`），记录页面访问历史并可逐级返回上一页，没有可返回的历史时按钮置灰禁用；设置入口位于左侧导航栏最下方（`NavigationView.FooterMenuItems`，齿轮 FontIcon 16 号，含文本“设置”，折叠时仅显示齿轮图标，点击打开设置弹窗，关闭后导航选中项恢复到当前页面），`AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall` 使标题栏与系统最小化/最大化/关闭按钮呈大号款式（48 DIP 高、175% DPI 下每个按钮 72×72 物理像素）。WinUI 1.8 在高 DPI 下会把 `AppWindow.TitleBar.RightInset`（物理像素）直接写入模板的右侧内边距列导致右侧内边距偏宽，程序按光栅化缩放换算回 DIP 修正。
工具栏、时间轴控制行与右侧属性栏会随窗口宽度自动折行或调整宽度，窄窗口的时间轴与放大的画布均提供常显可拖动的水平/垂直滚动条。
设计页版式（原“编辑界面”，侧栏与页面大标题均改称“设计”）：顶部工具栏（导入/保存/撤销/重做/快捷键与第二行的 − / 百分比 / + / 适应窗口）整体包在一圈浅色边框内，
两行按列对齐：− 与“导入素材…”左对齐、百分比在 − / + 之间居中、“适应窗口”与“保存”左对齐；非主按钮鼠标悬停/按下/禁用都有明显的底色与描边反馈（禁用态按钮内容明显变灰）；
右侧“选中图层属性”与上方“图层”标题同字号，标题与上方按钮行、与下方输入区的间距一致；属性为两列布局（X/Y、宽/高、开始/长度、裁剪/倍速、不透明度/旋转，不再显示秒/倍/° 等单位），各输入框的左右边缘垂直对齐；
对称与属性面板说明改为小问号（悬停显示 ToolTip）；数值输入框聚焦时右侧出现上下箭头（位于输入框右侧独立列，不遮挡数值），可点击微调数值（不弹出错误提示）；
图层列表项与列表保持同样圆角并带分割线，选中项显示 WinUI 风格左侧圆角强调色指示条（带淡入展开动画）与浅灰底、文字保持常规颜色，未选中行悬停有浅灰反馈；指示条列始终占位保证各行复选框与名称对齐，复选框点击区只覆盖方框本身（点击行内其余空白只改选中、不切换可见性）；
时间轴去掉标题/说明与下方的“工程总时长”文本，刻度时间文字居中压在刻度线上并按可用宽度自动抽稀不重叠，“应用”按钮与总时长输入框等高；
图层条块与两端控制柄采用圆角 Fluent 样式。
本程序对应需求文档 [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) 中描述的全部功能。

## 运行环境

- Windows 10 1809 (17763) 及以上 / Windows 11。
- .NET 10 SDK（构建需要；开发机使用 10.0.405）。程序为未打包的自包含 x64 应用，
  最终用户无需另行安装 .NET 或 Windows App SDK 运行时。
- BeamNG.drive 0.41（Steam 版；首次启动会自动定位游戏并校验 Steam 库与 appmanifest）。
  自定义 mod 车辆工程不依赖官方游戏目录。
- ffmpeg（`ffmpeg.exe` 必需，`ffprobe.exe` 可选）：程序只检查固定位置（`BAPS_FFMPEG` /
  `BAPS_FFPROBE` 环境变量、程序目录及其 `ffmpeg\` 子目录、`%LOCALAPPDATA%\BeamPaintMotion\ffmpeg\`（同时兼容改名前的 `%LOCALAPPDATA%\BeamAnimationPaintStudio\ffmpeg\`）、
  `%LOCALAPPDATA%\Microsoft\WinGet\Links\`、`%USERPROFILE%\scoop\shims\`、
  `%ProgramData%\chocolatey\bin\`、`C:\Program Files\TRCCCAP\`、`C:\Program Files (x86)\TRCCCAP\`、
  `C:\ffmpeg\bin\`、`C:\Program Files\ffmpeg\bin\` 和 PATH），不做任何递归扫盘。
  本机已有 `C:\Program Files\TRCCCAP\ffmpeg.exe`，直接使用；若全部找不到，启动后在后台从
  GitHub（eugeneware/ffmpeg-static b6.1.1 的 `ffmpeg-win32-x64.gz` / `ffprobe-win32-x64.gz`，
  下载后校验 SHA256）下载并解压到程序安装目录的 `ffmpeg\` 文件夹（该目录不可写时回退到
  `%LOCALAPPDATA%\BeamPaintMotion\ffmpeg\`），状态栏会提示下载进度与结果。需要 libvpx-vp9 编码器。
  首次启动（或游戏目录失效）打开“游戏目录”窗口时，程序在游戏目录检测结束后会在该窗口内接着检测 FFmpeg，
  并在窗口里显示“已找到 FFmpeg：路径”或下载进度及结果。

## 构建

需要 .NET 10 SDK（`net10.0-windows10.0.19041.0`）与 NuGet 上的
Windows App SDK 组件包（`Microsoft.WindowsAppSDK.Base` 1.8.251216001、`.Foundation` 1.8.260803002、
`.InteractiveExperiences` 1.8.260708001、`.WinUI` 1.8.260803003、`.DWrite` 1.8.25122902；不引用
带 AI/ML 载荷的总包和 `.Runtime` 全量包）、`Microsoft.Windows.SDK.BuildTools` 10.0.26100.4654；
开发机可用本机 SDK 或 `dotnet-install.ps1` 安装到 `.dotnet/`（已在 `.gitignore` 中忽略）。

```powershell
$env:DOTNET_CLI_HOME="$PWD\.dotnet"
$env:NUGET_PACKAGES="$PWD\.nuget"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1"
$env:MSBUILDDISABLENODEREUSE="1"
dotnet build .\src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64 -m:1 -nodeReuse:false
```

界面层使用 WinUI 3（Windows App SDK 1.8 + .NET 10），未打包（`WindowsPackageType=None`）且自包含
（`WindowsAppSDKSelfContained=true`、`SelfContained=true`、x64）。**构建前先关闭正在运行的程序**，
否则会因输出目录中的 `BeamPaintMotion.dll` 被占用而构建失败。

## 运行

```powershell
.\src\BeamAnimationPaintStudio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\BeamPaintMotion.exe
```

程序为未打包的自包含 x64 应用，直接运行 exe 即可（不需要另装 .NET 运行时或 Windows App SDK）。
exe 未签名，首次可能遇到 SmartScreen 提示，选择“更多信息 → 仍要运行”即可。

## 打包安装包

安装包使用 Inno Setup 编译（开发机使用 6.7.3，`ISCC.exe` 位于 `%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`），
中文界面语言文件在 `installer\Languages\ChineseSimplified.isl`。先关闭正在运行的程序，然后：

```powershell
.\_probe\dotnet10\dotnet.exe publish .\src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64 -m:1 -nodeReuse:false -o .\dist\publish
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" .\installer\BeamPaintMotion.iss
```

- 发布产物在 `dist\publish\`（自包含 x64，无需另装 .NET / Windows App SDK）。WinUI 运行时需要在发布目录中带上应用资源文件 `BeamPaintMotion.pri`（缺失时程序启动报 `0xc000027b` / 800f1000）；csproj 中的 `CopyAppPriToPublish` 目标会在 publish 后自动把构建生成的该文件复制到发布目录。
- 为减小体积，csproj 只引用用到的 Windows App SDK 组件包，不引用带 AI/ML 载荷的总包和 `.Runtime` 全量包（否则会带上 `onnxruntime.dll`、`DirectML.dll` 等约 40 MB 无关文件）；`PruneUnusedCultureResources` 目标会在 publish 后删除 WinUI 其余语言的 `.mui` 目录，只保留 `zh-CN`、`zh-TW`、`en-US`、`en-us`、`en-GB`。精简后的发布目录约 294 个文件 / 164 MB。
- 安装程序输出为 `dist\BeamPaintMotion-Setup-0.1.0.exe`：默认按当前用户安装到 `%LOCALAPPDATA%\Programs\BeamPaintMotion`（无需管理员权限），可选中文 / English 安装界面，创建开始菜单和桌面快捷方式，包含卸载程序（卸载时一并删除程序目录下的 `ffmpeg\` 下载缓存）；构建需 Windows 10 1809 (17763) 及以上、x64。
- 安装包同样未签名，首次运行可能出现 SmartScreen 提示，选择“更多信息 → 仍要运行”即可。
- `dist/` 已加入 `.gitignore`，不入库；需要重发版时按上述命令重新发布并编译即可。

## 使用流程

1. **首次启动**：自动从 Steam 库定位 `BeamNG.drive` 并做本地离线校验（库路径、清单
   `appmanifest_284160.acf`、安装目录），只把游戏目录路径与校验结果保存到
   `%LOCALAPPDATA%\BeamPaintMotion\config.json`（首次以新名字启动时会自动从改名前的
   `%LOCALAPPDATA%\BeamAnimationPaintStudio\config.json` 复制一份，语言 / 主题 / 游戏目录 / 最近工程都会保留），不扫描车辆、不读取 UV。
   找不到时可手动选择目录或重试；之后每次启动只检查已保存路径是否有效，失效时提示重新定位。
   设置弹窗中“路径调整”页可修改游戏路径。校验未通过时仍可使用自定义 mod 车辆。
   首页“**已保存的工程**”列出所有保存过的工程（默认保存目录扫描 + 最近打开记录），可一键打开
   或从列表移除（不会删除磁盘上的工程文件）。在工程卡片上点**右键**可打开菜单：**编辑工程信息**（工程名称、
   作者、版本、描述、标签、直接下载、下载链接、涂装名称；带 `*` 的为必填项：工程名称 / 作者 / 版本，其余选填；
   保存后写回该工程的 `project.baps`，并用于导出的
   `mod_info.json`）或**打开文件所在路径**（在资源管理器中选中该工程的 `project.baps`）。
2. **新建工程**：
   - **模组信息**：新建工程时直接填写 作者*、版本*（默认 `0.1.0`）、描述、标签、直接下载
     （`directDownload`）、下载链接、涂装名称，与“编辑工程信息”对话框使用同一套 `mod_info.json` 字段；
     带 `*` 的为必填项（工程名称 / 作者 / 版本），保存前校验。
   - **官方车辆**：选择工程名和保存位置后，程序扫描游戏 `content\vehicles\*.zip`，从各车
     `info.json` 动态检测可驾驶车辆（Car / Truck / Heavy Machinery）及 UV 变体；多 UV 车辆
     出现第二级“变体 / UV”下拉框。确认后才会把所选 UV 复制到工程的 `uv\` 目录。
     官方新增载具也会自动被发现；官方车辆已知车辆 ID，界面不显示自定义车辆 ID 输入框。
   - **自定义 mod 车辆**：输入车辆 ID、显示名称，选择车辆包（zip 或解包文件夹），可导入
     UV 图片（PNG/JPG/BMP），留空则使用 2048×2048 黑色画布。车辆包用于读取材质模板；
     留空时导出阶段会依次查找 `<游戏目录>\content\vehicles\<车辆ID>.zip`、Steam/本地 BeamNG
     用户目录 `mods\unpacked\<车辆ID>`、`mods\<车辆ID>.zip` 等位置。
3. **编辑**：
   - 工具栏 **导入素材…** 可多选图片（png/jpg/jpeg/bmp/gif/webp）与视频（webm/mp4/mov/mkv/
     avi/m4v/ogv），也可以把文件**拖放到画布**上导入。GIF 与视频按动画图层处理（读取时长，
     可设起始/长度/裁剪/倍速/不透明度/播放方式）；静态图片是静态图层。
     **实时预览**：画布按当前预览时间直接显示各图层（视频/GIF 由 ffmpeg 抽成 12 fps 低分辨率帧并缓存
     到 `preview_frames\<图层ID>\`，最多前 180 秒）；预览帧预先完整解码为 SoftwareBitmapSource 并缓存
     最近 32 帧、预取后续 3 帧；换帧时新旧两张 Image 叠放，旧帧保持可见，等新帧渲染完成后再隐藏旧帧，
     所以多图层同时换帧、开始播放时都不会闪白；画布始终严格按当前预览时间显示（所见即所得），
     暂停时也只显示时间窗（开始～结束）内的图层，不会额外显示时间窗外的选中图层；时间轴上方的“上一帧 / 播放·暂停 / 下一帧”
     按钮与“预览时间”滑块控制动画（单帧步进 = 1/导出帧率，滑块步进 0.01 秒，可用方向键微调）；编辑操作（移动/缩放/旋转/镜像/显隐/
     透明度）即时反映在画布上，无需导出。镜像通过图层内图像的负缩放变换翻转预览（静态图、视频/GIF 帧都适用），
     图层边框与缩放手柄保持不翻转，镜像后的图层仍可正常拖动与缩放。
   - **图层**：右侧列表从上到下对应画面前后顺序。支持 上移 / 下移 / 复制 / 移除 / 重新指定素材；
     每层可设 名称、X/Y/宽/高（画布百分比）、起始时间（秒）、长度（秒，必须 >0）、裁剪起点（秒）、
     倍速、不透明度（0–100%）、旋转角度（°）、水平/垂直镜像、动画播放（循环播放 / 播完停在
     最后一帧）、可见、锁定。锁定的图层不能在画布上拖动/缩放。
     图层可移出画布边缘：X/Y 不再限制在 0–100% 内（可为负或大于 100），画布拖动、方向键微调与属性面板都允许越界，
     超出画布的部分仅在界面上显示，导出时按画布范围裁掉。
     画布上鼠标拖动移动、拖右下角手柄缩放（旋转/镜像后仍可正常拖动与缩放）；鼠标移到右下角调整大小
     手柄上时指针变为调整大小样式（↘↖）；拖动右下角手柄缩放时
     按住 Shift 可按原比例（拖拽开始时的像素宽高比）等比缩放。
     点击画布中的空白处（没有点中任何可见图层）可取消当前选择，属性面板与选择框随之清空。
     源文件丢失时显示占位符，并在导出前报错。
    - **对称属性（按图层）**：每个图层在“选中图层属性”中可选 对称 = 无 / 映射 / 克隆；对称线方向
      （垂直居中（左右对称）或水平居中（上下对称））与位置（%）（0–100，0=顶部/左边）两项仅在对称
      设为 映射 或 克隆 时显示，点“应用属性”生效。
      **映射**：图层显示并导出一份随本体联动的镜像（与本体一起移动/缩放/旋转/镜像/播放变化，不能单独编辑）；
      仅在该图层被移动/缩放时于画布显示橙色虚线对称线，静止时隐藏（方向键微调会短暂显示后自动隐藏），
      导出时在过滤图中追加镜像图层。**克隆**：点“应用属性”时按当前对称线与位置一次性创建独立图层
      （名称“原名 对称副本”，新 Id），完成后源图层与副本都不带映射关系、互不关联，可分别编辑/删除。
      垂直居中=以左右方向的垂直线为对称轴（左右翻转），水平居中=以上下方向的水平线为对称轴（上下翻转）。
   - **时间轴**：底部时间轴显示各图层的条块与橙色播放头；拖动条块改起始时间，拖动左端手柄裁剪开始（被裁剪掉的部分以淡色显示），拖动右端手柄调整结束时间，与 AE 时间轴一致。
     “总时长(秒)”直接设定工程总时长（0.05–1800，新工程默认 5 秒），不再自动推算；
     旧版工程（没有总时长字段或长度为 0）打开时会自动换算为显式时长。
     时间轴刻度与图层条共享同一水平滚动区域：窗口较窄时内容按可用宽度自适应，必要时出现横向滚动条，
     行标签固定不动、刻度与条块一起左右滚动。
   - **画布缩放**：工具栏 − / + 调整缩放，Ctrl+滚轮缩放画布；“适应窗口”使画布随窗口大小
     等比例缩放（窗口拖动/最大化时自动适应）。缩放范围 5%–500%。放大后画布下方/右侧显示常显的
      滚动条，可拖动滑块或点击轨道跳转；普通鼠标滚轮滚动画布。窗口宽度变化时编辑器内容、画布区域与
      时间轴宽度同步横向自适应（编辑器根容器横向拉伸）。
   - **绘制系统已移除**：按要求去掉了整块绘图功能（绘画图层与各种绘制工具不再存在）。
     旧工程中已有的绘画图层 PNG 仍会作为普通图片图层正常加载、显示与导出。
   - **历史与快捷键**：撤销（Ctrl+Z）、重做（Ctrl+Y 或 Ctrl+Shift+Z），最多保留最近 40 步。
     常用快捷键：Ctrl+S 保存、Ctrl+D 复制选中图层、Delete 删除选中图层、Ctrl+E 导出并打包、
     Ctrl+↑/↓ 调整图层顺序、空格 播放/暂停、Ctrl+←/→ 上一帧/下一帧、Enter 应用属性、Esc 暂停、
     Ctrl+加号/减号 缩放画布、Ctrl+0 适应窗口、Ctrl+1 缩放 100%；点击画布后方向键微调选中图层位置
     （Shift 为 0.1%）、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放；
     全局 Ctrl+N 新建工程、Ctrl+O 打开工程、
     F1 打开快捷键说明（也可点设计页工具栏的“快捷键…”按钮；设置弹窗中不再包含快捷键页）。空格在编辑器内任何位置都切换播放/暂停
     （包括属性输入框与下拉框，只有“名称”输入框中保留空格输入）；输入框聚焦时其余组合快捷键不生效。
     界面内实时预览已取代单独的“预览动画”按钮。
   - **保存**：写入工程文件 `<工程目录>\project.baps`；工程引用素材源文件本身，不复制素材。
4. **导出并打包**：设置涂装名称（导出皮肤/部件名；留空自动生成 `baps_<ModId>`，只保留字母、数字、下划线；
   涂装名称标签后的小问号图标悬停可显示该说明）、
   帧率（1–120，默认 30）、码率（0.2–200 Mbps，默认 4）、输出宽高（以“输入框 × 输入框”呈现，
   0=自动：都 0 用 UV 画布尺寸，只填一个按画布比例推导；这些数值输入框与涂装名称输入框的左右边缘垂直对齐）、调试开关、输出目录。
   面板实时给出**推荐帧率/码率**（推荐帧率 30/60，码率 ≈ 宽×高×fps×0.08/1e6 Mbps）与
   **预计文件大小**，并提示：帧率 <15 或 >60、码率低于推荐值 25% 以上、码率 <0.5 Mbps、
   输出像素超过画布 1.5 倍、预计体积 >150 MB。
   调试开启时生成的 HTML 含 DEBUG 叠加与 `[VTStats]` 控制台日志。
   程序调用 ffmpeg 合成**单个 VP9 WebM**（永远 `-an` 静音），并从游戏官方材质中克隆车身
   材质生成 mod，打包为 **`<工程名>.zip`** 和同名文件夹（文件名取工程名，路径非法字符替换为
   `_`；ModId/SkinName 仍用于模组内部材质与皮肤键）。导出面板也会显示实际的导出文件名。
5. **安装模组**：把生成的 `<模组名>.zip` 放入 BeamNG 用户数据的 `mods` 目录（或通过游戏内
   模组管理器安装），启动游戏后在涂装/喷漆设计里选择生成的皮肤。软件不会自动安装或测试。

## 输出与工程文件

- 工程文件：`<工程目录>\project.baps`（UTF-8 JSON），以及保存时自动生成的 648×356 静态封面 `<工程目录>\cover.png`。
  请整体保留工程目录，尤其是 `uv\`、`preview\` 子目录（旧工程可能还有 `paint\`）。
- 工程记录：车型/变体、UV 来源（zip 与条目路径）、扫描时的游戏版本、ModId/SkinName、
  作者/模组版本/描述/标签/直接下载/下载链接（`mod_info.json` 字段）、图层列表、导出设置、
  自定义车辆包路径、总时长等。
- 导出结果默认位于 `我的文档\BeamPaintMotion\exports\`；默认工程目录也迁到 `我的文档\BeamPaintMotion\`，
  启动时仍会扫描旧目录 `我的文档\BeamAnimationPaintStudio\` 里的工程并保留在首页列表。
- 模组内容：`mod_info.json`（`name`/`author`/`version`/`description`/`tags`/`directDownload`/`downloadURL`
  取自工程信息，作者同时写入 jbeam 的 `information.authors`）、`README.txt`、`vehicles\<车辆>\<皮肤>.webm /
  .html / .jbeam / .materials.json`、`lua\vehicle\extensions\auto\<皮肤>.lua`。

## 本版范围与已知差异

已实现：

- 首次启动定位游戏目录并本地校验 Steam 来源（只保存路径与校验结果，不复制游戏资源）；
  每次启动检查路径有效性；
- 新建工程时动态扫描官方可驾驶车辆与 UV，两级车型/变体选择，确认后 UV 复制到工程目录；
  官方新增载具自动发现；
- 自定义 mod 车辆（导入 UV 或黑底、车辆包 zip/文件夹）；通用材质探测（按皮肤材质键与
  `diffuseMapUseUV` 识别车身材质，导出时会提示自拟皮肤/材质键名，需要时请核对生成结果）；
- 首页已保存工程列表（打开/从列表移除）；
- 图片/视频/GIF 图层、拖放导入、画布拖动缩放/旋转/水平垂直镜像、图层对称属性（映射/一次性克隆）、图层显隐/锁定/排序/复制/
  不透明度、每层显式起始/长度/裁剪/倍速、动画播放方式（循环/停末帧）、时间轴拖拽、
  时间轴上方 上一帧/播放·暂停/下一帧 控制、画布缩放与随窗口自适应、界面内实时动画预览与
  播放/暂停；完整快捷键与 F1 快捷键说明窗口；
- 撤销/重做（40 步）；按反馈移除整个绘图系统（不再提供绘画图层与绘制工具，旧工程中的绘画层 PNG
  仍按普通图片层加载）；
- 中英双语实时切换（界面与服务层提示均本地化）；
- 导出推荐值与警告、调试图层、`[VTStats]` 日志、VP9 WebM 视频（始终静音）；
- 自动生成并打包 BeamNG 模组；支持官方车身材质及可选变体（含 H-Series 货箱等）。

已知差异与限制：

- 界面使用 **WinUI 3（Windows App SDK 1.8 + .NET 10）** 实现（未打包、自包含 x64）。
- 官方车体之外的材质（玻璃、内饰、灯光、轮胎、extra 等）不生成；只做车身主材质及已确认
  的可选变体（如货箱）。
- 自定义车辆的车身材质键与皮肤 part 名按约定生成（`<JBeam>_skin_<skin>`）；不同 mod 的
  命名若不符合常规，可能需要在游戏内核对或手调生成结果。
- 编辑器实时预览的视频/GIF 为 ffmpeg 抽取的 12 fps 低分辨率缓存帧（最多前 180 秒），用于编辑
  观察而非逐帧校对；实际导出仍按原素材与设定完整处理。
- 未进行游戏内自动化测试与真实 GPU 性能测量；没有提供 exe 签名（SmartScreen 提示）。

## 无头测试

`_probe\FullTest` 是一套针对核心功能的无头测试（不入库，位于本地被忽略的 `_probe\` 下），
覆盖：黑色画布 PNG 生成、本地化（含多行与回退）、Timing 与旧工程迁移、官方 etk800 全量导出
（含 Opacity/TrimStart/Speed/Start/长度覆盖/不可见层）、导出产物检查、预览帧抽取与 RenderPreview、
导出命名、旋转/镜像滤镜与镜像像素、图层对称属性（镜像几何/规范化/映射导出的像素翻转）、错误本地化、
自定义车辆 zip/文件夹包导出与材质生成。

```powershell
# 在工作区根目录（需要 .NET 10 SDK，同上面的构建环境）
dotnet build .\_probe\FullTest\FullTest.csproj -c Release -p:Platform=x64 -m:1 -nodeReuse:false
.\_probe\FullTest\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\FullTest.exe
# 末行应输出 ALL TESTS PASSED
```

`_probe\check_keys.ps1` 可检查源码中 `L.T/L.F` 用到的文案是否都已在
`src\BeamAnimationPaintStudio\LocalizationEn.cs` 中提供英文；当前 447 个使用、543 条字典、缺失 0。

## 数据与测试资料

- `src\BeamAnimationPaintStudio\data\vehicle_catalog.json`：42 款官方可驾驶车辆与 52 个 UV
  变体的目录（名称来自游戏 en-US 翻译文件）。
- `src\BeamAnimationPaintStudio\data\vehicle_materials.json`：各车型/变体的车身材质前缀与
  是否动态替换的映射。
- `src\BeamAnimationPaintStudio\data\templates\`：生成的涂装 HTML 与 Lua 扩展模板。
- `official-uv\`：仅用于开发阶段核对官方 UV，不随应用分发；其中提取出的官方 UV 图片
  已在 `.gitignore` 中排除，不会进入 Git 仓库。运行时不从这里取 UV。
- `_probe\`：构建与导出验证脚本（`ExportTest`、`FullTest` 等），不属于发行内容，
  已整体被 `.gitignore` 忽略。
- [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md)：完整需求与已经确认的决策记录；
  [docs/HANDOFF.md](docs/HANDOFF.md)：前期技术调研记录。

## 仓库结构

```text
BeamAnimationPaintStudio/
├─ src/BeamAnimationPaintStudio/             应用源码与工程文件（WinUI 3 / .NET 10）
│  ├─ *.cs / BeamAnimationPaintStudio.csproj
│  └─ data/                                  运行期数据（车型目录、材质映射、HTML/Lua 模板）
├─ official-uv/                              UV 提取脚本与元数据（图片不入库）
├─ docs/                                     需求与技术调研文档
├─ README.md / .gitignore / .gitattributes
└─ （本地但不入库）_probe/ sessions/ .dotnet/ .nuget/ .dsh-vision-router/
```

克隆仓库后可直接用上面的构建命令生成程序；`_probe/`、`sessions/` 等本地目录
按需重新准备。

## 许可证

本项目以 **GPL-3.0-only**（GNU General Public License v3.0，仅限第 3 版）授权。
完整条款见 [LICENSE](LICENSE)。Copyright (c) 2026 Agua123。
