using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace Els.Game.Update;

/// <summary>GitHub Releases から新しいバージョンを探し、ダウンロードして置き換えを始める。</summary>
public static class AutoUpdater
{
    private const string LatestReleaseUrl = $"https://api.github.com/repos/{AppVersion.GitHubOwner}/{AppVersion.GitHubRepo}/releases/latest";
    private const int BufferSize = 81920;
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

    /// <summary>ダウンロードが、これだけの間まったく進まなければ諦める。</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    private static readonly System.Net.Http.HttpClient Http = CreateClient();

    /// <summary>今より新しいバージョンがあれば返す。なければもちろん、通信できない・リリースがない場合も null。</summary>
    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CheckTimeout);
            var json = await Http.GetStringAsync(LatestReleaseUrl, timeout.Token).ConfigureAwait(false);
            return UpdateInfo.Parse(json) is { } info && AppVersion.IsNewer(info.TagName, AppVersion.Current) ? info : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 更新をダウンロードし、ゲームの終了を待って置き換えるスクリプトを起動する。戻ったら、呼び出し側はすぐにゲームを終了する。
    /// </summary>
    /// <param name="progress">ダウンロードの進み具合（0〜1）。</param>
    /// <exception cref="InvalidOperationException">エディタなど、置き換えてはいけない環境で呼ばれた。</exception>
    public static async Task DownloadAndLaunchUpdaterAsync(UpdateInfo info, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        // エディタでは実行ファイルが Godot 本体なので、上書きすると開発環境を壊す。
        if (OS.HasFeature("editor") || !OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("この環境では自動アップデートを使えません。");
        }

        var exePath = Path.GetFullPath(OS.GetExecutablePath());
        var installDir = Path.GetDirectoryName(exePath)!;
        EnsureWritable(installDir);

        var directory = Path.Combine(Path.GetTempPath(), "ProjectElsUpdate");
        Directory.CreateDirectory(directory);
        var zipPath = Path.Combine(directory, AppVersion.AssetName);
        try
        {
            await DownloadAsync(info, zipPath, progress, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            using var process = Process.Start(UpdateScript.Create(directory, System.Environment.ProcessId, zipPath, installDir, exePath));
        }
        catch
        {
            TryDelete(zipPath);
            throw;
        }
    }

    private static async Task DownloadAsync(UpdateInfo info, string path, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var file = new FileStream(path, FileMode.Create, System.IO.FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
            var buffer = new byte[BufferSize];
            var received = 0L;
            var reported = -1L;
            int read;
            while ((read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
            {
                stall.CancelAfter(StallTimeout);
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                received += read;

                // 画面の更新は1%ごとで足りる。
                if (total is > 0 && received * 100 / total.Value is var percent && percent != reported)
                {
                    reported = percent;
                    progress?.Report((float)received / total.Value);
                }
            }

            if ((total is { } expected && received != expected)
                || (info.Sha256 is { } sha256 && !sha256.Equals(Convert.ToHexString(hash.GetHashAndReset()), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("ダウンロードしたファイルが壊れています。");
            }
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("通信が途切れました。", e);
        }
    }

    /// <summary>書き込めない場所に置かれていれば、ダウンロードする前に知らせる。</summary>
    private static void EnsureWritable(string directory)
    {
        try
        {
            using var probe = new FileStream(
                Path.Combine(directory, $".update-{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            throw new IOException("ゲームのフォルダに書き込めません。別の場所へ移してからお試しください。", e);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // 残っても次のダウンロードで上書きする。元の失敗の方を伝える。
        }
    }

    private static System.Net.Http.HttpClient CreateClient()
    {
        // 確認とダウンロードで待てる長さが違うので、時間切れは呼び出しごとに決める。
        var client = new System.Net.Http.HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectEls-Updater");
        return client;
    }
}
