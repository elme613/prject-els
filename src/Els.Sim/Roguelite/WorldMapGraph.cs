namespace Els.Sim;

/// <summary>
/// ワールド全体（1-1〜3-8 とエリアボスの25列）の、枝分かれする行き先の地図。線は交差せず、選んだノードから伸びる先だけへ進める。
/// 内容は種とステージだけで決まり、確保もしないので、どの時点からでも先読みできる。
/// </summary>
public static class WorldMapGraph
{
    /// <summary>1列に並ぶノードの最大数。</summary>
    public const int MaxLanes = 3;

    private const uint NodeSalt = 0x526F7574;
    private const uint EdgeSalt = 0x45646765;
    private const uint EdgePatternCount = 10;

    /// <summary>
    /// X-2〜X-6 から次のステージへの枝の全パターン。1行が1通りで、レーン 0・1・2 の接続先のビットを並べる。
    /// 出次数1〜2・非交差・孤立なしを満たす組み合わせは、この10通りだけ。
    /// （バイト列なら、最適化なしのビルドでも読むときに確保しない）
    /// </summary>
    private static ReadOnlySpan<byte> EdgePatterns =>
    [
        0b001, 0b010, 0b100,
        0b001, 0b010, 0b110,
        0b001, 0b110, 0b100,
        0b001, 0b001, 0b110,
        0b001, 0b011, 0b100,
        0b001, 0b011, 0b110,
        0b011, 0b100, 0b100,
        0b011, 0b010, 0b100,
        0b011, 0b010, 0b110,
        0b011, 0b110, 0b100,
    ];

    /// <summary>ステージに並ぶノードの種類を、レーンの順に書き込む。X-2〜X-7 は重複のない3種になる。</summary>
    /// <param name="isAreaBoss">エリアボスの列か。true なら <paramref name="chapter"/> と <paramref name="stage"/> は無視する。</param>
    /// <param name="destination">出力先。長さは <see cref="MaxLanes"/> 以上。返した数より後ろは変えない。</param>
    /// <returns>ノードの数（1 か 3）。</returns>
    public static int GetStageNodes(uint seed, int chapter, int stage, bool isAreaBoss, Span<NodeKind> destination)
    {
        if (isAreaBoss || !IsBranching(stage))
        {
            destination[0] = isAreaBoss ? NodeKind.AreaBoss
                : stage == RunRules.StagesPerChapter ? NodeKind.LargeBoss
                : NodeKind.Battle;
            return 1;
        }

        Span<NodeKind> pool = [NodeKind.Battle, NodeKind.EliteBoss, NodeKind.Rest, NodeKind.Event, NodeKind.Shop];
        var random = GetRandom(seed, NodeSalt, chapter, stage);
        for (var lane = 0; lane < MaxLanes; lane++)
        {
            var pick = lane + (int)(random % (uint)(pool.Length - lane));
            (pool[lane], pool[pick]) = (pool[pick], pool[lane]);
            random = UpgradeCatalog.Mix(random + 0x9E3779B9);
        }

        pool[..MaxLanes].CopyTo(destination);
        return MaxLanes;
    }

    /// <summary>ノードから次の列へ伸びる枝を、行き先のレーンのビット（0〜2）で返す。X-8 の先は次のチャプターかエリアボス。</summary>
    /// <returns>そのレーンにノードがなければ 0。</returns>
    public static byte GetOutgoingMask(uint seed, int chapter, int fromStage, int fromLane)
    {
        if (fromLane < 0 || fromLane >= (IsBranching(fromStage) ? MaxLanes : 1))
        {
            return 0;
        }

        return fromStage switch
        {
            1 => 0b111,
            >= 2 and <= RunRules.StagesPerChapter - 2 => EdgePatterns[((int)(GetRandom(seed, EdgeSalt, chapter, fromStage) % EdgePatternCount) * MaxLanes) + fromLane],
            _ => 0b001,
        };
    }

    private static bool IsBranching(int stage) => stage >= 2 && stage < RunRules.StagesPerChapter;

    private static uint GetRandom(uint seed, uint salt, int chapter, int stage) =>
        UpgradeCatalog.Mix(seed ^ UpgradeCatalog.Mix(salt + ((uint)chapter * 16u) + (uint)stage));
}
