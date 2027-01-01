namespace Els.Sim;

/// <summary>ワールドの種類。</summary>
public enum WorldId : byte
{
    /// <summary>森の古代遺跡。</summary>
    AncientRuins = 0,
}

/// <summary>ステージ1つの範囲・プレイヤーの開始位置・雑魚の配置。高さは、その位置で乗れる最も高い床へ合わせる。</summary>
public sealed record StageLayout(float MinS, float MaxS, float PlayerS, (float S, float Y)[] Minions);

/// <summary>ワールド1つの定義（不変）。地形の使い方・敵の性能・チャプターごとの伸びを持つ。</summary>
public sealed record WorldDef
{
    public required WorldId Id { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>X-1〜X-4 の通常戦・精鋭戦・特殊ノードの配置（短〜中距離）。</summary>
    public required StageLayout[] BattleLayouts { get; init; }

    /// <summary>X-5〜X-7 の通常戦・精鋭戦・特殊ノードの配置（X-1〜X-4 より長いマップ）。</summary>
    public required StageLayout[] LongBattleLayouts { get; init; }

    /// <summary>X-8 大型ボスの配置。</summary>
    public required StageLayout BossLayout { get; init; }
    public required float BossSpawnS { get; init; }

    public required StageLayout AreaBossLayout { get; init; }
    public required float AreaBossSpawnS { get; init; }

    public required FighterSpec Minion { get; init; }
    public required FighterSpec EliteBoss { get; init; }
    public required FighterSpec LargeBoss { get; init; }
    public required FighterSpec AreaBoss { get; init; }

    /// <summary>1チャプター進むごとに増える、最大HPの倍率。</summary>
    public float MinionHpPerChapter { get; init; } = 0.25f;
    public float BossHpPerChapter { get; init; } = 0.3f;

    /// <summary>1チャプター進むごとに増える、敵とボスのダウン中の被ダメージ軽減（<see cref="FighterSpec.DownDamageReduction"/>）。</summary>
    public float DownDamageReductionPerChapter { get; init; } = 0.1f;

    /// <summary>雑魚が精鋭の動き（攻撃の間隔が短い）になるチャプター。</summary>
    public int EliteAiFromChapter { get; init; } = 2;

    /// <summary>長いマップになる最初のステージ（X-5）。</summary>
    private const int LongBattleFromStage = 5;

    internal StageLayout GetLayout(int chapter, int stage, bool isAreaBoss) =>
        isAreaBoss ? AreaBossLayout
        : stage >= RunRules.StagesPerChapter ? BossLayout
        : stage >= LongBattleFromStage ? LongBattleLayouts[(chapter + stage - LongBattleFromStage - 1) % LongBattleLayouts.Length]
        : BattleLayouts[(chapter + stage - 2) % BattleLayouts.Length];

    /// <summary>そのノードに最初から出ている雑魚の数。精鋭戦も通常マップで湧く雑魚と同じ数が出る。</summary>
    internal int GetMinionCount(int chapter, int stage, NodeKind node) => node switch
    {
        NodeKind.Battle or NodeKind.EliteBoss => Math.Min(2 + (chapter - 1) + ((stage - 1) / 3), GetLayout(chapter, stage, false).Minions.Length),
        _ => 0,
    };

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

    internal FighterSpec GetMinionSpec(int chapter) => Scale(Minion, chapter, MinionHpPerChapter);

    internal FighterSpec GetBossSpec(int chapter, int stage, bool isAreaBoss) =>
        isAreaBoss ? AreaBoss
        : Scale(stage == RunRules.StagesPerChapter ? LargeBoss : EliteBoss, chapter, BossHpPerChapter);

    private FighterSpec Scale(FighterSpec spec, int chapter, float hpPerChapter) => spec with
    {
        MaxHp = (int)MathF.Round(spec.MaxHp * (1f + ((chapter - 1) * hpPerChapter))),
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
            // X-1〜X-4 用（全長 21m）
            BattleLayouts =
            [
                new(1f, 22f, 5f, [(12.5f, 0f), (16.5f, 0f), (10f, 2.3f)]),
                new(20f, 41f, 22f, [(29.5f, 0f), (34.5f, 0f), (26.5f, 2.3f)]),
                new(12f, 33f, 14f, [(21.5f, 0f), (26.5f, 0f), (24f, 2.3f)]),
            ],
            // X-5〜X-7 用（全長 32m：X-1〜X-4 より長い道中＋最奥に精鋭ボス配置スペース）
            LongBattleLayouts =
            [
                new(4f, 36f, 7f, [(15f, 0f), (22f, 0f), (28f, 2.3f)]),
                new(10f, 42f, 13f, [(21f, 0f), (28f, 0f), (34f, 2.3f)]),
                new(16f, 48f, 19f, [(27f, 0f), (34f, 0f), (40f, 2.3f)]),
            ],
            BossLayout = new(39f, 59f, 42f, [(49f, 0f)]),
            BossSpawnS = 53f,

            // 右端をボスの中心に合わせ、裏へ回り込んで挟まれないようにする。
            AreaBossLayout = new(39f, 53.5f, 42f, []),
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