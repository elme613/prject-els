<#
.SYNOPSIS
  バージョン更新・Windows エクスポート・GitHub Releases への公開をまとめて行う。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\release.ps1
  AppVersion.cs の現在のバージョンからパッチを 1 つ上げて公開する（0.1.0 -> 0.1.1）。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Version 0.2.0
.EXAMPLE
  .\scripts\release.ps1 -Version v0.2.0 -Notes "オンライン対戦の不具合を修正" -DryRun
#>
[CmdletBinding()]
param(
    # X.Y.Z 形式。先頭の v は付けても付けなくてもよい。
    # 省略時は AppVersion.cs の Current のパッチを +1 する
    [string]$Version,
    # 省略時は "Release v<Version>"
    [string]$Notes,
    # export-windows.ps1 へそのまま渡す
    [string]$GodotPath,
    # ZIP の生成まで行い、公開はしない。AppVersion.cs は最後に元へ戻す
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$versionFile = Join-Path $repoRoot 'src\Els.Godot\Scripts\Update\AppVersion.cs'
$exportScript = Join-Path $PSScriptRoot 'export-windows.ps1'
$zipPath = Join-Path $repoRoot 'dist\ProjectEls-win64.zip'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$versionPattern = [regex]'(public const string Current = ")([^"]*)(";)'

function Exit-WithError([string[]]$Lines) {
    Write-Host ''
    Write-Host "[エラー] $($Lines[0])" -ForegroundColor Red
    $Lines | Select-Object -Skip 1 | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
    exit 1
}

# DryRun では公開しないので、gh 側の問題は警告に留める
function Stop-OrWarn([string[]]$Lines) {
    if (-not $DryRun) { Exit-WithError $Lines }
    Write-Warning ($Lines -join ' ')
}

function Invoke-Gh([string[]]$Arguments) {
    # Windows PowerShell 5.1 は Stop のままだと、gh の stderr 出力だけで例外になる
    $ErrorActionPreference = 'Continue'
    $output = & gh @Arguments 2>&1 | ForEach-Object { "$_" }
    [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n").Trim() }
}

# --- バージョンの自動決定 ---
# 空文字の明示指定は省略とみなさず、下の検証でエラーにする
if (-not $PSBoundParameters.ContainsKey('Version')) {
    if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf)) { Exit-WithError "ファイルが見つかりません: $versionFile" }
    $currentMatch = $versionPattern.Match([System.IO.File]::ReadAllText($versionFile))
    if (-not $currentMatch.Success) { Exit-WithError "バージョンの定義が見つかりません: $versionFile" }
    $currentVersion = $currentMatch.Groups[2].Value
    if ($currentVersion -notmatch '\A([0-9]+)\.([0-9]+)\.([0-9]+)\z') {
        Exit-WithError "現在のバージョンが X.Y.Z 形式ではないため、自動決定できません: $currentVersion", '-Version で指定してください。例: -Version 0.2.0'
    }
    $Version = '{0}.{1}.{2}' -f $Matches[1], $Matches[2], ([int]$Matches[3] + 1)
    Write-Host "バージョンを自動決定しました: $currentVersion -> $Version"
}

# --- 引数の検証 ---
if ($Version -notmatch '\A[vV]?((0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*))\z') {
    Exit-WithError "-Version は X.Y.Z 形式で指定してください: $Version", '例: -Version 0.2.0'
}
$Version = $Matches[1]
$tag = "v$Version"
if (-not $Notes) { $Notes = "Release $tag" }

# gh は現在のフォルダーから対象リポジトリを決める
Push-Location -LiteralPath $repoRoot
$originalSource = $null
$published = $false
$notesFile = $null
try {
    # --- 1. gh の確認 ---
    if (-not (Get-Command gh -CommandType Application -ErrorAction SilentlyContinue)) {
        Stop-OrWarn 'GitHub CLI (gh) が見つかりません。', 'インストール: winget install GitHub.cli'
    }
    elseif ((Invoke-Gh 'auth', 'status').ExitCode -ne 0) {
        Stop-OrWarn 'GitHub CLI にログインしていません。', '実行してください: gh auth login'
    }
    else {
        $view = Invoke-Gh 'release', 'view', $tag
        if ($view.ExitCode -eq 0) {
            Stop-OrWarn "リリース $tag はすでに存在します。", '別のバージョンを指定してください。'
        }
        elseif ($view.Output -notmatch 'release not found') {
            # 通信エラーなどを「未公開」と取り違えない
            Stop-OrWarn "リリース $tag の有無を確認できませんでした。", $view.Output
        }
    }

    # --- 2. バージョンの書き換え ---
    $source = [System.IO.File]::ReadAllText($versionFile)
    $match = $versionPattern.Match($source)
    if (-not $match.Success) { Exit-WithError "バージョンの定義が見つかりません: $versionFile" }
    $updated = $versionPattern.Replace($source, "`${1}$Version`${3}", 1)
    $originalSource = $source
    [System.IO.File]::WriteAllText($versionFile, $updated, $utf8NoBom)
    Write-Host "バージョン: $($match.Groups[2].Value) -> $Version"

    # --- 3. エクスポートと ZIP 化 ---
    $exportArgs = @{}
    if ($GodotPath) { $exportArgs.GodotPath = $GodotPath }
    $global:LASTEXITCODE = 0
    & $exportScript @exportArgs
    if ($LASTEXITCODE -ne 0) { Exit-WithError 'エクスポートに失敗したため、公開を中止しました。' }
    if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) { Exit-WithError "ZIP が生成されていません: $zipPath" }

    # --- 4. 公開 ---
    if ($DryRun) {
        Write-Host ''
        Write-Host "[DryRun] $tag は公開していません。" -ForegroundColor Cyan
        Write-Host "  ZIP: $zipPath"
        Write-Host "  タイトル: $tag"
        Write-Host "  ノート: $Notes"
        return
    }
    # 5.1 は引数内の " を壊すため、ノートはファイルで渡す
    $notesFile = [System.IO.Path]::GetTempFileName()
    [System.IO.File]::WriteAllText($notesFile, $Notes, $utf8NoBom)
    Write-Host "GitHub Releases へ公開中 ($tag)..."
    $release = Invoke-Gh 'release', 'create', $tag, $zipPath, '--title', $tag, '--notes-file', $notesFile
    if ($release.ExitCode -ne 0) { Exit-WithError 'GitHub Releases への公開に失敗しました。', $release.Output }
    $published = $true

    # --- 5. 結果の表示 ---
    $url = if ($release.Output -match 'https://\S+/releases/\S+') { $Matches[0] } else { $release.Output }
    Write-Host ''
    Write-Host "公開しました: $tag" -ForegroundColor Green
    Write-Host "  $url"
    Write-Host '  AppVersion.cs の変更はコミットされていません。コミットして push してください。' -ForegroundColor Yellow
}
catch {
    Exit-WithError "リリース処理に失敗しました: $($_.Exception.Message)"
}
finally {
    # 公開しなかったときは、バージョンだけ進んだ状態を残さない
    if ($null -ne $originalSource -and -not $published) {
        [System.IO.File]::WriteAllText($versionFile, $originalSource, $utf8NoBom)
        Write-Host 'AppVersion.cs を元のバージョンに戻しました。'
    }
    if ($notesFile) { Remove-Item -LiteralPath $notesFile -Force -ErrorAction SilentlyContinue }
    Pop-Location
}
