; Beam Paint Motion 安装程序（Inno Setup 6.5+）
; 编译：ISCC.exe installer\BeamPaintMotion.iss
; 发布版可传入 /DMyAppVersion=0.2.1 /DMyAppVersionQuad=0.2.1.0。
; 先执行 dotnet publish 生成 ..\dist\publish（见 README「打包安装包」一节）。

#define MyAppName "Beam Paint Motion"
#ifndef MyAppVersion
  #define MyAppVersion "0.2.1"
#endif
#ifndef MyAppVersionQuad
  #define MyAppVersionQuad "0.2.1.0"
#endif
#define MyAppPublisher "Beam Paint Motion"
#define MyAppExeName "BeamPaintMotion.exe"

[Setup]
; AppId 保持固定，后续升级会沿用同一卸载项。
AppId={{ACB43281-21ED-49B2-A866-93A18CA7A65A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\BeamPaintMotion
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
; 最低权限：按当前用户安装到 %LOCALAPPDATA%\Programs，无需管理员权限。
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=BeamPaintMotion-Setup-{#MyAppVersion}
SetupIconFile=..\src\BeamAnimationPaintStudio\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=yes
UsePreviousTasks=yes
VersionInfoVersion={#MyAppVersionQuad}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} 安装程序
VersionInfoCompany={#MyAppPublisher}
VersionInfoCopyright=Copyright (C) 2026 {#MyAppPublisher}

[Languages]
Name: "chinesesimplified"; MessagesFile: "Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; 程序运行期间可能把 FFmpeg 下载到安装目录的 ffmpeg 子目录；卸载时一并清理。
Type: filesandordirs; Name: "{app}\ffmpeg"
