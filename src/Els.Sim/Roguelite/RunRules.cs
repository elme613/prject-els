using System.Numerics;

namespace Els.Sim;

/// <summary>
/// 1ワールドを踏破するラン（1-1〜3-8 とエリアボス）の構成。ステージの範囲・敵の配置・評価の基準と、カードを反映した性能を持つ。
/// カードごとの性能は初めて使うときに作って覚えておくが、内容は引数だけで決まるので結果には影響しない（複数スレッドからの同時利用は不可）。
/// </summary>
public sealed class RunRules
{
    public const int ChapterCount = 3;
    public const int StagesPerChapter = 8;

    /// <summary>通し番号で数えたステージの総数。最後の1つはエリアボス。</summary>
    public const int FloorCount = (ChapterCount * StagesPerChapter) + 1;

    // --- ファイターの枠。いない敵は FighterState.IsVanished の状態で置いておく ---
    public const int Player = 0;
    public const int FirstMinion = 1;

    /// <summary>雑魚の枠の数。最も多いステージ（3-7）の数より余裕を持たせる。</summary>
    public const int MinionCount = 8;
    public const int Boss = FirstMinion + MinionCount;
    public const int FighterCount = Boss + 1;

    /// <summary>恒久強化がないときの、1ラン中の引き直し回数。</summary>
    public const int BaseRerolls = 1;

    /// <summary>突破した後、次へ進むまでの WIPEOUT 演出のティック数。</summary>
    public const int WipeoutTicks = 54;

    /// <summary>精鋭ボスを突破したときに回復する、最大HPに対する割合（%）。</summary>
    public const int EliteClearHealPercent = 25;

    /// <summary>イベントで得るシャード。</summary>
    public const int EventShards = 15;

    // --- 突破報酬のコイン。基本額に、チャプター1つごとの増加額を足す ---
    public const int BattleCoins = 15;
    public const int BattleCoinsPerChapter = 5;
    public const int EliteCoins = 30;
    public const int EliteCoinsPerChapter = 10;

    /// <summary>大型ボスとエリアボスのコイン。</summary>
    public const int LargeBossCoins = 45;
    public const int LargeBossCoinsPerChapter = 15;

    /// <summary>空き枠がないときに、カード選択へ未習得スキルが混ざる確率（%）。空き枠があれば必ず1枠に並ぶ。</summary>
    public const int SkillDraftPercent = 50;

    /// <summary>カードの抽選と同じ並びにならないようにする値。</summary>
    private const uint SkillDraftSeedSalt = 0x534B494C;

    private readonly FighterSpec _playerSpec;

    /// <summary><see cref="RunState.SecondaryClass"/> ごとの、2つ目の職業のスキルを加えたスキル表。</summary>
    private readonly SkillTable[] _skills;

    /// <summary>ステージごとの地形と、敵（雑魚・ボス）の性能。並びは通し番号の順。</summary>
    private readonly LineMap[] _maps = new LineMap[FloorCount];
    private readonly (FighterSpec Minion, FighterSpec Boss)[] _enemies = new (FighterSpec, FighterSpec)[FloorCount];

    /// <summary>取得カード・2つ目の職業・スキル強化・スキル配置ごとの、各ステージ・各枠の性能。</summary>
    private readonly Dictionary<(ulong Cards, uint ClassBuild, RunSkillSlots Skills), FighterSpec[][]> _specs = [];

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
        StartingSkills = GetStartingSkills(playerSpec);
        _skills =
        [
            playerSpec.Skills,
            .. Enum.GetValues<WeaponKind>().Select(secondary => secondary == playerSpec.Weapon
                ? playerSpec.Skills
                : playerSpec.Skills.WithSubClass(SkillTable.ForWeapon(secondary))),
        ];
        for (var floor = 1; floor <= FloorCount; floor++)
        {
            var (chapter, stage, isAreaBoss) = FromFloor(floor);
            var layout = World.GetLayout(chapter, stage, isAreaBoss);
            _maps[floor - 1] = map.WithBounds(layout.MinS, layout.MaxS);
            _enemies[floor - 1] = (World.GetMinionSpec(chapter, stage), World.GetBossSpec(chapter, stage, isAreaBoss));
        }
    }

    /// <summary>ロックのない、ステージ全体の地形。</summary>
    public LineMap Map { get; }

    public MetaUpgrades Meta { get; }

    public WorldDef World { get; }

    public WeaponKind Weapon => _playerSpec.Weapon;

    /// <summary>最初の職業のスキル一覧。未習得のものも含む。</summary>
    public IReadOnlyList<SkillDef> PrimarySkillPool => _playerSpec.Skills.Pool;

    /// <summary>ラン開始時点で習得し、枠に入れているスキル。</summary>
    public RunSkillSlots StartingSkills { get; }

    /// <summary>
    /// 今のランで習得できるスキルの一覧。未習得のものも含む。別の職業へ転職していれば、<see cref="PrimarySkillPool"/> の後ろに
    /// 2つ目の職業のスキルが続く。同じ職業を重ねたときは増えない。
    /// </summary>
    public IReadOnlyList<SkillDef> GetSkillPool(in RunState run) => _skills[run.SecondaryClass].Pool;

    /// <summary>ラン開始時点の引き直し回数。</summary>
    public int StartingRerolls => BaseRerolls + Meta.RerollLevel;

    /// <summary>通し番号（1〜<see cref="FloorCount"/>）。エリアボスは <see cref="FloorCount"/>。</summary>
    public static int ToFloor(int chapter, int stage, bool isAreaBoss) =>
        isAreaBoss ? FloorCount : ((chapter - 1) * StagesPerChapter) + stage;

    /// <summary>通し番号から戻す。エリアボスは 3-8 の続きとして扱う。</summary>
    public static (int Chapter, int Stage, bool IsAreaBoss) FromFloor(int floor) => floor >= FloorCount
        ? (ChapterCount, StagesPerChapter, true)
        : (((floor - 1) / StagesPerChapter) + 1, ((floor - 1) % StagesPerChapter) + 1, false);

    /// <summary>「1-1」〜「3-8」、または「AREA BOSS」。</summary>
    public static string GetStageLabel(int chapter, int stage, bool isAreaBoss = false) =>
        isAreaBoss ? "AREA BOSS" : $"{chapter}-{stage}";

    /// <summary>通し番号の表示名。</summary>
    public static string GetFloorLabel(int floor)
    {
        var (chapter, stage, isAreaBoss) = FromFloor(floor);
        return GetStageLabel(chapter, stage, isAreaBoss);
    }

    /// <summary>今のステージと、取得カード・2つ目の職業・スキル強化・スキル配置を反映した、各枠の性能。並びはプレイヤー・雑魚・ボス。</summary>
    public ReadOnlySpan<FighterSpec> GetSpecs(in RunState run)
    {
        var classBuild = run.SecondaryClass | ((uint)run.SkillLevel0 << 8) | ((uint)run.SkillLevel1 << 12)
            | ((uint)run.SkillLevel2 << 16) | ((uint)run.SkillLevel3 << 20);
        var key = (run.Cards.Packed, classBuild, run.SkillSlots);
        if (!_specs.TryGetValue(key, out var specs))
        {
            var player = (_playerSpec with { Skills = _skills[run.SecondaryClass].Rearranged(run.SkillSlots) }).ApplyBuild(BuildModifiers.Create(run, Weapon, Meta));
            specs = Array.ConvertAll(_enemies, e =>
            {
                var stageSpecs = new FighterSpec[FighterCount];
                Array.Fill(stageSpecs, e.Minion);
                stageSpecs[Player] = player;
                stageSpecs[Boss] = e.Boss;
                return stageSpecs;
            });
            _specs.Add(key, specs);
        }

        return specs[run.Floor - 1];
    }

    /// <summary>まだ上限まで取っていないカードか、未習得のスキルがあるか。どちらもなければ、突破してもカード選択は開かない。</summary>
    public bool CanDraft(in RunState run) =>
        UpgradeCatalog.HasAvailable(Weapon, run.Cards) || GetLockedSkillsMask(run, run.UnlockedSkillsMask) != 0;

    /// <summary>未習得のスキルの集合。<see cref="GetSkillPool"/> での番号のビットが立つ。</summary>
    /// <param name="unlocked">習得済みのスキルの集合。</param>
    internal uint GetLockedSkillsMask(in RunState run, ushort unlocked) => ((1u << GetSkillPool(run).Count) - 1) & ~(uint)unlocked;

    /// <summary>
    /// 種・ステージ・引き直した回数から、その場の3枚を決める。未習得スキルは、空き枠があれば必ず、なければ
    /// <see cref="SkillDraftPercent"/> の確率でカード1枚と入れ替わる。カードの候補が足りない枠は、残りの未習得スキルで埋める。
    /// </summary>
    internal void RollDraft(ref RunState run)
    {
        var seed = UpgradeCatalog.Mix(run.Seed + UpgradeCatalog.Mix((uint)((run.Floor << 8) | run.RerollsUsed)));
        Span<UpgradeId> cards = stackalloc UpgradeId[UpgradeCatalog.DraftSize];
        UpgradeCatalog.RollDraft(seed, Weapon, run.Cards, out cards[0], out cards[1], out cards[2]);

        Span<byte> skills = stackalloc byte[UpgradeCatalog.DraftSize];
        skills.Clear();
        var random = UpgradeCatalog.Mix(seed + SkillDraftSeedSalt);
        var locked = GetLockedSkillsMask(run, run.UnlockedSkillsMask);
        if (locked != 0 && !cards.Contains(UpgradeId.None)
            && (run.SkillSlots.HasEmptySlot || UpgradeCatalog.NextRandom(ref random) % 100 < SkillDraftPercent))
        {
            cards[(int)(UpgradeCatalog.NextRandom(ref random) % (uint)cards.Length)] = UpgradeId.None;
        }

        for (var i = 0; i < cards.Length; i++)
        {
            if (cards[i] == UpgradeId.None && locked != 0)
            {
                var skill = PickSkill(locked, UpgradeCatalog.NextRandom(ref random));
                skills[i] = (byte)(skill + 1);
                locked &= ~(1u << skill);
            }
        }

        (run.Draft0, run.Draft1, run.Draft2) = (cards[0], cards[1], cards[2]);
        (run.DraftSkill0, run.DraftSkill1, run.DraftSkill2) = (skills[0], skills[1], skills[2]);
    }

    /// <summary>スキルの集合から1つを選び、その番号を返す。</summary>
    /// <param name="skills">空でない集合。</param>
    internal static int PickSkill(uint skills, uint random)
    {
        for (var skip = random % (uint)BitOperations.PopCount(skills); skip > 0; skip--)
        {
            skills &= skills - 1;
        }

        return BitOperations.TrailingZeroCount(skills);
    }

    /// <summary>ラン開始時のスキル。職業ごとに決まった2つを先頭の枠に入れ、残りの枠は空けておく。出撃前に選んだ配置は使わない。</summary>
    public static RunSkillSlots GetStartingSkills(FighterSpec player)
    {
        ReadOnlySpan<MoveId> starters = player.Weapon switch
        {
            WeaponKind.Greatsword => [MoveId.SkillCounter, MoveId.SkillMeteor],
            WeaponKind.Bow => [MoveId.BowSkillRailStinger, MoveId.BowSkillAssaultKick],
            WeaponKind.Staff => [MoveId.StaffSkillTeleport, MoveId.StaffSkillGigaFlare],
            _ => throw new ArgumentOutOfRangeException(nameof(player), player.Weapon, null),
        };
        var slots = default(RunSkillSlots);
        for (var slot = 0; slot < starters.Length; slot++)
        {
            slots = slots.With(slot, player.Skills.IndexOf(starters[slot]));
        }

        return slots;
    }

    /// <summary>今のステージの範囲とシードからプロシージャルに起伏と足場を生成した地形。</summary>
    public LineMap GetActiveMap(in RunState run)
    {
        var key = (run.Seed, run.Floor);
        if (!_generatedMaps.TryGetValue(key, out var generated))
        {
            var baseMap = _maps[run.Floor - 1];
            var (_, stage, isAreaBoss) = FromFloor(run.Floor);
            var isBossStage = isAreaBoss || stage >= StagesPerChapter;
            var layout = PlatformGenerator.GenerateLayout(
                run.Seed, run.Floor, baseMap.MinS, baseMap.MaxS, baseMap.GroundY, isBossStage, isAreaBoss);
            generated = baseMap.WithPlatforms(layout.Platforms, layout.MidSplit, layout.GroundProfile);
            _generatedMaps.Add(key, generated);
        }

        return generated;
    }

    /// <summary>ステージを突破したときに得るコイン。戦闘のない特殊ノードでは 0。</summary>
    public static int GetClearCoins(NodeKind node, int chapter) => node switch
    {
        NodeKind.Battle => BattleCoins + (BattleCoinsPerChapter * chapter),
        NodeKind.EliteBoss => EliteCoins + (EliteCoinsPerChapter * chapter),
        NodeKind.LargeBoss or NodeKind.AreaBoss => LargeBossCoins + (LargeBossCoinsPerChapter * chapter),
        _ => 0,
    };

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
