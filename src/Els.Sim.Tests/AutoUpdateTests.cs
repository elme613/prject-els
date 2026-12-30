using System.Diagnostics;
using System.IO.Compression;
using Els.Game.Update;

namespace Els.Sim.Tests;

public class AutoUpdateTests
{
    [Theory]
    [InlineData("v0.2.0", "0.1.0", true)]
    [InlineData("0.1.1", "v0.1.0", true)]
    [InlineData("v0.10.0", "0.9.9", true)]
    [InlineData("V1.0", "0.9.0", true)]
    [InlineData("v0.1.0", "0.1.0", false)]
    [InlineData("v0.1", "0.1.0", false)]
    [InlineData("v0.0.9", "0.1.0", false)]
    [InlineData("v0.2.0-beta.1", "0.1.0", true)]
    [InlineData("v0.2.0-beta.1", "0.2.0", false)]
    [InlineData("v0.2.0", "0.2.0-beta.1", true)]
    [InlineData("v0.2.0-beta.10", "0.2.0-beta.2", true)]
    [InlineData("v0.1.0+build5", "0.1.0", false)]
    [InlineData("latest", "0.1.0", false)]
    [InlineData("", "0.1.0", false)]
    [InlineData("v1.-2.0", "0.1.0", false)]
    [InlineData("v1.2.3.4", "0.1.0", false)]
    public void バージョンの新旧を比べる(string latest, string current, bool expected) =>
        Assert.Equal(expected, AppVersion.IsNewer(latest, current));

    [Fact]
    public void リリースの応答から配布ZIPを選ぶ()
    {
        var info = UpdateInfo.Parse("""
            {"tag_name":"v0.2.0","body":"一行目\r\n二行目","assets":[
              {"name":"other.zip","browser_download_url":"https://github.com/o/r/other.zip"},
              {"name":"ProjectEls-win64.zip","digest":"sha256:abcd","browser_download_url":"https://github.com/o/r/ProjectEls-win64.zip"}]}
            """);
        Assert.Equal(new UpdateInfo("v0.2.0", "一行目\n二行目", new Uri("https://github.com/o/r/ProjectEls-win64.zip"), "abcd"), info);
    }

    [Theory]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("[]")]
    [InlineData("""{"tag_name":"v1.0.0","body":null,"assets":[]}""")]
    [InlineData("""{"tag_name":"v1.0.0","assets":[{"name":"ProjectEls-win64.zip"}]}""")]
    [InlineData("""{"tag_name":"v1.0.0","assets":[{"name":"ProjectEls-win64.zip","browser_download_url":"http://github.com/a.zip"}]}""")]
    [InlineData("""{"tag_name":"v1.0.0","assets":[{"name":"ProjectEls-win64.zip","browser_download_url":"https://example.com/a.zip"}]}""")]
    public void 更新に使えない応答は無視する(string json) => Assert.Null(UpdateInfo.Parse(json));

    [Fact]
    public void リリースノートも要約値もないリリースを受け付ける()
    {
        var info = UpdateInfo.Parse("""{"tag_name":"v1.0.0","body":null,"assets":[{"name":"ProjectEls-win64.zip","browser_download_url":"https://github.com/a.zip"}]}""");
        Assert.NotNull(info);
        Assert.Empty(info.Notes);
        Assert.Null(info.Sha256);
    }

    /// <summary>本物のスクリプトを動かし、記号や日本語を含むフォルダでも、終了を待って置き換え、再起動し、後始末することを確かめる。</summary>
    [Fact]
    public void スクリプトが終了を待って置き換えと再起動と後始末をする()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Directory.CreateTempSubdirectory("ElsUpdateTest").FullName;
        try
        {
            var temp = Directory.CreateDirectory(Path.Combine(root, "temp")).FullName;
            var install = Directory.CreateDirectory(Path.Combine(root, "ゲーム [a]'s $x & y")).FullName;
            var source = Directory.CreateDirectory(Path.Combine(root, "source", "data")).Parent!.FullName;

            // ゲームの代わりに、起動すると印のファイルを残すバッチを使う。
            var exe = Path.Combine(install, "game.cmd");
            File.WriteAllText(exe, "old");
            File.WriteAllText(Path.Combine(install, "keep.txt"), "keep");
            File.WriteAllText(Path.Combine(source, "game.cmd"), "@echo ok> restarted.txt\r\n");
            File.WriteAllText(Path.Combine(source, "data", "new.txt"), "new");
            var zip = Path.Combine(temp, AppVersion.AssetName);
            ZipFile.CreateFromDirectory(source, zip);

            using var game = Process.Start(new ProcessStartInfo("ping.exe", "-n 4 127.0.0.1") { CreateNoWindow = true })!;
            using var updater = Process.Start(UpdateScript.Create(temp, game.Id, zip, install, exe))!;
            Assert.True(updater.WaitForExit(60_000));
            Assert.True(game.HasExited);
            Assert.Equal(0, updater.ExitCode);
            Assert.StartsWith("@echo", File.ReadAllText(exe));
            Assert.Equal("new", File.ReadAllText(Path.Combine(install, "data", "new.txt")));
            Assert.True(File.Exists(Path.Combine(install, "keep.txt")));
            Assert.Empty(Directory.GetFiles(temp));
            Assert.True(SpinWait.SpinUntil(() => File.Exists(Path.Combine(install, "restarted.txt")), 10_000));
        }
        finally
        {
            // 再起動したバッチが閉じるまで、フォルダを消せないことがある。
            SpinWait.SpinUntil(() =>
            {
                try
                {
                    Directory.Delete(root, recursive: true);
                    return true;
                }
                catch (IOException)
                {
                    Thread.Sleep(100);
                    return false;
                }
            }, 5_000);
        }
    }
}
