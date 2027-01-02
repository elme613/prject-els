namespace Els.Sim;

/// <summary>ワールドの種類。</summary>
public enum WorldId : byte
{
    /// <summary>森の古代遺跡。</summary>
    AncientRuins = 0,
}

/// <summary>ステージ1つの範囲と、プレイヤーの開始位置。</summary>
public readonly record struct StageLayout(float MinS, float MaxS, float PlayerS);

/// <summary>チャプター1つ分の、戦闘ステージ（X-1〜X-7）の規模。</summary>
/// <param name="ShortLength">X-1〜X-4 の長さ(m)。</param>
/// <param name="LongLength">X-5〜X-7 の長さ(m)。</param>
/// <param name="FirstMinions">X-1 の雑魚の数。</param>
/// <param name="LastMinions">X-7 の雑魚の数。その間は、ステージが進むごとに段階的に増える。</param>
public sealed record ChapterScale(float ShortLength, float LongLength, int FirstMinions, int LastMinions);

/// <summary>ワールド1つの定義（不変）。地形の使い方・敵の性能・チャプターごとの伸びを持つ。</summary>
public sealed record WorldDef
{
    public required WorldId Id { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>チャプターごとの戦闘ステージの規模。並びはチャプターの順。</summary>
    public required ChapterScale[] Chapters { get; init; }

    /// <summary>X-8 大型ボスの配置。</summary>
    public required StageLayout BossLayout { get; init; }
    public required float BossSpawnS { get; init; }

    public required StageLayout AreaBossLayout { get; init; }
    public required float AreaBossSpawnS { get; init; }

    public required FighterSpec Minion { get; init; }
    public required FighterSpec EliteBoss { get; init; }
    public required FighterSpec LargeBoss { get; init; }
    public required FighterSpec AreaBoss { get; init; }

    /// <summary>1フロア（通し番号）進むごとに増える、雑魚と、精鋭・大型ボスの最大HPの倍率。エリアボスには掛けない。</summary>
    public float MinionHpPerFloor { get; init; } = 0.04f;
    public float BossHpPerFloor { get; init; } = 0.04f;

    /// <summary>1チャプター進むごとに増える、敵とボスのダウン中の被ダメージ軽減（<see cref="FighterSpec.DownDamageReduction"/>）。</summary>
    public float DownDamageReductionPerChapter { get; init; } = 0.1f;

    /// <summary>雑魚が精鋭の動き（攻撃の間隔が短い）になるチャプター。</summary>
    public int EliteAiFromChapter { get; init; } = 2;

    /// <summary>長いマップになる最初のステージ（X-5）。</summary>
    private const int LongBattleFromStage = 5;

    /// <summary>戦闘ステージを置ける範囲。表示側のラインの全長(約60m)に、両端の壁まで収める。</summary>
    private const float BattleMinS = 1f;
    private const float BattleMaxS = 58f;

    /// <summary>戦闘ステージの左端から、プレイヤーの開始位置までの距離。</summary>
    private const float EntranceMargin = 4f;

    /// <summary>雑魚を置かない、開始位置の先・ステージの奥の端・ボスの手前の幅。</summary>
    private const float EntranceClearance = 5f;
    private const float ExitClearance = 1f;
    private const float BossClearance = 1.5f;

    internal StageLayout GetLayout(int chapter, int stage, bool isAreaBoss)
    {
        if (isAreaBoss)
        {
            return AreaBossLayout;
        }

        if (stage >= RunRules.StagesPerChapter)
        {
            return BossLayout;
        }

        // 同じ長さが続いても景色が変わるよう、ライン上の左寄り・中央・右寄りを順に使う。
        var scale = Chapters[chapter - 1];
        var length = stage >= LongBattleFromStage ? scale.LongLength : scale.ShortLength;
        var minS = BattleMinS + ((BattleMaxS - BattleMinS - length) * 0.5f * ((chapter + stage - 2) % 3));
        return new StageLayout(minS, minS + length, minS + EntranceMargin);
    }

    /// <summary>そのノードに最初から出ている雑魚の数（<see cref="RunRules.MinionCount"/> 以下）。精鋭戦も通常マップで湧く雑魚と同じ数が出る。</summary>
    internal int GetMinionCount(int chapter, int stage, NodeKind node)
    {
        if (node is not (NodeKind.Battle or NodeKind.EliteBoss))
        {
            return 0;
        }

        const int lastBattleStage = RunRules.StagesPerChapter - 1;
        var scale = Chapters[chapter - 1];
        return scale.FirstMinions + ((scale.LastMinions - scale.FirstMinions) * (stage - 1) / (lastBattleStage - 1));
    }

    /// <summary>
    /// 雑魚の出現位置と、地面からの高さ。入口の先から奥まで等間隔に散らし、3体に1体は1段目の足場へ出す。
    /// 実際の高さは、その位置で乗れる最も高い床へ合わせる。
    /// </summary>
    /// <param name="index">雑魚の番号（0 〜 <see cref="GetMinionCount"/> - 1）。</param>
    internal (float S, float Height) GetMinionSpawn(int chapter, int stage, NodeKind node, int index)
    {
        var layout = GetLayout(chapter, stage, false);
        var from = layout.PlayerS + EntranceClearance;
        var to = node == NodeKind.EliteBoss
            ? GetBossSpawnS(chapter, stage, false, node) - BossClearance
            : layout.MaxS - ExitClearance;
        var spacing = (to - from) / GetMinionCount(chapter, stage, node);
        return (from + ((index + 0.5f) * spacing), index % 3 == 2 ? PlatformGenerator.Tier1Height : 0f);
    }

    /// <summary>ボスの出現位置。精鋭ボスは基本的にそのマップの一番奥へ配置する。</summary>
    internal float GetBossSpawnS(int chapter, int stage, bool isAreaBoss, NodeKind node)
    {
        if (isAreaBoss || node == NodeKind.AreaBoss)
        {
            return AreaBossSpawnS;
        }

        if (node == NodeKind.LargeBoss)
        {
            return BossSpawnS;
        }

        var layout = GetLayout(chapter, stage, false);
        return MathF.Max(layout.PlayerS + 6f, layout.MaxS - 3.2f);
    }

    internal FighterSpec GetMinionSpec(int chapter, int stage) => Scale(Minion, chapter, stage, MinionHpPerFloor);

    internal FighterSpec GetBossSpec(int chapter, int stage, bool isAreaBoss) =>
        isAreaBoss ? AreaBoss
        : Scale(stage == RunRules.StagesPerChapter ? LargeBoss : EliteBoss, chapter, stage, BossHpPerFloor);

    private FighterSpec Scale(FighterSpec spec, int chapter, int stage, float hpPerFloor) => spec with
    {
        MaxHp = (int)MathF.Round(spec.MaxHp * (1f + ((RunRules.ToFloor(chapter, stage, false) - 1) * hpPerFloor))),
        DownDamageReduction = spec.DownDamageReduction + ((chapter - 1) * DownDamageReductionPerChapter),
    };
}

/// <summary>全ワールドの一覧。ワールドを増やすときは、<see cref="WorldId"/> とここに足す。</summary>
public static class WorldCatalog
{
    /// <summary>並びは <see cref="WorldId"/> の順。</summary>
    private static readonly WorldDef[] Worlds =
    [
        new()
        {
            Id = WorldId.AncientRuins,
            DisplayName = "森の古代遺跡",
            Chapters =
            [
                new(ShortLength: 20f, LongLength: 28f, FirstMinions: 2, LastMinions: 4),
                new(ShortLength: 30f, LongLength: 40f, FirstMinions: 3, LastMinions: 5),
                new(ShortLength: 42f, LongLength: 52f, FirstMinions: 4, LastMinions: 7),
            ],
            BossLayout = new(39f, 59f, 42f),
            BossSpawnS = 53f,

            // 右端をボスの中心に合わせ、裏へ回り込んで挟まれないようにする。
            AreaBossLayout = new(39f, 53.5f, 42f),
            AreaBossSpawnS = 53.5f,
            Minion = FighterSpec.EnemyDefault with { VanishesOnDefeat = true, RespawnFrames = DungeonRules.VanishTicks },
            EliteBoss = FighterSpec.BossDefault,
            LargeBoss = FighterSpec.LargeBossDefault,
            AreaBoss = FighterSpec.AreaBossDefault with { DownDamageReduction = 0.5f },
        },
    ];

    public static IReadOnlyList<WorldDef> All { get; } = Array.AsReadOnly(Worlds);

    public static WorldDef Get(WorldId id) =>
        (int)id < Worlds.Length ? Worlds[(int)id] : throw new ArgumentOutOfRangeException(nameof(id), id, null);
}