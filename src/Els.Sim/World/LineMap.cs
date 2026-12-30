namespace Els.Sim;

/// <summary>
/// 1本のライン（s軸）と高さ（y軸）で表した不変のステージ地形。3D上の曲がり方は一切知らない。
/// </summary>
public sealed class LineMap
{
    private readonly PlatformDef[] _platforms;

    public LineMap(float minS, float maxS, float groundY, IEnumerable<PlatformDef>? platforms = null)
    {
        if (!(minS < maxS))
        {
            throw new ArgumentException($"minS ({minS}) は maxS ({maxS}) より小さい必要があります。");
        }

        _platforms = platforms?.ToArray() ?? [];
        foreach (var p in _platforms)
        {
            if (!(p.SStart < p.SEnd) || !(p.Y > groundY))
            {
                throw new ArgumentException($"足場の定義が不正です（SStart < SEnd かつ Y > GroundY が必要）: {p}");
            }
        }

        MinS = minS;
        MaxS = maxS;
        GroundY = groundY;
        Platforms = Array.AsReadOnly(_platforms);
    }

    private LineMap(LineMap source, float minS, float maxS)
    {
        _platforms = source._platforms;
        Platforms = source.Platforms;
        GroundY = source.GroundY;
        MinS = minS;
        MaxS = maxS;
    }

    public float MinS { get; }

    public float MaxS { get; }

    public float GroundY { get; }

    public IReadOnlyList<PlatformDef> Platforms { get; }

    /// <summary>地形はそのままに、移動できる範囲だけを狭めたマップを作る（エリアロック）。範囲は元のマップの内側へ収める。</summary>
    public LineMap WithBounds(float minS, float maxS)
    {
        minS = ClampS(minS);
        maxS = ClampS(maxS);
        return minS < maxS
            ? new LineMap(this, minS, maxS)
            : throw new ArgumentException($"minS ({minS}) は maxS ({maxS}) より小さい必要があります。");
    }

    public float ClampS(float s) => Math.Clamp(s, MinS, MaxS);

    /// <summary>
    /// prevY → nextY の下降で最初に触れる床（＝条件を満たす中で最も高い床）を探す。
    /// </summary>
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さのすり抜け足場だけを無視する。</param>
    public bool TryFindLanding(float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY)
    {
        var found = nextY <= GroundY;
        landingY = GroundY;

        foreach (var p in _platforms)
        {
            if (!p.ContainsS(s) || prevY < p.Y || nextY > p.Y)
            {
                continue;
            }

            if (p.IsOneWay && ignoredOneWayY == p.Y)
            {
                continue;
            }

            if (!found || p.Y > landingY)
            {
                found = true;
                landingY = p.Y;
            }
        }

        return found;
    }

    /// <summary>
    /// prevY → nextY の上昇で、足が下から上面へ届いた足場（＝条件を満たす中で最も低い足場）を探す。
    /// すでに上面以上にいる足場は対象にならないので、足場から跳んだ直後に元の足場へ吸い戻されることはない。
    /// </summary>
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さのすり抜け足場だけを無視する。</param>
    public bool TryFindStepUpLanding(float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY)
    {
        var found = false;
        landingY = 0f;

        foreach (var p in _platforms)
        {
            if (!p.ContainsS(s) || prevY >= p.Y || nextY < p.Y || (p.IsOneWay && ignoredOneWayY == p.Y))
            {
                continue;
            }

            if (!found || p.Y < landingY)
            {
                found = true;
                landingY = p.Y;
            }
        }

        return found;
    }

    /// <summary>prevY → nextY の下降で触れる、すり抜けられない床を探す。飛び道具用で、すり抜け足場は無視する。</summary>
    public bool TryFindSolidFloor(float s, float prevY, float nextY, out float floorY)
    {
        var found = nextY <= GroundY;
        floorY = GroundY;
        foreach (var p in _platforms)
        {
            if (!p.IsOneWay && p.ContainsS(s) && prevY >= p.Y && nextY <= p.Y && (!found || p.Y > floorY))
            {
                found = true;
                floorY = p.Y;
            }
        }

        return found;
    }

    /// <summary>足元（s, y）に立てる床があるか。接地中のYは床の高さへ厳密にスナップされている前提。</summary>
    public bool IsSupported(float s, float y)
    {
        if (y == GroundY)
        {
            return true;
        }

        foreach (var p in _platforms)
        {
            if (p.Y == y && p.ContainsS(s))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>足元が「↓で降りられる」足場か。本床や固定足場が同じ高さに重なっていれば false。</summary>
    public bool CanDropThrough(float s, float y)
    {
        if (y == GroundY)
        {
            return false;
        }

        var onOneWay = false;
        foreach (var p in _platforms)
        {
            if (p.Y == y && p.ContainsS(s))
            {
                if (!p.IsOneWay)
                {
                    return false;
                }

                onOneWay = true;
            }
        }

        return onOneWay;
    }

    /// <summary>（s, y）の真下にある最も高い床の高さ。丸影の描画などに使う。</summary>
    public float GetFloorBelow(float s, float y)
    {
        var floor = GroundY;
        foreach (var p in _platforms)
        {
            if (p.ContainsS(s) && p.Y <= y && p.Y > floor)
            {
                floor = p.Y;
            }
        }

        return floor;
    }
}
