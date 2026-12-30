using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Els.Game.Update;

/// <summary>ゲームの終了後にファイルを置き換える PowerShell スクリプト。実行中の自分自身は上書きできないので、別プロセスに任せる。</summary>
public static class UpdateScript
{
    public const string FileName = "apply-update.ps1";

    /// <summary>パスは引数で受け取り、記号を含むフォルダ名がコードとして解釈されるのを防ぐ。</summary>
    private const string Content = """
        param(
            [Parameter(Mandatory)] [int]$GamePid,
            [Parameter(Mandatory)] [string]$ZipPath,
            [Parameter(Mandatory)] [string]$InstallDir,
            [Parameter(Mandatory)] [string]$ExePath
        )
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        try {
            $deadline = (Get-Date).AddSeconds(15)
            $game = Get-Process -Id $GamePid -ErrorAction SilentlyContinue
            if ($game) { [void]$game.WaitForExit(15000) }

            # 別に起動したゲームが残っていると中途半端に上書きされるので、置き換えられると分かるまで始めない。
            while ($true) {
                try {
                    [IO.File]::Open($ExePath, 'Open', 'ReadWrite', 'None').Dispose()
                    break
                } catch {
                    if ((Get-Date) -ge $deadline) { throw 'ゲームが起動したままのため、更新できませんでした。すべて終了してから、もう一度お試しください。' }
                    Start-Sleep -Milliseconds 300
                }
            }

            # 展開先はワイルドカードとして解釈されるので、[ ] を含むフォルダ名でも動くよう打ち消す。
            Expand-Archive -LiteralPath $ZipPath -DestinationPath ([WildcardPattern]::Escape($InstallDir)) -Force

            $start = New-Object Diagnostics.ProcessStartInfo $ExePath
            $start.WorkingDirectory = $InstallDir
            $start.UseShellExecute = $true
            [void][Diagnostics.Process]::Start($start)
        } catch {
            [void](New-Object -ComObject WScript.Shell).Popup("アップデートに失敗しました。`n$($_.Exception.Message)", 60, 'Project Els', 16)
            exit 1
        } finally {
            Remove-Item -LiteralPath $ZipPath, $PSCommandPath -Force -ErrorAction SilentlyContinue
        }
        """;

    /// <summary>スクリプトを <paramref name="directory"/> に書き出し、起動の設定を返す。</summary>
    public static ProcessStartInfo Create(string directory, int gamePid, string zipPath, string installDir, string exePath)
    {
        var scriptPath = Path.Combine(directory, FileName);

        // Windows PowerShell 5.1 は、BOM がないと日本語を化けさせる。
        File.WriteAllText(scriptPath, Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = directory,
        };
        foreach (var argument in (string[])
            [
                "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath,
                "-GamePid", gamePid.ToString(CultureInfo.InvariantCulture),
                "-ZipPath", zipPath,
                "-InstallDir", installDir,
                "-ExePath", exePath,
            ])
        {
            start.ArgumentList.Add(argument);
        }

        // PowerShell 7 から起動されたゲームだと、7 用のモジュールを引き継いで Expand-Archive を読み込めないことがある。
        start.Environment.Remove("PSModulePath");
        return start;
    }
}
