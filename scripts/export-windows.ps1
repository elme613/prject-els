<#
.SYNOPSIS
  Project ELS を Windows 向けにエクスポートし、配布用 ZIP を作る。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\export-windows.ps1
.EXAMPLE
  .\scripts\export-windows.ps1 -GodotPath "C:\Godot\Godot_v4.8-stable_mono_win64_console.exe" -DebugBuild
#>
[CmdletBinding()]
param(
    # 省略時は GODOT_EXE、PATH、一般的なインストール先の順に探す
    [string]$GodotPath,
    # 省略時は <repo>/dist
    [string]$OutputDir,
    [string]$ZipName = 'ProjectEls-win64.zip',
    [switch]$DebugBuild
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectDir = Join-Path $repoRoot 'src\Els.Godot'
$presetName = 'Windows Desktop'

function Exit-WithError([string[]]$Lines) {
    Write-Host ''
    Write-Host "[エラー] $($Lines[0])" -ForegroundColor Red
    $Lines | Select-Object -Skip 1 | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
    exit 1
}

# 通常版は出力が見えないため、隣に console 版があればそちらを使う
function Get-ConsoleVariant([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    $console = Join-Path $item.DirectoryName ($item.BaseName + '_console.exe')
    if ($item.BaseName -notlike '*_console' -and (Test-Path -LiteralPath $console)) { return $console }
    return $item.FullName
}

function Find-Godot {
    # 明示された指定が間違っているときは、別の Godot で代用せずに止める
    if ($GodotPath) {
        if (Test-Path -LiteralPath $GodotPath -PathType Leaf) { return Get-ConsoleVariant $GodotPath }
        Exit-WithError "-GodotPath のファイルがありません: $GodotPath"
    }
    if ($env:GODOT_EXE) {
        if (Test-Path -LiteralPath $env:GODOT_EXE -PathType Leaf) { return Get-ConsoleVariant $env:GODOT_EXE }
        Exit-WithError "環境変数 GODOT_EXE のファイルがありません: $env:GODOT_EXE"
    }

    foreach ($name in 'godot_console', 'godot') {
        $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($command) { return Get-ConsoleVariant $command.Source }
    }

    # C# プロジェクトなので .NET (mono) 版だけを対象にする
    $patterns = @(
        "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_*\*"
        "$env:LOCALAPPDATA\Programs\Godot*"
        "$env:LOCALAPPDATA\Programs\Godot*\*"
        "$env:ProgramFiles\Godot*"
        "$env:ProgramFiles\Godot*\*"
        "$env:USERPROFILE\scoop\apps\godot-mono\current"
        'C:\Godot*'
        'C:\Godot*\*'
    ) | ForEach-Object { Join-Path $_ 'Godot*mono*.exe' }
    $found = @(Get-ChildItem -Path $patterns -File -ErrorAction SilentlyContinue)
    # 4.8 を優先し、なければ新しい版を選ぶ
    $best = $found | Sort-Object `
        @{ Expression = { $_.Name -like '*v4.8*' }; Descending = $true },
        @{ Expression = { if ($_.Name -match 'v(\d+(\.\d+)+)') { [version]$Matches[1] } else { [version]'0.0' } }; Descending = $true } |
        Select-Object -First 1
    if ($best) { return Get-ConsoleVariant $best.FullName }
    return $null
}

# --- 1. Godot の検出 ---
$godot = Find-Godot
if (-not $godot) {
    Exit-WithError 'Godot が見つかりません。次のどれかで指定してください。',
        '・-GodotPath "C:\path\to\Godot_v4.8-stable_mono_win64_console.exe"',
        '・環境変数 GODOT_EXE に実行ファイルのパスを設定',
        '・インストール: winget install GodotEngine.GodotEngine.Mono'
}
$version = "$(& $godot --version | Select-Object -Last 1)".Trim()
Write-Host "Godot: $godot ($version)"
if ($version -notmatch '^(\d+\.\d+(\.\d+)?\.[a-z]+\d*)\.mono\b') {
    Exit-WithError "Godot の .NET 版ではありません: $version", 'C# プロジェクトのため .NET (mono) 版の Godot 4.8 が必要です。'
}
$templateVersion = "$($Matches[1]).mono"
if ($version -notlike '4.8.*') { Write-Warning "Godot 4.8 以外の版を使っています: $version" }

# --- エクスポートテンプレートの確認 ---
$flavor = if ($DebugBuild) { 'debug' } else { 'release' }
$templateRoots = @(
    "$env:APPDATA\Godot\export_templates"
    (Join-Path (Split-Path -Parent $godot) 'editor_data\export_templates')
)
$templateFile = "$templateVersion\windows_${flavor}_x86_64.exe"
if (-not ($templateRoots | Where-Object { Test-Path -LiteralPath (Join-Path $_ $templateFile) })) {
    Exit-WithError "エクスポートテンプレート ($templateVersion) が入っていません。",
        'Godot エディターの「エディター > エクスポートテンプレートの管理」からダウンロードしてください。',
        "必要なファイル: $(Join-Path $templateRoots[0] $templateFile)"
}

# --- 2. 出力先の準備 ---
if (-not $OutputDir) { $OutputDir = Join-Path $repoRoot 'dist' }
$OutputDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
$stageDir = Join-Path $OutputDir 'ProjectEls'
$exePath = Join-Path $stageDir 'ProjectEls.exe'
$zipPath = Join-Path $OutputDir $ZipName
if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

# --- 3. エクスポート ---
Write-Host "エクスポート中 ($flavor)..."
# パイプを通すと、console 版でない Godot でも終了まで待つ
& $godot --headless --path $projectDir "--export-$flavor" $presetName $exePath | Out-Host
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0 -or -not (Test-Path -LiteralPath $exePath)) {
    Exit-WithError "エクスポートに失敗しました (終了コード $exitCode)。",
        '上の Godot の出力を確認してください。C# のエラーは dotnet build ProjectEls.sln でも確認できます。'
}
# C# の出力が欠けていても Godot は成功扱いにすることがある
if (-not (Get-ChildItem -LiteralPath $stageDir -Recurse -File -Filter 'Els.Godot.dll')) {
    Exit-WithError 'C# のビルド結果 (Els.Godot.dll) が出力に含まれていません。',
        'src/Els.Godot/Els.Godot.sln があるか確認してください。'
}

# --- 4. ZIP 圧縮 ---
Write-Host 'ZIP を作成中...'
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

# --- 5. 結果 ---
$zip = Get-Item -LiteralPath $zipPath
Write-Host ''
Write-Host '完了しました。' -ForegroundColor Green
Write-Host "  ZIP   : $($zip.FullName)"
Write-Host ('  サイズ: {0:N1} MB ({1:N0} バイト)' -f ($zip.Length / 1MB), $zip.Length)
exit 0
