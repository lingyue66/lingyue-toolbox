# 灵岳工具箱 一键发布脚本
# 用法：改好代码后运行
#   powershell -ExecutionPolicy Bypass -File src\release.ps1 -Version 2.4.1
# 可选：-Notes "更新说明"（进 Release 正文）；-Push 跳过 git 推送（默认推送）
# 前置条件：
#   1) 本机装了 Inno Setup 6（ISCC.exe 路径见下）
#   2) git 已配置 GitHub 凭据（凭据管理器）
#   3) GitHub 仓库：lingyue66/lingyue-toolbox

param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$Notes = "",
    [switch]$NoPush
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Path $dist -Force | Out-Null }

# ---------- 0) 参数检查 ----------
$tag = "v$Version"
Write-Host "==== 灵岳工具箱 发布 $tag ====" -ForegroundColor Cyan

# ---------- 1) 版本号三处同步 ----------
$files = @{
    (Join-Path $src 'ToolboxForm.cs') = @{ 'vVERSION' = "v$Version" }
    (Join-Path $src 'Modules.cs')    = @{ '版本 VER  ·' = "版本 $Version  ·" }
    (Join-Path $src 'installer.iss') = @{ 'MyAppVersion "VER"' = "MyAppVersion `"$Version`""; 'VersionInfoVersion=VER.0' = "VersionInfoVersion=$Version.0" }
}
# 逐文件用正则替换旧版本号
foreach ($f in @('ToolboxForm.cs', 'Modules.cs', 'installer.iss')) {
    $p = Join-Path $src $f
    $c = [IO.File]::ReadAllText($p)
    $c = [regex]::Replace($c, 'v\d+\.\d+\.\d+', "v$Version")
    $c = [regex]::Replace($c, '版本 \d+\.\d+\.\d+', "版本 $Version")
    $c = [regex]::Replace($c, 'MyAppVersion "\d+\.\d+\.\d+"', "MyAppVersion `"$Version`"")
    $c = [regex]::Replace($c, 'VersionInfoVersion=\d+\.\d+\.\d+\.0', "VersionInfoVersion=$Version.0")
    [IO.File]::WriteAllText($p, $c, (New-Object Text.UTF8Encoding($true)))
}
Write-Host "[1/6] 版本号已同步到 $Version"

# ---------- 2) 编译 ----------
& (Join-Path $PSScriptRoot 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "编译失败" }
$exe = Join-Path $dist "灵岳工具箱.exe"
$setup = Join-Path $dist "灵岳工具箱-Setup-$Version.exe"
Write-Host "[2/6] 编译完成：$setup"

# ---------- 3) SHA256 ----------
$sums = @("$((Get-FileHash $exe -Algorithm SHA256).Hash)  灵岳工具箱.exe")
if (Test-Path $setup) { $sums += "$((Get-FileHash $setup -Algorithm SHA256).Hash)  灵岳工具箱-Setup-$Version.exe" }
$sumFile = Join-Path $dist 'SHA256SUMS.txt'
[IO.File]::WriteAllLines($sumFile, $sums)
Write-Host "[3/6] 校验值已生成"

# ---------- 4) git 提交 ----------
git -C $root add -A
$commitMsg = "release: $tag"
git -C $root commit -m $commitMsg --quiet
if (-not $NoPush) {
    git -C $root push origin main
    if ($LASTEXITCODE -ne 0) { Write-Host "推送失败（网络？），可稍后手动 git push 再重跑本脚本并加 -NoPush" -ForegroundColor Yellow }
}
Write-Host "[4/6] git 提交完成"

# ---------- 5) 建 Release 并上传资产（需要 GitHub 凭据） ----------
if (-not $NoPush) {
    python (Join-Path $PSScriptRoot 'release_upload.py') $Version $Notes
    if ($LASTEXITCODE -ne 0) { Write-Host "Release 上传未完成，稍后手动补：gh release 或重跑" -ForegroundColor Yellow }
}
Write-Host "[5/6] Release 处理完成"

# ---------- 6) 清理旧版安装包 ----------
Get-ChildItem $dist -Filter '*Setup-*.exe' |
    Where-Object { $_.Name -notmatch $Version } |
    ForEach-Object { try { Remove-Item $_.FullName -Force } catch {} }
Write-Host "[6/6] 完成！$tag 已发布"

Write-Host ""
Write-Host "资产名规则：GitHub 对中文附件名不可靠，上传时已自动改英文名（LingYue-Toolbox-*）。"