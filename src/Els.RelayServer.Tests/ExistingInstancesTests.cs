using System.Diagnostics;

namespace Els.RelayServer.Tests;

// 本物の中継サーバーを巻き込まないよう、TerminateOthers は呼ばない
public class ExistingInstancesTests
{
    private static Process StartDummy() =>
        Process.Start(new ProcessStartInfo("ping", [OperatingSystem.IsWindows() ? "-n" : "-c", "60", "127.0.0.1"])
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;

    [Fact]
    public void FindOthers_ExcludesCurrentProcess()
    {
        using var current = Process.GetCurrentProcess();

        Assert.DoesNotContain(ExistingInstances.FindOthers(current.ProcessName), p => p.Id == current.Id);
    }

    [Fact]
    public void FindOthers_FindsRunningProcess()
    {
        using var dummy = StartDummy();
        try
        {
            Assert.Contains(ExistingInstances.FindOthers(dummy.ProcessName), p => p.Id == dummy.Id);
        }
        finally
        {
            dummy.Kill();
        }
    }

    [Fact]
    public void TryTerminate_StopsProcessAndLogsPid()
    {
        using var dummy = StartDummy();
        var logs = new List<string>();

        Assert.True(ExistingInstances.TryTerminate(dummy, ExistingInstances.ExitTimeout, logs.Add));

        Assert.True(dummy.HasExited);
        Assert.Equal($"既存の Els.RelayServer (PID: {dummy.Id}) を終了しました。", Assert.Single(logs));
    }
}
