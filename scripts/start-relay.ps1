# 中継サーバーを起動する。実行中だとビルドがファイルロックで失敗するため、先に終了させる。
# 例: .\scripts\start-relay.ps1 --port 7779 --no-upnp（引数なしなら既定のポート 7778）

foreach ($process in @(Get-Process -Name 'Els.RelayServer' -ErrorAction Ignore)) {
    try {
        Stop-Process -InputObject $process -Force -ErrorAction Stop
        if ($process.WaitForExit(3000)) {
            Write-Host "既存の Els.RelayServer (PID: $($process.Id)) を終了しました。"
        } else {
            Write-Warning "Els.RelayServer (PID: $($process.Id)) が時間内に終了しませんでした。"
        }
    } catch {
        Write-Warning "Els.RelayServer (PID: $($process.Id)) を終了できません: $($_.Exception.Message)"
    }
}

$project = Join-Path $PSScriptRoot '..\src\Els.RelayServer'
dotnet run --project $project -- @args
exit $LASTEXITCODE
