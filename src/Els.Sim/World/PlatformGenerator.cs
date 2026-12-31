namespace Els.Sim;

/// <summary>
/// シードとステージ範囲から、すり抜け足場・坂道（<see cref="PlatformDef"/>）および
/// 道中分岐区間（<see cref="MidSplitDef"/>）のレイアウトをプロシージャルに生成する純粋関数。
/// ジャンプ高度に合わせた2段グリッド（+2.3m / +4.6m）と、地面から駆け上がれる坂道・分岐ルートにより、
/// 毎回違うが必ず登れて戦いやすい地形を保証する。
/// </summary>
public static class PlatformGenerator
{
    public const float Tier1Height = 2.3f;
    public const float Tier2Height = 4.6f;

    private const float EdgePadding = 1.4f;
    private const float MinSameTierGap = 1.6f;
    private const float MinPlatformWidth = 2.6f;

    /// <summary>指定されたシード・フロア・移動範囲に対するすり抜け足場・坂道の一覧を決定的に生成する。</summary>
    public static PlatformDef[] Generate(
        uint seed, int floor, float minS, float maxS, float groundY, bool isBossStage = false, bool isAreaBoss = false) =>
        GenerateWithSplit(seed, floor, minS, maxS, groundY, isBossStage, isAreaBoss, out _);

    /// <summary>
    /// すり抜け足場・坂道の一覧と同時に、道中で地上ルートと足場ルートが別 Path3D に分岐して合流する区間（<paramref name="midSplit"/>）を生成する。
    /// </summary>
    public static PlatformDef[] GenerateWithSplit(
        uint seed,
        int floor,
        float minS,
        float maxS,
        float groundY,
        bool isBossStage,
        bool isAreaBoss,
        out MidSplitDef? midSplit)
    {
        midSplit = null;
        var usableMin = minS + EdgePadding;
        var usableMax = maxS - EdgePadding;
        var span = usableMax - usableMin;
        if (span < MinPlatformWidth)
        {
            return [];
        }

        var rng = UpgradeCatalog.Mix(seed ^ UpgradeCatalog.Mix(0x504C4154u + ((uint)floor * 0x9E3779B9u)));
        var tier1Y = groundY + Tier1Height;
        var tier2Y = groundY + Tier2Height;

        var list = new List<PlatformDef>(6);

        if (isAreaBoss || span < 13f)
        {
            // 狭いエリアボス戦は中央寄りの2段構成にして、床ハザード回避と反撃の足場を確実に確保する。
            BuildCentralCanopy(ref rng, usableMin, usableMax, tier1Y, tier2Y, list, compact: true);
            return Normalize(list, usableMin, usableMax);
        }

        // 戦闘ステージかつ十分な長さがあるときは、道中分岐＆合流ルートを生成する。
        // 長いマップ（X-3 の 32m 等）では約 50%、通常マップ（21m 等）では約 25% で登場させる。
        if (!isBossStage && span >= 16f)
        {
            var splitRoll = (NextUInt(ref rng) + (uint)floor) % 4u;
            var useSplit = span >= 24f ? splitRoll < 2u : splitRoll == 0u;
            if (useSplit)
            {
                midSplit = BuildSplitRoute(ref rng, usableMin, usableMax, groundY, tier1Y, tier2Y, list);
                return Normalize(list, usableMin, usableMax);
            }
        }

        // 前後のフロアで同じ型が連続しにくいよう、フロア番号とシードを混ぜてテンプレートを選ぶ。
        var templateCount = isBossStage ? 5 : 8;
        var template = (int)((NextUInt(ref rng) + (uint)floor) % (uint)templateCount);

        switch (template)
        {
            case 0:
                BuildCentralCanopy(ref rng, usableMin, usableMax, tier1Y, tier2Y, list, compact: false);
                break;
            case 1:
                BuildSteppingStones(ref rng, usableMin, usableMax, tier1Y, tier2Y, list);
                break;
            case 2:
                BuildStairs(ref rng, usableMin, usableMax, tier1Y, tier2Y, list, ascendingRight: true);
                break;
            case 3:
                BuildStairs(ref rng, usableMin, usableMax, tier1Y, tier2Y, list, ascendingRight: false);
                break;
            case 4:
                BuildRampCanopy(ref rng, usableMin, usableMax, groundY, tier1Y, tier2Y, list, slopeOnLeft: (NextUInt(ref rng) & 1u) == 0u);
                break;
            case 5:
                BuildTwinTowers(ref rng, usableMin, usableMax, tier1Y, tier2Y, list);
                break;
            case 6:
                BuildLowBridge(ref rng, usableMin, usableMax, tier1Y, tier2Y, list);
                break;
            default:
                BuildTwinRamps(ref rng, usableMin, usableMax, groundY, tier1Y, tier2Y, list);
                break;
        }

        return Normalize(list, usableMin, usableMax);
    }

    /// <summary>
    /// 地上ルート（メイン Path3D）と、奥へカーブして最後に合流する足場ルート（上ルート Path3D）の道中分岐を生成する。
    /// 入口の上り坂 → 長い空中ブリッジ → 出口の下り坂で1本の連続した上ルートを構成する。
    /// </summary>
    private static MidSplitDef BuildSplitRoute(
        ref uint rng, float minS, float maxS, float groundY, float tier1Y, float tier2Y, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var marginLeft = Range(ref rng, 0.5f, Math.Min(2.0f, span * 0.10f));
        var marginRight = Range(ref rng, 0.5f, Math.Min(2.0f, span * 0.10f));
        var splitStart = SnapQuarter(minS + marginLeft);
        var splitEnd = SnapQuarter(maxS - marginRight);
        var splitSpan = splitEnd - splitStart;

        var rampW = SnapQuarter(Math.Clamp(splitSpan * Range(ref rng, 0.21f, 0.26f), 3.25f, 5.25f));
        var deckStart = SnapQuarter(splitStart + rampW);
        var deckEnd = SnapQuarter(splitEnd - rampW);

        AddSlope(list, splitStart, deckStart, groundY, tier1Y, minS, maxS);
        AddRange(list, deckStart, deckEnd, tier1Y, minS, maxS);
        AddSlope(list, deckEnd, splitEnd, tier1Y, groundY, minS, maxS);

        // 上ルート中央の2段目足場（十分な長さがあるとき）
        var deckW = deckEnd - deckStart;
        if (deckW >= 5.5f)
        {
            var topW = Math.Clamp(deckW * Range(ref rng, 0.42f, 0.60f), 3.0f, 5.8f);
            AddCentered(list, (deckStart + deckEnd) * 0.5f, topW, tier2Y, minS, maxS);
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

    /// <summary>地面から1段目高台へ駆け上がれる坂道＋2段目足場。</summary>
    private static void BuildRampCanopy(
        ref uint rng, float minS, float maxS, float groundY, float tier1Y, float tier2Y, List<PlatformDef> list, bool slopeOnLeft)
    {
        var span = maxS - minS;
        var rampW = Math.Clamp(span * Range(ref rng, 0.22f, 0.28f), 4.0f, 5.4f);
        var flatW = Math.Clamp(span * Range(ref rng, 0.30f, 0.40f), 4.8f, 8.2f);
        var topW = Math.Clamp(flatW * Range(ref rng, 0.58f, 0.78f), 3.2f, 5.6f);
        var totalW = rampW + flatW;
        var start = minS + ((span - totalW) * Range(ref rng, 0.3f, 0.7f));
        start = Math.Clamp(start, minS, maxS - totalW);

        if (slopeOnLeft)
        {
            var join = SnapQuarter(start + rampW);
            var end = SnapQuarter(Math.Min(join + flatW, maxS));
            AddSlope(list, SnapQuarter(start), join, groundY, tier1Y, minS, maxS);
            AddRange(list, join, end, tier1Y, minS, maxS);
            AddCentered(list, (join + end) * 0.5f, topW, tier2Y, minS, maxS);
        }
        else
        {
            var flatStart = SnapQuarter(start);
            var join = SnapQuarter(flatStart + flatW);
            var end = SnapQuarter(Math.Min(join + rampW, maxS));
            AddRange(list, flatStart, join, tier1Y, minS, maxS);
            AddSlope(list, join, end, tier1Y, groundY, minS, maxS);
            AddCentered(list, (flatStart + join) * 0.5f, topW, tier2Y, minS, maxS);
        }
    }

    /// <summary>左右の坂道から中央の1段目高台へ駆け上がれる対称アリーナ＋2段目足場。</summary>
    private static void BuildTwinRamps(
        ref uint rng, float minS, float maxS, float groundY, float tier1Y, float tier2Y, List<PlatformDef> list)
    {
        var span = maxS - minS;
        var rampW = Math.Clamp(span * Range(ref rng, 0.20f, 0.25f), 3.8f, 4.8f);
        var deckW = Math.Clamp(span * Range(ref rng, 0.28f, 0.38f), 4.4f, 8.6f);
        var center = (minS + maxS) * 0.5f;
        var deckStart = SnapQuarter(Math.Max(minS + rampW, center - (deckW * 0.5f)));
        var deckEnd = SnapQuarter(Math.Min(maxS - rampW, center + (deckW * 0.5f)));
        var leftStart = SnapQuarter(Math.Max(minS, deckStart - rampW));
        var rightEnd = SnapQuarter(Math.Min(maxS, deckEnd + rampW));

        AddSlope(list, leftStart, deckStart, groundY, tier1Y, minS, maxS);
        AddRange(list, deckStart, deckEnd, tier1Y, minS, maxS);
        AddSlope(list, deckEnd, rightEnd, tier1Y, groundY, minS, maxS);

        var topW = Math.Clamp((deckEnd - deckStart) * Range(ref rng, 0.62f, 0.82f), 3.2f, 5.4f);
        AddCentered(list, (deckStart + deckEnd) * 0.5f, topW, tier2Y, minS, maxS);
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