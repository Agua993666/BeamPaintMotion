# BeamNG 动态车身涂装 — 技术验证交接

日期：2026-12-25  
阶段：技术验证；软件尚未开始  
目标：做一个「视频作为车身涂装」的 BeamNG 模组；后续把这套制作流程整合成软件，方便自己制作和他人使用。

> 本文件给下一条对话使用。最初的技术调查记录在 `sessions/2026-12-25-rain-weather/analysis.md`，其中部分结论是早期假设，后来被验证或推翻；**当前状态以本文件为准**。

## 可直接粘贴到新对话的开场

```text
我在做 BeamNG 动态车身涂装模组。目前处于技术验证阶段，已经跑通“视频 → HTML <video>/canvas → htmlTexture → 车漆材质 baseColorMap”的最小链路，测试模组在 sessions/2026-12-25-rain-weather/videotest_mod/，完整交接材料在同工作区的 HANDOFF.md。

下一步我想先讨论软件大概的形状，不开始实现。请先读 HANDOFF.md，然后帮我：
1. 用用户视角描述从导入视频到生成可用涂装的完整流程；
2. 列出软件必须处理的约束（车型/UV、材质、视频转码、多车/性能、安装分发）；
3. 提出 2–3 种可能的软件形态（例如离线生成 mod、运行时控制、混合），分析各自优缺点；
4. 指出还需要技术验证的关键未知项。
先停留在产品形态和边界层面，不要写代码。
```

## 1. 一句话现状

**已验证**：视频解码成纹理 → 作为车漆材质的 `baseColorMap` → 在 BeamNG 0.41 中实时显示到车身上。  
**尚未验证/未完成**：通用车型支持、稳定性能、多车/AI、自动 UV 适配、正式打包分发。当前测试模组是硬编码给 ETK 800 的 1024×1024 原型。

### 状态一览

| 项目 | 状态 |
|---|---|
| HTML 页面 + `<video>` → canvas → `htmlTexture` → 车漆 `baseColorMap` | 已验证，用户确认效果 |
| 视频编码 | VP9 WebM 正常；H.264 MP4 未解出；AVI 不支持。测试源为 5s、2048×2048、30fps |
| 皮肤/材质 | 已验证：新增 `paint_design` 皮肤 + 两个材质（车身/extra），stage 2 换 `baseColorMap` |
| 帧率 | 发现并修掉 33ms 硬门槛导致的丢帧；正常使用已没有大问题。重载后单页采样仍见过约 24–28fps 的波动，长期稳定 30fps 未彻底验证 |
| 占位图闪烁 | 已修：循环瞬间 `readyState=1` 时不画占位图，保留上一帧 |
| 每 5 秒循环点 | 仍有 `waiting → playing` 过渡（约 0.1ms）；不是磁盘重读。用 Blob 放内存后也一样，已回退内存方案 |
| UV 比例 | 官方大多数主车身是 2:1；当前测试是 1:1，会拉伸。需要按车型/材质分别处理 |
| 多车 | 两辆带同一视频皮肤的车 = 两个 WebView；性能/生命周期未做正式方案 |
| 通用车型 | 未做：当前只有 ETK800 的皮肤和材质 |
| 正式 mod 打包 | 未做：目前是解包测试目录，页面上还带调试信息 |
| 软件 | 未开始；本文件只提供做软件形态构想所需的现状 |

## 2. 已验证的最小链路

```text
AE/视频文件（H.264 MP4 等）
        │  ffmpeg 转码（当前手工）
        ▼
VP9 WebM（muted、loop、无音轨）
        │  同目录
        ▼
HTML 页面：<video> → requestVideoFrameCallback 逐帧 → <canvas> drawImage
        │  htmlTexture.create("@videotest_livery", "local://.../videotest.html", W, H, 30, "automatic")
        ▼
车漆材质 stage 2: "baseColorMap": "@videotest_livery"
        │  保留官方 AO/法线/粗糙度/清漆/透明度
        ▼
BeamNG 车辆皮肤（paint_design 槽）→ 车身
```

这个路线来自用户提供的 `BeamPaint` 模组（`sessions/2026-12-25-rain-weather/extracted/BeamPaint/`）：它用 HTML 2D canvas 生成 livery 并放到车漆材质的 `baseColorMap`。我们把它改成了播放视频。

### 技术事实

- BeamNG 版本：0.41.0.0，build 332972。  
- 官方 API：`lua/vehicle/htmlTexture.lua` 的 `htmlTexture.create(tag, uri, width, height, fps, usageMode)`；`usageMode="automatic"` 时按 fps 自动刷新（默认 25），另支持 `"once"`、`"manual"`。`htmlTexture.lua` 注释写有 **only for the own vehicle**。  
- 当前 Lua 用的是自动模式、30fps。网页的 `<video>` 以 `muted loop playsinline autoplay preload="auto"` 运行；`<video>` 本身有 `muted` 属性，音频不需要保留。  
- 当前页面用 `requestVideoFrameCallback` 绘制，每来一帧画一次到 canvas；33ms 的 rAF 硬门槛已删除。页面当前还有诊断模式（mode 0/1/2/3），默认 mode 1 = rVFC 绘制。  
- `videotest` 皮肤 part 名为 `etk800_skin_videotest`，`globalSkin: "videotest"`；材质 `etk800.skin.videotest` / `etk800_extra.skin.videotest`。  
- 皮肤 part 的名字必须能配合 `core_vehicle_partmgmt.setSkin("videotest")`（内部把 `<JBeam>_skin_<skin>` 作为 part 名）；当前 part 名就是因此改对的。  
- 找不到 `createTexture`/动态纹理上传的 Lua API；`htmlTexture` 是现成的“视频进 GPU 纹理”的桥。  
- `htmlTexture.lua` 有 `create/call/new`；没有发现 `destroyWebView` 之类的销毁接口。

## 3. 当前手工流程（软件要替代的步骤）

### 3.1 准备视频

- 视频来自 AE 的 H.264 MP4。BeamNG 0.41 的 CEF 实测无法解 H.264 MP4，VP9 WebM 可以；AVI 不支持。  
- 当前用 ffmpeg 转码（本机 `C:\Program Files\TRCCCAP\ffmpeg.exe`，版本 7.0）：
  ```powershell
  ffmpeg -hide_banner -y -i "source.mp4" -c:v libvpx-vp9 -pix_fmt yuv420p -b:v 0 -crf 30 -row-mt 1 -deadline good -cpu-used 4 -an -frames:v 150 "test.webm"
  ```
- 当前测试视频：5.07s → 5.00s，2048×2048，30fps；转码后约 620KB。  
- 还需要决定：循环点、分辨率、帧率、裁切/letterbox。  
- **关键点**：视频最终是“一张按车身 UV 展开的贴图”，不是屏幕叠加。源视频比例必须和目标材质的 UV 比例匹配，或者做裁切/留黑。

### 3.2 确定目标车的 UV / 材质比例

官方车内容打包在 `content/vehicles/*.zip`，没有解包。里面的 UV 参考图一般叫 `*_skin_UVs.png`（也有 `_uvmap.png` / `_uvlayout.png`）。

- 扫描到的 59 张带 UV 字样的 PNG 中：
  - **41 张是 2:1 长方形**：ETK800 4096×2048、Pickup 4096×2048、Hopper 2048×1024、Lansdale 8192×4096 等。
  - **18 张是正方形**：Autobello 2048×2048、Covet 2048×2048、Dumptruck 4096×4096 等。
- ETK800 有普通版和 sedan 两张主车身 UV 图，都是 4096×2048。
- 实际被材质使用的车身颜色贴图：
  - ETK800 主车身：4096×2048；ETK800 extra：2048×2048。
  - Pickup 主车身：4096×2048（也有 2048×1024、256×128 的变体）。
- `*_skin_UVs.png` 只是参考线框图，jbeam/material 里没有引用它；**真正逐顶点的 UV 坐标在网格文件里**。
- 当前测试模组把同一张 1024×1024 视频纹理同时给了主车身和 extra。对 ETK800 主车身 2:1 的 UV 会拉伸，extra 的 2048² 又是另一套比例。正式制作时需要按材质区分。
- 所以软件不能写死“正方形”或“2:1”，要从目标车的 UV 模板/材质贴图（或网格 UV 范围）读取比例和分辨率。

UV 扫描结果和图片在 `sessions/2026-12-25-rain-weather/uv-investigation/`；示例 `etk800_skin_UVs.png` 可直接看。

### 3.3 新增皮肤（jbeam part）

当前文件 `sessions/2026-12-25-rain-weather/videotest_mod/vehicles/etk800/videotest.jbeam`：

```json
{
  "etk800_skin_videotest": {
    "information": { "authors": "BeamAnimationPaintStudio", "name": "Video Test", "value": 10000 },
    "slotType": "paint_design",
    "globalSkin": "videotest"
  }
}
```

游戏内 `paint_design` 槽会显示 “Video Test”；或用 `core_vehicle_partmgmt.setSkin("videotest")` 程序化切换。

### 3.4 材质

当前文件 `sessions/2026-12-25-rain-weather/videotest_mod/vehicles/etk800/videotest.materials.json`：

- `etk800.skin.videotest`（车身）和 `etk800_extra.skin.videotest`（extra）。  
- 第 1 stage 保留官方 AO/baseColor/金属度/粗糙度/法线；第 2 stage 保留官方清漆/透明度/法线，把 `baseColorMap` 换成 `"@videotest_livery"`，并设 `"diffuseMapUseUV": 1`。  
- 清漆参数参考 BeamPaint：`clearCoatFactor: 1`、`clearCoatRoughnessFactor: 0.03`；还保留 `clearCoatMap`、`opacityMap`、`dynamicCubemap` 等。  
- 实现上，视频**替换车漆颜色层**，不是贴在屏幕上的叠加层，因此会参与光照、清漆、遮挡和车身 UV。  
- 同一辆车可能有多个需要涂装的材质（主车身、extra 等），它们可能有不同 UV 比例；当前原型共用一个 tag，是简化做法。

### 3.5 HTML 页面

当前文件 `sessions/2026-12-25-rain-weather/videotest_mod/vehicles/etk800/videotest.html`：

- `<video>` 内 WebM 优先、MP4 兜底；同目录放 `test.webm` / `test.mp4`。实际只有 WebM 能播。  
- 画到 canvas，再由 `htmlTexture.create` 变成纹理。  
- 当前 canvas 是 1024×1024；**这是原型尺寸，不是 ETK800 车身的 2:1 比例**。  
- `requestVideoFrameCallback` 逐帧绘制；`readyState<2` 时不重画、保留上一帧；只有 `video.error` 才画橙蓝占位图。  
- 当前 `DEBUG = true`，左上角会烧录绿色调试文字；正式版应移除或做成可选。  
- 页面还有 `window.setMode(0/1/2/3)` 诊断模式和 `[VTStats]` 日志（rAF、draw、rVFC、ready、掉帧数等）。这些是测试工具，不是软件接口。

### 3.6 Lua 扩展

当前文件 `sessions/2026-12-25-rain-weather/videotest_mod/lua/vehicle/extensions/auto/VideoTest.lua`：

- 车辆扩展，遍历 `partsTree`，在 `paint_design.chosenPartName == "etk800_skin_videotest"` 时创建一次 HTML 纹理。  
- 调用形式：
  ```lua
  htmlTexture.create("@videotest_livery", "local://local/vehicles/etk800/videotest.html", 1024, 1024, 30, "automatic")
  ```
- 只要车辆用了这个皮肤，这个 Lua 扩展就会为它创建 WebView。两辆车都用了同一皮肤时，观察到两个页面/两个 WebView 同时运行；多车场景的资源管理没有正式方案。  
- 测试切换皮肤后需要用 `location.reload(true)` 让页面重读；这是测试流程，不是软件功能。

### 3.7 安装和当前测试入口

- 模组源目录：`sessions/2026-12-25-rain-weather/videotest_mod/`（解包 mod 目录）。
- 安装位置：`F:\bng user data\current\mods\unpacked\videotest_mod`。
- 游戏路径：`I:\SteamLibrary\steamapps\common\BeamNG.drive`；用户数据：`F:\bng user data\current`。
- 当前测试是用 MCP 自动化的：启动 BeamNG 带 `-enablemcp`，MCP 端点 `http://127.0.0.1:29292/mcp`；测试脚本 `sessions/2026-12-25-rain-weather/mcp_call.ps1`。用于 spawn ETK800、设置皮肤、读取日志、截图、看性能指标。  
- 日志：`F:\bng user data\current\beamng.log`。视频相关日志前缀 `[VideoTest]`、`[VTStats]`。  
- 测试时不带声卡/音频需求，视频静音。  
- 当前 mod 没有正式 UI：用户只能选皮肤后看到效果。

## 4. 关键发现与限制（做软件前必须知道）

### 4.1 编码

- 当前 BeamNG 的 CEF 对 H.264 MP4 不通，VP9 WebM 通过。AE 用户需要导出 VP9 或由软件转码。  
- 软件很可能会内置/调用 ffmpeg。转码时需要处理：分辨率、宽高比、帧率、时长、循环、静音。  
- 当前视频是 5 秒、30fps；更长视频会增加解码/内存压力，未测。  
- 内存方案（fetch→Blob→objectURL）测试过：文件可以一次性进入内存，但每 5 秒的 `waiting` 仍存在，帧率也没提升；当前已回退为直接 `<source>`。这说明循环处不是磁盘重读，而是 CEF 视频管线的过渡。

### 4.2 帧率

- 原问题：视频在 30fps 附近但偶尔掉帧。调查发现页面原先每帧 `if (now - lastDraw < 33) return;` 会把 CEF 26–34Hz 的 rAF 错拍成 16–19fps 的绘制；去掉了这个门槛，改用 rVFC 驱动。  
- 用户确认正常使用已经没有大问题。  
- 但单页重载后采样仍有约 24–28fps 的波动，game 本身 FramePresent 约 15ms（约 65fps），瓶颈在 CEF 页面侧；用户提到的“车动/镜头动时偶尔 30”没有稳定复现。  
- 有两点相关现象：
  - 带 33ms 门槛的页面在 rAF 31–33 时只画 16–19fps（确定是丢帧）。无门槛单页 rAF 31–36、rVFC 28–30、掉帧少。  
  - 视频循环点每 5 秒会有 `waiting`（readyState=1）再 `playing`；已通过保留上一帧避免占位闪烁。  
- 软件需要定义性能预算和降级策略：分辨率、帧率、车辆数量、页面数量等。

### 4.3 多车

- 每个带该视频皮肤的车，会各自运行自己的 HTML 页面/WebView；两辆车时观察到两个页面。  
- HTML 纹理 API 注释是 own vehicle；尚未验证 AI 车、其他玩家车、多个不同视频皮肤的场景。  
- 软件要决定：只支持玩家车？还是所有车？同屏几辆？不同车不同视频？  
- 这是目前最不清晰的产品边界之一。

### 4.4 UV 与材质

- 当前原型 1:1 的视频贴图对 ETK800 2:1 车身会造成比例拉伸；extra 还有 2048² 的另一套。  
- 官方 UV 模板只能看布局，真正 UV 在网格里；软件要“自动按车适配”的话，需要研究读取材质/贴图维度、解析网格 UV 或建立车型元数据。  
- 若只做预置车型支持，可以给每个车型维护一份 UV/材质清单；若做任意车型工具，需要更通用的自动识别。

## 5. 文件索引

- `sessions/2026-12-25-rain-weather/videotest_mod/` — 当前测试 mod（Lua、HTML、jbeam、材质、视频）。
  - `lua/vehicle/extensions/auto/VideoTest.lua` — 皮肤检测 + `htmlTexture.create`。
  - `vehicles/etk800/videotest.html` — 视频/Canvas 页面（带诊断）。
  - `vehicles/etk800/videotest.jbeam` — 皮肤 part。
  - `vehicles/etk800/videotest.materials.json` — 车身/extra 材质。
  - `vehicles/etk800/test.webm` / `test.mp4` — 当前 5s 测试视频。
- `sessions/2026-12-25-rain-weather/analysis.md` — 最早 Rain Weather 调查与早期 BeamPaint/HTML 纹理结论；部分已过时，仅作参考。
- `sessions/2026-12-25-rain-weather/uv-investigation/` — 官方 UV 图扫描和抽取结果（`all-uvs/`）。
- `sessions/2026-12-25-rain-weather/extracted/` — Rain Weather / BeamPaint 原始模组文件，供参考。
- `sessions/2026-12-25-rain-weather/mcp_call.ps1` — MCP 调用脚本（测试自动化）。
- BeamNG 0.41.0.0 build 332972；官方车内容在 `content/vehicles/*.zip`。
- 已安装测试 mod：`F:\bng user data\current\mods\unpacked\videotest_mod`。

## 6. 给新对话的"软件形态"素材

用户已表达的方向：**先把制作流程技术验证，再整合成软件，方便自己制作并供他人使用；现在只想大致构想软件形状，不正式开始。**

目前能看到的端到端流程可以拆成：

1. **项目/目标车**：选车型、配置、使用场景（玩家车/多车）、皮肤名称。
2. **视频导入**：AE 导出 → 转 VP9 WebM；裁剪/letterbox、缩放、帧率、循环、时长。
3. **UV/材质映射**：识别主车身、extra 等材质及各自宽高比；决定纹理分辨率；生成裁切/预览。
4. **资产生成**：HTML 页面（视频 + canvas + rVFC）、Lua 扩展、jbeam 皮肤 part、materials.json。
5. **构建/安装**：生成解包 mod 或压缩包；部署到 `mods`；写入皮肤。
6. **验证**：启动游戏、切换皮肤、读日志、看效果、测性能。
7. **分发**：打包给其他用户；兼容不同 BeamNG 版本/车型/配置。

可能的软件形态（待讨论，不预判）：

- **A. 离线生成器**：用户选车 + 导入视频 → 生成并导出一个可安装的 mod。优点：简单、可复现、不对游戏运行时做侵入；缺点：每个车/配置需要预置或生成皮肤材质，视频变更要重新生成。
- **B. 运行时控制包**：一个基础 mod/插件，运行时读取视频/配置并切换涂装。优点：灵活；难点：htmlTexture 的 own vehicle 限制、每车材质皮肤、生命周期、性能、通用材质覆盖。
- **C. 混合**：基础运行时 + 按车型生成的皮肤包；或桌面编辑器负责素材/预览，游戏内只负责播放。
- 还可能是“只做素材生成 + 手动安装”的轻量工具；这和用户期望的“方便他人使用”程度有关。

关键待决策/未知：

- 目标用户是 mod 作者还是普通玩家？决定交互复杂度。
- 只支持玩家车还是所有车/AI？决定运行时方案是否可行。
- 只支持预置车型还是任意车型？决定是否必须解析车辆网格/材质。
- 视频长度、分辨率、帧率、同屏车辆数的性能预算。
- H.264/AVI 用户输入如何自动转码；ffmpeg 是内置、调用系统还是云端。
- 车身/extra/其他材质的多套 UV 如何处理；是否支持局部贴图或遮罩。
- 一个 mod 如何让用户选择多个视频/皮肤；皮肤名、文件命名、资源管理。
- 预览和验证如何做：游戏外预览？游戏内控制台？截图/日志？
- 正式 mod 的安装/分发方式；是否需要处理版权/视频素材来源。
- 是否继续研究运行时动态材质覆盖，减少“每车一份 jbeam/materials”的工作量。
- 与已有 BeamPaint 模组的关系：复用什么、不依赖什么。

## 7. 下一步可选的验证项（不是现在必须做）

- 将当前测试页 canvas / `htmlTexture` 改成 ETK800 主车身的 2:1（例如 2048×1024），extra 单独处理，观察画面比例。
- 用 1024²/2048×1024 视频对比 2048² 的页面/视频性能；观察长时间播放和循环边界。
- 研究通用材质覆盖或自动生成皮肤/材质的最小方案；试验不同车型、不同皮肤、AI 车/多车。
- 测试干净安装、压缩 mod 包、无调试版本的体验。
- 设计软件的项目文件/预设格式，以及“生成 mod”与“原地安装”的边界。

## 8. 相关但当前未采用的路线

- **Rain Weather 模组**：纯屏幕空间的后处理（深度/法线/OBB + HLSL 粒子与水滴）。它没有视频/HTML，也不是本次视频涂装的实现路线；之后如果需要雨滴/环境效果，可参考它。详见 `analysis.md`。
- **屏幕空间透明覆盖层**：不能按车身 UV、遮挡和光照正确贴合，只适合 UI 预览；当前没有采用。
- **引擎 Lua 动态纹理上传**：没有找到直接可用的公开 Lua 上传接口；当前依赖 CEF 的 `htmlTexture`。
