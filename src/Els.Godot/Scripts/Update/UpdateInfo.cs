using System;
using System.Text.Json;

namespace Els.Game.Update;

/// <summary>見つかった新しいバージョン。</summary>
/// <param name="TagName">リリースのタグ（例: v0.2.0）。</param>
/// <param name="Notes">リリースノート。なければ空。</param>
/// <param name="DownloadUrl">配布ZIPのURL。</param>
/// <param name="Sha256">配布ZIPのSHA-256（16進）。GitHubが返さなければ null。</param>
public sealed record UpdateInfo(string TagName, string Notes, Uri DownloadUrl, string? Sha256)
{
    private const string Sha256Prefix = "sha256:";

    /// <summary>GitHub の「最新リリース」の応答を読む。配布ZIPがないなど、更新に使えない応答なら null。</summary>
    /// <exception cref="JsonException">JSONとして読めない。</exception>
    public static UpdateInfo? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (GetString(root, "tag_name") is not { Length: > 0 } tag
            || !root.TryGetProperty("assets", out var assets)
            || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            if (GetString(asset, "name") != AppVersion.AssetName)
            {
                continue;
            }

            // 実行ファイルを置き換えるので、GitHub から HTTPS で配られるもの以外は受け付けない。
            if (!Uri.TryCreate(GetString(asset, "browser_download_url"), UriKind.Absolute, out var url)
                || url.Scheme != Uri.UriSchemeHttps
                || url.Host != "github.com")
            {
                return null;
            }

            var digest = GetString(asset, "digest");
            var sha256 = digest?.StartsWith(Sha256Prefix, StringComparison.Ordinal) == true ? digest[Sha256Prefix.Length..] : null;
            return new UpdateInfo(tag, (GetString(root, "body") ?? string.Empty).ReplaceLineEndings("\n").Trim(), url, sha256);
        }

        return null;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
