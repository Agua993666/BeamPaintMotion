# Beam PaintMotion 需求与方向

> 应用自 2026-12-26 起显示名为 **Beam PaintMotion**（exe `BeamPaintMotion.exe`）；仓库目录与 `src` 子目录仍叫 `BeamAnimationPaintStudio`，下文历史复查记录中旧标题按当时截图原样保留。

日期：2026-12-25
状态：需求澄清完成（v0.1）；功能实现状态与差异见第 11 节（2026-12-26）。

## 1. 一句话

面向半资深 BeamNG 玩家的离线动态车身涂装制作工具：用视频 / GIF 等素材在类 paint.net 的编辑器里制作车身动态涂装，一键导出为可安装的 BeamNG mod。

## 2. 目标用户

- 普通玩家，但有一定技术能力：会自己安装 mod、懂 BeamNG 配置，属于半资深 mod 玩家。
- 不需要用户理解 UV 展开原理或手写材质。

## 3. 产品形态

- **形态 A：离线生成器**（非运行时控制、非游戏内菜单）。
- Windows 桌面应用，**WinUI 3** 构建。
- **中 / 英双语**界面。
- 技术实现尽量采用**成熟的开源项目**。
- 用户暂无未来扩展规划。

## 4. 端到端流程（用户视角）

0. 首次启动：程序自动寻找 BeamNG 游戏目录。找到后做 **Steam 来源校验**（见 5.2）：通过则把目录路径与校验结果保存到本地配置（**不扫描车辆、不读取 UV**）；校验不通过或找不到则提示“未找到游戏”，并提供**手动选择目录/重试**入口（手动重新选择后会重新校验）；仍未定位则官方车辆不可用（仍可使用自定义 mod 车）。之后每次启动只检查已保存的路径是否有效，失效时提示重新定位并重新校验。
1. 新建工程：
   - 仅当首次启动保存的 Steam 校验结果为通过时，才列出官方车型；否则不提供官方车辆，只能用自定义 mod 车；
   - 程序用保存的游戏目录路径扫描 `content/vehicles/*.zip`，**从各车 info 动态检测**当前安装中可用的可驾驶车型及其变体，供后续两级下拉选择；不依赖固定车型清单，**官方后续新增的载具也会自动发现**；内置映射只作已知变体的辅助；此阶段只检测，不读取 UV 图片；
   - 用户填写工程信息（名称等）。
2. 选择目标车辆并确认：
   - 官方车辆用**两级下拉选择**：先在第一级下拉框选大车型；若该车型有多个 UV，第二级下拉框出现在其下方，列出该车可选的 UV 变体（不同车身版本/附件）供用户选择；只有一个 UV 的车型不显示第二级；
   - 第二级默认选中该车默认配置对应的 UV 变体；
   - 用户完成工程信息填写并确认选择后，程序才从对应 zip 读取所选 UV 底图，并**复制到项目文件夹**（如 `<project>/uv/...`）作为画布；
   - 或输入**自定义 mod 车辆 id**：玩家自行导入 UV 底图，或不要底图（默认黑色）。
3. 进入**编辑界面**（类似 paint.net）：
   - 将 GIF / 视频文件拖入窗口导入编辑器；
   - 有图层系统；
   - 导入的元素可以随意调整位置、大小；
   - 可以编辑 GIF / 视频的长度、倍速；
   - 有历史记录系统。
4. 调整完成后保存工程文件，之后可在“新建工程”界面重新打开。
5. 导出：
   - 选择导出选项：带 / 不带调试信息、导出视频帧率、码率、模组输出位置（分辨率也可调）；
   - 程序自动打包成 BeamNG mod，放进玩家选择的输出文件夹。

## 5. 功能需求

### 5.1 工程

- 新建、保存、打开工程。
- 工程文件**引用源文件**，不复制素材；源文件丢失时显示**占位符**（类似 Premiere 等软件的逻辑）。
- 工程文件格式待定。

### 5.2 车型与 UV

- **首次启动只定位并保存游戏目录**：成功则只把目录路径保存到本地配置，**启动时不扫描车辆、不读取/提取 UV**；失败则提示“未找到游戏目录”，提供**手动选择目录/重试**入口，仍未定位则官方车辆不可用（仍可使用自定义 mod 车）。之后每次启动校验已保存路径是否有效，失效时提示重新定位。
- 创建工程时，程序按保存的路径扫描游戏 `content/vehicles/*.zip`，**从各车 info 文件动态检测**当前安装中可用的可驾驶车型（Car / Truck / Heavy Machinery）及其变体——**不硬编码车型清单，官方后续新增的载具也会自动发现和读取**；`official-uv/vehicle_catalog.json` 只是对当前版本已知多 UV 变体的辅助映射，未知新车型走通用检测规则。此阶段只检测/列出，不读取图片。
- **官方新增载具**：无需更新软件即可自动出现在可选车型中并读取其 UV；沿用两级选择规则，默认变体优先按默认配置判定，判断不了时由用户手动选择，不阻塞。
- **Steam 来源校验（官方车辆门槛）**：仅当已保存的游戏目录被确认来自 **Steam 安装**时，才显示官方车型列表并允许选择和读取其 UV；否则不提供官方车辆（仍可使用自定义 mod 车）。校验为本地、离线：
  - 从注册表/默认路径找到 Steam 安装目录，读取 `steamapps/libraryfolders.vdf` 获取所有 Steam 库；
  - 游戏目录须位于某个 Steam 库的 `steamapps/common/BeamNG.drive` 下，且该库存在 BeamNG.drive 的官方清单 `steamapps/appmanifest_284160.acf`（AppID 284160），清单中 `InstallDir` 指向该目录且安装状态为已完成；
  - 通过：官方车辆可选，走两级下拉并拉取 UV；不通过：不显示官方车辆，只能用自定义 mod 车或自行导入 UV；
  - 校验只在首次启动定位游戏目录时（以及随后手动重新选择目录时）执行一次，结果随路径保存；之后新建工程直接用这个结果，不重复校验；不联网、不读取 Steam 账号；
  - 局限：本地校验只防君子不防小人，只能挡住普通复制版；更强验证需在线 Steam 验证（本期不做）。
- **UV 底图不随软件分发**；只有用户完成工程信息填写并确认目标车辆/变体后，才从对应 zip 读取所选 UV 底图，并**复制到项目文件夹**（如 `<project>/uv/...`）作为画布；工程记录所选车型/变体、扫描时的游戏版本以及 UV 来源（zip 名/条目路径）。之后再打开工程使用项目内 UV 副本，不再依赖游戏目录。
- 官方清单**只保留可驾驶车辆**（Car / Truck / Heavy Machinery），**不含 Trailer 与 common 共享资源**。
- 官方车辆采用**两级选择**：第一级为检测到的车型（当前 42 个）；第二级仅当该车型有多个 UV 时出现，列出各 UV 变体供用户选择（当前 9 辆多 UV 车：autobello、etk800、fullsize、md_series、midtruck、miramar、us_semi、van、vivace；共 19 张 UV，其余 33 辆各 1 张）。默认选中默认配置车身对应的变体。
- 变体映射数据见 `official-uv/vehicle_catalog.json`（车型 → variants：label / zip 内 UV 路径 / 是否默认 / kind）。变体标签暂为英文，需接入中英双语（Q28）。
- 变体标为 `body` 或 `attachment`（如 van 的 Cargo Box）；**货箱也支持涂装，保留为可选变体**。
- 若找不到游戏目录、对应 zip/UV 条目缺失或版本不匹配：**只对该车/该变体**回退默认黑色画布或提示玩家导入 UV（或手动选图），不影响其他车辆。
- 自定义 mod 车辆：输入车辆 id；UV 底图可由玩家导入，或留空（默认黑色）。
- **目前只制作车身（主车身材质）及可选变体（含货箱）的涂装**；extra 等其他材质暂不处理。
- 生成 mod 需要每辆车的皮肤 part 名、材质 key 名等，官方车与自定义车的这部分来源待确认。

### 5.3 编辑器

- 类似 paint.net 的编辑界面。
- 导入素材：GIF、视频（是否支持静态图片待确认）。
- 图层系统；**每个图层可分别设置长度、倍速等**，多图层分别配置。
- 素材的位置、大小可自由调整。
- 历史记录（撤销 / 重做）。
- 绘制工具（形状、文字、笔刷、填充等）：**方便的话就做**，先调研有没有成熟开源项目可复用。

### 5.4 导出与打包

- 导出时把所有图层**合并为一条视频**。
- 输出 **VP9 WebM**；帧率、码率、分辨率均可调，软件提供**推荐值与警告**（阈值待定）。
- “调试信息”可开关：即当前原型里的 DEBUG 叠加文字和 `[VTStats]` 日志。
- 素材**永远静音**（音频丢弃）。
- 程序自动生成 mod 资产：HTML 页面（video + canvas + rVFC）、Lua 扩展（`htmlTexture.create`）、jbeam 皮肤 part、materials.json、转码后的视频。
- 自动打包成 BeamNG mod，放进玩家选择的输出文件夹。

### 5.5 安装 / 分发 / 验证

- 本软件只负责**生成并打包 mod**；不自动安装、不自动启动或测试游戏。
- 玩家自己把生成物放进 BeamNG 的 mods 目录。
- 软件不负责测试与验证（当前技术路线已定，软件只按该路径帮玩家打包作品）。
- 性能相关：**仅提供警告与推荐值，参数开放给玩家自行调整**。

## 6. 本期明确的边界（非目标）

- 只做离线生成（形态 A），不做运行时控制包 / 游戏内切换。
- 只做车身主材质；extra 等其他材质暂不做。
- 不做自动测试 / 自动验证。
- 暂无未来扩展规划。
- Q9（源视频与 UV 比例不一致时自动裁切/留黑/拉伸）不符合本产品形态，未采纳。

## 7. 技术约束（来自 HANDOFF，实现时需遵循）

- BeamNG 0.41.0.0 build 332972；当前 CEF 能解 **VP9 WebM**，H.264 MP4 和 AVI 不行，需转码。
- 链路：视频 → HTML `<video>` → canvas → `htmlTexture` → 车漆材质 `baseColorMap`。
- `htmlTexture.create(tag, uri, width, height, fps, "automatic")`；30fps 自动刷新；注释限制 **only for the own vehicle**。
- 皮肤 part 名需配合 `core_vehicle_partmgmt.setSkin("<skin>")`（part 名为 `<JBeam>_skin_<skin>`）。
- 材质第 2 stage 换 `baseColorMap`，保留官方 AO / 法线 / 粗糙度 / 清漆 / 透明度。
- 官方主车身多数是 2:1，也有 2048² 等；当前原型 1024²、1:1 会拉伸，导出需按目标车 UV 比例。
- 当前原型仅 ETK800、带调试信息；多车/性能/生命周期没有正式方案。

## 8. MVP 范围

- 素材的导入；
- 素材的位置、大小调整；
- 完整的导出与打包（流程第 5 步全流程）。

即：流程第 3 步中有关导入和调整的部分 + 完整的导出打包；完整编辑器（图层、时间轴、历史、绘制工具）为后续迭代。

## 9. 开发前待确认 / 待研究

1. **官方车型清单/映射**：已确定只含可驾驶车辆（Car / Truck / Heavy Machinery），不含 Trailer 与 common；多 UV 为两级下拉，货箱（Cargo Box）也纳入可涂装变体；**动态检测为主，`official-uv/vehicle_catalog.json` 为已知变体辅助映射**；官方新增载具自动发现。仍待研究：新车型的通用检测规则（info 类型、UV 命名/结构、默认变体判定）与不同 BeamNG 版本的兼容（zip 名称、UV 条目路径可能变化）。（UV 图片本身运行时从游戏目录读取并复制到项目，不随软件分发）
2. **自定义 mod 车生成 mod 所需信息**：材质 key、皮肤 part 名等从哪里获得？
3. **编辑器技术选型**：WinUI 3 之外，视频解码/播放、时间轴、图层合成、绘制、历史记录可复用的成熟开源项目。
4. 静态图片素材是否支持。
5. 游戏更新后的重新检测：刷新车型列表时如何保持旧工程可用（项目内 UV 副本不受影响）。
6. 定位 BeamNG 目录：已定——首次启动自动寻找，失败提供手动选择目录/重试入口；每次启动校验已保存路径，失效时提示重新定位；官方车辆仍不可用时可持续使用自定义 mod 车。仍待研究：自动定位的来源（Steam 库/注册表/配置等）与如何从 zip 中按需读取图片。
7. ffmpeg 的集成方式（内置/调用/打包）。
8. 工程文件格式细节。
9. Steam 来源校验的误判兜底：首次启动校验失败时的提示与重新选择目录引导（重新选择会重新校验）；是否在后续版本升级为在线 Steam 验证。

## 10. 决策记录（问答要点）

| 编号 | 问题 | 回答 |
|---|---|---|
| Q1 | 目标用户 | 半资深 mod 玩家，会装 mod、懂 BeamNG 配置 |
| Q2 | 核心流程 | 新建工程 → 选车 → 编辑器（图层/素材/长度/倍速/历史）→ 保存/打开 → 导出打包 |
| Q3 | 形态 | A：离线生成器 |
| Q8/Q10 | 视频规格/转码参数 | 玩家自行选择，软件给建议值与警告 |
| Q9 | 比例不一致处理 | 不符合产品形态，跳过 |
| Q11 | UI 技术 | WinUI 3 |
| Q14/Q16 | 验证与性能 | 不做测试验证；仅警告与推荐值，参数开放 |
| Q19 | MVP | 素材导入、位置/大小调整、完整导出打包 |
| Q20 | 技术偏好 | 尽量使用成熟开源项目；暂无未来扩展 |
| Q21 | 官方车清单 | 动态检测为主、内置元数据/映射为辅；创建工程时按游戏目录动态检测可用车型与变体；UV 底图运行时从游戏目录读取，不随软件分发 |
| Q22 | 多材质 | 目前只制作车身 |
| Q23 | 自定义 mod 车 | 只导入 UV 底图，或不要底图默认黑色 |
| Q24 | 绘制工具 | 方便的话就做，先调研成熟开源项目 |
| Q25 | 时间轴 | 多图层可分别设置，导出合并为一条视频 |
| Q26 | 导出 | 单个 VP9 WebM，帧率/码率/分辨率可调，调试信息可开关，永远静音 |
| Q27 | 工程素材 | 引用源文件，丢失用占位符 |
| Q28 | 语言 | 中英双语 |
| Q29 | 官方车清单范围 | 只保留可驾驶车辆，不含 Trailer、common 共享资源 |
| Q30 | 官方车多 UV 选择 | 两级下拉：先选大车型；若该车型有多个 UV，下方再出现第二级下拉框供玩家选变体 |
| Q31 | 首次启动找游戏目录 | 自动寻找；成功只保存目录路径到本地（不扫描车辆、不读 UV）；失败提示并提供手动选择/重试入口，仍未定位则官方车不可用；每次启动校验路径有效性，失效提示重新定位 |
| Q32 | 工程创建与 UV 拉取 | 创建工程时按路径扫描所有可用车型/变体；用户完成工程信息后才从 zip 拉取所选 UV 并存入项目文件夹 |
| Q33 | 货箱涂装 | 货箱（Cargo Box）也支持涂装，保留为可选变体 |
| Q34 | 官方新增载具 | 动态检测，无需更新软件即可自动出现在列表并读取 UV；默认变体判定不了时由用户手动选择 |
| Q35 | 工程来源记录 | 工程记录所选车型/变体、扫描时游戏版本、UV 来源（zip/条目路径） |
| Q36 | 局部失败处理 | 单车/单变体读图失败只影响该车/该变体，回退黑底或提示导入，不拖累其他车辆 |
| Q37 | 官方 UV 盗版防护 | 仅当首次启动（或手动重新选择目录时）本地校验确认游戏来自 Steam 安装（位于 Steam 库、存在 BeamNG.drive 的 appmanifest 且已安装）才允许选择官方车辆和 UV；否则只能用自定义 mod 车；只做本地校验，防君子不防小人 |

## 11. 实现状态（2026-12-26）

界面层采用 **WinUI 3（Windows App SDK 1.8 + .NET 10，未打包自包含 x64）** 与 **Fluent Design**
（WinUI 官方 `TitleBar` 控件：标题栏高 48 DIP（`AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall`，系统最小化/最大化/关闭按钮为大号款式）、内置返回按钮（记录页面访问历史、逐级返回上一页，无可返回历史时禁用）、`Title`、设置入口位于左侧导航栏最下方（`NavigationView.FooterMenuItems`，齿轮 FontIcon 16 号，含文本“设置”，折叠时仅显示齿轮图标，点击打开设置弹窗，关闭后导航选中项恢复到当前页面），系统最小化/最大化/关闭按钮；高 DPI 下按光栅化缩放修正模板 `RightPaddingColumn` 宽度（`RightInset` 物理像素 ÷ 缩放）；页面内容使用主题色与 Mica 材质（Windows 11 上 `MicaBackdrop` + 透明根背景 + 半透明卡片/面板/导航栏，透出桌面模糊背景，不支持时回退主题实色）；设置弹窗：`ContentDialog` 内左侧分类列表 + 右侧内容面板；所有页面共用 WinUI `NavigationView` 左侧栏；错误与完成提示统一使用 WinUI `ContentDialog`（`ShowMessageAsync`：图标标题 + 可选中正文 + “确定”按钮，随主题切换），不再使用 Win32 `MessageBox`；弹窗自动封送到窗口 UI 线程，owner 缺省时按 `App.MainWindowInstance` → `App.ActiveWindow`（含首次启动的游戏目录窗口）取 XamlRoot；设置弹窗内“选择游戏目录…”校验失败改为页面内红字提示）实现；此前的 WPF（.NET 6）
版本已迁移替换。高 DPI 与窗口自适应：清单声明 Per-Monitor V2 DPI 感知，窗口尺寸与最小尺寸按当前 DPI
换算为物理像素（最小 900×600 DIP）；启动时默认按主显示器工作区（`DisplayArea.WorkArea`，不含任务栏）宽高 80% 设置窗口大小并居中（`AppWindow.MoveAndResize`，小于最小尺寸时取最小尺寸且不超过工作区），
设置弹窗「个性化」页的「窗口行为」区可选择「每次启动居中（显示器工作区的 80%）」或「恢复上次窗口大小与位置」（`AppConfig.WindowRemember` 等字段；恢复时按保存的物理像素位置/大小，夹回对应显示器工作区并遵守最小尺寸；正常关闭时记录，最大化/最小化时不更新），编辑器内容根容器横向拉伸并随窗口宽度自适应，工具栏/时间轴控制行使用换行面板，
所有页面（主页、新建工程、设计、导出）共用 WinUI `NavigationView` 左侧栏：导航项为 主页 / 设计 / 导出，栏底为 设置（`FooterMenuItems`，齿轮 FontIcon 16 号，展开显示图标+“设置”文本、折叠显示齿轮图标，点击弹出设置对话框，关闭后恢复当前页面选中；标题栏不再有设置齿轮），
栏顶是控件自带的展开/折叠开关（展开 260 DIP / 折叠为 48 DIP 仅图标窄栏，悬停显示名称提示），
折叠状态保存到 `AppConfig.NavPaneCollapsed`；未新建或打开工程时 设计 / 导出 两项置灰不可进入（`IsEnabled=false`，只有新建或打开工程后才可用），
主页也显示在左侧栏中，侧栏栏顶不再有工程信息与返回首页按钮（工程信息在窗口标题栏与主页标题中体现）；
所有页面（主页、新建工程、设计、导出）采用统一版式「大标题 + 问号帮助 + 内容」：大标题 28 号粗体（Bold，中英文一致加粗），标题右侧为 16 DIP 小问号图标（`UiKit.HelpIcon`），鼠标悬停弹出该页说明文字 ToolTip（原 13 号弱化说明段落不再显示）；
内容区由 `UiKit.PageHeader` / `UiKit.PageStack` 统一构造，与设计页一样左对齐并占满工作区（不再居中、不限制最大宽度），顶部留白 12 DIP、底部 16 DIP，块间距 14；工作区外框左右内边距 40 DIP（上边距版式上为工作区 4 + 页头 12 = 16 DIP，但 28 号标题行高在文字上方多出约 9.7 DIP 视觉留白，视觉上边距约 25.7 DIP；左右 40 DIP 加字形侧边留白后视觉约 43 DIP，明显大于上边距视觉）；所有页面大标题的起始位置与页边距一致；
主页边距较旧版收紧，设计页（原“编辑界面”）新增顶部大标题“设计”与问号帮助；新建工程页移除冗余的“返回首页”按钮（由左侧栏 主页 导航项取代）；
右侧属性栏随宽度在 300/330/360 DIP 间调整，时间轴刻度与图层条共享水平滚动区域（`_tlWidth` 随可用宽度重算）；
画布使用自绘的常显水平/垂直滚动条（仅内容溢出时显示，可拖动滑块或点击轨道）；预览时间滑块步进 0.01 秒；
对称线/对称位置两行仅在对称类型不为“无”时显示；实时预览将视频/GIF 帧预先完整解码为 SoftwareBitmapSource
并缓存最近 32 帧、预取后续 3 帧，换帧时新旧两张 Image 叠放、旧帧保持可见直到新帧渲染完成再隐藏（多图层同时换帧与播放开始均不闪白）；鼠标悬停在图层右下角缩放手柄上时指针变为调整大小样式。
编辑界面 UI 优化（按用户反馈）：顶部工具栏（导入/保存/撤销/重做/快捷键与缩放行）整体包在浅色边框卡片内；
缩放百分比在 − / + 之间水平居中；“选中图层属性”采用两列布局（X/Y、宽/高、开始/长度、裁剪/速度、不透明度/旋转），
各输入框的左右边缘垂直对齐；数值输入框聚焦时右侧显示上下箭头可点击微调（`UiKit.Numeric`，步长按字段 0.1–0.5，
微调不弹错误提示）；图层列表项与列表同为圆角并带分割线；时间轴刻度文字按可用宽度自动抽稀、互不重叠；
时间轴条块与两端控制柄为圆角 Fluent 样式，左端手柄拖动按 AE 式裁剪（`TrimStart`，被裁剪掉的部分在时间轴上以淡色显示）。
编辑界面精简（按用户反馈）：侧栏导航项与页面大标题由“编辑界面”改为“设计”；工具栏第一行（导入素材…/保存/撤销/重做/快捷键…）与第二行共用网格列，
去掉“缩放”文字只保留 − / 百分比 / + / 适应窗口（− 与“导入素材…”左对齐、百分比在 − / + 间居中、“适应窗口”与“保存”左对齐）；
非主按钮统一加 1px 透明边框并覆盖 `ButtonBackgroundPointerOver`/`Pressed`/`Disabled` 等资源，鼠标悬停与按下有明显底色与描边反馈；工具栏按钮内容使用显式前景色，因此禁用时由 `ToolButton` 把内容透明度降到 0.35（撤销/重做不可用时明显变灰；初始禁用状态在控件尚未进入可视树时设置，故 `Loaded` 与 `IsEnabledChanged` 都会重新应用该外观）；
时间轴删除标题“时间轴”与说明文字，删除下方“工程总时长：x 秒”文本，刻度时间文字居中置于刻度线上方、按可用宽度抽稀不重叠，“应用”按钮 MinHeight 32 与总时长输入框等高；
图层列表标题只留“图层”；列表项使用最简 `ControlTemplate` 去掉系统蓝色选中底，按 WinUI ListView 风格显示左侧圆角强调色指示条（4×20 DIP，Storyboard 淡入并从 0.4 高度展开）+ 浅灰选中底，文字保持常规颜色，悬停浅灰反馈，选中项圆角与列表圆角同为 8 DIP；指示条列始终占位（未选中仅透明度 0）保证各行复选框与名称对齐；复选框 `MinWidth=0`、28×28 且 `Padding=0`，点击区域只覆盖方框本身，点击行内其余空白不切换可见性；
属性面板标签去掉“秒/倍/°”等单位，“速度(倍)”改为“倍速”（`LocalizationEn` 新增 设计/开始/长度/裁剪/倍速/旋转 词条）；
“选中图层属性”的说明改到标题旁小问号（ToolTip），对称类型行的说明同样改为标签旁小问号，原底部说明与 `_symHint` 文本行移除；
“选中图层属性”标题与上方“图层”标题同字号（14 号半粗），标题与上方按钮行、与下方第一行输入框的间距一致（`propsHeader` 下边距 16 DIP；175% DPI 截图上上下视觉间距均为 32 px）。
其余功能按本需求实现：

- 首次启动定位与 Steam 本地校验、路径失效提示、手动切换游戏目录；
- 首页白色主题：顶部整块“新建工程”按钮（点击进入新建工程面板；16 DIP 圆角白底卡片，1 DIP 描边 + 与工程卡片同款的 `ThemeShadow` 轻微投影）、右上“打开工程…”按钮、“已保存的工程”卡片列表（默认保存目录扫描 + 最近打开记录；卡片按 Flutter/Material 卡片样式：360 DIP 宽、16 DIP 圆角、1 DIP 描边 + `ThemeShadow` 轻微投影，上方 326×180 DIP、8 DIP 圆角设计图缩略图——黑底上按工程画布比例合成 `UvFile` 与所有 `Visible` 图层，含不透明度/旋转/翻转与镜像预览，素材缺失时显示 FontIcon 占位；GIF/WebP/视频图层封面只显示静态首帧（优先 `PreviewPath`，其次 `preview_frames\<图层ID>\` 中按文件名排序的第一帧，再否则对 GIF/WebP 用 `BitmapDecoder` 只解码首帧，避免 WinUI `Image` 播放动画），下方依次为项目名称 16 号粗体、车辆、路径（单行省略，悬停显示完整路径）、修改时间 `yyyy-MM-dd HH:mm:ss`（优先 `SavedAt`，否则文件最后修改时间），标题行右侧是圆形删除按钮（32 DIP，点击从列表移除，不删磁盘文件），整卡按钮打开工程、悬停背景 #F7F9FC，文件不存在时卡片置灰并在名称后显示“（文件不存在）”；在卡片上右键弹出菜单：**编辑工程信息** / **打开文件所在路径**；保存工程时由 `CoverService` 在工程目录生成 648×356 静态封面 `cover.png`（后台合成，保存返回前写完），主页卡片优先异步加载该封面（先显示占位图标，加载完成后替换，不阻塞页面），无封面时回退到即时合成并异步解码 UV/图层图像）；右上角设置弹窗（单一 `ContentDialog`）左侧分类列表：路径调整 / 语言 / 个性化 / 关于（不含快捷键设置，快捷键说明仅由工具栏“快捷键…”按钮与 F1 打开），右侧对应内容：路径调整页显示当前游戏目录与“选择游戏目录…”；语言页单选 中文 / English，切换后弹窗与主界面同时刷新；「个性化」页单选 浅色 / 深色 / 跟随系统（对应 `AppConfig.Theme` = `light`/`dark`/`system`，默认 `system` 跟随系统），选择即保存配置并调用 `UiKit.ApplyTheme` 即时应用，弹窗与主界面同时刷新；「跟随系统」由 `UiKit.SystemPrefersDark()` 读取 `UISettings.GetColorValue(UIColorType.Background)` 的亮度判断系统应用模式，并通过 `UISettings.ColorValuesChanged` 在系统切换明暗时自动调用 `ApplyTheme` 更新窗口（配置为 `system` 时）；同一「个性化」页下半部分「窗口行为」区单选每次启动居中（工作区 80%）或恢复上次窗口大小与位置（`AppConfig.WindowRemember`），选择即保存配置；深色主题使用 Fluent 深色调色板（PanelBg #202020、CardBg #2B2B2B、LayerBg #2E2E2E、Ink #FFFFFF、Muted #C5FFFFFF、Line #1FFFFFFF、Accent #60CDFF、LayerSelectedBg #2A3B55、CanvasHostBg #16181C 等），标题栏、主页、设计、导出与各 ContentDialog 通过 `ApplyWindowTheme`/主题笔刷同步切换；Mica 材质：`UiKit.MicaSupported` 由 `Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()` 判定，支持时 `ApplyWindowTheme` 设 `w.SystemBackdrop = new MicaBackdrop()`、系统标题栏 `BackgroundColor = Transparent`，根背景新建的 `UiKit.WindowSurface` 笔刷为透明（不支持时为主题实色 #202020/#FFFFFF），卡片/面板/悬停改用 Fluent 半透明填充（CardBg 浅 #CCFFFFFF / 深 #1AFFFFFF，LayerBg 浅 #80FFFFFF / 深 #4C3A3A3A，HeroBorder/CardBorder/EmptyBorder 半透明笔触，HeroHover/SurfaceHover 半透明浅层），使 Mica 糊化背景透出；`NavigationView` 与 `TitleBar` 控件背景保持透明；「关于」页包含版本说明与「使用的开源项目」列表（Windows App SDK / WinUI 3、.NET 10、Microsoft.Windows.SDK.BuildTools、FFmpeg），与独立对话框同内容；
- 动态扫描官方可驾驶车辆与变体、两级下拉选择、确认后 UV 复制入工程、官方新增载具通用发现；
- 自定义 mod 车辆（导入 UV / 黑色画布、车辆包 zip 或解包文件夹、通用材质规则探测与导出提示）；
- 编辑器：图片/视频/GIF 图层与文件拖放、画布拖动/缩放（拖右下角手柄缩放时按住 Shift 按原比例等比缩放）/旋转/水平垂直镜像、点击画布空白处取消选择、图层显隐/锁定/排序/复制/
  重命名/重新指定、不透明度、显式起始/长度（必须 >0）/裁剪/倍速、动画播放方式（循环或停在末帧）、
  时间轴拖拽（条块移动 / 左端手柄 AE 式裁剪 / 右端手柄改长度）与显式工程总时长、时间轴上方的 上一帧/播放·暂停/下一帧 控制（单帧步进=1/导出帧率）、
  画布 −/+ 与 Ctrl+滚轮缩放、适应窗口（随窗口尺寸自适应，放大后可拖动常显的滚动条滑块或点击轨道）、
  界面内实时动画预览（视频/GIF 用 ffmpeg 抽帧，播放/暂停、预览时间滑块（0.01 秒步进）、橙色播放头；
  预览帧预先完整解码为 SoftwareBitmapSource 并缓存最近 32 帧、预取后续 3 帧，换帧时新旧两张 Image 叠放、旧帧保持可见直到新帧渲染完成再隐藏（多图层同时换帧与播放开始均不闪白）；
  画布始终严格按当前预览时间显示（所见即所得），暂停时也只显示时间窗（开始～结束）内的图层，不再额外显示时间窗外的选中图层；
  预览镜像通过图层内图像的负缩放变换翻转，图层边框与缩放手柄不翻转）、
  撤销/重做（40 步）；
  工程格式为 `project.baps`（格式版本 2；打开旧版工程自动换算显式时长）；
- 图层对称属性（按反馈调整）：对称不再是独立工具，改为每个图层可选的属性——在“选中图层属性”中设置
  `Layer.Symmetry`（""/map）、`Layer.SymmetryAxis`（vertical/horizontal）、`Layer.SymmetryPosition`
  （0–100%），点“应用属性”生效；“对称线”与“对称位置(%)”两行仅在对称类型为“映射”或“克隆”时显示。映射模式：镜像实时跟随本体（移动/缩放/旋转/镜像/播放），不能单独编辑，
  导出时在过滤图中追加镜像图层；仅在该图层被移动/缩放时于画布显示橙色虚线对称线，静止时隐藏
  （方向键微调短暂显示后自动隐藏）。克隆模式：点“应用属性”时按当前对称线和位置一次性创建独立图层
  （名称“原名 对称副本”，新 Id），完成后源层与副本都清除映射模式、互不关联，可分别编辑/删除。
- 画布边界放开：图层 X/Y 不再限制在 0–100% 内（可为负值或大于 100%），画布拖动、方向键微调、
  属性面板输入与缩放手柄调整都不再夹回画布内；导出时 ModBuilder 不再把 X/Y 截断到 0–1，
  超出画布的部分由 FFmpeg overlay 按画布范围裁掉（预览中仍显示在画布外）。
  `ProjectService.Migrate` 规范化旧工程的图层对称字段；
- 完整快捷键：Ctrl+S 保存、Ctrl+Z 撤销、Ctrl+Y/Ctrl+Shift+Z 重做、Ctrl+D 复制图层、Delete 删除图层、
  Ctrl+E 导出并打包、Ctrl+↑/↓ 调整图层顺序、空格 播放/暂停、Ctrl+←/→ 上一帧/下一帧、Enter 应用属性、
  Esc 暂停、Ctrl+加号/减号 缩放画布、Ctrl+0 适应窗口、Ctrl+1 缩放 100%；点击画布后方向键微调选中图层
  （Shift 为 0.1%）、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放；
  全局 Ctrl+N 新建工程、Ctrl+O 打开工程、F1 打开
  快捷键说明（工具栏也有“快捷键…”按钮与快捷键说明窗口）。空格在编辑器内任何位置都切换播放/暂停
  （包括属性输入框与下拉框，只有“名称”输入框中保留空格输入）；
- 按要求移除整个绘图系统（绘画图层与绘制工具不再提供；旧工程中已有的绘画图层 PNG 仍按普通图片层加载）；
- 中英双语实时切换（界面与服务层消息，字典 522 条，键检查脚本缺失 0）；
- 工程信息（右键“编辑工程信息”对话框，写入 `project.baps`；新建工程页同样提供这些“模组信息”字段，
  参考 BeamNG `mod_info.json` 语义标注必填/选填）：工程名称*（必填）、作者*（必填）、版本*（必填，新建时默认
  `0.1.0`）、描述（选填）、标签（选填）、直接下载（`directDownload`，选填）、下载链接（`downloadURL`，
  选填）、涂装名称（`SkinName`，选填，留空自动生成 `baps_<ModId>`）；官方车辆隐藏自定义车辆 ID 输入框
  （仅在自定义 mod 车辆时显示）；“打开文件所在路径”在资源管理器中
  选中 `project.baps`。导出时这些字段写入模组 `mod_info.json`（`name`/`author`/`version`/`description`/`tags`/
  `directDownload`/`downloadURL`，作者同时写入 jbeam `information.authors`、`README.txt` 增加作者与版本行；
  留空时回退 `Beam PaintMotion` / `0.1.0` / 自动生成描述 / `["Paint"]`）；
- 导出：VP9 WebM 单文件、永远静音、帧率/码率/分辨率/调试开关、涂装名称（导出皮肤/部件名，留空自动生成
  `baps_<ModId>`，只保留字母、数字、下划线；说明以小问号图标悬停显示）、分辨率以“输入框 × 输入框”呈现、
  所有设置输入框左右边缘垂直对齐、推荐值与警告、官方车身材质克隆与
  可选变体（含货箱）、自动生成 HTML/Lua/jbeam/materials.json 并打包 zip 和文件夹（文件名取工程名，
  非法字符替换 `_`）；自定义车辆车辆包定位与临时打包；
- 验证：`_probe\FullTest` 无头测试全部通过（本地化、显式时间语义与旧工程迁移、官方车与
  自定义车导出、旋转/镜像滤镜与镜像像素、预览帧抽取与 RenderPreview、导出命名、产物与错误消息检查；
  WinUI 3 迁移后在 .NET 10 下重新构建复跑，末行 ALL TESTS PASSED），
  并做过 GUI 检查（首页最近工程、迁移工程打开、GIF 实时预览、时间轴 上一帧/播放·暂停/下一帧、
  导出文件名、工具栏“快捷键…”与快捷键说明窗口、方向键微调及 Ctrl+Z/Ctrl+Y/Ctrl+D/Delete 快捷键、
  镜像视频层实时预览与镜像后拖动/缩放方向、0 秒播放按钮与空格播放/暂停、图层对称属性（对称模式下拉、
  映射镜像跟随本体、移动时显示/隐藏对称线、克隆图层独立编辑与撤销、按住 Shift 拖动缩放手柄等比缩放）；
  WinUI 3 迁移后 GUI 复查：启动与首页、打开工程、画布拖动与状态提示、Ctrl+Z 撤销/重做、Shift 等比缩放、
  点击空白取消选择、X 输入框聚焦时空格播放、应用属性、中英切换、快捷键 ContentDialog、导出面板与返回）。
  Fluent 重设计后 GUI 复查（175% DPI）：浅色主题与强调色正常、首页/新建工程/编辑器/导出/快捷键对话框渲染正常、
  窗口可在 1100×820 DIP 下完整显示工具栏与时间轴、最小尺寸约束为 900×600 DIP，中英实时切换正常。
  后续反馈修复后 GUI 复查：预览时间滑块键盘 Right 步进 0.01 秒（0→0.01→0.02）且拖动可停在非整秒值（0.78）；
  对称模式“无”时不显示对称线/对称位置两行，切到“映射”显示、切回“无”隐藏；
  Ctrl+1（100%）下画布自绘水平/垂直滚动条可见，水平滑块拖动后画布内容横向滚动；适应窗口时无溢出不显示滑块；
  窗口从 1700×1200 放大到 2600×1500 物理像素后编辑器内容铺满横向宽度、右栏与时间轴同步自适应。
  主页白色主题改版后 GUI 复查（175% DPI）：自绘标题栏左侧显示应用名、设置齿轮位于系统最小化按钮左侧；
  主页显示整块“新建工程”按钮与“已保存的工程”卡片；点击设置齿轮打开单一设置弹窗（标题“设置”、底部“关闭”），
  左侧分类列表包含 路径调整 / 窗口 / 语言 / 主题 / 使用的开源项目 / 关于（不含快捷键设置），右侧内容面板与左侧联动：
  路径调整页显示当前游戏目录与“选择游戏目录…”，语言页单选 中文 / English 切换后弹窗与主界面文字同时变为英文并可切回中文，
  主题页显示 浅色（当前）/ 深色（即将推出，禁用）（加入深色模式前的历史状态；现为浅色 / 深色即时切换），开源项目页、关于页内容完整且可滚动；
  点击工程卡片可打开编辑器，标题栏显示“BeamAnimationPaintStudio — 我的动画涂装”。
  预览稳定性与光标修复后 GUI 复查（175% DPI）：播放「我的动画涂装2」工程期间连拍 8 张截图，
  每张画布均正常显示视频/GIF 帧内容，无占位/空白闪烁；改用 SoftwareBitmapSource 后以 ffmpeg 30fps 录屏复核
  从 0 秒开始播放的前几秒，各图层逐帧亮度连续、无空白闪帧；叠放双图层缓冲后以 ffmpeg 60fps 录屏复核（逐帧步进三帧后再开始播放），
  各图层逐帧亮度连续、无空白闪帧；鼠标悬停在选中图层右下角缩放手柄上时指针变为调整大小样式（用户手动测试确认正常）。
  NavigationView 侧栏改版后 GUI 复查（175% DPI）：启动后主页位于侧栏内（导航项 主页 / 编辑界面 / 导出），
  未加载或新建工程时 编辑界面 与 导出 置灰不可进入，打开「我的动画涂装2」后两项恢复可用且选中 编辑界面；
  点击 主页 / 编辑界面 可互相切换（选中项带强调色指示条），页面内容切换即时、无重叠；
  栏顶为控件自带的展开/折叠开关，折叠后侧栏收为 48 DIP 仅图标窄栏（仅显示 主页 / 编辑界面 / 导出 图标），
  折叠状态写入 config.NavPaneCollapsed；界面截图确认无返回按钮、无工程信息与导航项重叠。
  页面统一版式后 GUI 复查（175% DPI）：主页 / 新建工程 / 编辑界面 / 导出 四页标题均为 28 号粗体大标题 + 13 号弱化说明，
  左对齐且起始位置一致（大标题左缘与顶部位置均一致），内容区占满工作区、不再居中/限制最大宽度；主页顶部留白由 26 DIP 收紧为 12 DIP；
  新建工程页保留 创建工程并复制 UV / 重新扫描 按钮，不再有 返回首页 按钮；编辑界面在工具栏上方显示 编辑界面 标题与说明；截图 page_home/page_setup/page_editor/page_export。
  编辑界面 UI 优化后 GUI 复查（175% DPI）：工具栏带浅色边框卡片、缩放百分比居中；属性面板为两列且各输入框左右边缘垂直对齐，
  未聚焦时数值完整显示（71.731 / 59.22 / 21.102 / 37.222 / 90.67）；
  X 输入框聚焦后右侧出现上下箭头，点击上箭头 71.731→72.231 即时生效（`_probe/final_ui_spin.png`）；
  图层列表项与列表圆角一致并带分割线；时间轴刻度 0s…5s 不重叠（`_probe/final_ui_top.png`）；
  左端手柄拖动裁剪（+1s：开始=1.168 长度=3.801 裁剪=2.337，End 固定、被裁剪段淡色显示）、右端手柄改结束（长度=3.792）、
  条块移动（开始=1.168，End 不变）、左端手柄拖回后裁剪归 0（开始=0.561 长度=4.399，受素材自然起点限制）；
  脚本 `_probe/t_timeline_final.ps1` 与截图 final_tl_trim1/final_tl_resize/final_tl_move/final_tl_recover。
  暂停显示修复后 GUI 复查（175% DPI）：把选中图层的开始设为 2 秒后停在 0.00 s，画布不再显示该图层（`_probe/pausevis_t0_paused.png`），
  播放片刻（0.65 s）再暂停仍不显示（`_probe/pausevis_t0_after_pause.png`），把预览时间拖到 2.50 s 才显示（`_probe/pausevis_t2_5_paused.png`）；
  测试脚本 `_probe/t_pause_vis.ps1`（临时 BAPS_PAUSE 日志确认 t=0.602 时 show=False、t=2.5 时 show=True，日志代码已移除）。

  工程信息与导出涂装名称 GUI 复查（175% DPI，测试工程“右键测试工程”，用后已删除并恢复 config）：
  主页工程卡片右键菜单出现“编辑工程信息”“打开文件所在路径”两项（`_probe/mi_menu.png`）；
  编辑工程信息对话框可编辑工程名称/作者/版本/描述/标签/直接下载/下载链接/涂装名称，保存后
  `project.baps` 写入 Author=测试作者A、ModVersion=2.1.0、Description=这是测试描述、Tags=Paint, Test; 涂装、
  DirectDownload=True、DownloadUrl=https://example.com/dl.zip、SkinName=test_skin_rm（`_probe/mi_dialog_filled.png`）；
  “打开文件所在路径”在资源管理器中选中测试工程目录；导出页新增“涂装名称”输入框并显示 test_skin_rm
  （`_probe/mi_export.png`）；测试脚本 `_probe/t_modinfo.ps1`。FullTest 新增 `export: default mod_info fallbacks`、
  `custom: jbeam author from project`、`custom: mod_info fields` 三项断言并通过（`_probe/fulltest_out_modinfo.txt`）。
  导出设置版式微调后 GUI 复查（175% DPI）：涂装名称/帧率/码率/分辨率四组输入框左缘（2244px）与右缘（2636px）对齐，
  分辨率显示为 [2048] × [0] 两个输入框；涂装名称标签后为小问号图标，悬停弹出说明 ToolTip
  （`_probe/exp_ui_top.png`、`_probe/exp_ui_tooltip.png`，脚本 `_probe/t_export_ui.ps1`、`_probe/t_export_tip.ps1`）。
  页面大标题说明改为问号图标后 GUI 复查（175% DPI）：主页 / 新建工程 / 编辑界面 / 导出 四页标题下方不再显示说明文字，
  标题右侧显示 16 DIP 小问号图标（`_probe/hdr2_home.png`、`hdr2_setup.png`、`hdr2_editor.png`、`hdr2_export.png`）；
  主页悬停弹出说明 ToolTip（`_probe/hdr_home_tip3.png`，脚本 `_probe/t_headers_ui.ps1`、`_probe/t_headers_home3.ps1`）；
  其余页面图标位置由用户手动测试确认可正常触发。
  页面左右边距继续扩大后 GUI 复查（175% DPI）：窗口 (1482,345)-(3722,1815)，主页与编辑界面大标题左缘均位于屏幕 x=2021
  （初始 1979，左右内边距由 16 依次改为 22.4 / 33 / 40 DIP），标题顶 y=446 不变；截图字形测量：页面左缘 x=467、内容顶 y=74，
  标题字形左缘 543（45→76px）、字形顶 119（45px 不变），视觉左右边距约为上边距的 1.69 倍；
  主页“打开工程...”按钮右缘距窗口右 82px；截图 `_probe/final_margin3_home.png`、`final_margin3_editor.png`，
  脚本 `_probe/t_margins3_final.ps1`。

编辑界面精简后 GUI 复查（175% DPI，测试工程“我的动画涂装2”，用后已恢复 config）：侧栏导航项与页面大标题显示“设计”；
UIA 实测工具栏按钮框：导入素材… L=2041、保存 L=2241、撤销 L=2374、重做 L=2506、快捷键 L=2641；
第二行 − L=2041、适应窗口 L=2241，与上方按钮按列对齐；悬停“保存”出现浅蓝底、按下为更深的蓝色描边（`_probe/d_editor_hover_save.png`、`_probe/d_editor_press_save.png`）；
时间轴无标题/说明与“工程总时长”文本，0.5s 等刻度时间文字居中压在刻度线正上方，“应用”按钮与总时长输入框等高（`_probe/d_editor_top.png`）；
图层列表标题只剩“图层”，选中项按 WinUI ListView 风格显示左侧圆角强调色指示条 + 浅灰选中底（`_probe/d3_selected.png`，列表区域裁切 `_probe/d3_list_crop2.png`）；指示条带淡入展开动画（`_probe/d5_anim_mid.png`）；选中行与未选中行复选框左边缘一致（UIA 测得 3123/3123）；点击复选框右侧空白不变更可见性、点击方框正常切换（`_probe/d4_selected.png`、`_probe/d4_toggled.png`，脚本 `_probe/t_design4.ps1`、`_probe/t_design5.ps1`）；
属性标签显示 开始/长度/裁剪/倍速/旋转 且无单位，“选中图层属性”与“对称”后带小问号 ToolTip；脚本 `_probe/t_design_ui.ps1`、`_probe/t_design2.ps1`；属性标题与“图层”标题同字号、标题上下视觉间距均为 32 px（`_probe/p1_crop.png`）；未操作时撤销/重做按钮内容变灰显示禁用态（`_probe/p1_toolbar.png`，脚本 `_probe/t_design7.ps1`）；
撤销/重做禁用外观修复后 GUI 复查（175% DPI）：进入设计页未操作时撤销/重做文字灰度 176（保存按钮为 27），切换图层可见性后撤销变黑、重做仍灰，点击撤销后撤销变灰、重做变黑（`_probe/redo3_undone_toolbar.png`，脚本 `_probe/t_redo3.ps1`）；
check_keys 425 使用 / 522 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_designui.txt`）。
标题栏改用 WinUI 官方 `TitleBar` 控件后 GUI 复查（175% DPI）：`TitleBar` 控件位于 1494,346（2216×70），内置返回按钮位于 1498,350（70×66），主页时 `IsEnabled=False`，打开工程进入设计页后为 `True`，点击返回主页恢复 `False`（`_probe/tb2_home.png`、`_probe/tb2_editor.png`、`_probe/tb2_after.png`，脚本 `_probe/t_titlebar2.ps1`）；设置齿轮（`RightHeader`）位于 3349,364（70×49），与系统 Minimize 按钮（3503,345，69×48）间距 84px = 48 DIP（模板最小拖动区）；高 DPI 修正前 `RightPaddingColumn` 为 207 DIP（`RightInset` 207 物理像素未换算），修正后为 118.29 DIP；check_keys 425 使用 / 522 字典 / 缺失 0。
标题栏大号款式与设置图标复查（175% DPI，`TitleBarHeightOption.Tall`）：`TitleBar` 控件 1494,346（2216×84），返回按钮 1498,350（70×77），设置齿轮 3340,353（70×70，FontIcon 16 号），系统最小化/最大化/关闭按钮各 72×72（3503 之前的 69×48 → 3494,345 72×72）；主页返回禁用、设计页可用、返回主页禁用；脚本 `_probe/t_titlebar3.ps1`（UIA Invoke 与真实鼠标点击均返回主页），截图 `_probe/tb2_home.png`、`tb2_editor.png`、`tb2_after.png`。
设置入口移到左侧导航栏底部后 GUI 复查（175% DPI）：窗口 (1482,345)-(3722,1815)；标题栏内不再有设置元素（`titlebar settings elements: 0`）；
展开侧栏时 `设置` 项位于左栏最下方（UIA ListItem 1501,1682，440×63），点击打开设置弹窗（标题“设置”，左侧 路径调整/窗口/语言/主题/使用的开源项目/关于，无快捷键设置项），关闭后导航选中恢复为主页（脚本 `_probe/t_navset.ps1`，截图 `_probe/navset_home.png`、`navset_dialog.png`、`navset_after.png`）；
折叠侧栏为 48 DIP 窄栏时 `设置` 仅显示齿轮图标，位于左栏最下方（ListItem 1501,1682，70×63），点击同样打开设置弹窗（脚本 `_probe/t_navset2.ps1`，截图 `_probe/navset_collapsed.png`、`navset_collapsed_dialog.png`、`navset_collapsed_after.png`）；check_keys 425 使用 / 522 字典 / 缺失 0。
设置弹窗移除“快捷键设置…”项后复查（175% DPI）：弹窗分类列表为 路径调整 / 窗口 / 语言 / 主题 / 使用的开源项目 / 关于（无快捷键项，`_probe/noshortcut_settings.png`），设计页工具栏“快捷键…”按钮与 F1 仍可打开快捷键说明窗口（`_probe/noshortcut_shortcuts.png`，脚本 `_probe/t_noshortcut.ps1`）；check_keys 429 使用 / 526 字典 / 缺失 0。
启动窗口大小与位置 GUI 复查（175% DPI）：主显示器工作区为 84,0–5120,2160（5036×2160），80% 期望 4029×1728，默认“每次启动居中”模式实测窗口 587,216（4029×1728）；
在设置弹窗“窗口”页选择“恢复上次窗口大小与位置”后配置 `WindowRemember=True`，窗口移到 300,200 并改为 2000×1200，正常关闭后再启动恢复到同一位置与大小；脚本 `_probe/t_winsize_final.ps1`（隔离版为 `_probe/t_winsize.ps1`），截图 `_probe/finalws_a.png`、`finalws_settings_window.png`、`finalws_restored.png`；check_keys 430 使用 / 527 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_winsize.txt`）。
主页工程卡片（Flutter/Material 卡片）GUI 复查（175% DPI，80% 工作区窗口 4029×1728，测试后已恢复 config）：4 张卡片并排，卡片按钮 626×550 物理像素（360 DIP 宽），
缩略图 570×315（326×180 DIP）显示真实 UV + 图层合成图，名称/车辆/路径/修改时间各一行，路径超出省略，删除圆钮 56×56（32 DIP）位于标题行右侧不遮挡缩略图
（`_probe/cards2_crop.png`、`cards2_home.png`）；右键卡片弹出“编辑工程信息”“打开文件所在路径”（`_probe/cards2_menu.png`）；点击卡片打开工程，标题变为
“BeamAnimationPaintStudio — 我的动画涂装5555”（`_probe/cards2_editor.png`）；点击删除按钮后 config 中最近项目 4→3 且未误触打开（`_probe/cards2_removed.png`）；
悬停卡片背景变为 #F7F9FC（逐像素比对 761 个差异采样点，`_probe/hover_a.png`、`hover_b.png`）；测试脚本 `_probe/t_cards.ps1`；
check_keys 429 使用 / 526 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_cards.txt`）。
工程卡片封面静态化复查：工程“我的动画涂装”含两个 `PreviewPath` 为空的 GIF 图层，修复前其封面经 `Image` + `BitmapImage`
直接播放 GIF 动画；修复后优先使用 `preview_frames\<图层ID>\00001.jpg` 首帧、无抽帧时用 `BitmapDecoder` 仅解码首帧，
间隔 1.8 秒截取主页两张图比较卡片缩略图区域 295,800 个采样点差异为 0（`_probe/static_a.png`、`static_b.png`、裁切 `_probe/static_crop.png`，
脚本 `_probe/t_static_thumb.ps1`）；check_keys 429 使用 / 526 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_thumbfix.txt`）。
保存时生成封面文件与异步加载复查（175% DPI）：测试工程 `我的动画涂装` 的副本（名称“封面测试工程”）在 `project.baps` 保存后
立即生成 `cover.png`（648×356，132,246 字节，保存到文件包含封面写入耗时约 96–113 ms），主页切回后该卡片用封面显示，与无封面时
的回退合成外观一致（`_probe/cover_home_before.png`、`_probe/cover_home_after.png`，脚本 `_probe/t_cover.ps1`）；
CoverTest 独立测试对 4 个样例工程生成封面均正常（`_probe/cover_test1.png`、`cover_test2.png`、`cover_test5555.png`、`cover_test555.png`）；
check_keys 429 使用 / 526 字典 / 缺失 0，FullTest 新增断言 `cover: generated at save 648x356 exists=True` 并 ALL TESTS PASSED
（`_probe/fulltest_out_cover.txt`）。
“新建工程”卡片加同款投影复查（175% DPI）：启动主页后“新建工程”按钮矩形 755,422（3778×298），下方卡片边框行（x=1000, y=502–503 为 #E5E5E5）
之后 y=504–510 出现灰度渐变 240→254→255 的柔和阴影（加阴影前该区域全为 255），与工程卡片投影同为 `ThemeShadow` + `Translation.Z=8`
（`_probe/heroshadow_home.png`、裁切 `_probe/heroshadow_crop.png`，对比 `_probe/heroshadow_before_crop.png`，脚本 `_probe/t_heroshadow.ps1`）。
主页工程卡片缩略图圆角复查（175% DPI）：卡片缩略图外框（`FrameThumb`）设置 `CornerRadius=8`，截图放大可见四角圆角
（`_probe/thumbr_corner.png`、`thumbr_cards.png`；真实 bin 版 `_probe/finalthumb_corner.png`、`finalthumb_cards.png`，脚本 `_probe/t_thumbradius.ps1`、`t_thumbradius_final.ps1`）；
check_keys 429 使用 / 526 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_thumbradius.txt`）。

深色模式 GUI 复查（175% DPI）：设置弹窗「主题」页切到 深色 后配置 `Theme=dark`，界面即时变为深色且弹窗同步刷新
（`_probe/t_dark.ps1`）：主页 `_probe/dark_home.png`、设置弹窗 `_probe/dark_settings_dark.png`、设计页 `_probe/dark_editor.png`、
导出页 `_probe/dark_export.png`、返回主页 `_probe/dark_back_home.png` 渲染正常；像素采样页面底 (300,150)=#202020、
画布区 (650,1000)=#16181C、选中图层行 (3600,300)=#2D3A4B、时间轴条 (1500,1580)=#5BA7E8、主按钮 (600,240)=#60CDFF、
设置弹窗底 (2300,500)=#2B2B2B；随后切回浅色配置 `Theme=light` 正常。把 `Theme=dark` 写入配置后重新启动，
页面底色采样仍为 32,32,32（`_probe/dark_persist.png`，配置备份 `_probe/config_backup_dark3.json`）；
check_keys 430 使用 / 527 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_dark.txt`）。
“跟随系统”主题复查（175% DPI）：系统当前为深色应用模式（`AppsUseLightTheme=0`）时，设置弹窗「主题」页选 跟随系统
→ 配置 `Theme=system`、单选项“跟随系统”选中，主页页面底色采样 (300,150)=32,32,32（深色）；切回 浅色 → 配置 `Theme=light`、
页面底色 255,255,255；把 `Theme=system` 写入配置后重新启动，页面底色仍为 32,32,32（`_probe/t_systheme.ps1`，
截图 `_probe/sys_settings_follow.png`、`sys_home_follow.png`、`sys_home_light.png`、`sys_persist.png`，配置备份
`_probe/config_backup_systheme.json`）；check_keys 432 使用 / 529 字典 / 缺失 0。
“个性化”与 Mica 材质复查（175% DPI，Windows 11 build 26300）：设置弹窗分类列表中原「主题」改名「个性化」，页面标题同为 个性化，
单选项 浅色 / 深色 / 跟随系统 正常（`_probe/t_mica.ps1`，截图 `_probe/mica_settings_personalization.png`）；
`MicaController.IsSupported()` 为真，主页空白区域像素采样 浅色 distinct=2 avg=249,249,249、导航栏 avg=242,242,248，
切到深色后 distinct=1 avg=39,39,39、导航栏 avg=31,32,37（透出桌面模糊后的 Mica 底，非单一主题实色），截图
`_probe/mica_light_home.png`、`mica_dark_home.png`；深色设计页 `_probe/mica_dark2_editor.png`、导出页 `_probe/mica_dark2_export.png`
（`_probe/t_mica2.ps1`）中标题栏、导航栏、卡片与面板均透出材质且文字可读；check_keys 432 使用 / 530 字典 / 缺失 0，
FullTest ALL TESTS PASSED（`_probe/fulltest_out_mica.txt`）。

新建工程“模组信息”与必填校验复查（175% DPI，`_probe/t_setupinfo.ps1`）：主页“新建工程”进入新建工程页，可见 8 个输入框
（工程名称 / 保存位置 / 作者 / 版本（默认 `0.1.0`）/ 描述 / 标签 / 下载链接 / 涂装名称）与 `directDownload` 复选框，
标签行带星号必填（`*` 文本 3 个：工程名称、作者、版本），说明文字含“带 * 的为必填项。”（`_probe/setupinfo_filled.png`）；
作者留空时点击“创建工程并复制 UV”弹出 WinUI `ContentDialog`（标题 模组信息无效、内容 请填写作者。、“确定”按钮），
`_probe/t_msgdlg.ps1` 用 UIA 断言 `模组信息无效` / `请填写作者。` / `确定` 均存在并在点击确定后关闭（`_probe/msgdlg_error.png`）；填写完整后创建成功：
窗口标题 `BeamAnimationPaintStudio  —  setupinfotest`，`project.baps` 中
`Author=测试作者A | ModVersion=2.1.0 | Description=这是测试描述 | Tags=Paint, Test; 涂装 | DirectDownload=True | DownloadUrl=https://example.com/dl.zip | SkinName=test_skin_si`，
工程目录生成 `cover.png`（`coverExists=True`，`_probe/setupinfo_created.png`）；编辑工程信息对话框（`_probe/t_projinfo.ps1`）同样显示
3 个必填星号与“带 * 的为必填项。”说明、7 个输入框，作者为空时保存弹出 WinUI `ContentDialog` 模组信息无效 / 请填写作者。且“确定”按钮存在
（`_probe/t_projinfo.ps1` 输出 `editAuthorErrorDlg=True`、`editAuthorErrorMsg=True`、`editAuthorErrorOk=True`；`_probe/projinfo_dialog.png`、
`_probe/projinfo_after.png`）；check_keys 438 使用 / 536 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_setupinfo.txt`）。

提示信息改用 WinUI `ContentDialog` 复查（175% DPI）：`UiKit.ShowError/ShowInfo` 改为经 `ShowMessageAsync` 以 `ContentDialog` 显示（图标标题 + 可选中正文 + “确定”按钮，随主题切换，不再调用 Win32 `MessageBoxW`）；`_probe/t_msgdlg.ps1` 中新建工程作者留空点击创建后 UIA 文本 `模组信息无效`、`请填写作者。` 与按钮 `确定` 均 found=True，点击后弹窗关闭（`_probe/msgdlg_error.png`、`msgdlg_after.png`），真实构建复测 `_probe/t_msgdlg_final.ps1` 相同（`_probe/msgdlg_final_error.png`、`msgdlg_final_after.png`）；设置弹窗“选择游戏目录…”校验失败改为页面内红字提示（避免与已打开的设置 `ContentDialog` 冲突）；全仓无任何 `MessageBox`/`MessageBoxW` 调用，`ShowMessageAsync` 在非 UI 线程调用时会通过 `DispatcherQueue.TryEnqueue` 回到窗口 UI 线程，owner 缺省按 `App.MainWindowInstance` → `App.ActiveWindow`（含游戏目录设置窗口）取 XamlRoot，保证未处理异常与后台线程错误也通过 WinUI 弹窗呈现；check_keys 439 使用 / 536 字典 / 缺失 0，FullTest ALL TESTS PASSED（`_probe/fulltest_out_msgdlg.txt`、`_probe/fulltest_out_msgdlg2.txt`）。

首次启动找不到游戏目录复查（模拟：隔离测试构建临时让 `SteamLocator.AutoLocate` 强制失败，配置中 `GameDir` 置空；175% DPI，`_probe/t_firstrun2.ps1`）：
进入 `GameSetupWindow`（标题 `BeamAnimationPaintStudio — 游戏目录`，1330×840 物理像素），首屏 `InfoBar` 直接显示错误“自动寻找游戏失败：未找到完整安装的 Steam 版 BeamNG.drive（AppID 284160）。”与手动选择示例路径，
“使用此目录”禁用，其余“退出/重试自动检测/手动选择目录…”可用（修复前构造顺序导致首屏一直停在“正在自动检测…”）；点击“重试自动检测”仍显示失败；
“手动选择目录…”打开 Win32 文件夹选择器（窗口类 `#32770`，标题“浏览文件夹”），取消后仍保持“自动寻找游戏失败”而非误标为“手动目录校验失败”（修复前取消也会把标签改成手动）；
语言切换为 English 后标题 `First launch: locating BeamNG.drive`、`Auto game discovery failed:` 与按钮文本正常（截图 `_probe/firstrun2_fail.png`、`firstrun2_fail_en.png`）；点击“退出”窗口关闭、进程退出。

FFmpeg 检测与自动下载复查（175% DPI，隔离构建临时让检测只认程序下载目录，模拟本机没有 FFmpeg；`_probe/t_ffmpeg.ps1`）：
本机已有 FFmpeg 时（`C:\Program Files\TRCCCAP\ffmpeg.exe`）启动不产生任何下载相关状态文本、状态栏保持“就绪。”且程序目录下不创建 `ffmpeg\` 文件夹（`_probe/ffmpeg_existing.png`）；
模拟缺失后启动，状态栏依次出现“未找到 FFmpeg，正在从 GitHub 下载…”，“正在下载 FFmpeg… 4%/34%/64%/94%/100%”、“正在下载 ffprobe… 4%/34%/64%/74%/94%”、“FFmpeg 已下载并启用。”（`_probe/ffmpeg_progress.png`、`ffmpeg_downloaded.png`），
并在隔离程序目录生成 `ffmpeg\ffmpeg.exe`（82,797,568 字节）与 `ffprobe.exe`（82,668,032 字节），`ffmpeg -version` 输出 `ffmpeg version 6.1.1-essentials_build-www.gyan.dev`；下载源为 eugeneware/ffmpeg-static b6.1.1（SHA256 校验）。
检测仅检查固定候选路径与 PATH，无任何磁盘递归扫描。check_keys 445/542/0，FullTest 输出 `_probe/fulltest_out_ffmpeg.txt`。

游戏目录窗口内的 FFmpeg 复查（175% DPI，隔离构建临时模拟游戏检测失败；`_probe/t_setupff.ps1`）：
游戏目录检测结束后窗口内 `InfoBar` 显示 FFmpeg 状态——本机已有 FFmpeg 时显示“已找到 FFmpeg：C:\Program Files\TRCCCAP\ffmpeg.exe”（`_probe/setupff_found.png`）；
模拟缺失时依次显示“正在检测 FFmpeg…”→“正在下载 FFmpeg… 4% … 100%”→（ffprobe 进度）→“FFmpeg 已下载并启用。”（`_probe/setupff_downloading.png`、`setupff_done.png`），
程序目录生成 `ffmpeg\ffmpeg.exe`（82,797,568 字节）。check_keys 447/544/0，FullTest 输出 `_probe/fulltest_out_setupff.txt`。

页面切换动画复查（175% DPI，`_probe/t_pagetrans.ps1`、`_probe/t_pagetrans_video.ps1`）：
主页 → 新建工程（前进）的过渡中帧同时可见新页面自右侧约 40 DIP 滑入淡入、旧页面淡出左移（`_probe/pt_fwd_04.png`、`pt_fwd_tile.png`），
点击标题栏返回按钮回到主页时方向相反（`_probe/pt_back_tile.png`），动画时长 240ms（`_probe/pt_pagetrans.gif` 为录制回放）；
同一页面原地刷新不播放动画；check_keys 447/544/0，FullTest 输出 `_probe/fulltest_out_pagetrans.txt`。

设置弹窗选项卡切换动画复查（`_probe/t_settingtrans.ps1`，隔离版 `_probe/build_settingtrans`，175% DPI）：
路径调整 → 窗口 → 个性化（向后一类）与 个性化 → 路径调整（向前一类）的过渡中帧可见新旧内容交叉淡入并分别向左/向右位移
（定稿 `_probe/st_settings_path.png`、`st_settings_window.png`、`st_settings_theme.png`、`st_settings_path2.png`；过渡帧 `st_win_03.png`、`st_win_04.png`、`st_theme_04.png`、`st_back_04.png`）；
按 4px 步长抽样与切换前后定稿逐帧比对，过渡帧同时与两张定稿存在差异（如 `st_win_04` vsBefore=6256 vsAfter=3144、`st_theme_04` vsBefore=2212 vsAfter=1160、`st_back_04` vsBefore=2968 vsAfter=1584），定稿帧与目标一致（vsAfter=0）；
各分类文案正确（“新建工程将从这里设置的游戏目录扫描车型与 UV。”、“选择应用启动时的窗口大小与位置。”、“选择界面使用的主题。”），关闭弹窗后文本恢复；check_keys 447 使用 / 544 字典 / 缺失 0，FullTest 输出 `_probe/fulltest_out_settingtrans.txt`。

设置页合并复查（`_probe/t_settingsmerge.ps1`，隔离版 `_probe/build_settingsmerge`，175% DPI）：
设置弹窗左侧分类列表仅剩 路径调整 / 语言 / 个性化 / 关于（UIA 检查 `窗口=False`、`使用的开源项目=False`）；
「个性化」页标题下含主题单选（浅色/深色/跟随系统）与「窗口行为」区（`选择应用启动时的窗口大小与位置。`、`每次启动居中（显示器工作区的 80%）`、`恢复上次窗口大小与位置`及说明文本，`_probe/sg_settings_personalization.png`），点击“恢复上次窗口大小与位置”后配置 `WindowRemember=True`、点击“每次启动居中”后为 `False`；
「关于」页含 `关于此版本` 与 `使用的开源项目` 条目（Windows App SDK / WinUI 3、FFmpeg 等，`_probe/sg_settings_about.png`）；关闭弹窗后文本恢复；
`LocalizationEn.cs` 删除不再使用的 `窗口`/`主题` 两条英文词条、新增 `窗口行为`=Window behavior；check_keys 447/543/0，FullTest 输出 `_probe/fulltest_out_settingsmerge.txt`。

设置“关于”页文字不显示修复复查（`_probe/t_aboutbug.ps1`，隔离版 `_probe/build_aboutbug`；真实版 `_probe/t_aboutbug_final.ps1`，175% DPI）：
根因：`BuildPage`/`SwitchPage` 在 `Children.Add(panel)` 之后才订阅 `Loaded`；WinUI 有时在加入可视树时同步触发 `Loaded`，漏掉后新面板永久停留在 `Opacity=0`，文字不可见（切到“关于”页时复现；调试日志显示 `built page=about` 后没有 `loaded`）。
修复：改为先订阅 `Loaded` 再 `Children.Add`，并用 `IsLoaded` 兜底（`ShowPanel`/`ShowLayer` 一次性恢复 `Opacity=1`、`Translation=0`）；主页面 `SwitchPage` 与设置弹窗 `BuildPage` 同步修正。
验证：路径调整→语言→关于、路径调整→个性化→关于均正常显示（`_probe/aboutbugfinal_theme_about.png`、`aboutbugfinal_lang_about.png`，内容区亮像素 1250；过渡中帧 120ms 仍可见），隔离版连续 3 次运行稳定；check_keys 447/543/0；FullTest 输出 `_probe/fulltest_out_aboutfix.txt`（ALL TESTS PASSED）；真实 Release 构建 0 警告 0 错误。

改名与图标复查（2026-12-26，`_probe/t_rename.ps1`，隔离版 `_probe/build_rename`，175% DPI）：
应用改名为 **Beam PaintMotion**，`AssemblyName`/exe 为 `BeamPaintMotion.exe`、`Product`=Beam Paint Motion；图标采用候选 B（蓝紫渐变油漆滴 + 播放三角 + 左侧速度线），`_probe/icons/make_final_icon.py` 生成透明圆角多尺寸 `src\BeamAnimationPaintStudio\Assets\app.ico`（16/20/24/32/40/48/64/128/256，39,263 字节）与 `app.png`，csproj `ApplicationIcon` 嵌入 exe（提取 `_probe/rename_exe_icon.png` 为蓝紫水滴+播放三角），`UiKit.StyleWindow` 调用 `ApplyAppIcon` 设置 `AppWindow.SetIcon`（主窗口与游戏目录窗口共用）；窗口标题、状态栏品牌 `Beam PaintMotion 0.1.0 · WinUI 3 / Fluent`、主页页头与关于页标题使用 `AppState.AppTitle`。
改名兼容：配置目录迁到 `%LOCALAPPDATA%\BeamPaintMotion`，`ConfigService.Load()` 首次启动把旧 `BeamAnimationPaintStudio\config.json` 复制过来（实测新配置 theme=system、lang=zh、recent=4）；默认工程与导出目录改到 `我的文档\BeamPaintMotion\`，`RefreshRecentFromDisk` 同时扫描旧的 `我的文档\BeamAnimationPaintStudio\`；FFmpeg 候选同时保留旧 `%LOCALAPPDATA%\BeamAnimationPaintStudio\ffmpeg\`；ModBuilder 默认作者与 L.T 键更新为 `Beam PaintMotion`；`LocalizationEn` 欢迎/启动失败/模组生成三条英文键同步改名；`app.manifest` assemblyIdentity=`BeamPaintMotion.app`。
验证：隔离构建 0 警告 0 错误；UIA 启动标题 `Beam PaintMotion`、页面含品牌文本；新配置目录自动生成并与旧配置内容一致（theme=system、lang=zh、recent=4）；`_probe/check_keys.ps1` → 447 使用 / 543 字典 / 缺失 0；FullTest 更新导出默认作者断言后 ALL TESTS PASSED（`_probe/fulltest_out_rename.txt`）；真实 Release 重建 0 警告 0 错误（`BeamPaintMotion.exe`/`.dll` 23:14:54）；真实版 `_probe/t_rename_final.ps1`：标题 `Beam PaintMotion`、打开设置→个性化→关于后含 `Beam PaintMotion 0.1.0` / `关于此版本` / `使用的开源项目`，截图 `_probe/renamefinal_personalization.png`、`renamefinal_about.png`；exe 图标提取 `_probe/rename_exe_icon.png` 为蓝紫水滴+播放三角。
安装包复查（2026-12-26，Inno Setup 6.7.3，`installer\BeamPaintMotion.iss` + `installer\Languages\ChineseSimplified.isl`）：
- 发布：`dotnet publish ... -o dist\publish` 生成自包含 x64 输出；**发现 dotnet publish 不复制应用资源 PRI**（发布目录缺少 `BeamPaintMotion.pri` 1,353,472 字节，仅 514 个文件），安装后启动崩溃：事件日志 `Microsoft.UI.Xaml.dll` 3.1.8.0 异常 `0xc000027b`（combase 800f1000）。csproj 新增 `CopyAppPriToPublish`（`AfterTargets="Publish"` 复制 `$(TargetDir)$(AssemblyName).pri` 到 `$(PublishDir)`）后发布目录含 PRI（515 个文件），`_probe\pubtest` 与安装目录启动窗口标题均为 `Beam Paint Motion`。
- 安装包：AppId `{ACB43281-21ED-49B2-A866-93A18CA7A65A}`、x64compatible、最低 Windows 10 1809 (10.0.17763)、`PrivilegesRequired=lowest`、默认目录 `%LOCALAPPDATA%\Programs\BeamPaintMotion`、中文/English 语言、开始菜单与桌面快捷方式、lzma2/ultra64 压缩、安装后可选启动、卸载时删除 `{app}\ffmpeg`；`dist\BeamPaintMotion-Setup-0.1.0.exe` 57.50 MB（ISCC 编译 35.157 秒，警告无）。
- 静默安装测试（`_probe\installtest\BeamPaintMotion`，`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=...`）：退出码 0；安装目录 516 个文件，含 `BeamPaintMotion.pri`；`BeamPaintMotion.exe` 文件版本 0.1.0.0、ProductName/FileDescription `Beam Paint Motion`；开始菜单与桌面快捷方式均创建；卸载注册表项 `{ACB43281-21ED-49B2-A866-93A18CA7A65A}_is1`；启动后窗口标题 `Beam Paint Motion`、进程保持运行，`PrintWindow` 截图 `_probe/installtest_home_pw.png` 显示主页与最近工程正常、状态栏 `Beam PaintMotion 0.1.0 · WinUI 3 / Fluent`；正常关闭后无残留进程。
- 卸载测试（`unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`）：退出码 0；安装目录、开始菜单目录、桌面快捷方式、卸载注册表项全部移除，无残留进程。
- `.gitignore` 增加 `dist/`；README 新增“打包安装包”章节（publish + ISCC 命令、PRI 说明、默认安装目录/快捷方式/卸载/未签名提示）；`installer\BeamPaintMotion.iss` 与 `installer\Languages\ChineseSimplified.isl` 入库。

安装包精简复查（2026-12-26，`_probe/t_slim.ps1`，发布目录 `_probe\pubtest5`）：
根因：`Microsoft.WindowsAppSDK` 总包 1.8.260921001 传递引用 Base/Foundation/InteractiveExperiences/WinUI/DWrite/Widgets/AI/ML/Runtime，且 `Microsoft.WindowsAppSDK.Runtime` 的 `tools\Msix\win10-x64\Microsoft.WindowsAppRuntime.1.8.msix`（43,025,663 字节）由 `Microsoft.WindowsAppSDK.SelfContained.targets` 的 `ExtractMicrosoftWindowsAppSDKMsixFiles` 整包解压到 `obj\...\MsixContent`，因此即使不引用 AI/ML 组件包也会带出 `onnxruntime.dll`（21,723,896 字节）、`DirectML.dll`（17.8 MB）以及 79 种语言的 `.mui` 目录。
修复：csproj 改为只引用 5 个组件包（Base 1.8.251216001、Foundation 1.8.260803002、InteractiveExperiences 1.8.260708001、WinUI 1.8.260803003、DWrite 1.8.25122902），**不引用 `.Runtime` 包**（`MicrosoftWindowsAppSDKPackageDir` 为空，改走 `AddMicrosoftWindowsAppSDKPayloadFilesFromComponents`，从组件包 `runtimes-framework\win-x64\native` 复制所需 DLL；`Microsoft.WindowsAppRuntime.dll`/`MRM.dll` 来自 Foundation，`DWriteCore.dll` 来自 DWrite，WinUI 二进制来自 WinUI 包）；新增 `PruneUnusedCultureResources`（`AfterTargets="Publish"`，用 `[System.IO.Directory]::GetDirectories('$(PublishDir)')` 枚举顶层目录，正则 `^[a-z]{2,3}(-[A-Za-z0-9]{2,8}){1,2}$` 匹配语言目录后，保留 `zh-CN`/`zh-TW`/`en-US`/`en-us`/`en-GB`，其余 `RemoveDir`；注：MSBuild 通配符 `$(PublishDir)*` 不会匹配目录，必须用 GetDirectories）。
验证：`dotnet publish ... -o _probe\pubtest5` 退出码 0，输出 294 个文件、约 164.1 MB（原 514 文件 / 213.6 MB），顶层目录仅 `Assets`、`data`、`Microsoft.UI.Xaml`（内含 WinUI 需要的 `Assets\NoiseAsset_256x256_PNG.png`、`Assets\map.html`）、`en-GB`、`en-us`、`zh-CN`、`zh-TW`；`onnxruntime.dll`、`DirectML.dll` 均不存在，`BeamPaintMotion.pri` 存在；Release 重建 0 警告 0 错误（`BeamPaintMotion.exe` 324,608 字节）；`_probe/check_keys.ps1` → 447 使用 / 543 字典 / 缺失 0；FullTest 隔离构建（`_probe/ftout_slim`）`ALL TESTS PASSED`（`_probe/fulltest_out_slim.txt`）；`_probe/t_slim.ps1`（175% DPI，启动 `_probe\pubtest5\BeamPaintMotion.exe`，PrintWindow 截图）：标题 `Beam PaintMotion`，主页显示新建工程与最近工程卡片（`_probe/slim_home.png`），设置弹窗四个分类（路径调整/语言/个性化/关于）可切换，个性化页有主题与窗口行为内容（`_probe/slim_personalization.png`），关于页显示 `关于此版本`/`使用的开源项目`（`_probe/slim_about.png`），路径→语言→关于、路径→个性化→关于均正常显示，关闭弹窗后打开最近工程 `我的动画涂装2`，设计页与图层面板/时间轴正常（`_probe/slim_editor.png`），进程保持运行，测试后配置从 `_probe/config_backup_slim.json` 恢复。
重编安装包与安装复查（`_probe/t_installfinal.ps1`，`installer\BeamPaintMotion.iss` 修正 `AppId` 为单右花括号 `{{ACB43281-21ED-49B2-A866-93A18CA7A65A}`，卸载注册表项 `{ACB43281-21ED-49B2-A866-93A18CA7A65A}_is1`）：ISCC 编译成功 24.203 秒，`dist\BeamPaintMotion-Setup-0.1.0.exe` **43.24 MB（45,344,840 字节）**，SHA256 `5BE0D1D75EF31ED7A13E886B4FEF142F63CA2A6E9D2C5509DA7303DCF46A55D2`（原 57.50 MB / 60,346,890 字节）；静默安装到 `_probe\installtest2\BeamPaintMotion`：exit 0，295 个文件 / 168.3 MB（发布 294 文件 164.1 MB + `unins000.exe`），无 `onnxruntime.dll`/`DirectML.dll`，含 `BeamPaintMotion.pri`，顶层仅 `Assets`、`data`、`Microsoft.UI.Xaml`、`en-GB`、`en-us`、`zh-CN`、`zh-TW`；exe 版本 0.1.0.0 / ProductName/FileDescription `Beam Paint Motion`；桌面与开始菜单快捷方式创建、卸载注册表项存在；安装版启动标题 `Beam PaintMotion`、主页 `新建工程` 与最近工程正常（`_probe/install2_home.png`），设置→个性化页打开正常（`_probe/install2_settings.png`），关闭弹窗后进程保持运行；静默卸载 exit 0，安装目录、桌面/开始菜单快捷方式、卸载注册表项全部移除，无残留进程。

“关于”页顶部签名区复查（`_probe/t_aboutlogo.ps1`，隔离版 `_probe/build_aboutlogo`，175% DPI）：
`BuildAboutContent()` 顶部新增居中 StackPanel：96×96 的 `Image`（异步通过 `MediaUtil.LoadImageAsync` 载入 `Assets/app.png` 图标）、应用名 `Beam PaintMotion`（24 号粗体）、`版本 0.1.0 · 由 WinUI 3 驱动` 与 `By Agua123 · 使用 DeepSeek Harness 制作` 两条署名；下方仍为「关于此版本」说明与「使用的开源项目」列表；`LocalizationEn` 新增 `版本 {0} · 由 WinUI 3 驱动`=Version {0} · Powered by WinUI 3、`By Agua123 · 使用 DeepSeek Harness 制作`=By Agua123 · Made with DeepSeek Harness。
验证：`_probe/check_keys.ps1` → 449 使用 / 545 字典 / 缺失 0；FullTest 隔离构建（`_probe/ftout_aboutlogo`）`ALL TESTS PASSED`（`_probe/fulltest_out_aboutlogo.txt`）；中文界面截图 `_probe/aboutlogo_zh.png`（图标、标题与两行署名正常显示），切 English 后 `_probe/aboutlogo_en.png` 显示 `Version 0.1.0 · Powered by WinUI 3`、`By Agua123 · Made with DeepSeek Harness`，UIA 文本校验均通过，进程保持运行，测试后配置从 `_probe/config_backup_aboutlogo.json` 恢复；真实 Release 重建 0 警告 0 错误（`BeamPaintMotion.exe` 324,608 字节，00:01:16），真实版 `_probe/t_aboutlogo_final.ps1` 结果一致（`_probe/aboutlogofinal_zh.png`、`aboutlogofinal_en.png`）；重新发布 `dist\publish`（294 文件 / 164.1 MB，无 onnx/DirectML，含 PRI），ISCC 编译 28.031 秒，`dist\BeamPaintMotion-Setup-0.1.0.exe` 45,382,795 字节（43.28 MB），SHA256 `A44E955E4DC435C5E28D765B808C162BF50183D449CB661A967B0DFF7E8685DC`；`_probe/t_installfinal2.ps1` 静默安装到 `_probe\installtest2\BeamPaintMotion`：安装/卸载 exit 0，295 文件 / 168.3 MB，安装版关于页显示图标、名称与两行署名（`_probe/install3_about.png`），卸载后目录、快捷方式与注册表项均清理完毕。

默认主题改为跟随系统复查（`_probe/t_deftheme.ps1`，隔离版 `_probe/build_deftheme`；真实版 `_probe/t_deftheme_final.ps1`，175% DPI）：
`Models.AppConfig.Theme` 默认值由 `light` 改为 `system`，`UiKit` 的系统主题监听判断与 `AppConfig` 空值回退同步为 `system`；`README` 与本节同步更新说明。
验证：临时移走新旧两个 `config.json` 模拟首次启动（测试后从 `_probe/config_backup_deftheme.json`、`config_backup_deftheme_legacy.json` 恢复），系统当前 `AppsUseLightTheme=0`（深色）；启动后设置→个性化单选 `浅色=False 深色=False 跟随系统=True`（截图 `_probe/deftheme_personalization.png`、主页 `deftheme_home.png` 为跟随系统的深色界面），新生成的配置 `Theme='system' Language='zh' WindowRemember=False NavPaneCollapsed=False`；真实 Release 重建 0 警告 0 错误（`BeamPaintMotion.exe` 324,608 字节，00:17:38），真实版结果一致（`_probe/defthemefinal_personalization.png`）；`_probe/check_keys.ps1` 449 使用 / 545 字典 / 缺失 0，FullTest 隔离构建（`_probe/ftout_deftheme`）`ALL TESTS PASSED`（`_probe/fulltest_out_deftheme.txt`）；重新发布 `dist\publish` 294 文件 / 164.1 MB，ISCC 编译 27.187 秒，安装包 45,355,483 字节（43.25 MB），SHA256 `F8C268AEE2D04D3D6AEC4EEC6E1D3BA4808C55C2EBDAA4FE845EDACBE1DF1378`，`_probe/t_installfinal2.ps1` 安装/卸载及安装版关于页检查全部通过（`_probe/install3_about.png`）。

已知差异：不生成 extra/玻璃/内饰/轮胎等非车身材质；自定义车辆 skin part 命名按 `<JBeam>_skin_<skin>`
规则生成，特殊 mod 需人工核对；编辑器实时预览的视频/GIF 为 ffmpeg 抽取的 12 fps 低分辨率缓存帧
（最多前 180 秒），仅用于编辑观察，导出仍按原素材完整处理；未做游戏内自动化测试；exe 未签名。

