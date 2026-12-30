namespace Els.Sim;

/// <summary>ダンジョンの構成（不変）。エリアの範囲・敵の配置・評価の基準と、各ファイター枠の性能を持つ。</summary>
public sealed class DungeonRules
{
    /// <summary>一緒に挑める人数の上限。</summary>
    public const int MaxPlayers = 4;

    // --- 1人用のファイターの枠。ウェーブごとに増減させず、いない敵は FighterState.IsVanished の状態で置いておく。
    // --- 複数人では敵の枠が人数分だけ後ろへずれるので、BossIndex などのプロパティを使う ---
    public const int Player = 0;
    public const int FirstMinion = 1;
    public const int MinionCount = 3;
    public const int Boss = FirstMinion + MinionCount;
    public const int FighterCount = Boss + 1;

    // --- エリアの範囲と、次の戦闘が始まる位置 ---
    public const float Area1MinS = 1f;
    public const float Area1MaxS = 22f;
    public const float Wave2TriggerS = 23f;
    public const float Area2MinS = 20f;
    public const float Area2MaxS = 41f;
    public const float BossTriggerS = 42f;
    public const float BossAreaMinS = 39f;
    public const float BossSpawnS = 53f;

    public const int BossIntroTicks = 60;

    /// <summary>複数人で始めるときの、隣のプレイヤーとの間隔。</summary>
    public const float PlayerSpacing = 1.2f;

    /// <summary>撃破された敵が、倒れてから消えるまでのティック数。</summary>
    public const int VanishTicks = 45;

    /// <summary>雑魚の配置（s, 高さ）。高さは、その位置で乗れる最も高い床へ合わせる。</summary>
    private static readonly (float S, float Y)[] Wave1Spawns = [(13.5f, 0f), (17.5f, 0f)];
    private static readonly (float S, float Y)[] Wave2Spawns = [(30f, 0f), (35.5f, 0f), (25.5f, 2.3f)];

    private readonly FighterSpec[] _specs;
    private readonly LineMap[] _lockedMaps;

    /// <summary>1人用の構成を作る。</summary>
    /// <param name="map">ロックのない、ステージ全体の地形。</param>
    public DungeonRules(LineMap map, FighterSpec playerSpec)
        : this(map, new ReadOnlySpan<FighterSpec>(in playerSpec))
    {
    }

    /// <summary>1〜<see cref="MaxPlayers"/> 人用の構成を作る。</summary>
    /// <param name="map">ロックのない、ステージ全体の地形。</param>
    /// <param name="playerSpecs">各プレイヤーの性能。長さがそのまま人数になる。</param>
    public DungeonRules(LineMap map, ReadOnlySpan<FighterSpec> playerSpecs)
    {
        if (playerSpecs.Length is < 1 or > MaxPlayers)
        {
            throw new ArgumentException($"プレイヤーは 1〜{MaxPlayers} 人である必要があります: {playerSpecs.Length}", nameof(playerSpecs));
        }

        Map = map;
        PlayerCount = playerSpecs.Length;

        // プレイヤーは敗北画面の間や、仲間が戦っている間、倒れたまま起き上がらない。
        _specs = new FighterSpec[TotalFighterCount];
        Array.Fill(_specs, FighterSpec.EnemyDefault with { VanishesOnDefeat = true, RespawnFrames = VanishTicks });
        for (var i = 0; i < playerSpecs.Length; i++)
        {
            _specs[i] = playerSpecs[i] with { VanishesOnDefeat = true };
        }

        _specs[BossIndex] = FighterSpec.BossDefault;

        // ステップ中に確保しないよう、起こり得る範囲をすべて先に作っておく。
        _lockedMaps =
        [
            map.WithBounds(Area1MinS, Area1MaxS),
            map.WithBounds(Area1MinS, Area2MaxS),
            map.WithBounds(Area2MinS, Area2MaxS),
            map.WithBounds(Area2MinS, map.MaxS),
            map.WithBounds(BossAreaMinS, map.MaxS),
        ];
    }

    /// <summary>ロックのない、ステージ全体の地形。</summary>
    public LineMap Map { get; }

    /// <summary>プレイヤーの人数。プレイヤーの枠は 0 から始まる。</summary>
    public int PlayerCount { get; }

    /// <summary>最初の雑魚の枠。1人用では <see cref="FirstMinion"/> と同じ。</summary>
    public int FirstMinionIndex => PlayerCount;

    /// <summary>ボスの枠。1人用では <see cref="Boss"/> と同じ。</summary>
    public int BossIndex => FirstMinionIndex + MinionCount;

    /// <summary>全ファイターの枠の数。1人用では <see cref="FighterCount"/> と同じ。</summary>
    public int TotalFighterCount => BossIndex + 1;

    /// <summary>各枠の性能。並びはプレイヤー・雑魚・ボス。</summary>
    public ReadOnlySpan<FighterSpec> Specs => _specs;

    /// <summary>今のエリアロックを反映した地形。</summary>
    public LineMap GetActiveMap(in DungeonState state)
    {
        foreach (var map in _lockedMaps)
        {
            if (map.MinS == state.ActiveMinS && map.MaxS == state.ActiveMaxS)
            {
                return map;
            }
        }

        throw new ArgumentException($"エリアの範囲が不正です: {state.ActiveMinS}..{state.ActiveMaxS}");
    }

    /// <summary>その段階に入ったときの移動範囲。決着の段階では、直前の範囲を保つので呼ばない。</summary>
    internal LineMap GetLockedMap(DungeonPhase phase) => phase switch
    {
        DungeonPhase.Wave1 => _lockedMaps[0],
        DungeonPhase.GoToWave2 => _lockedMaps[1],
        DungeonPhase.Wave2 => _lockedMaps[2],
        DungeonPhase.GoToBoss => _lockedMaps[3],
        DungeonPhase.BossIntro or DungeonPhase.BossFight => _lockedMaps[4],
        _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, null),
    };

    internal static ReadOnlySpan<(float S, float Y)> GetMinionSpawns(DungeonPhase phase) => phase switch
    {
        DungeonPhase.Wave1 => Wave1Spawns,
        DungeonPhase.Wave2 => Wave2Spawns,
        _ => [],
    };

    /// <summary>クリアタイム・最大コンボ・被ダメージを各3点で採点し、合計で評価を決める。</summary>
    public static DungeonRank CalculateRank(int elapsedTicks, int maxCombo, int damageTaken)
    {
        var score = Score(elapsedTicks <= 75 * FighterSim.TicksPerSecond, elapsedTicks <= 120 * FighterSim.TicksPerSecond, elapsedTicks <= 180 * FighterSim.TicksPerSecond)
            + Score(maxCombo >= 25, maxCombo >= 15, maxCombo >= 8)
            + Score(damageTaken <= 60, damageTaken <= 150, damageTaken <= 250);
        return score switch
        {
            >= 8 => DungeonRank.S,
            >= 5 => DungeonRank.A,
            >= 3 => DungeonRank.B,
            _ => DungeonRank.C,
        };

        static int Score(bool best, bool good, bool fair) => best ? 3 : good ? 2 : fair ? 1 : 0;
    }
}
