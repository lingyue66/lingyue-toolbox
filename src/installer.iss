; 灵岳工具箱 安装脚本（Inno Setup 6.7）
; 编译：ISCC.exe installer.iss
; 修改版本号：改 MyAppVersion，然后重跑 build.ps1

#define MyAppName "灵岳工具箱"
#define MyAppVersion "2.4.1"
#define MyAppPublisher "灵岳"
#define MyAppExeName "灵岳工具箱.exe"

[Setup]
AppId={{B5D1F3A2-9C64-4E7B-8A05-6E2F4D91C3B7}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion=2.4.1.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 安装程序
VersionInfoProductName={#MyAppName}
DefaultDirName={autopf}\灵岳工具箱
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
OutputDir=..\dist
OutputBaseFilename=灵岳工具箱-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
AllowNoIcons=yes

[Languages]
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
; 桌面快捷方式默认勾选
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："
; 开机自启可选，默认不勾
Name: "autostart"; Description: "开机自动运行（计划任务，不弹 UAC）"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "..\dist\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\使用说明.html"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "本地工具箱"
Name: "{group}\使用说明"; Filename: "{app}\使用说明.html"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; 开机自启：创建最高权限计划任务，避免每次登录弹 UAC
Filename: "{sys}\schtasks.exe"; Parameters: "/create /tn ""LingYueToolbox"" /tr ""{app}\{#MyAppExeName}"" /sc onlogon /rl highest /f"; Flags: runhidden; Tasks: autostart; StatusMsg: "正在创建开机启动任务…"
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn ""LingYueToolbox"" /f"; Flags: runhidden; RunOnceId: "DelTask"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"