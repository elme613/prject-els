namespace Els.Sim;

/// <summary>
/// 1ワールドを踏破するラン（1-1〜8-4 とエリアボス）の構成。ステージの範囲・敵の配置・評価の基準と、カードを反映した性能を持つ。
/// カードごとの性能は初めて使うときに作って覚えておくが、内容は引数だけで決まるので結果には影響しない（複数スレッドからの同時利用は不可）。
/// </summary>
public sealed class RunRules
{
    public const int ChapterCount = 8;
    public const int StagesPerChapter = 4;

    /// <summary>ルート分岐で行き先を選ぶステージ（X-2）。</summary>
    public const int RouteStage = 2;

    /// <summary>中型精鋭ボスのステージ（X-3）。</summary>
    public const int EliteStage = 3;

    /// <summary>通し番号で数えたステージの総数。最後の1つはエリアボス。</summary>
    public const int FloorCount = (ChapterCount * StagesPerChapter) + 1;

    // --- ファイターの枠。いない敵は FighterState.IsVanished の状態で置いておく ---
    public const int Player = 0;
    public const int FirstMinion = 1;
    public const int MinionCount = 3;
    public const int Boss = FirstMinion + MinionCount;
    public const int FighterCount = Boss + 1;

    /// <summary>恒久強化がないときの、1ラン中の引き直し回数。</summary>
    public const int BaseRerolls = 1;

    /// <summary>突破した後、次へ進むまでの WIPEOUT 演出のティック数。</summary>
    public const int WipeoutTicks = 54;

    /// <summary>精鋭ボス（X-3）を突破したときに回復する、最大HPに対する割合（%）。</summary>
    public const int EliteClearHealPercent = 25;

    /// <summary>休憩で回復する、最大HPに対する割合（%）。</summary>
    public const int RestHealPercent = 30;

    /// <summary>イベントで得るシャード。</summary>
    public const int EventShards = 15;

    /// <summary>ルート分岐に並ぶ行き先の最大数。</summary>
    public const int MaxRoutes = 3;

    private readonly FighterSpec _playerSpec;

    /// <summary>ステージごとの地形と、敵（雑魚・ボス）の性能。並びは通し番号の順。</summary>
    private readonly LineMap[] _maps = new LineMap[FloorCount];
    private readonly (FighterSpec Minion, FighterSpec Boss)[] _enemies = new (FighterSpec, FighterSpec)[FloorCount];

    /// <summary>取得カードごとの、各ステージ・各枠の性能。</summary>
    private readonly Dictionary<ulong, FighterSpec[][]> _specs = [];

    /// <summary>シードとフロア番号ごとにプロシージャル生成した足場付きマップのキャッシュ。</summary>
    private readonly Dictionary<(uint Seed, int Floor), LineMap> _generatedMaps = [];

    /// <param name="map">ロックのない、ステージ全体の地形。</param>
    /// <param name="playerSpec">武器とスキル配置を決めた、ビルド補正前のプレイヤーの性能。</param>
    /// <param name="meta">出撃した時点の恒久強化。</param>
    public RunRules(LineMap map, FighterSpec playerSpec, MetaUpgrades meta = default, WorldId world = WorldId.AncientRuins)
    {
        Map = map;
        Meta = meta;
        World = WorldCatalog.Get(world);

        // 敗北画面の間、倒れたまま起き上がらない。
        _playerSpec = playerSpec with { VanishesOnDefeat = true };
        for (var floor = 1; floor <= FloorCount; floor++)
        {
            var (chapter, stage, isAreaBoss) = FromFloor(floor);
            var layout = World.GetLayout(chapter, stage, isAreaBoss);
            _maps[floor - 1] = map.WithBounds(layout.MinS, layout.MaxS);
            _enemies[floor - 1] = (World.GetMinionSpec(chapter), World.GetBossSpec(chapter, stage, isAreaBoss));
        }
    }

    /// <summary>ロックのない、ステージ全体の地形。</summary>
    public LineMap Map { get; }

    public MetaUpgrades Meta { get; }

    public WorldDef World { get; }

    public WeaponKind Weapon => _playerSpec.Weapon;

    /// <summary>ラン開始時点の引き直し回数。</summary>
    public int StartingRerolls => BaseRerolls + Meta.RerollLevel;

    /// <summary>通し番号（1〜<see cref="FloorCount"/>）。エリアボスは <see cref="FloorCount"/>。</summary>
    public static int ToFloor(int chapter, int stage, bool isAreaBoss) =>
        isAreaBoss ? FloorCount : ((chapter - 1) * StagesPerChapter) + stage;

    /// <summary>通し番号から戻す。エリアボスは 8-4 の続きとして扱う。</summary>
    public static (int Chapter, int Stage, bool IsAreaBoss) FromFloor(int floor) => floor >= FloorCount
        ? (ChapterCount, StagesPerChapter, true)
        : (((floor - 1) / StagesPerChapter) + 1, ((floor - 1) % StagesPerChapter) + 1, false);

    /// <summary>「1-1」〜「8-4」、または「AREA BOSS」。</summary>
    public static string GetStageLabel(int chapter, int stage, bool isAreaBoss = false) =>
        isAreaBoss ? "AREA BOSS" : $"{chapter}-{stage}";

    /// <summary>通し番号の表示名。</summary>
    public static string GetFloorLabel(int floor)
    {
        var (chapter, stage, isAreaBoss) = FromFloor(floor);
        return GetStageLabel(chapter, stage, isAreaBoss);
    }

    /// <summary>今のステージと取得カードを反映した、各枠の性能。並びはプレイヤー・雑魚・ボス。</summary>
    public ReadOnlySpan<FighterSpec> GetSpecs(in RunState run)
    {
        if (!_specs.TryGetValue(run.Cards.Packed, out var specs))
        {
            var player = _playerSpec.ApplyBuild(BuildModifiers.Create(run.Cards, Meta));
            specs = Array.ConvertAll(_enemies, e => new[] { player, e.Minion, e.Minion, e.Minion, e.Boss });
            _specs.Add(run.Cards.Packed, specs);
        }

        return specs[run.Floor - 1];
    }

    /// <summary>指定したステージでのプレイヤー開始位置(s)。分岐先の事前生成で論理座標を合わせるために使う。</summary>
    public float GetPlayerStartS(int chapter, int stage, bool isAreaBoss = false) =>
        World.GetLayout(chapter, stage, isAreaBoss).PlayerS;

    /// <summary>今のステージの範囲とシードからプロシージャルに足場を生成した地形。</summary>
    public LineMap GetActiveMap(in RunState run)
    {
        var key = (run.Seed, run.Floor);
        if (!_generatedMaps.TryGetValue(key, out var generated))
        {
            var baseMap = _maps[run.Floor - 1];
            var (_, stage, isAreaBoss) = FromFloor(run.Floor);
            var isBossStage = isAreaBoss || stage >= StagesPerChapter;
            var platforms = PlatformGenerator.GenerateWithSplit(
                run.Seed, run.Floor, baseMap.MinS, baseMap.MaxS, baseMap.GroundY, isBossStage, isAreaBoss, out var midSplit);
            generated = baseMap.WithPlatforms(platforms, midSplit);
            _generatedMaps.Add(key, generated);
        }

        return generated;
    }

    /// <summary>上ルート分岐からシームレスに接続したステージ用に、着陸デッキ＋下り坂を含めた足場でそのフロアのマップを上書きする。</summary>
    public LineMap SetStagePlatforms(uint seed, int floor, IReadOnlyList<PlatformDef> platforms, MidSplitDef? midSplit = null)
    {
        var updated = _maps[floor - 1].WithPlatforms(platforms, midSplit);
        _generatedMaps[(seed, floor)] = updated;
        return updated;
    }

    /// <summary>クリアタイム・最大コンボ・被ダメージを各3点で採点し、合計で評価を決める。</summary>
    public static DungeonRank CalculateRank(int elapsedTicks, int maxCombo, int damageTaken)
    {
        const int Minute = 60 * FighterSim.TicksPerSecond;
        var score = Score(elapsedTicks <= 20 * Minute, elapsedTicks <= 30 * Minute, elapsedTicks <= 40 * Minute)
            + Score(maxCombo >= 25, maxCombo >= 15, maxCombo >= 8)
            + Score(damageTaken <= 1000, damageTaken <= 2300, damageTaken <= 4000);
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
