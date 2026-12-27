<p align="center">
  <img src="docs/images/icon.png" width="128" alt="Beam PaintMotion icon">
</p>

<h1 align="center">Beam PaintMotion</h1>

<p align="center">
  <strong>Create animated liveries for BeamNG.drive</strong><br>
  Overlay images, GIFs and videos on a vehicle's UV canvas, preview in real time, and package everything into a game mod with one click
</p>

<p align="center">
  <a href="https://github.com/Agua993666/BeamPaintMotion/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/Agua993666/BeamPaintMotion"></a>
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%201809%2B%20x64-0078D6">
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
</p>

<p align="center">
  <a href="README.md">简体中文</a> | English
</p>

## Introduction

**Beam PaintMotion** is a Windows desktop tool for creating **animated liveries** for [BeamNG.drive](https://www.beamng.com/). Place image, GIF or video layers on a vehicle's UV canvas, adjust their position, size, timing and animation effects, then export a ready-to-install BeamNG mod with one click.

The interface is built with **WinUI 3 + Fluent Design** and supports Chinese / English, light / dark / system-following themes, and a Mica background.

## ✨ Key Features

- **Animated layers**: images, GIFs and WebM / MP4 videos, with multiple layers stacked together
- **Layer editing**: position, size, rotation, crop, mirror, opacity, speed and visibility
- **Timeline**: start time, display duration, per-frame control, loop or hold on the last frame
- **Symmetry options**: horizontal / vertical symmetry for layers (mapping / one-time clone)
- **Live preview**: the canvas shows the animation instantly, with undo / redo
- **Vehicle support**: reads official BeamNG.drive vehicles and variants, and also supports custom mod vehicles or a blank black canvas
- **Export & packaging**: generates VP9 WebM videos, HTML dynamic textures, Lua extensions, materials and JBeam, and packages them into a mod zip
- **Automatic FFmpeg handling**: uses a local FFmpeg installation first, and downloads it from GitHub when missing
- **Installer**: a Windows installer with per-user installation, no administrator rights required

## 📷 Screenshots

![Design interface](docs/images/design.png)

*Design interface: UV canvas, layer properties and timeline*

| Home | New Project |
| :---: | :---: |
| ![Home](docs/images/home.png) | ![New Project](docs/images/setup.png) |
| New projects and recent projects | Project info, mod info and vehicle UV selection |

| Export & Package | Personalization |
| :---: | :---: |
| ![Export & Package](docs/images/export.png) | ![Personalization](docs/images/personalization.png) |
| Output settings, export log and one-click packaging | Theme and window behavior |

| About |
| :---: |
| ![About](docs/images/about.png) |
| Version info and open-source components |

## 🧭 Workflow

1. **New Project** — choose "Official vehicle (read from game directory)" or "Custom mod vehicle", fill in the project name, author, version and other information (those with `*` are required), and select a vehicle and UV.
2. **Design** — click "Import media…" to add an image, GIF or video. In the layer panel, adjust position, size, crop, speed, opacity, rotation, mirror, animation playback mode and symmetry options. Use the timeline to control when and for how long each layer appears.
3. **Export & Package** — go to "Export", set the livery name, frame rate, bitrate, resolution and output directory, then click "Start Export". The program renders the video, generates the mod files and packages them into `<project name>.zip`.
4. **Install in game** — copy the exported folder (or zip) into the `mods` folder of your BeamNG user directory (for example `mods\unpacked\`), then select the corresponding livery in the vehicle's paint options.

> [!NOTE]
> The exported livery name, mod ID and similar information are written into the generated `mod_info.json`. You can also fill in all project information at once when creating a new project.

## 🧩 How It Works in BeamNG.drive

Mods exported by Beam PaintMotion use BeamNG.drive's **`htmlTexture`** mechanism to use a web page as a dynamic vehicle texture:

```
Layers (images / GIFs / videos)
        │  FFmpeg composites each frame onto the UV canvas
        ▼
<mod ID>.webm (VP9, silent, looped)
        │  <livery name>.html (<video> → <canvas>)
        ▼
htmlTexture dynamic texture @<livery name>_livery
        ▲  <livery name>.lua (vehicle extension, auto-registered)
        │
<livery name>.materials.json (Stage 1 baseColorMap)
        │
<vehicle ID>_skin_<livery name>.jbeam (paint_design skin part)
```

### 1. Video Rendering

When exporting, FFmpeg uses the selected UV image as the background and composites the visible layers frame by frame into a silent VP9 WebM video at the chosen output resolution and frame rate. Each layer's position, scale, rotation, crop, opacity, time range, speed and mirroring are included in the filter graph; symmetric layers are drawn according to the mapping or one-time clone rule.

### 2. HTML Dynamic Texture

The program generates a `<livery name>.html` for each livery. The `<video>` on the page plays the WebM video silently and in a loop, drawing each frame onto a `<canvas>`:

- Uses `requestVideoFrameCallback` first to draw in sync with the video frames;
- Falls back to a `requestAnimationFrame` loop when unsupported;
- Shows a message when the video fails to load or debug mode is enabled.

BeamNG.drive's `htmlTexture` uses this page as the texture source, so the vehicle paint displays the video content in real time.

### 3. Lua Auto-Registration

The generated `lua/vehicle/extensions/auto/<livery name>.lua` checks the currently configured `paint_design` part when vehicle extensions are loaded. When the player selects the corresponding livery, the script calls:

```lua
htmlTexture.create("@<livery name>_livery", "local://local/vehicles/<vehicle ID>/<livery name>.html", width, height, frame rate, "automatic")
```

This registers the HTML page as a dynamic texture named `@<livery name>_livery`. It is not registered when that livery is not selected.

### 4. Material Cloning

The program generates `<livery name>.materials.json`:

- **Official vehicles**: reads the material JSON from the game's `content\vehicles\<vehicle ID>.zip` and finds the body material prefixes using the built-in `data/vehicle_materials.json` rules.
- **Custom mod vehicles**: scans the `.materials.json` files in the vehicle package and automatically detects material prefixes that match the livery naming convention (up to 6).

The program clones the matched materials, creates new material keys `<prefix>.<livery name>`, and for dynamic materials points Stage 1's `baseColorMap` to `@<livery name>_livery` (while enabling `diffuseMapUseUV`, cleaning up the original dynamic placeholder properties, and ensuring `activeLayers` is at least 2). The rest of the material structure follows the original game material, so lighting, reflections and other behavior match official liveries.

### 5. Skin Part

`<vehicle ID>_skin_<livery name>.jbeam` defines a skin part with `slotType` set to `paint_design` and `globalSkin` set to the livery name. Once it is selected in the vehicle's paint configuration, the Lua extension registers the dynamic texture, and the material references that texture as the source of the body color.

### 6. Mod File Structure

```
<project name>/
├─ mod_info.json                    name, author, version, description, tags, download info
├─ README.txt                       mod description
├─ vehicles/
│  └─ <vehicle ID>/
│     ├─ <mod ID>.webm              animated livery video
│     ├─ <livery name>.html         video → canvas page
│     ├─ <livery name>.jbeam        paint_design skin part
│     └─ <livery name>.materials.json  cloned materials
└─ lua/
   └─ vehicle/
      └─ extensions/
         └─ auto/
            └─ <livery name>.lua    htmlTexture auto-registration extension
```

Export also generates a `<project name>.zip` with the same name for easy sharing or installation.

### Notes and Limitations

- Generated mods contain only the files needed for the animated livery; they do not copy the game's original vehicle models or UVs.
- Official vehicle UVs are not distributed with this software; the software only reads the game's `content\vehicles` data on the local machine.
- Custom mod vehicles rely on the skin part naming and material prefix conventions. If the livery does not appear in game, check the vehicle mod's material files and the game log.
- Different vehicle models have different numbers of body materials. Official vehicles use the built-in mapping, while unlisted vehicles rely on automatic detection.

## 🎨 Interface Design

The interface is built with **WinUI 3 + Fluent Design** and offers a Chinese / English switch, light / dark / system-following themes, and page transition animations. The window uses the **Mica material**: on Windows 11 it shows the blurred colors of the desktop wallpaper, and falls back to a solid background when unsupported.

## 🚀 Installation

### Installer

Download the latest `BeamPaintMotion-Setup-0.1.0.exe` from [Releases](https://github.com/Agua993666/BeamPaintMotion/releases) and run it.

| Item | Description |
| --- | --- |
| System requirements | Windows 10 1809 (17763) or later, x64 |
| Install location | `%LOCALAPPDATA%\Programs\BeamPaintMotion`, per-user installation, no administrator rights required |
| First launch | Automatically finds an installed BeamNG.drive (Steam AppID 284160); you can also choose the game directory manually if not found |
| Game requirements | BeamNG.drive 0.41 (Steam version); custom mod vehicle projects do not require the game directory |
| FFmpeg | Uses a local `ffmpeg.exe` first; if not found, automatically downloads it from GitHub into the `ffmpeg` folder in the program directory |

> [!TIP]
> FFmpeg only checks fixed candidate locations and `PATH`; it does not recursively scan the whole disk.

### Run from Source

Requires [.NET 10 SDK](https://dotnet.microsoft.com/) (verified with 10.0.405):

```powershell
dotnet build src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64
.\src\BeamAnimationPaintStudio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\BeamPaintMotion.exe
```

### Data Locations

| Content | Location |
| --- | --- |
| Project directory | `Documents\BeamPaintMotion\<project name>\`, containing `project.baps` and cover `cover.png` |
| Export directory | `Documents\BeamPaintMotion\exports\` (changeable on the Export page) |
| Config file | `%LOCALAPPDATA%\BeamPaintMotion\config.json` |
| Downloaded FFmpeg | Program directory `ffmpeg\`; uses `%LOCALAPPDATA%\BeamPaintMotion\ffmpeg\` if not writable |

## ⌨️ Common Shortcuts

| Action | Shortcut |
| --- | --- |
| New / Open project | `Ctrl+N` / `Ctrl+O` |
| Save project | `Ctrl+S` |
| Undo / Redo | `Ctrl+Z` / `Ctrl+Y` or `Ctrl+Shift+Z` |
| Duplicate / Delete layer | `Ctrl+D` / `Delete` |
| Move layer up / down | `Ctrl+↑` / `Ctrl+↓` |
| Play / Pause | `Space` |
| Previous frame / Next frame | `Ctrl+←` / `Ctrl+→` |
| Jump to timeline start / end | `Home` / `End` |
| Fit to window / Zoom 100% | `Ctrl+0` / `Ctrl+1` |
| Zoom in / out on canvas | `Ctrl+Plus` / `Ctrl+Minus`, or `Ctrl+mouse wheel` |
| Nudge selected layer | Click the canvas, then use the arrow keys; hold `Shift` for finer movement |
| Scale layer proportionally | Hold `Shift` while dragging the bottom-right handle |
| Export & package | `Ctrl+E` |
| Shortcut help | `F1` |

## 🛠️ Building & Packaging

### Requirements

- Windows 10 1809 (17763) or later, x64
- .NET SDK 10.0.405 or newer
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) is required to build the installer (verified with 6.7.3)

### Publish the App

```powershell
dotnet publish src\BeamAnimationPaintStudio\BeamAnimationPaintStudio.csproj -c Release -p:Platform=x64 -o dist\publish
```

The app is published self-contained (no need to install the .NET or Windows App SDK runtime). It references only the Windows App SDK components actually used and trims unused language resources. The publish directory contains about 294 files and is 164 MB.

### Build the Installer

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\BeamPaintMotion.iss
```

This outputs `dist\BeamPaintMotion-Setup-0.1.0.exe` (about 43 MB). Close any running Beam PaintMotion instance before rebuilding.

## 📁 Repository Structure

```
src/BeamAnimationPaintStudio/     application source (WinUI 3 / C#)
  ├─ data/                        templates, vehicle and material data
  ├─ Assets/                      application icons
  └─ *.cs                         UI, services and export logic
official-uv/                      official vehicle UV extraction scripts and catalog (no UV images)
docs/                             README screenshots, requirements and handoff documents
installer/                        Inno Setup installer script and language files
LICENSE                           GPL-3.0-only
```

> The application display name and executable name are **BeamPaintMotion**; the repository directory and source subdirectory still use the earlier name `BeamAnimationPaintStudio`.

For more requirements and implementation notes, see [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) and [docs/HANDOFF.md](docs/HANDOFF.md).

## 🙏 Acknowledgements

- [WinUI 3 / Windows App SDK](https://learn.microsoft.com/windows/apps/winui/winui3/)
- [.NET 10](https://dotnet.microsoft.com/)
- [FFmpeg](https://ffmpeg.org/) (`libvpx-vp9` encoding)
- [Inno Setup](https://jrsoftware.org/isinfo.php)

## 📄 License

This project is released under the [GPL-3.0-only](LICENSE) license. Copyright (c) 2026 Agua123.

BeamNG.drive and its official vehicle assets and UV textures are the property of BeamNG GmbH and are not distributed with this project.
