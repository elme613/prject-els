namespace Els.Sim;

/// <summary>
/// 1本のライン（s軸）と高さ（y軸）で表した不変のステージ地形。3D上の曲がり方は一切知らない。
/// 水平のすり抜け足場に加え、斜めの坂道（<see cref="PlatformDef.IsSlope"/>）にも対応する。
/// </summary>
public sealed class LineMap
{
    private const float HeightEpsilon = 0.025f;

    private readonly PlatformDef[] _platforms;

    public LineMap(float minS, float maxS, float groundY, IEnumerable<PlatformDef>? platforms = null, MidSplitDef? midSplit = null)
    {
        if (!(minS < maxS))
        {
            throw new ArgumentException($"minS ({minS}) は maxS ({maxS}) より小さい必要があります。");
        }

        _platforms = platforms?.ToArray() ?? [];
        foreach (var p in _platforms)
        {
            var validHeight = p.IsSlope
                ? p.MinY >= groundY - 0.001f && p.MaxY > groundY
                : p.Y > groundY;
            if (!(p.SStart < p.SEnd) || !validHeight)
            {
                throw new ArgumentException($"足場の定義が不正です（SStart < SEnd かつ Y > GroundY が必要）: {p}");
            }
        }

        MinS = minS;
        MaxS = maxS;
        GroundY = groundY;
        Platforms = Array.AsReadOnly(_platforms);
        MidSplit = midSplit is { } split && split.SplitStartS < split.SplitEndS ? split : null;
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

    /// <summary>道中で地上ルートと足場ルートが別 Path3D に分岐して合流する区間。なければ null。</summary>
    public MidSplitDef? MidSplit { get; }

    /// <summary>範囲と地面の高さはそのままに、すり抜け足場だけを差し替えたマップを作る。</summary>
    public LineMap WithPlatforms(IEnumerable<PlatformDef> platforms, MidSplitDef? midSplit = null) => new(MinS, MaxS, GroundY, platforms, midSplit);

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
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さ付近のすり抜け足場だけを無視する。</param>
    public bool TryFindLanding(float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY)
    {
        var found = nextY <= GroundY;
        landingY = GroundY;

        foreach (var p in _platforms)
        {
            if (!p.ContainsS(s))
            {
                continue;
            }

            var py = p.GetYAt(s);
            var eps = p.IsSlope ? HeightEpsilon : 0f;
            if (prevY < py - eps || nextY > py + eps)
            {
                continue;
            }

            if (p.IsOneWay && ignoredOneWayY is { } ig && MathF.Abs(ig - py) <= 0.35f)
            {
                continue;
            }

            if (!found || py > landingY)
            {
                found = true;
                landingY = py;
            }
        }

        return found;
    }

    /// <summary>
    /// prevY → nextY の上昇で、足が下から上面へ届いた足場（＝条件を満たす中で最も低い足場）を探す。
    /// すでに上面以上にいる足場は対象にならないので、足場から跳んだ直後に元の足場へ吸い戻されることはない。
    /// </summary>
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さ付近のすり抜け足場だけを無視する。</param>
    public bool TryFindStepUpLanding(float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY)
    {
        var found = false;
        landingY = 0f;

        foreach (var p in _platforms)
        {
            if (!p.ContainsS(s))
            {
                continue;
            }

            var py = p.GetYAt(s);
            if (prevY >= py || nextY < py || (p.IsOneWay && ignoredOneWayY is { } ig && MathF.Abs(ig - py) <= 0.35f))
            {
                continue;
            }

            if (!found || py < landingY)
            {
                found = true;
                landingY = py;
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
            if (p.IsOneWay || !p.ContainsS(s))
            {
                continue;
            }

            var py = p.GetYAt(s);
            var eps = p.IsSlope ? HeightEpsilon : 0f;
            if (prevY >= py - eps && nextY <= py + eps && (!found || py > floorY))
            {
                found = true;
                floorY = py;
            }
        }

        return found;
    }

    /// <summary>
    /// 接地中に <paramref name="previousS"/> から <paramref name="nextS"/> へ移動したときの床の高さを求める。
    /// 坂道の上り下りや、地面・水平足場と坂道のつなぎ目を途切れずに追従し、段差から踏み外したときは false を返す。
    /// </summary>
    public bool TryFollowGround(
        float previousS, float nextS, float currentY, float? ignoredOneWayY, out float nextY)
    {
        var ds = MathF.Abs(nextS - previousS);
        var maxStep = MathF.Max(0.45f, ds * 1.25f);
        var bestFound = false;
        var bestDist = float.MaxValue;
        var bestY = currentY;
        var bestIsSlope = false;

        // 1. すり抜け足場・坂道の候補を調べる（坂道が地面と接している入口では坂道への乗り上げを優先する）。
        foreach (var p in _platforms)
        {
            if (!p.ContainsS(nextS))
            {
                continue;
            }

            var py = p.GetYAt(nextS);
            if (p.IsOneWay && ignoredOneWayY is { } ig && MathF.Abs(ig - py) <= 0.35f)
            {
                continue;
            }

            var dy = py - currentY;
            if (MathF.Abs(dy) > maxStep)
            {
                continue;
            }

            // 水平足場へは同じ高さにいるときだけ追従し、坂道は上り下りどちらにも滑らかに追従する。
            if (!p.IsSlope && MathF.Abs(dy) > HeightEpsilon)
            {
                // ただし直前まで坂道に乗っていたなら、接続先の水平足場へスナップを許す。
                if (!IsOnSlope(previousS, currentY))
                {
                    continue;
                }
            }

            var dist = MathF.Abs(dy);
            var preferSlope = p.IsSlope && !bestIsSlope && MathF.Abs(dist - bestDist) <= 0.25f;
            if (!bestFound || preferSlope || (p.IsSlope == bestIsSlope && dist < bestDist))
            {
                bestFound = true;
                bestDist = dist;
                bestY = py;
                bestIsSlope = p.IsSlope;
            }
        }

        // 2. 本床（GroundY）の候補を調べる。
        var groundDist = MathF.Abs(GroundY - currentY);
        if (groundDist <= maxStep)
        {
            // すでに坂道がすぐ上に見つかっていて、坂道を登り始めているときは坂道を優先する。
            var climbingSlopeFromGround = bestFound && bestIsSlope && bestY > GroundY + HeightEpsilon;
            if (!climbingSlopeFromGround && (!bestFound || groundDist < bestDist))
            {
                bestFound = true;
                bestY = GroundY;
            }
        }

        nextY = bestY;
        return bestFound;
    }

    /// <summary>足元（s, y）に立てる床があるか。接地中のYは床の高さへ厳密にスナップされている前提。</summary>
    public bool IsSupported(float s, float y)
    {
        if (MathF.Abs(y - GroundY) <= HeightEpsilon)
        {
            return true;
        }

        foreach (var p in _platforms)
        {
            if (p.ContainsS(s) && MathF.Abs(p.GetYAt(s) - y) <= HeightEpsilon)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>足元が「↓で降りられる」足場か。本床や固定足場が同じ高さに重なっていれば false。</summary>
    public bool CanDropThrough(float s, float y)
    {
        if (MathF.Abs(y - GroundY) <= HeightEpsilon)
        {
            return false;
        }

        var onOneWay = false;
        foreach (var p in _platforms)
        {
            if (p.ContainsS(s) && MathF.Abs(p.GetYAt(s) - y) <= HeightEpsilon)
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
            if (!p.ContainsS(s))
            {
                continue;
            }

            var py = p.GetYAt(s);
            if (py <= y + HeightEpsilon && py > floor)
            {
                floor = py;
            }
        }

        return floor;
    }

    private bool IsOnSlope(float s, float y)
    {
        foreach (var p in _platforms)
        {
            if (p.IsSlope && p.ContainsS(s) && MathF.Abs(p.GetYAt(s) - y) <= HeightEpsilon)
            {
                return true;
            }
        }

        return false;
    }
}