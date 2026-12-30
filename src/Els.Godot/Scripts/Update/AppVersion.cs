using System;
using System.Globalization;

namespace Els.Game.Update;

/// <summary>このビルドのバージョンと、更新の配布元。リリースのたびに <see cref="Current"/> をタグに合わせて上げる。</summary>
public static class AppVersion
{
    public const string Current = "0.1.0";
    public const string GitHubOwner = "elme613";
    public const string GitHubRepo = "prject-els";
    public const string AssetName = "ProjectEls-win64.zip";

    /// <summary>
    /// <paramref name="latestTag"/> が <paramref name="currentVersion"/> より新しいか。セマンティックバージョンの順序に従い、先頭の v は無視する。
    /// どちらかがバージョンとして読めなければ、誤って更新しないよう false を返す。
    /// </summary>
    public static bool IsNewer(string latestTag, string currentVersion) =>
        TryParse(latestTag, out var latest, out var latestPre)
        && TryParse(currentVersion, out var current, out var currentPre)
        && (latest.CompareTo(current) is not 0 and var order ? order : ComparePreRelease(latestPre, currentPre)) > 0;

    /// <summary>省略された桁は 0 とみなす（v1.2 は 1.2.0）。</summary>
    private static bool TryParse(string text, out (int Major, int Minor, int Patch) core, out string preRelease)
    {
        core = default;
        preRelease = string.Empty;
        var value = text.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
        {
            value = value[1..];
        }

        // + 以降のビルド情報は、新旧の比較に使わない。
        value = value.Split('+', 2)[0];
        var parts = value.Split('-', 2);
        if (parts.Length == 2)
        {
            preRelease = parts[1];
            if (preRelease.Length == 0)
            {
                return false;
            }
        }

        var numbers = parts[0].Split('.');
        if (numbers.Length > 3)
        {
            return false;
        }

        Span<int> parsed = stackalloc int[3];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (!int.TryParse(numbers[i], NumberStyles.None, CultureInfo.InvariantCulture, out parsed[i]))
            {
                return false;
            }
        }

        core = (parsed[0], parsed[1], parsed[2]);
        return true;
    }

    /// <summary>正式版はプレリリースより新しい。プレリリース同士は . 区切りで、数字は数値、それ以外は文字として比べる。</summary>
    private static int ComparePreRelease(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return b.Length.CompareTo(a.Length);
        }

        var left = a.Split('.');
        var right = b.Split('.');
        for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var leftIsNumber = int.TryParse(left[i], NumberStyles.None, CultureInfo.InvariantCulture, out var x);
            var rightIsNumber = int.TryParse(right[i], NumberStyles.None, CultureInfo.InvariantCulture, out var y);
            var order = (leftIsNumber, rightIsNumber) switch
            {
                (true, true) => x.CompareTo(y),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(left[i], right[i]),
            };
            if (order != 0)
            {
                return order;
            }
        }

        return left.Length.CompareTo(right.Length);
    }
}
