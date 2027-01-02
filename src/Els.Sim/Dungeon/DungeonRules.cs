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
    public const int SoloMinionCount = 3;
    public const int Boss = FirstMinion + SoloMinionCount;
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

    /// <summary>複数人で挑むとき、敵の数とHPに掛ける、1人あたりの倍率。</summary>
    public const float CoopScalePerPlayer = 1.5f;

    /// <summary>複数人のとき、エリアの左端から、雑魚を置き始める位置までの距離。入ってきたプレイヤーの立つ場所を空けておく。</summary>
    private const float Wave1Entrance = 9.5f;
    private const float Wave2Entrance = 5f;

    /// <summary>1人用の雑魚の配置（s, 高さ）。高さは、その位置で乗れる最も高い床へ合わせる。</summary>
    private static readonly (float S, float Y)[] Wave1Spawns = [(13.5f, 0f), (17.5f, 0f)];
    private static readonly (float S, float Y)[] Wave2Spawns = [(30f, 0f), (35.5f, 0f), (25.5f, 2.3f)];

    private readonly FighterSpec[] _specs;
    private readonly LineMap[] _lockedMaps;
    private readonly (float S, float Y)[] _wave1Spawns;
    private readonly (float S, float Y)[] _wave2Spawns;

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
        MinionCount = GetMaxMinionCount(PlayerCount);
        _wave1Spawns = PlayerCount == 1
            ? Wave1Spawns
            : SpreadSpawns(Area1MinS + Wave1Entrance, Area1MaxS, ScaleByPlayers(Wave1Spawns.Length, PlayerCount));
        _wave2Spawns = PlayerCount == 1
            ? Wave2Spawns
            : SpreadSpawns(Area2MinS + Wave2Entrance, Area2MaxS, ScaleByPlayers(Wave2Spawns.Length, PlayerCount));

        // プレイヤーは敗北画面の間や、仲間が戦っている間、倒れたまま起き上がらない。
        _specs = new FighterSpec[TotalFighterCount];
        Array.Fill(_specs, FighterSpec.EnemyDefault with
        {
            MaxHp = ScaleByPlayers(FighterSpec.EnemyDefault.MaxHp, PlayerCount),
            VanishesOnDefeat = true,
            RespawnFrames = VanishTicks,
        });
        for (var i = 0; i < playerSpecs.Length; i++)
        {
            _specs[i] = playerSpecs[i] with { VanishesOnDefeat = true };
        }

        _specs[BossIndex] = FighterSpec.BossDefault with { MaxHp = ScaleByPlayers(FighterSpec.BossDefault.MaxHp, PlayerCount) };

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

    /// <summary>雑魚の枠の数。最も多いウェーブの数に合わせるので、人数が多いほど増える。</summary>
    public int MinionCount { get; }

    /// <summary>最初の雑魚の枠。1人用では <see cref="FirstMinion"/> と同じ。</summary>
    public int FirstMinionIndex => PlayerCount;

    /// <summary>ボスの枠。1人用では <see cref="Boss"/> と同じ。</summary>
    public int BossIndex => FirstMinionIndex + MinionCount;

    /// <summary>全ファイターの枠の数。1人用では <see cref="FighterCount"/> と同じ。</summary>
    public int TotalFighterCount => BossIndex + 1;

    /// <summary>各枠の性能。並びはプレイヤー・雑魚・ボス。</summary>
    public ReadOnlySpan<FighterSpec> Specs => _specs;

    /// <summary>敵の数とHPに掛ける倍率。1人なら 1、複数人なら 人数 × <see cref="CoopScalePerPlayer"/>。</summary>
    public static float GetEnemyScale(int playerCount) => playerCount > 1 ? playerCount * CoopScalePerPlayer : 1f;

    /// <summary>その人数で必要になる、雑魚の枠の数。</summary>
    public static int GetMaxMinionCount(int playerCount) => ScaleByPlayers(SoloMinionCount, playerCount);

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

    internal ReadOnlySpan<(float S, float Y)> GetMinionSpawns(DungeonPhase phase) => phase switch
    {
        DungeonPhase.Wave1 => _wave1Spawns,
        DungeonPhase.Wave2 => _wave2Spawns,
        _ => [],
    };

    private static int ScaleByPlayers(int value, int playerCount) =>
        (int)MathF.Round(value * GetEnemyScale(playerCount), MidpointRounding.AwayFromZero);

    /// <summary>範囲を人数分に等分し、それぞれの中央へ1体ずつ置く。3体に1体は、1段目の足場があればその上へ出す。</summary>
    private static (float S, float Y)[] SpreadSpawns(float minS, float maxS, int count)
    {
        var spawns = new (float S, float Y)[count];
        for (var i = 0; i < count; i++)
        {
            spawns[i] = (minS + ((i + 0.5f) * (maxS - minS) / count), i % 3 == 2 ? PlatformGenerator.Tier1Height : 0f);
        }

        return spawns;
    }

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
