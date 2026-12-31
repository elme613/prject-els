namespace Els.Sim;

/// <summary>
/// 4フロアのランの構成。フロアの範囲・敵の配置・評価の基準と、カードを反映した性能を持つ。
/// カードごとの性能は初めて使うときに作って覚えておくが、内容は引数だけで決まるので結果には影響しない（複数スレッドからの同時利用は不可）。
/// </summary>
public sealed class RunRules
{
    public const int FloorCount = 4;
    public const int EliteFloor = 3;
    public const int BossFloor = 4;

    // --- ファイターの枠。いない敵は FighterState.IsVanished の状態で置いておく ---
    public const int Player = 0;
    public const int FirstMinion = 1;
    public const int MinionCount = 3;
    public const int Boss = FirstMinion + MinionCount;
    public const int FighterCount = Boss + 1;

    /// <summary>恒久強化がないときの、1ラン中の引き直し回数。</summary>
    public const int BaseRerolls = 1;

    /// <summary>精鋭の最大HPの倍率。</summary>
    public const float EliteHpScale = 1.35f;

    /// <summary>精鋭フロアを突破したときに回復する、最大HPに対する割合（%）。</summary>
    public const int EliteClearHealPercent = 25;

    /// <summary>各フロアの範囲・プレイヤーの開始位置・雑魚の配置。高さは、その位置で乗れる最も高い床へ合わせる。</summary>
    private static readonly Floor[] Floors =
    [
        new(1f, 22f, 5f, [(13.5f, 0f), (17.5f, 0f)]),
        new(20f, 41f, 22f, [(30f, 0f), (35.5f, 0f), (25.5f, 2.3f)]),
        new(10f, 34f, 12f, [(20f, 0f), (25f, 0f), (30f, 0f)]),
        new(39f, 59f, 42f, []),
    ];

    internal const float BossSpawnS = 53f;

    private static readonly FighterSpec MinionSpec =
        FighterSpec.EnemyDefault with { VanishesOnDefeat = true, RespawnFrames = DungeonRules.VanishTicks };

    private static readonly FighterSpec EliteSpec =
        MinionSpec with { MaxHp = (int)MathF.Round(MinionSpec.MaxHp * EliteHpScale) };

    private readonly FighterSpec _playerSpec;
    private readonly LineMap[] _maps;

    /// <summary>取得カードごとの、各枠の性能。[0] は通常のフロア、[1] は精鋭フロア。</summary>
    private readonly Dictionary<ulong, FighterSpec[][]> _specs = [];

    /// <param name="map">ロックのない、ステージ全体の地形。</param>
    /// <param name="playerSpec">武器とスキル配置を決めた、ビルド補正前のプレイヤーの性能。</param>
    /// <param name="meta">出撃した時点の恒久強化。</param>
    public RunRules(LineMap map, FighterSpec playerSpec, MetaUpgrades meta = default)
    {
        Map = map;
        Meta = meta;

        // 敗北画面の間、倒れたまま起き上がらない。
        _playerSpec = playerSpec with { VanishesOnDefeat = true };
        _maps = Array.ConvertAll(Floors, f => map.WithBounds(f.MinS, f.MaxS));
    }

    /// <summary>ロックのない、ステージ全体の地形。</summary>
    public LineMap Map { get; }

    public MetaUpgrades Meta { get; }

    public WeaponKind Weapon => _playerSpec.Weapon;

    /// <summary>ラン開始時点の引き直し回数。</summary>
    public int StartingRerolls => BaseRerolls + Meta.RerollLevel;

    /// <summary>今のフロアと取得カードを反映した、各枠の性能。並びはプレイヤー・雑魚・ボス。</summary>
    public ReadOnlySpan<FighterSpec> GetSpecs(in RunState run)
    {
        if (!_specs.TryGetValue(run.Cards.Packed, out var specs))
        {
            var player = _playerSpec.ApplyBuild(BuildModifiers.Create(run.Cards, Meta));
            specs = [CreateSpecs(player, MinionSpec), CreateSpecs(player, EliteSpec)];
            _specs.Add(run.Cards.Packed, specs);
        }

        return specs[run.Floor == EliteFloor ? 1 : 0];
    }

    /// <summary>今のフロアの範囲に狭めた地形。</summary>
    public LineMap GetActiveMap(in RunState run) => _maps[run.Floor - 1];

    /// <summary>クリアタイム・最大コンボ・被ダメージを各3点で採点し、合計で評価を決める。</summary>
    public static DungeonRank CalculateRank(int elapsedTicks, int maxCombo, int damageTaken)
    {
        const int Second = FighterSim.TicksPerSecond;
        var score = Score(elapsedTicks <= 150 * Second, elapsedTicks <= 220 * Second, elapsedTicks <= 300 * Second)
            + Score(maxCombo >= 25, maxCombo >= 15, maxCombo >= 8)
            + Score(damageTaken <= 120, damageTaken <= 280, damageTaken <= 480);
        return score switch
        {
            >= 8 => DungeonRank.S,
            >= 5 => DungeonRank.A,
            >= 3 => DungeonRank.B,
            _ => DungeonRank.C,
        };

        static int Score(bool best, bool good, bool fair) => best ? 3 : good ? 2 : fair ? 1 : 0;
    }

    internal static float GetPlayerStartS(int floor) => Floors[floor - 1].PlayerS;

    /// <summary>そのフロアに最初から出ている敵。ボスは雑魚の枠を使わない。</summary>
    internal static ReadOnlySpan<(float S, float Y)> GetMinionSpawns(int floor) => Floors[floor - 1].Minions;

    private static FighterSpec[] CreateSpecs(FighterSpec player, FighterSpec minion) =>
        [player, minion, minion, minion, FighterSpec.BossDefault];

    private sealed record Floor(float MinS, float MaxS, float PlayerS, (float S, float Y)[] Minions);
}
