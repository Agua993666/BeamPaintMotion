# BeamAnimationPaintStudio

BeamNG.drive 动画涂装制作工具：在类似 paint.net 的编辑器里，把图片、GIF、视频和手绘内容
贴到车辆 UV 上，导出为 VP9 WebM 视频，并自动打包成可安装的 BeamNG 模组。

界面采用 **Fluent Design**（WinUI 3 自绘标题栏、白色主页与设置弹窗）并支持
**中文 / English** 实时切换（右上角设置按钮 → 设置弹窗 → 语言），选择保存在本地配置中。程序按 Per-Monitor V2 DPI 感知，
窗口与控件使用设备无关像素，不同缩放比例下文字与布局保持清晰；窗口可自由缩放，最小尺寸 900×600（DIP）。
主页顶部是整块“新建工程”按钮，“已保存的工程”以卡片列表展示；右上角（系统最小化按钮左侧）的设置按钮打开
一个设置弹窗（左侧分类列表、右侧内容面板），分类包含 路径调整 / 语言 / 主题（即将推出）/ 快捷键设置… /
使用的开源项目 / 关于。
所有页面（主页、新建工程、编辑界面、导出）共用 WinUI `NavigationView` 左侧栏：导航项为 主页 / 编辑界面 / 导出，
栏顶是控件自带的展开/折叠开关（展开 260 DIP / 折叠为 48 DIP 图标窄栏，悬停显示名称提示），折叠状态保存在配置中。
未新建或打开工程时，编辑界面 / 导出 两项置灰不可进入，只有新建或打开工程后才可用；打开主页时侧栏仍在左侧显示。
所有页面采用统一的「大标题 + 说明段落 + 内容」版式：标题为 28 号粗体（Bold，中英文均实心加粗），下方是一段 13 号弱化说明文字，
所有页面均左对齐并占满工作区，大标题的起始位置与页边距完全一致（顶部留白 12 DIP、块间距 14 DIP，与编辑界面相同）；编辑界面也在画布上方显示大标题与说明。
新建工程页不再提供“返回首页”按钮，统一通过左侧栏的 主页 导航项返回。
工具栏、时间轴控制行与右侧属性栏会随窗口宽度自动折行或调整宽度，窄窗口的时间轴与放大的画布均提供常显可拖动的水平/垂直滚动条。
本程序对应需求文档 [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) 中描述的全部功能。

## 运行环境

- Windows 10 1809 (17763) 及以上 / Windows 11。
- .NET 10 SDK（构建需要；开发机使用 10.0.405）。程序为未打包的自包含 x64 应用，
  最终用户无需另行安装 .NET 或 Windows App SDK 运行时。
- BeamNG.drive 0.41（Steam 版；首次启动会自动定位游戏并校验 Steam 库与 appmanifest）。
  自定义 mod 车辆工程不依赖官方游戏目录。
- ffmpeg（仅 `ffmpeg.exe` 即可，不需要 ffprobe；程序依次查找 `BAPS_FFMPEG` 环境变量、
  程序目录、`C:\Program Files\TRCCCAP\`、`C:\Program Files (x86)\TRCCCAP\`、
  `C:\ffmpeg\bin\`、`C:\Program Files\ffmpeg\bin\` 和 PATH）。
  本机实际路径为 `C:\Program Files\TRCCCAP\ffmpeg.exe`，需要 libvpx-vp9 编码器。

## 构建

需要 .NET 10 SDK（`net10.0-windows10.0.19041.0`）与 NuGet 上的
`Microsoft.WindowsAppSDK` 1.8.260921001、`Microsoft.Windows.SDK.BuildTools` 10.0.26100.4654；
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
否则会因输出目录中的 `BeamAnimationPaintStudio.dll` 被占用而构建失败。

## 运行

```powershell
.\src\BeamAnimationPaintStudio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\BeamAnimationPaintStudio.exe
```

程序为未打包的自包含 x64 应用，直接运行 exe 即可（不需要另装 .NET 运行时或 Windows App SDK）。
exe 未签名，首次可能遇到 SmartScreen 提示，选择“更多信息 → 仍要运行”即可。

## 使用流程

1. **首次启动**：自动从 Steam 库定位 `BeamNG.drive` 并做本地离线校验（库路径、清单
   `appmanifest_284160.acf`、安装目录），只把游戏目录路径与校验结果保存到
   `%LOCALAPPDATA%\BeamAnimationPaintStudio\config.json`，不扫描车辆、不读取 UV。
   找不到时可手动选择目录或重试；之后每次启动只检查已保存路径是否有效，失效时提示重新定位。
   设置弹窗中“路径调整”页可修改游戏路径。校验未通过时仍可使用自定义 mod 车辆。
   首页“**已保存的工程**”列出所有保存过的工程（默认保存目录扫描 + 最近打开记录），可一键打开
   或从列表移除（不会删除磁盘上的工程文件）。
2. **新建工程**：
   - **官方车辆**：选择工程名和保存位置后，程序扫描游戏 `content\vehicles\*.zip`，从各车
     `info.json` 动态检测可驾驶车辆（Car / Truck / Heavy Machinery）及 UV 变体；多 UV 车辆
     出现第二级“变体 / UV”下拉框。确认后才会把所选 UV 复制到工程的 `uv\` 目录。
     官方新增载具也会自动被发现。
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
     所以多图层同时换帧、开始播放时都不会闪白；时间轴上方的“上一帧 / 播放·暂停 / 下一帧”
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
   - **时间轴**：底部时间轴显示各图层的条块与橙色播放头；拖动条块改起始时间，拖动右边缘改长度。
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
     F1 打开快捷键说明（也可点右上角设置弹窗的“快捷键设置…”页）。空格在编辑器内任何位置都切换播放/暂停
     （包括属性输入框与下拉框，只有“名称”输入框中保留空格输入）；输入框聚焦时其余组合快捷键不生效。
     界面内实时预览已取代单独的“预览动画”按钮。
   - **保存**：写入工程文件 `<工程目录>\project.baps`；工程引用素材源文件本身，不复制素材。
4. **导出并打包**：设置帧率（1–120，默认 30）、码率（0.2–200 Mbps，默认 4）、输出宽高
   （0=自动：都 0 用 UV 画布尺寸，只填一个按画布比例推导）、调试开关、输出目录。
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

- 工程文件：`<工程目录>\project.baps`（UTF-8 JSON）。请整体保留工程目录，尤其是 `uv\`、
  `preview\` 子目录（旧工程可能还有 `paint\`）。
- 工程记录：车型/变体、UV 来源（zip 与条目路径）、扫描时的游戏版本、ModId/SkinName、
  图层列表、导出设置、自定义车辆包路径、总时长等。
- 导出结果默认位于 `我的文档\BeamAnimationPaintStudio\exports\`。
- 模组内容：`mod_info.json`、`README.txt`、`vehicles\<车辆>\<皮肤>.webm / .html / .jbeam /
  .materials.json`、`lua\vehicle\extensions\auto\<皮肤>.lua`。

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
`src\BeamAnimationPaintStudio\LocalizationEn.cs` 中提供英文；当前 403 个使用、485 条字典、缺失 0。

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
