namespace Els.Sim;

/// <summary>地面の起伏の生成と、起伏・足場の型の抽選、足場を起伏へ載せる処理。</summary>
public static partial class PlatformGenerator
{
    /// <summary>地面の傾斜（高さ / 水平距離）の上限。</summary>
    public const float MaxGroundSlope = 0.35f;

    private const int ShapeCount = (int)GroundShape.ValleyArena + 1;
    private const int TemplateCount = (int)PlatformTemplate.ArchBridges + 1;
    private const int SplitStyleCount = 3;

    /// <summary>ボス戦で使う足場の型。床の予告が隠れない、平らで見通しのよいものに絞る。</summary>
    private const uint BossTemplates =
        (1u << (int)PlatformTemplate.CentralCanopy) | (1u << (int)PlatformTemplate.SteppingStones)
        | (1u << (int)PlatformTemplate.StairsRight) | (1u << (int)PlatformTemplate.StairsLeft)
        | (1u << (int)PlatformTemplate.ArenaWings);

    /// <summary>
    /// 1フロア目から順に抽選し、直前のフロアと違う型を選ぶ。範囲に依存しないので、どのフロアから生成しても結果が揃う。
    /// 平地になるボス戦の前も、平地を避ける。
    /// </summary>
    private static (GroundShape Shape, PlatformTemplate Template, PlatformTemplate Split) PickPlan(uint seed, int floor, bool isBossStage)
    {
        var (shape, template, split) = (-1, -1, -1);
        for (var i = 1; i <= Math.Max(floor, 1); i++)
        {
            var rng = UpgradeCatalog.Mix(seed ^ UpgradeCatalog.Mix(0x47524E44u + ((uint)i * 0x9E3779B9u)));
            var isBoss = i == floor ? isBossStage : IsBossFloor(i);

            var shapes = isBoss ? 1u << (int)GroundShape.Flat : Exclude((1u << ShapeCount) - 1u, shape);
            if (!isBoss && IsBossFloor(i + 1))
            {
                shapes = Exclude(shapes, (int)GroundShape.Flat);
            }

            shape = Pick(ref rng, shapes);

            var templates = isBoss ? BossTemplates : (1u << TemplateCount) - 1u;
            templates = i >= RunRules.FloorCount ? 1u << (int)PlatformTemplate.CentralCanopy : Exclude(templates, template);
            if (i + 1 == RunRules.FloorCount)
            {
                templates = Exclude(templates, (int)PlatformTemplate.CentralCanopy);
            }

            template = Pick(ref rng, templates);
            split = Pick(ref rng, Exclude((1u << SplitStyleCount) - 1u, split));
        }

        return ((GroundShape)shape, (PlatformTemplate)template, PlatformTemplate.SplitStandard + (byte)split);

        static bool IsBossFloor(int i) => i >= RunRules.FloorCount || i % RunRules.StagesPerChapter == 0;
        static uint Exclude(uint mask, int index) => index < 0 ? mask : mask & ~(1u << index);
    }

    /// <summary>立っているビットの中から1つを選ぶ。</summary>
    private static int Pick(ref uint rng, uint mask)
    {
        for (var skip = NextUInt(ref rng) % (uint)System.Numerics.BitOperations.PopCount(mask); skip > 0; skip--)
        {
            mask &= mask - 1u;
        }

        return System.Numerics.BitOperations.TrailingZeroCount(mask);
    }

    /// <param name="gentle">道中分岐に使う、途中で折れない緩やかな坂にするか。</param>
    private static GroundPoint[] BuildGround(ref uint rng, GroundShape shape, float minS, float maxS, float groundY, bool gentle)
    {
        var length = maxS - minS;
        switch (shape)
        {
            case GroundShape.Uphill:
            case GroundShape.Downhill:
            {
                var isUphill = shape == GroundShape.Uphill;
                var high = Range(ref rng, isUphill ? 2.2f : 2.4f, gentle ? 2.8f : 3.8f);
                var padStart = gentle ? 0f : length * Range(ref rng, 0f, 0.1f);
                var padEnd = gentle ? 0f : length * Range(ref rng, 0f, 0.1f);
                return
                [
                    new(minS + padStart, groundY + (isUphill ? 0f : high)),
                    new(maxS - padEnd, groundY + (isUphill ? high : 0f)),
                ];
            }

            case GroundShape.SteppedAscent:
            case GroundShape.SteppedDescent:
            {
                var middle = Range(ref rng, 1.6f, 2f);
                var high = Range(ref rng, 3.2f, 3.8f);
                var w1 = GetSlopeWidth(ref rng, middle, length, 0.31f);
                var w2 = GetSlopeWidth(ref rng, high - middle, length, 0.31f);

                // 残りを、入口・中段・高台の平らな部分へ分ける。
                var rest = length - w1 - w2;
                var entry = rest * Range(ref rng, 0.25f, 0.35f);
                var terrace = rest * Range(ref rng, 0.3f, 0.4f);
                var s1 = entry + w1;
                var s2 = s1 + terrace;
                GroundPoint[] ascent = [new(entry, 0f), new(s1, middle), new(s2, middle), new(s2 + w2, high)];
                return shape == GroundShape.SteppedAscent
                    ? Array.ConvertAll(ascent, p => new GroundPoint(minS + p.S, groundY + p.Y))
                    : [.. ascent.Reverse().Select(p => new GroundPoint(maxS - p.S, groundY + p.Y))];
            }

            case GroundShape.HillRidge:
            {
                var high = Range(ref rng, 2f, 2.6f);
                var w1 = GetSlopeWidth(ref rng, high, length, 0.32f);
                var w2 = GetSlopeWidth(ref rng, high, length, 0.32f);
                var rest = length - w1 - w2;
                var ridge = rest * Range(ref rng, 0.55f, 0.75f);
                var start = minS + ((rest - ridge) * Range(ref rng, 0.3f, 0.7f));
                return
                [
                    new(start, groundY),
                    new(start + w1, groundY + high),
                    new(start + w1 + ridge, groundY + high),
                    new(start + w1 + ridge + w2, groundY),
                ];
            }

            case GroundShape.ValleyArena:
            {
                var left = Range(ref rng, 1.8f, 2.4f);
                var right = Range(ref rng, 1.8f, 2.4f);
                var start = minS + (length * Range(ref rng, 0.03f, 0.06f));
                var end = maxS - (length * Range(ref rng, 0.03f, 0.06f));
                return
                [
                    new(start, groundY + left),
                    new(start + GetSlopeWidth(ref rng, left, length, 0.34f), groundY),
                    new(end - GetSlopeWidth(ref rng, right, length, 0.34f), groundY),
                    new(end, groundY + right),
                ];
            }

            default:
                return [];
        }
    }

    /// <summary>高さ <paramref name="rise"/> の坂の幅。<paramref name="maxSlope"/> を超えない範囲で、ステージの長さに合わせて延ばす。</summary>
    private static float GetSlopeWidth(ref uint rng, float rise, float length, float maxSlope) =>
        MathF.Max(rise / maxSlope, length * Range(ref rng, 0.2f, 0.28f));

    /// <summary>
    /// 「地面からの高さ」で組み立てた足場を、起伏の上の実際の高さへ移す。足場は地面のどこからも段の高さ以上離れ、
    /// 少なくとも1か所は段の高さちょうどになるので、必ず跳び乗れる。
    /// </summary>
    private static PlatformDef[] DrapeOverGround(PlatformDef[] relative, GroundPoint[] ground, float groundY)
    {
        if (ground.Length == 0)
        {
            return groundY == 0f
                ? relative
                : Array.ConvertAll(relative, p => p with { Y = p.Y + groundY, EndY = p.EndY + groundY });
        }

        var result = new PlatformDef[relative.Length];
        for (var i = 0; i < relative.Length; i++)
        {
            if (!relative[i].IsSlope)
            {
                result[i] = DrapeFlat(relative[i], ground, groundY);
            }
        }

        for (var i = 0; i < relative.Length; i++)
        {
            if (!relative[i].IsSlope && relative[i].Y > Tier1Height + 0.01f)
            {
                result[i] = AlignToLowerTier(result[i], relative, result, ground, groundY);
            }
        }

        // 坂道は、つながる水平足場の端の高さに揃え、そうでない端は地面からの高さを保つ。
        for (var i = 0; i < relative.Length; i++)
        {
            var p = relative[i];
            if (p.IsSlope)
            {
                result[i] = PlatformDef.Slope(
                    p.SStart, p.SEnd,
                    GetSlopeEnd(p.SStart, p.YStart, relative, result, ground, groundY),
                    GetSlopeEnd(p.SEnd, p.YEnd, relative, result, ground, groundY),
                    p.IsOneWay);
            }
        }

        return result;
    }

    private static PlatformDef DrapeFlat(in PlatformDef p, GroundPoint[] ground, float groundY)
    {
        var start = GroundPoint.Sample(ground, p.SStart, groundY);
        var end = GroundPoint.Sample(ground, p.SEnd, groundY);
        var (min, max) = (MathF.Min(start, end), MathF.Max(start, end));
        var (above, below) = (0f, 0f);
        foreach (var point in ground)
        {
            if (p.ContainsS(point.S))
            {
                // 両端を結ぶ直線から、地面がどれだけ膨らむか・へこむか。
                var offset = point.Y - (start + ((end - start) * ((point.S - p.SStart) / (p.SEnd - p.SStart))));
                (above, below) = (MathF.Max(above, offset), MathF.Max(below, -offset));
                (min, max) = (MathF.Min(min, point.Y), MathF.Max(max, point.Y));
            }
        }

        var followsGround = max - min > MaxLevelRise && MathF.Abs(end - start) > 0.3f && MathF.Max(above, below) <= 0.5f;
        return followsGround
            ? PlatformDef.Slope(p.SStart, p.SEnd, start + above + p.Y, end + above + p.Y, p.IsOneWay)
            : new PlatformDef(p.SStart, p.SEnd, max + p.Y, p.IsOneWay);
    }

    /// <summary>2段目を、真下か最も近い1段目から跳び乗れる高さへずらす。地面との間隔は保つ。</summary>
    private static PlatformDef AlignToLowerTier(
        in PlatformDef high, PlatformDef[] relative, PlatformDef[] result, GroundPoint[] ground, float groundY)
    {
        const float MinGap = 2f;
        const float MaxGap = 2.6f;
        var nearest = float.MaxValue;
        var gap = Tier1Height;
        for (var i = 0; i < relative.Length; i++)
        {
            if (relative[i].IsSlope || relative[i].Y > Tier1Height + 0.01f)
            {
                continue;
            }

            var low = result[i];
            var from = MathF.Max(low.SStart, high.SStart);
            var to = MathF.Min(low.SEnd, high.SEnd);
            var distance = MathF.Max(from - to, 0f);
            var g = MathF.Min(high.GetYAt(from) - low.GetYAt(from), high.GetYAt(to) - low.GetYAt(to));
            if (distance > 0f)
            {
                // 離れているときは、向かい合う端同士で比べる（GetYAt は範囲外を端の高さで返す）。
                g = MathF.Max(g, MinGap);
            }

            if (distance < nearest || (distance == nearest && g < gap))
            {
                (nearest, gap) = (distance, g);
            }
        }

        var shift = Math.Clamp(gap, MinGap, MaxGap) - gap;
        if (shift < 0f)
        {
            var clearance = MathF.Min(
                high.YStart - GroundPoint.Sample(ground, high.SStart, groundY), high.YEnd - GroundPoint.Sample(ground, high.SEnd, groundY));
            foreach (var point in ground)
            {
                if (high.ContainsS(point.S))
                {
                    clearance = MathF.Min(clearance, high.GetYAt(point.S) - point.Y);
                }
            }

            shift = MathF.Max(shift, MathF.Min(Tier1Height - clearance, 0f));
        }

        return high with { Y = high.Y + shift, EndY = high.EndY + shift };
    }

    private static float GetSlopeEnd(
        float s, float height, PlatformDef[] relative, PlatformDef[] result, GroundPoint[] ground, float groundY)
    {
        for (var i = 0; i < relative.Length; i++)
        {
            var p = relative[i];
            if (!p.IsSlope && MathF.Abs(p.Y - height) < 0.001f && (p.SStart == s || p.SEnd == s))
            {
                return result[i].GetYAt(s);
            }
        }

        return GroundPoint.Sample(ground, s, groundY) + height;
    }
}
