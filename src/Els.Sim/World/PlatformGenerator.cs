namespace Els.Sim;

/// <summary>
/// シードとステージ範囲から、地面の起伏（<see cref="GroundPoint"/>）、すり抜け足場（<see cref="PlatformDef"/>）および
/// 道中分岐区間（<see cref="MidSplitDef"/>）のレイアウトをプロシージャルに生成する純粋関数。
/// ジャンプ高度に合わせた2段グリッド（+2.3m / +4.6m）と分岐ルートにより、
/// 毎回違うが必ず登れて戦いやすい地形を保証する。足場はすべて地面から浮いていて、歩くだけなら地面を進み続ける。
/// </summary>
public static partial class PlatformGenerator
{
    public const float Tier1Height = 2.3f;
    public const float Tier2Height = 4.6f;

    /// <summary>起伏の上でも水平のまま置く足場の、地面の高低差の上限。これより大きければ地面に沿って傾ける。</summary>
    internal const float MaxLevelRise = 0.6f;

    private const float EdgePadding = 1.4f;
    private const float MinSameTierGap = 1.6f;
    private const float MinPlatformWidth = 2.6f;

    /// <summary>1つの足場の型で埋める幅の上限(m)。これより広いと、足場の間が開きすぎて登れなくなるので、前半と後半に分ける。</summary>
    private const float MaxTemplateSpan = 32f;

    /// <summary>前半と後半の足場の間の幅(m)。</summary>
    private const float SectionGap = 2f;

    /// <summary>平地に置く、すり抜け足場の一覧を決定的に生成する。</summary>
    public static PlatformDef[] Generate(
        uint seed, int floor, float minS, float maxS, float groundY, bool isBossStage = false, bool isAreaBoss = false) =>
        GenerateWithSplit(seed, floor, minS, maxS, groundY, isBossStage, isAreaBoss, out _);

    /// <summary>
    /// 平地に置く足場と、道中で地上ルートと足場ルートが別 Path3D に分岐して合流する区間（<paramref name="midSplit"/>）を生成する。
    /// 地面の起伏も使うなら <see cref="GenerateLayout"/> を呼ぶ。
    /// </summary>
    public static PlatformDef[] GenerateWithSplit(
        uint seed, int floor, float minS, float maxS, float groundY, bool isBossStage, bool isAreaBoss, out MidSplitDef? midSplit)
    {
        var layout = GenerateLayout(seed, floor, minS, maxS, groundY, isBossStage, isAreaBoss, allowSlopedGround: false);
        midSplit = layout.MidSplit;
        return layout.Platforms;
    }

    /// <summary>地面の起伏と、それに合わせた足場・道中分岐を決定的に生成する。ボス戦は床の警告が見やすいよう平地にする。</summary>
    /// <param name="allowSlopedGround">false なら、起伏だけを取り除いた平地の地形を作る。</param>
    public static TerrainLayout GenerateLayout(
        uint seed,
        int floor,
        float minS,
        float maxS,
        float groundY,
        bool isBossStage,
        bool isAreaBoss,
        bool allowSlopedGround = true)
    {
        isBossStage |= isAreaBoss;
        var usableMin = minS + EdgePadding;
        var usableMax = maxS - EdgePadding;
        var span = usableMax - usableMin;
        var plan = PickPlan(seed, floor, isBossStage);
        var shape = isBossStage || span < 13f ? GroundShape.Flat : plan.Shape;
        if (span < MinPlatformWidth)
        {
            return new TerrainLayout([], null, [], GroundShape.Flat, PlatformTemplate.CentralCanopy);
        }

        var rng = UpgradeCatalog.Mix(seed ^ UpgradeCatalog.Mix(0x504C4154u + ((uint)floor * 0x9E3779B9u)));

        // 道中分岐は、上ルートと地面の高さの関係が崩れないよう、平地か緩やかな一直線の坂だけで使う。
        var useSplit = !isBossStage && span >= 16f
            && shape is GroundShape.Flat or GroundShape.Uphill or GroundShape.Downhill
            && NextUInt(ref rng) % 100u < (span >= 24f ? 85u : 50u);
        var ground = allowSlopedGround ? BuildGround(ref rng, shape, minS, maxS, groundY, gentle: useSplit) : [];
        if (!allowSlopedGround)
        {
            shape = GroundShape.Flat;
        }

        // 足場の型は「地面からの高さ」で組み立て、最後に起伏へ載せる。
        var list = new List<PlatformDef>(8);
        MidSplitDef? midSplit = null;
        var template = useSplit ? plan.Split : plan.Template;
        if (useSplit)
        {
            midSplit = BuildSplitRoute(ref rng, usableMin, usableMax, Tier1Height, Tier2Height, list, template);
        }
        else if (isAreaBoss || span < 13f)
        {
            // 狭いエリアボス戦は中央寄りの2段構成にして、床ハザード回避と反撃の足場を確実に確保する。
            template = PlatformTemplate.CentralCanopy;
            BuildCentralCanopy(ref rng, usableMin, usableMax, Tier1Height, Tier2Height, list, compact: true);
        }
        else
        {
            BuildSections(ref rng, template, usableMin, usableMax, list);
        }

        return new TerrainLayout(DrapeOverGround(Normalize(list, usableMin, usableMax), ground, groundY), midSplit, ground, shape, template);
    }

    /// <summary>範囲を足場で埋める。長いステージでは前半と後半に分け、後半には前半と違う型を使う。</summary>
    private static void BuildSections(
        ref uint rng, PlatformTemplate template, float minS, float maxS, List<PlatformDef> list)
    {
        if (maxS - minS <= MaxTemplateSpan)
        {
            BuildTemplate(ref rng, template, minS, maxS, list);
            return;
        }

        var middle = (minS + maxS) * 0.5f;
        var second = (PlatformTemplate)(((int)template + 1 + (int)(NextUInt(ref rng) % (TemplateCount - 1))) % TemplateCount);
        BuildTemplate(ref rng, template, minS, middle - (SectionGap * 0.5f), list);
        BuildTemplate(ref rng, second, middle + (SectionGap * 0.5f), maxS, list);
    }

    private static void BuildTemplate(
        ref uint rng, PlatformTemplate template, float minS, float maxS, List<PlatformDef> list)
    {
        switch (template)
        {
            case PlatformTemplate.CentralCanopy:
                BuildCentralCanopy(ref rng, minS, maxS, Tier1Height, Tier2Height, list, compact: false);
                break;
            case PlatformTemplate.SteppingStones:
                BuildSteppingStones(ref rng, minS, maxS, Tier1Height, Tier2Height, list);
                break;
            case PlatformTemplate.StairsRight:
                BuildStairs(ref rng, minS, maxS, Tier1Height, Tier2Height, list, ascendingRight: true);
                break;
            case PlatformTemplate.StairsLeft:
                BuildStairs(ref rng, minS, maxS, Tier1Height, Tier2Height, list, ascendingRight: false);
                break;
            case PlatformTemplate.TwinTowers:
                BuildTwinTowers(ref rng, minS, maxS, Tier1Height, Tier2Height, list);
                break;
            case PlatformTemplate.LowBridge:
                BuildLowBridge(ref rng, minS, maxS, Tier1Height, Tier2Height, list);
                break;
            case PlatformTemplate.ArenaWings:
                BuildArenaWings(ref rng, minS, maxS, list);
                break;
            case PlatformTemplate.Zigzag:
                BuildZigzag(ref rng, minS, maxS, list);
                break;
            default:
                BuildArchBridges(ref rng, minS, maxS, list);
                break;
        }
    }

    /// <summary>左右の端に2段の高台を置き、中央を広く空けた闘技場。</summary>
    private static void BuildArenaWings(ref uint rng, float minS, float maxS, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var w1 = Math.Clamp(span * Range(ref rng, 0.24f, 0.29f), 3.75f, 7f);
        var w2 = Math.Clamp(w1 * Range(ref rng, 0.62f, 0.80f), 2.9f, 5f);
        var left = minS + Range(ref rng, 0f, 0.6f);
        var right = maxS - Range(ref rng, 0f, 0.6f);
        AddRange(list, left, left + w1, Tier1Height, minS, maxS);
        AddRange(list, right - w1, right, Tier1Height, minS, maxS);
        AddRange(list, left, left + w2, Tier2Height, minS, maxS);
        AddRange(list, right - w2, right, Tier2Height, minS, maxS);
    }

    /// <summary>1段目と2段目の短い足場を交互に並べ、跳び移りながら進むルート。</summary>
    private static void BuildZigzag(ref uint rng, float minS, float maxS, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var count = span >= 24f ? 5 : 4;
        var width = Math.Clamp(span * Range(ref rng, 0.18f, 0.23f), 3.25f, 5f);
        var step = (span - width) / (count - 1);
        var startsHigh = count % 2 == 0 && (NextUInt(ref rng) & 1u) == 0u;
        for (var i = 0; i < count; i++)
        {
            AddCentered(
                list, minS + (width * 0.5f) + (step * i), width, (i % 2 == 1) != startsHigh ? Tier2Height : Tier1Height, minS, maxS);
        }
    }

    /// <summary>両端の下がったアーチ橋を並べ、そのうち1つの上に2段目を載せる。</summary>
    private static void BuildArchBridges(ref uint rng, float minS, float maxS, List<PlatformDef> list)
    {
        const float SideWidth = 2.75f;
        const float FootHeight = 1.6f;
        const float Gap = 1.25f;
        var start = MathF.Ceiling(minS * 4f) * 0.25f;
        var end = MathF.Floor(maxS * 4f) * 0.25f;
        var count = end - start >= 24f ? 3 : 2;
        var width = MathF.Floor((end - start - (Gap * (count - 1))) / count * 4f) * 0.25f;
        var perch = (int)(NextUInt(ref rng) % (uint)count);
        for (var i = 0; i < count; i++)
        {
            var left = start + (i * (width + Gap));
            var right = left + width;
            AddSlope(list, left, left + SideWidth, FootHeight, Tier1Height, minS, maxS);
            AddRange(list, left + SideWidth, right - SideWidth, Tier1Height, minS, maxS);
            AddSlope(list, right - SideWidth, right, Tier1Height, FootHeight, minS, maxS);
            if (i == perch)
            {
                AddCentered(list, (left + right) * 0.5f, Range(ref rng, 3.2f, 4.4f), Tier2Height, minS, maxS);
            }
        }
    }

    /// <summary>
    /// 地上ルート（メイン Path3D）と、奥へカーブして最後に合流する足場ルート（上ルート Path3D）の道中分岐を生成する。
    /// 上ルートは分岐の全長にわたる1段目デッキ。地面を歩けば地上ルートを進み、入口か出口の合流部で跳び乗れば上ルートに入る。
    /// </summary>
    private static MidSplitDef BuildSplitRoute(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list, PlatformTemplate style)
    {
        var isSkyway = style == PlatformTemplate.SplitSkyway;
        var span = maxS - minS;
        var marginLeft = isSkyway ? 0.25f : Range(ref rng, 0.5f, Math.Min(2.0f, span * 0.10f));
        var marginRight = isSkyway ? 0.25f : Range(ref rng, 0.5f, Math.Min(2.0f, span * 0.10f));
        var splitStart = SnapQuarter(minS + marginLeft);
        var splitEnd = SnapQuarter(maxS - marginRight);
        var splitSpan = splitEnd - splitStart;

        AddRange(list, splitStart, splitEnd, tier1Y, minS, maxS);

        // 2段目は、合流部にかからないよう両端を空けて載せる。
        var inset = SnapQuarter(Math.Clamp(splitSpan * Range(ref rng, 0.21f, 0.26f), 3.75f, 5.25f));
        var upperStart = splitStart + inset;
        var upperEnd = splitEnd - inset;
        var upperW = upperEnd - upperStart;
        if (style == PlatformTemplate.SplitTowers && upperW >= 7.5f)
        {
            // デッキの両側寄りに2段目の櫓を立てる。
            var towerW = Math.Clamp(upperW * Range(ref rng, 0.26f, 0.34f), 2.75f, 4.5f);
            AddRange(list, upperStart, upperStart + towerW, tier2Y, minS, maxS);
            AddRange(list, upperEnd - towerW, upperEnd, tier2Y, minS, maxS);
        }
        else if (isSkyway)
        {
            // デッキのほぼ全長に、もう1本の長い道を重ねる。
            AddCentered(list, (upperStart + upperEnd) * 0.5f, upperW * Range(ref rng, 0.72f, 0.86f), tier2Y, minS, maxS);
        }
        else if (upperW >= 5.5f)
        {
            var topW = Math.Clamp(upperW * Range(ref rng, 0.42f, 0.60f), 3.0f, 5.8f);
            AddCentered(list, (upperStart + upperEnd) * 0.5f, topW, tier2Y, minS, maxS);
        }

        var lateralOffset = -Range(ref rng, 3.5f, 4.4f);
        return new MidSplitDef(splitStart, splitEnd, lateralOffset);
    }

    private static void BuildCentralCanopy(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list, bool compact)
    {
        var span = maxS - minS;
        var center = (minS + maxS) * 0.5f + Range(ref rng, -span * 0.08f, span * 0.08f);
        var w1 = Math.Clamp(span * Range(ref rng, compact ? 0.56f : 0.44f, compact ? 0.68f : 0.58f), 4.5f, 10.5f);
        var w2 = Math.Clamp(w1 * Range(ref rng, 0.55f, 0.70f), 3.0f, 6.8f);

        AddCentered(list, center, w1, tier1Y, minS, maxS);
        AddCentered(list, center + Range(ref rng, -0.8f, 0.8f), w2, tier2Y, minS, maxS);
    }

    private static void BuildSteppingStones(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var center = (minS + maxS) * 0.5f;
        var sideWidth = Math.Clamp(span * Range(ref rng, 0.18f, 0.24f), 3.0f, 4.6f);
        var topWidth = Math.Clamp(span * Range(ref rng, 0.18f, 0.26f), 3.0f, 5.0f);
        var maxReachOffset = ((sideWidth + topWidth) * 0.5f) + 2.2f;
        var offset = Math.Clamp(
            span * Range(ref rng, 0.27f, 0.34f),
            (sideWidth * 0.5f) + (MinSameTierGap * 0.75f),
            Math.Min((span * 0.5f) - (sideWidth * 0.5f), maxReachOffset));

        AddCentered(list, center - offset, sideWidth, tier1Y, minS, maxS);
        AddCentered(list, center + offset, sideWidth, tier1Y, minS, maxS);
        AddCentered(list, center + Range(ref rng, -0.7f, 0.7f), topWidth, tier2Y, minS, maxS);
    }

    private static void BuildStairs(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list, bool ascendingRight)
    {
        var span = maxS - minS;
        var w1 = Math.Clamp(span * Range(ref rng, 0.28f, 0.38f), 4.2f, 6.8f);
        var w2 = Math.Clamp(span * Range(ref rng, 0.26f, 0.35f), 3.8f, 6.2f);
        var overlap = Range(ref rng, 0.6f, 2.0f);

        if (ascendingRight)
        {
            var start1 = minS + Range(ref rng, 0.5f, Math.Max(1.2f, span * 0.14f));
            var end1 = start1 + w1;
            var start2 = end1 - overlap;
            AddRange(list, start1, end1, tier1Y, minS, maxS);
            AddRange(list, start2, start2 + w2, tier2Y, minS, maxS);

            if ((NextUInt(ref rng) & 1u) == 0u)
            {
                var sideW = Math.Clamp(span * Range(ref rng, 0.16f, 0.22f), 2.8f, 4.0f);
                var sideEnd = maxS - Range(ref rng, 0.4f, 1.4f);
                AddRange(list, sideEnd - sideW, sideEnd, tier1Y, minS, maxS);
            }
        }
        else
        {
            var end1 = maxS - Range(ref rng, 0.5f, Math.Max(1.2f, span * 0.14f));
            var start1 = end1 - w1;
            var end2 = start1 + overlap;
            AddRange(list, start1, end1, tier1Y, minS, maxS);
            AddRange(list, end2 - w2, end2, tier2Y, minS, maxS);

            if ((NextUInt(ref rng) & 1u) == 0u)
            {
                var sideW = Math.Clamp(span * Range(ref rng, 0.16f, 0.22f), 2.8f, 4.0f);
                var sideStart = minS + Range(ref rng, 0.4f, 1.4f);
                AddRange(list, sideStart, sideStart + sideW, tier1Y, minS, maxS);
            }
        }
    }

    private static void BuildTwinTowers(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var center = (minS + maxS) * 0.5f;
        var w1 = Math.Clamp(span * Range(ref rng, 0.22f, 0.29f), 3.6f, 5.4f);
        var w2 = Math.Clamp(w1 * Range(ref rng, 0.65f, 0.80f), 2.8f, 4.2f);
        var offset = Math.Clamp(span * Range(ref rng, 0.27f, 0.34f), (w1 * 0.5f) + MinSameTierGap, (span * 0.5f) - (w1 * 0.5f));

        AddCentered(list, center - offset, w1, tier1Y, minS, maxS);
        AddCentered(list, center + offset, w1, tier1Y, minS, maxS);
        AddCentered(list, center - offset, w2, tier2Y, minS, maxS);
        AddCentered(list, center + offset, w2, tier2Y, minS, maxS);
    }

    private static void BuildLowBridge(
        ref uint rng, float minS, float maxS, float tier1Y, float tier2Y, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var center = (minS + maxS) * 0.5f + Range(ref rng, -span * 0.08f, span * 0.08f);
        var bridgeW = Math.Clamp(span * Range(ref rng, 0.54f, 0.68f), 7.5f, 12.5f);
        var start = Math.Clamp(center - (bridgeW * 0.5f), minS, maxS - bridgeW);
        var end = start + bridgeW;
        AddRange(list, start, end, tier1Y, minS, maxS);

        var perchW = Math.Clamp(bridgeW * Range(ref rng, 0.30f, 0.42f), 3.0f, 4.6f);
        var onRight = (NextUInt(ref rng) & 1u) == 0u;
        var perchCenter = onRight
            ? end - (perchW * 0.5f) - Range(ref rng, 0.2f, 1.0f)
            : start + (perchW * 0.5f) + Range(ref rng, 0.2f, 1.0f);
        AddCentered(list, perchCenter, perchW, tier2Y, minS, maxS);
    }

    private static void AddCentered(List<PlatformDef> list, float center, float width, float y, float minS, float maxS) =>
        AddRange(list, center - (width * 0.5f), center + (width * 0.5f), y, minS, maxS);

    private static void AddRange(List<PlatformDef> list, float start, float end, float y, float minS, float maxS)
    {
        var width = end - start;
        if (start < minS)
        {
            start = minS;
            end = Math.Min(start + width, maxS);
        }

        if (end > maxS)
        {
            end = maxS;
            start = Math.Max(end - width, minS);
        }

        start = SnapQuarter(start);
        end = SnapQuarter(end);
        if (end - start >= MinPlatformWidth)
        {
            list.Add(new PlatformDef(start, end, y));
        }
    }

    private static void AddSlope(
        List<PlatformDef> list, float start, float end, float yStart, float yEnd, float minS, float maxS)
    {
        start = SnapQuarter(Math.Clamp(start, minS, maxS));
        end = SnapQuarter(Math.Clamp(end, minS, maxS));
        if (end - start >= MinPlatformWidth)
        {
            list.Add(PlatformDef.Slope(start, end, yStart, yEnd));
        }
    }

    private static float SnapQuarter(float v) => MathF.Round(v * 4f) * 0.25f;

    /// <summary>同じ高さの水平足場が重なったり近すぎたりしないよう整列・間引きする（坂道はそのまま保持）。</summary>
    private static PlatformDef[] Normalize(List<PlatformDef> raw, float minS, float maxS)
    {
        var flats = new List<PlatformDef>(raw.Count);
        var slopes = new List<PlatformDef>(raw.Count);

        foreach (var p in raw)
        {
            var clamped = new PlatformDef(
                Math.Clamp(p.SStart, minS, maxS), Math.Clamp(p.SEnd, minS, maxS), p.Y, p.IsOneWay, p.EndY);
            if (clamped.SEnd - clamped.SStart < MinPlatformWidth)
            {
                continue;
            }

            if (clamped.IsSlope)
            {
                slopes.Add(clamped);
            }
            else
            {
                flats.Add(clamped);
            }
        }

        flats.Sort(static (a, b) =>
        {
            var yCmp = a.Y.CompareTo(b.Y);
            return yCmp != 0 ? yCmp : a.SStart.CompareTo(b.SStart);
        });

        var result = new List<PlatformDef>(flats.Count + slopes.Count);
        foreach (var p in flats)
        {
            if (result.Count > 0 && MathF.Abs(result[^1].Y - p.Y) < 0.01f && p.SStart < result[^1].SEnd + MinSameTierGap)
            {
                continue;
            }

            result.Add(p);
        }

        result.AddRange(slopes);
        return [.. result];
    }

    private static uint NextUInt(ref uint state)
    {
        state = UpgradeCatalog.Mix(state + 0x9E3779B9u);
        return state;
    }

    private static float Range(ref uint state, float min, float max)
    {
        var t = (NextUInt(ref state) & 0x00FFFFFFu) / (float)0x01000000u;
        return min + ((max - min) * t);
    }
}