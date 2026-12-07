$ErrorActionPreference = 'Stop'

# 一键编译：改完 src\*.cs 后执行本脚本即可重出 exe 与安装包
# 依赖：系统自带 csc.exe（.NET Framework 4.x）；安装包需要 Inno Setup 6 的 ISCC.exe
# 若 ISCC 不在默认位置，改下面 $iscc 路径或删掉该段只出 exe
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Path $dist -Force | Out-Null }

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "找不到 csc.exe：$csc" }

$files = Get-ChildItem -Path $src -Filter *.cs | Select-Object -ExpandProperty FullName
$exe = Join-Path $dist '灵岳工具箱.exe'

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/codepage:65001'
    "/win32manifest:$src\app.manifest"
    "/out:$exe"
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
    '/r:System.Management.dll'
    '/r:System.Web.Extensions.dll'
    '/r:Microsoft.VisualBasic.dll'
) + $files

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败，exit=$LASTEXITCODE" }
Write-Host ("编译成功：" + $exe + "  (" + [math]::Round((Get-Item $exe).Length / 1KB, 1) + " KB)")

$iscc = 'D:\teleagent\其他\.temp\InnoSetup6\ISCC.exe'
$iss = Join-Path $src 'installer.iss'
if ((Test-Path $iscc) -and (Test-Path $iss)) {
    & $iscc $iss
    if ($LASTEXITCODE -eq 0) { Write-Host '安装包编译成功' } else { Write-Host "安装包编译失败 exit=$LASTEXITCODE" }
}
else {
    Write-Host '未找到 ISCC.exe 或 installer.iss，跳过安装包'
}