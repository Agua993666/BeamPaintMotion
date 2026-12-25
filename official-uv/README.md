# 官方车辆 UV 底图暂存

来源：BeamNG.drive 0.41.0.0 安装目录 `I:\SteamLibrary\steamapps\common\BeamNG.drive\content\vehicles\*.zip`（版本 build 332972）。

提取规则：只取可驾驶官方车型（info 中 `Type` 为 Car / Truck / Heavy Machinery；**不含 Trailer，也不含共享资源 common.zip**）；`vehicles/` 下文件名为 png/jpg 且名字包含 `uv`（排除 `suv` 如 `limo_suv.jpg`）。

目录结构：`<zip名>/<压缩包内相对路径>`，与官方车文件一一对应。详细来源条目、尺寸、宽高比见 `manifest.json`。

## 汇总

- 共提取 **52 张** UV 底图，来自 **42 个 zip**。
- 按车辆类型：
  - Car：28 个 zip
  - Truck：12 个 zip
  - Heavy Machinery：2 个 zip
- 尺寸分布：
  - 4096×2048：34 张
  - 2048×2048：8 张
  - 4096×4096：7 张
  - 2048×1024：2 张
  - 8192×4096：1 张
- 宽高比：**2:1 共 37 张**，**1:1 共 15 张**。
- 所有 Car / Truck / Heavy Machinery 的官方车辆都找到了至少一张 UV 底图（无缺失车）。

## 两级选择数据（给软件用）

`vehicle_catalog.json`：第一级 = 42 个可驾驶官方车型（`vehicles[]`）；第二级 = `variants[]`，仅当 `multi_uv` 为 true 时显示。每个变体含 `label`、zip 内 UV 路径 `uv`、`default`、`kind`（body / attachment）。9 辆多 UV 车的默认变体已按游戏默认配置的车身确认：etk800=Wagon、us_semi=Conventional、vivace=FCV、van=H-Series、midtruck=Stambecco、miramar=Miramar、autobello=Piccolina、fullsize=Grand Marshal、md_series=MD-Series。**货箱（Cargo Box）也支持涂装**，保留为 H-Series 的可选变体。`_build_catalog.py` 可重新生成该数据（只读 manifest 与官方 zip）。

## 软件中的使用流程

1. 首次启动自动寻找 BeamNG 游戏目录并做一次 **Steam 来源校验**：通过则把目录路径与校验结果保存到本地配置（不扫描车辆、不读 UV）；不通过或找不到则提示，并提供手动选择目录/重试入口（重新选择会重新校验），仍未定位则官方车辆不可用。之后每次启动只校验已保存路径是否有效。
2. 用户创建工程时，软件根据保存的 Steam 校验结果决定是否提供官方车辆；通过才按保存的路径扫描 `content/vehicles/*.zip`，从各车 info 动态检测可驾驶车型与变体（不依赖固定清单，官方新增载具也会自动发现；此阶段只检测/列出，不读取图片）；不通过只能使用自定义 mod 车。
3. 用户完成工程信息并选定车型/变体后，软件才从对应 zip 读取所选 UV，并**复制到项目文件夹**（如 `<project>/uv/...`）作为画布；工程记录游戏版本与 UV 来源，之后打开工程使用项目内副本。

## 注意

- 这些是 UV 参考线框图，不是实际的车漆贴图；真正的逐顶点 UV 在网格文件里。
- 提取脚本本身只按文件名收集 UV，不做“主 UV”判定；主/变体关系记录在 `vehicle_catalog.json` 里（默认变体按游戏默认配置确认）。文件夹里的 52 张 = 42 辆车的基准图 + 10 张变体/部件图。
- 有多个 UV 图的可驾驶车辆（9 个 zip，共 19 张）：
  - autobello：`autobello_skin_UVs.png`、`autobuggy/autobuggy_skin_uvs.png`
  - etk800：`etk800_skin_UVs.png`、`etk800_skin_UVs_sedan.png`
  - fullsize：`fullsize_skin_UVs.png`、`limo/fullsize_limo_skin_UVs.png`
  - md_series：`md_series_skin_UVs.png`、`schoolbus/schoolbus_skin_UV.png`、`armored/md_series_armored_UV_layout.png`
  - midtruck：`midtruck_main_skin_uv.png`、`midtruck_shelter_skin_uvs.png`
  - miramar：`miramar_skin_UVs.png`、`miramar_skin_ute_UVs.png`
  - us_semi：`cabover_skin_UV.png`、`conventional_skin_UV.png`（两套车头，没有单一“主图”）
  - van：`van_skin_UVs.png`、`van_cargobox_skin_UVs.png`
  - vivace：`skin_uvs.png`、`ardente/ardente_skin_uv_wire.png`
- 这些多出的图大多对应不同车身/配置（ute、sedan、limo、schoolbus、armored、shelter、ardente、autobuggy、conventional/cabover）或附加部件（cargobox），不能简单当成同一辆车的替代底图。
- `_extract_official_uv.py` 可重复运行以刷新暂存内容（只读官方 zip，不改游戏文件）。重跑前如改了筛选范围，需先手动删除不再需要的旧目录。
