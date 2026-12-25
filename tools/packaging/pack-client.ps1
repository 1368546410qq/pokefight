param(
    [string]$Godot = "",
    [string]$Preset = "Windows Desktop",
    [string]$OutputDir = "dist\PokeFight_Client",
    [switch]$AssembleOnly,
    [switch]$IncludeAssets,
    [switch]$Zip
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$TargetDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $RepoRoot $OutputDir }
$ExePath = Join-Path $TargetDir "PokeFight.exe"

Write-Host "=== PokeFight Client Packager ===" -ForegroundColor Cyan
Write-Host "RepoRoot  : $RepoRoot"
Write-Host "TargetDir : $TargetDir"

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

if (-not $AssembleOnly) {
    if ([string]::IsNullOrWhiteSpace($Godot)) {
        $cmd = Get-Command godot -ErrorAction SilentlyContinue
        if ($cmd) { $Godot = $cmd.Source }
    }
    if ([string]::IsNullOrWhiteSpace($Godot) -or -not (Test-Path $Godot)) {
        Write-Host ""
        Write-Host "[Notice] No Godot executable supplied or found on PATH." -ForegroundColor Yellow
        Write-Host "Option 1 (Auto export): pass -Godot `"C:\path\to\Godot_v4.8-stable_mono_win64.exe`""
        Write-Host "Option 2 (GUI export) : export PokeFight.exe into `"$TargetDir`" from Godot Editor,"
        Write-Host "                        then re-run with -AssembleOnly (-IncludeAssets -Zip)."
        exit 1
    }

    $presetFile = Join-Path $RepoRoot "src\PokeFight.Client\export_presets.cfg"
    if (-not (Test-Path $presetFile)) {
        Write-Host "[Error] Missing src\PokeFight.Client\export_presets.cfg." -ForegroundColor Red
        Write-Host "Please open src\PokeFight.Client\project.godot in Godot 4.8 (.NET) once,"
        Write-Host "install Export Templates, and add a `"$Preset`" preset under Project -> Export."
        exit 1
    }

    Write-Host "[1/4] Building PokeFight.sln (Release)..." -ForegroundColor Green
    & dotnet build (Join-Path $RepoRoot "PokeFight.sln") -c Release
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }

    Write-Host "[2/4] Exporting Godot client via preset `"$Preset`"..." -ForegroundColor Green
    & $Godot --path (Join-Path $RepoRoot "src\PokeFight.Client") --export-release $Preset $ExePath
    if ($LASTEXITCODE -ne 0) { throw "Godot export failed." }
} else {
    Write-Host "[1/4] AssembleOnly mode: skipping Godot export." -ForegroundColor Yellow
}

if (-not (Test-Path $ExePath)) {
    Write-Host "[Error] PokeFight.exe not found at: $ExePath" -ForegroundColor Red
    Write-Host "Please export PokeFight.exe from Godot Editor into `"$TargetDir`" first."
    exit 1
}

Write-Host "[3/4] Copying data/ ..." -ForegroundColor Green
$DestData = Join-Path $TargetDir "data"
if (Test-Path $DestData) { Remove-Item -Recurse -Force $DestData }
Copy-Item -Recurse -Force (Join-Path $RepoRoot "data") $DestData

Write-Host "[3.2/4] Publishing PokeFight.Server into server/ ..." -ForegroundColor Green
$DestServer = Join-Path $TargetDir "server"
if (Test-Path $DestServer) { Remove-Item -Recurse -Force $DestServer }
& dotnet publish (Join-Path $RepoRoot "src\PokeFight.Server\PokeFight.Server.csproj") -c Release --no-self-contained -o $DestServer
if ($LASTEXITCODE -ne 0) { throw "PokeFight.Server publish failed." }

if ($IncludeAssets) {
    $SrcAssets = Join-Path $RepoRoot "external_assets"
    $Manifest = Join-Path $SrcAssets "asset_manifest.json"
    if (-not (Test-Path $Manifest)) {
        Write-Host "[Warn] external_assets/asset_manifest.json not found; skipping real assets." -ForegroundColor Yellow
    } else {
        Write-Host "[3.5/4] Copying external_assets/ (sprites, audio, asset_manifest.json)..." -ForegroundColor Green
        $DestAssets = Join-Path $TargetDir "external_assets"
        if (Test-Path $DestAssets) { Remove-Item -Recurse -Force $DestAssets }
        New-Item -ItemType Directory -Force -Path $DestAssets | Out-Null
        Copy-Item -Force $Manifest (Join-Path $DestAssets "asset_manifest.json")
        foreach ($sub in @("sprites", "audio")) {
            $srcSub = Join-Path $SrcAssets $sub
            if (Test-Path $srcSub) {
                Copy-Item -Recurse -Force $srcSub (Join-Path $DestAssets $sub)
            }
        }
    }
}

# Create convenient launcher batch files for friends
$LobbyBat = @"
@echo off
cd /d "%~dp0"
start "" "%~dp0PokeFight.exe" -- --lobby
"@
[System.IO.File]::WriteAllText((Join-Path $TargetDir "启动联机大厅.bat"), $LobbyBat, [System.Text.Encoding]::Default)

$ServerBat = @"
@echo off
cd /d "%~dp0server"
echo PokeFight Server starting (Local TCP 3000 / UDP 3200 | Public TCP 55865 / UDP 11193) ...
"%~dp0server\PokeFight.Server.exe" --urls http://0.0.0.0:3000 --UdpAddress 0.0.0.0 --UdpPort 3200 --PublicUdpPort 11193
pause
"@
[System.IO.File]::WriteAllText((Join-Path $TargetDir "启动本机服务器.bat"), $ServerBat, [System.Text.Encoding]::Default)

$GuideTxt = @"
=== PokeFight 玩家启动说明 ===

1. 单机试玩：直接双击 PokeFight.exe（单机选队按 B 可直接编辑队伍！）
2. 联机开服（一键）：
   - 方法 A：在大厅顶部直接点「启动本机服」即可本机开服（本地 TCP 3000 / UDP 3200，公网映射 TCP 55865 / UDP 11193）
   - 方法 B：双击「启动本机服务器.bat」
   - 若 UDP 被路由器/FRP 拦截，客户端会自动无缝回退到 WebSocket 通道！
3. 联机大厅：双击「启动联机大厅.bat」（或单机选队页按 L）
   - 自己填：ws://127.0.0.1:3000/ws
   - 朋友填：ws://<SakuraFrp节点域名>:55865/ws
4. 常用按键：
   - 移动/冲刺/跳跃/闪避：WASD / Shift / 空格 / 右键(或Alt)
   - 4 个技能：Q / E / R / F（或 1 / 2 / 3 / 4）
   - 辅助瞄准切换（智能/锁定/手动）：T 或鼠标中键；双打切锁目标：~
   - 单机编辑队伍 / 技能沙盒 / 联机大厅：B / F6 / L
   - 换人 / 训练家道具：F1~F5 / Z、X、C
   - Mega / 太晶 / Z 招式 / 极巨化：G / H / J / K
   - 双打切控 / 指挥搭档放招 / 切姿态：Tab / Shift+1~4 / B
   - 静音 / 减弱震动闪光 / 暂停：M / F7 / Esc

注：请勿移动或删除同目录下的 data、server 与 external_assets 文件夹。
若双击提示缺少 .NET 运行时，请安装微软官方 .NET 10 Desktop Runtime (x64)。
"@
[System.IO.File]::WriteAllText((Join-Path $TargetDir "玩家说明.txt"), $GuideTxt, [System.Text.UTF8Encoding]::new($true))

if ($Zip) {
    $ZipPath = "$TargetDir.zip"
    Write-Host "[4/4] Creating zip archive: $ZipPath ..." -ForegroundColor Green
    if (Test-Path $ZipPath) { Remove-Item -Force $ZipPath }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($TargetDir, $ZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $true)
    $sizeMB = [Math]::Round((Get-Item $ZipPath).Length / 1MB, 1)
    Write-Host "Done! Archive ready: $ZipPath ($sizeMB MB)" -ForegroundColor Cyan
} else {
    Write-Host "[4/4] Done! Packaged folder ready: $TargetDir" -ForegroundColor Cyan
}
