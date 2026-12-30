using System.ComponentModel;
using System.Diagnostics;

namespace Els.RelayServer;

/// <summary>先に起動している中継サーバーを探して終了させる。</summary>
internal static class ExistingInstances
{
    public const string ProcessName = "Els.RelayServer";
    public static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(3);

    /// <summary>自分以外の同名プロセス。呼び出し側で破棄する。</summary>
    public static IReadOnlyList<Process> FindOthers(string processName)
    {
        var others = new List<Process>();
        foreach (var process in Process.GetProcessesByName(processName))
        {
            if (process.Id == Environment.ProcessId)
            {
                process.Dispose();
            }
            else
            {
                others.Add(process);
            }
        }

        return others;
    }

    /// <summary>プロセスを終了させ、合計で最大 <paramref name="timeout"/> だけ待つ。終了できなければログを出してfalseを返す。</summary>
    public static bool TryTerminate(Process process, TimeSpan timeout, Action<string> log)
    {
        var id = process.Id;
        try
        {
            // ウィンドウを閉じて終わるなら、UPnPの後始末もしてもらえる。残り時間は強制終了用に残す
            var graceful = timeout * (2.0 / 3.0);
            var remaining = timeout;
            var exited = false;
            if (process.CloseMainWindow())
            {
                exited = process.WaitForExit(graceful);
                remaining -= graceful;
            }

            if (!exited)
            {
                process.Kill();
                exited = process.WaitForExit(remaining);
            }

            log(exited
                ? $"既存の {ProcessName} (PID: {id}) を終了しました。"
                : $"既存の {ProcessName} (PID: {id}) が時間内に終了しませんでした。");
            return exited;
        }
        catch (InvalidOperationException)
        {
            // 調べている間に自分で終了した
            return true;
        }
        catch (Exception e) when (e is Win32Exception or NotSupportedException)
        {
            log($"既存の {ProcessName} (PID: {id}) を終了できないため無視します: {e.Message}");
            return false;
        }
    }

    public static void TerminateOthers(Action<string> log)
    {
        foreach (var process in FindOthers(ProcessName))
        {
            using (process)
            {
                TryTerminate(process, ExitTimeout, log);
            }
        }
    }
}
