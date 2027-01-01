namespace Els.Sim;

/// <summary>
/// 1本のライン（s軸）と高さ（y軸）で表した不変のステージ地形。3D上の曲がり方は一切知らない。
/// 水平のすり抜け足場に加え、斜めの坂道（<see cref="PlatformDef.IsSlope"/>）にも対応する。
/// </summary>
public sealed class LineMap
{
    private const float HeightEpsilon = 0.025f;

    /// <summary>弾が起伏に沿う、地面からの高さの上限。最も低い足場(2.3m)より下。</summary>
    private const float TerrainFollowHeight = 2.2f;

    private readonly PlatformDef[] _platforms;
    private readonly GroundPoint[] _ground;

    /// <param name="groundProfile">地面の起伏。<see cref="GroundPoint.S"/> の昇順。省略すると <paramref name="groundY"/> の平地になる。</param>
    public LineMap(
        float minS, float maxS, float groundY, IEnumerable<PlatformDef>? platforms = null, MidSplitDef? midSplit = null,
        IEnumerable<GroundPoint>? groundProfile = null)
    {
        if (!(minS < maxS))
        {
            throw new ArgumentException($"minS ({minS}) は maxS ({maxS}) より小さい必要があります。");
        }

        _ground = groundProfile?.ToArray() ?? [];
        for (var i = 1; i < _ground.Length; i++)
        {
            if (!(_ground[i - 1].S < _ground[i].S))
            {
                throw new ArgumentException($"地面の頂点は S の昇順で、重複なく並べる必要があります: {_ground[i - 1]} → {_ground[i]}");
            }
        }

        GroundY = groundY;
        _platforms = platforms?.ToArray() ?? [];
        foreach (var p in _platforms)
        {
            var startHeight = p.YStart - GetGroundY(p.SStart);
            var endHeight = p.YEnd - GetGroundY(p.SEnd);
            var validHeight = p.IsSlope
                ? MathF.Min(startHeight, endHeight) >= -0.001f && MathF.Max(startHeight, endHeight) > 0f
                : startHeight > 0f && endHeight > 0f;
            if (!(p.SStart < p.SEnd) || !validHeight)
            {
                throw new ArgumentException($"足場の定義が不正です（SStart < SEnd かつ両端が地面より上であることが必要）: {p}");
            }
        }

        MinS = minS;
        MaxS = maxS;
        GroundProfile = Array.AsReadOnly(_ground);
        Platforms = Array.AsReadOnly(_platforms);
        MidSplit = midSplit is { } split && split.SplitStartS < split.SplitEndS ? split : null;
    }

    private LineMap(LineMap source, float minS, float maxS)
    {
        _platforms = source._platforms;
        _ground = source._ground;
        GroundProfile = source.GroundProfile;
        Platforms = source.Platforms;
        GroundY = source.GroundY;
        MidSplit = source.MidSplit;
        MinS = minS;
        MaxS = maxS;
    }

    public float MinS { get; }

    public float MaxS { get; }

    /// <summary>起伏のない地面の高さ。位置ごとの実際の高さは <see cref="GetGroundY"/> で求める。</summary>
    public float GroundY { get; }

    /// <summary>地面の起伏。平地なら空。</summary>
    public IReadOnlyList<GroundPoint> GroundProfile { get; }

    public IReadOnlyList<PlatformDef> Platforms { get; }

    /// <summary>道中で地上ルートと足場ルートが別 Path3D に分岐して合流する区間。なければ null。</summary>
    public MidSplitDef? MidSplit { get; }

    /// <summary>範囲はそのままに、すり抜け足場を差し替えたマップを作る。</summary>
    /// <param name="groundProfile">新しい地面の起伏。省略すると今の起伏を引き継ぐ。</param>
    public LineMap WithPlatforms(
        IEnumerable<PlatformDef> platforms, MidSplitDef? midSplit = null, IEnumerable<GroundPoint>? groundProfile = null) =>
        new(MinS, MaxS, GroundY, platforms, midSplit, groundProfile ?? _ground);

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

    /// <summary>位置 <paramref name="s"/> における地面の高さ。</summary>
    public float GetGroundY(float s) => _ground.Length == 0 ? GroundY : GroundPoint.Sample(_ground, s, GroundY);

    /// <summary>起伏のある地面に立ったまま横へずらされたときの、ずれた先の足元の高さ。平地や足場の上では変わらない。</summary>
    public float SlideAlongGround(float fromS, float toS, float y, byte depthLane = 0) =>
        _ground.Length > 0 && !(depthLane != 0 && IsDepthSeparated(fromS)) && MathF.Abs(y - GetGroundY(fromS)) <= HeightEpsilon
            ? GetGroundY(toS)
            : y;

    /// <summary>
    /// 水平に飛ぶ弾が、起伏に沿って上下する量。坂道でも平地と同じ高さで相手に届くようにする。
    /// 地面から離れた高さでは 0。奥ルートは地面と平行なので、離れている区間では高さを問わず沿わせる。
    /// </summary>
    public float GetTerrainShift(float fromS, float toS, float y, byte depthLane = 0)
    {
        if (_ground.Length == 0)
        {
            return 0f;
        }

        var ground = GetGroundY(fromS);
        return y - ground < TerrainFollowHeight || (depthLane != 0 && IsDepthSeparated(fromS)) ? GetGroundY(toS) - ground : 0f;
    }

    /// <summary>2者の奥行きが揃っていて、押し合いや攻撃が届くか。分岐のない地形では常に true。</summary>
    public bool AreDepthsAligned(float sA, byte laneA, float sB, byte laneB) =>
        MidSplit is not { } split || split.AreDepthsAligned(sA, laneA, sB, laneB);

    /// <summary>
    /// 位置から奥行きレーン（0 = 手前、1 = 奥）を決める。道が離れている区間では今のレーンを保ち、
    /// 合流部では、奥ルートの最下段以上の高さにいれば奥、それより下なら手前に切り替える。
    /// 地面を歩くか低く跳んだだけなら手前のままで、デッキへ跳び乗ったときだけ奥に入る。
    /// </summary>
    public byte ResolveDepthLane(float s, float y, byte currentLane)
    {
        if (MidSplit is not { } split || !split.ContainsS(s))
        {
            return 0;
        }

        return split.IsDepthSeparated(s) ? currentLane
            : TryGetLowestPlatform(s, out var lowestY) && y > GetGroundY(s) + HeightEpsilon && y >= lowestY - HeightEpsilon ? (byte)1
            : (byte)0;
    }

    /// <summary>手前と奥の道が離れていて、行き来できない位置か。</summary>
    public bool IsDepthSeparated(float s) => MidSplit is { } split && split.IsDepthSeparated(s);

    /// <summary>そのレーンで最も低い床の高さ。奥ルートが離れている区間では、手前の地面ではなく奥の最下段になる。</summary>
    public float GetLowestFloor(float s, byte depthLane) =>
        IsDepthSeparated(s) && TryGetUpperLaneFloor(s, depthLane, out var lowestY) ? lowestY : GetGroundY(s);

    /// <summary>
    /// prevY → nextY の下降で最初に触れる床（＝条件を満たす中で最も高い床）を探す。
    /// </summary>
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さ付近のすり抜け足場だけを無視する。</param>
    /// <param name="depthLane">奥行きレーン（0 = 手前、1 = 奥）。道が離れている区間では、もう一方の道の床を無視する。</param>
    /// <param name="previousS">動く前の位置。坂道へ横から近づいたとき、動く前に坂道より上にいたかを正しく調べるために使う。</param>
    public bool TryFindLanding(
        float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY, byte depthLane = 0, float? previousS = null)
    {
        var groundY = GetGroundY(s);
        landingY = groundY;
        if (IsFrontLaneOnly(s, depthLane))
        {
            return nextY <= groundY;
        }

        var onUpperLane = TryGetUpperLaneFloor(s, depthLane, out var lowestY);
        var found = !onUpperLane && nextY <= groundY;

        foreach (var p in _platforms)
        {
            if (!p.ContainsS(s))
            {
                continue;
            }

            var py = p.GetYAt(s);
            var eps = p.IsSlope ? HeightEpsilon : 0f;
            var previousPy = previousS is { } from ? MathF.Min(py, p.GetYAt(from)) : py;
            if (prevY < previousPy - eps || nextY > py + eps)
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

        // 奥ルートの最下段より下へ抜けそうになっても、手前の地面へは落とさない。
        if (onUpperLane && !found && nextY <= lowestY)
        {
            found = true;
            landingY = lowestY;
        }

        return found;
    }

    /// <summary>
    /// prevY → nextY の上昇で、足が下から上面へ届いた足場（＝条件を満たす中で最も低い足場）を探す。
    /// すでに上面以上にいる足場は対象にならないので、足場から跳んだ直後に元の足場へ吸い戻されることはない。
    /// </summary>
    /// <param name="ignoredOneWayY">すり抜け中の足場の高さ。この高さ付近のすり抜け足場だけを無視する。</param>
    /// <param name="depthLane">奥行きレーン（0 = 手前、1 = 奥）。道が離れている区間では、もう一方の道の床を無視する。</param>
    public bool TryFindStepUpLanding(float s, float prevY, float nextY, float? ignoredOneWayY, out float landingY, byte depthLane = 0)
    {
        var found = false;
        landingY = 0f;
        if (IsFrontLaneOnly(s, depthLane))
        {
            return false;
        }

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
    public bool TryFindSolidFloor(float s, float prevY, float nextY, out float floorY, byte depthLane = 0)
    {
        floorY = GetGroundY(s);
        var found = nextY <= floorY;
        if (IsFrontLaneOnly(s, depthLane))
        {
            return found;
        }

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
        float previousS, float nextS, float currentY, float? ignoredOneWayY, out float nextY, byte depthLane = 0)
    {
        var frontLaneOnly = IsFrontLaneOnly(nextS, depthLane);
        var onUpperLane = TryGetUpperLaneFloor(nextS, depthLane, out _);
        var ds = MathF.Abs(nextS - previousS);
        var maxStep = MathF.Max(0.45f, ds * 1.25f);
        var bestFound = false;
        var bestDist = float.MaxValue;
        var bestY = currentY;
        var bestIsSlope = false;

        // 1. すり抜け足場・坂道の候補を調べる（坂道が地面と接している入口では坂道への乗り上げを優先する）。
        foreach (var p in _platforms)
        {
            if (frontLaneOnly || !p.ContainsS(nextS) || IsWalkingUnderRamp(p, previousS, currentY))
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

        // 2. 本床の候補を調べる。地面に埋まる位置からは、段差の大きさを問わず地面へ押し上げる。
        var groundY = GetGroundY(nextS);
        var groundDist = MathF.Abs(groundY - currentY);
        if (!onUpperLane && (groundDist <= maxStep || groundY > currentY))
        {
            // すでに坂道がすぐ上に見つかっていて、坂道を登り始めているときは坂道を優先する。
            var climbingSlopeFromGround = bestFound && bestIsSlope && bestY > groundY + HeightEpsilon;
            if (!climbingSlopeFromGround && (!bestFound || groundDist < bestDist))
            {
                bestFound = true;
                bestY = groundY;
            }
        }

        nextY = bestY;
        return bestFound;
    }

    /// <summary>足元（s, y）に立てる床があるか。接地中のYは床の高さへ厳密にスナップされている前提。</summary>
    public bool IsSupported(float s, float y, byte depthLane = 0)
    {
        if (!TryGetUpperLaneFloor(s, depthLane, out _) && MathF.Abs(y - GetGroundY(s)) <= HeightEpsilon)
        {
            return true;
        }

        if (IsFrontLaneOnly(s, depthLane))
        {
            return false;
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

    /// <summary>
    /// 足元が「↓で降りられる」足場か。本床や固定足場が同じ高さに重なっていれば false。
    /// 奥ルートが離れている区間の最下段も、手前の地面へは降りられないので false。
    /// </summary>
    public bool CanDropThrough(float s, float y, byte depthLane = 0)
    {
        if (MathF.Abs(y - GetGroundY(s)) <= HeightEpsilon
            || IsFrontLaneOnly(s, depthLane)
            || (TryGetUpperLaneFloor(s, depthLane, out var lowestY) && y <= lowestY + HeightEpsilon))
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
    public float GetFloorBelow(float s, float y, byte depthLane = 0)
    {
        if (IsFrontLaneOnly(s, depthLane))
        {
            return GetGroundY(s);
        }

        var floor = TryGetUpperLaneFloor(s, depthLane, out var lowestY) ? lowestY : GetGroundY(s);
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

    /// <summary>道が離れている区間の手前ルートか。この区間にある足場はすべて奥ルートのものなので、地面だけを床とみなす。</summary>
    private bool IsFrontLaneOnly(float s, byte depthLane) => depthLane == 0 && IsDepthSeparated(s);

    /// <summary>道が離れている区間の奥ルートなら、その最下段の高さを求める。足場が途切れている位置では false（地面を床とみなす）。</summary>
    private bool TryGetUpperLaneFloor(float s, byte depthLane, out float lowestY)
    {
        lowestY = float.MaxValue;
        return depthLane != 0 && IsDepthSeparated(s) && TryGetLowestPlatform(s, out lowestY);
    }

    /// <summary>位置 <paramref name="s"/> にある最も低い足場の高さを求める。足場がなければ false。</summary>
    private bool TryGetLowestPlatform(float s, out float lowestY)
    {
        lowestY = float.MaxValue;
        var found = false;
        foreach (var p in _platforms)
        {
            if (p.ContainsS(s))
            {
                found = true;
                lowestY = MathF.Min(lowestY, p.GetYAt(s));
            }
        }

        return found;
    }

    /// <summary>
    /// 分岐や起伏のある地形で、坂道の下の地面を歩いているか。坂道へは付け根からだけ上れるようにし、
    /// ↓で地面へ降りた後に坂道へ吸い上げられず、手前ルートへ進めるようにする。
    /// </summary>
    private bool IsWalkingUnderRamp(in PlatformDef p, float s, float y) =>
        p.IsSlope
        && (_ground.Length > 0 || (MidSplit is { } split && split.ContainsS(s)))
        && MathF.Abs(y - GetGroundY(s)) <= HeightEpsilon
        && p.ContainsS(s) && p.GetYAt(s) > y + HeightEpsilon;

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