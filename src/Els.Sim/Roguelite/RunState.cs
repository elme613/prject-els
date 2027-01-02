namespace Els.Sim;

/// <summary>ランの進行段階。</summary>
public enum RunPhase : byte
{
    /// <summary>今のステージの敵と戦っている（ボス戦を含む）。</summary>
    Combat,

    /// <summary>戦闘と戦闘の間。内訳は <see cref="RunState.SubPhase"/>。</summary>
    Intermission,

    /// <summary>ボスの登場演出。互いに行動できない。</summary>
    BossIntro,
    StageClear,
    GameOver,
}

/// <summary><see cref="RunPhase.Intermission"/> の内訳。</summary>
public enum RunSubPhase : byte
{
    None,

    /// <summary>ステージを突破した直後の演出。操作は効かず、<see cref="RunRules.WipeoutTicks"/> で自動的に次へ進む。</summary>
    WipeoutTransition,

    /// <summary>X-2〜X-7 の行き先を選ぶのを待っている。</summary>
    RouteSelect,

    /// <summary>休憩・イベント・ショップの中。<see cref="RunSim.CompleteSpecialNode"/> を待っている。</summary>
    SpecialNode,

    /// <summary>強化カードを選ぶのを待っている。</summary>
    Draft,
}

/// <summary>ランの進行状態。値型なので、<see cref="FighterState"/> の列などと一緒にコピーすれば巻き戻せる。</summary>
public record struct RunState
{
    /// <summary><see cref="GetVisitedLane"/> が返す、まだ通っていないフロアの値。</summary>
    public const int UnvisitedLane = WorldMapGraph.MaxLanes;

    /// <summary>スキル枠1つを強化できる上限。</summary>
    public const int MaxSkillUpgradeLevel = 3;

    /// <summary>カード抽選の種。同じ種と同じ操作なら、同じカードが並ぶ。</summary>
    public uint Seed;

    public RunPhase Phase;

    /// <summary><see cref="RunPhase.Intermission"/> の間だけ <see cref="RunSubPhase.None"/> 以外になる。</summary>
    public RunSubPhase SubPhase;

    public WorldId WorldId;

    /// <summary>今のチャプター（1〜<see cref="RunRules.ChapterCount"/>）とステージ（1〜<see cref="RunRules.StagesPerChapter"/>）。次へ進むまでは、突破したステージ。</summary>
    public int Chapter;
    public int Stage;

    /// <summary>3-8 の後のエリアボスにいるか。このとき <see cref="Chapter"/> と <see cref="Stage"/> は 3-8 のまま。</summary>
    public bool IsAreaBoss;

    /// <summary>今のステージの種類。</summary>
    public NodeKind Node;

    /// <summary>今のステージの、<see cref="WorldMapGraph"/> でのレーン。ノードが1つのステージでは 0。</summary>
    public byte NodeLane;

    /// <summary>並んでいる行き先の数と中身。<see cref="RunSubPhase.RouteSelect"/> の間だけ有効。</summary>
    public int RouteCount;
    public NodeKind Route0;
    public NodeKind Route1;
    public NodeKind Route2;

    /// <summary>並んでいる行き先それぞれの、次のステージでのレーン。</summary>
    public byte RouteLane0;
    public byte RouteLane1;
    public byte RouteLane2;

    /// <summary>
    /// 各フロアで通ったレーン。フロア1から順に2ビットずつ詰める。
    /// 値はレーン+1 で、0 は未到達。読み書きは <see cref="GetVisitedLane"/> と <see cref="SetVisitedLane"/> で行う。
    /// </summary>
    public ulong VisitedLanes;

    /// <summary>イベントで得た、報酬に足すシャード。</summary>
    public int BonusShards;

    /// <summary>このランの間だけ使える、ショップの通貨。戦闘ステージを突破すると増え、ランが終わると失われる。</summary>
    public int Coins;

    /// <summary>今の段階に入ってからの経過ティック。選択を待っている間は進まない。</summary>
    public int PhaseTicks;

    /// <summary>戦闘の合計ティック。戦闘の間と決着後は進まない。</summary>
    public int ElapsedTicks;

    /// <summary>今のステージで移動できる範囲の左右の端。</summary>
    public float ActiveMinS;
    public float ActiveMaxS;

    /// <summary>残っている敵の数。撃破されても、倒れて消えるまでは数える。</summary>
    public int EnemiesAlive;

    public int TotalEnemiesDefeated;
    public int MaxCombo;
    public int DamageTaken;

    /// <summary>ボス戦で、ボスのHPが半分以下になって怒っているか。</summary>
    public bool IsBossEnraged;

    /// <summary>クリア評価。<see cref="RunPhase.StageClear"/> になったときに決まる。</summary>
    public DungeonRank Rank;

    /// <summary>このランで取得したカード。</summary>
    public UpgradeStackCounts Cards;

    /// <summary>残りの引き直し回数と、このランで引き直した回数。</summary>
    public int RerollsLeft;
    public int RerollsUsed;

    /// <summary>
    /// 並んでいる3枚。<see cref="RunSubPhase.Draft"/> の間だけ有効で、それ以外は <see cref="UpgradeId.None"/>。
    /// 未習得スキルの並ぶ枠も <see cref="UpgradeId.None"/> になる。
    /// </summary>
    public UpgradeId Draft0;
    public UpgradeId Draft1;
    public UpgradeId Draft2;

    /// <summary>3枚のうち、未習得スキルの並ぶ枠。値はスキル一覧（<see cref="RunRules.GetSkillPool"/>）での番号+1 で、0 はスキルではない。読むときは <see cref="GetDraftSkill"/> を使う。</summary>
    public byte DraftSkill0;
    public byte DraftSkill1;
    public byte DraftSkill2;

    /// <summary>このランで習得済みのスキル。スキル一覧（<see cref="RunRules.GetSkillPool"/>）での番号のビットが立つ。</summary>
    public ushort UnlockedSkillsMask;

    /// <summary>このランでのスキル枠への配置。習得したスキルだけが入る。</summary>
    public RunSkillSlots SkillSlots;

    /// <summary>2つ目の職業。0 なら未転職、それ以外は <see cref="WeaponKind"/>+1。</summary>
    public byte SecondaryClass;

    /// <summary>スキル枠ごとの強化レベル（0〜<see cref="MaxSkillUpgradeLevel"/>）。</summary>
    public byte SkillLevel0;
    public byte SkillLevel1;
    public byte SkillLevel2;
    public byte SkillLevel3;

    /// <summary>今の休憩マップで、回復・転職・スキル強化のいずれかを使ったか。次の休憩マップに入ると戻る。</summary>
    public bool RestActionUsed;

    /// <summary>今のショップで買った商品。<see cref="ShopItemDef.Slot"/> 番目のビットが立つ。次のショップに入ると戻る。</summary>
    public byte ShopPurchasedMask;

    /// <summary>今のショップに入った時点のカードと、スキル枠ごとに4ビットずつ詰めた強化レベル。買い物の途中で品揃えが変わらないよう、覚えておく。</summary>
    public UpgradeStackCounts ShopEntryCards;
    public uint ShopEntrySkillLevels;

    /// <summary>今のショップに入った時点の、習得済みのスキルと枠への配置。</summary>
    public ushort ShopEntryUnlockedSkillsMask;
    public RunSkillSlots ShopEntrySkillSlots;

    /// <summary>2つ目の職業の武器。未転職なら null。</summary>
    public readonly WeaponKind? SecondaryWeapon => SecondaryClass == 0 ? null : (WeaponKind)(SecondaryClass - 1);

    /// <summary>休憩マップのアクションを、今選べるか。</summary>
    public readonly bool CanUseRestAction => IsInSpecialNode && Node == NodeKind.Rest && !RestActionUsed;

    /// <summary>ショップの中で、買い物ができるか。</summary>
    public readonly bool IsInShop => IsInSpecialNode && Node == NodeKind.Shop;

    /// <summary>強化カードの選択を待っているか。</summary>
    public readonly bool IsAwaitingDraft => SubPhase == RunSubPhase.Draft;

    /// <summary>行き先の選択を待っているか。</summary>
    public readonly bool IsAwaitingRoute => SubPhase == RunSubPhase.RouteSelect;

    /// <summary>休憩・イベント・ショップの完了を待っているか。</summary>
    public readonly bool IsInSpecialNode => SubPhase == RunSubPhase.SpecialNode;

    /// <summary>プレイヤーの選択を待って止まっているか。</summary>
    public readonly bool IsPaused => IsAwaitingDraft || IsAwaitingRoute || IsInSpecialNode;

    /// <summary>通し番号（1〜<see cref="RunRules.FloorCount"/>）。</summary>
    public readonly int Floor => RunRules.ToFloor(Chapter, Stage, IsAreaBoss);

    /// <summary>「1-1」〜「3-8」、または「AREA BOSS」。</summary>
    public readonly string StageLabel => RunRules.GetStageLabel(Chapter, Stage, IsAreaBoss);

    /// <summary>クリアか敗北で決着したか。</summary>
    public readonly bool IsFinished => Phase is RunPhase.StageClear or RunPhase.GameOver;

    /// <summary>スキル枠（0〜3）の強化レベル。</summary>
    public readonly int GetSkillLevel(int slot) => slot switch
    {
        0 => SkillLevel0,
        1 => SkillLevel1,
        2 => SkillLevel2,
        3 => SkillLevel3,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null),
    };

    /// <summary>そのスキル（スキル一覧での番号）を、このランで習得しているか。</summary>
    public readonly bool IsSkillUnlocked(int skillIndex) => (UnlockedSkillsMask & (1 << skillIndex)) != 0;

    /// <summary>今のショップに入った時点の、スキル枠（0〜3）の強化レベル。</summary>
    public readonly int GetShopEntrySkillLevel(int slot) => (int)(ShopEntrySkillLevels >> (slot * 4)) & 15;

    /// <summary>今のショップの、その棚の商品を買ったか。</summary>
    public readonly bool IsShopItemPurchased(int slot) => (ShopPurchasedMask & (1 << slot)) != 0;

    /// <summary>新しいショップに入る。購入済みの印を消し、今の所持品を品揃えの基準にする。</summary>
    public void EnterShop()
    {
        ShopPurchasedMask = 0;
        ShopEntryCards = Cards;
        ShopEntryUnlockedSkillsMask = UnlockedSkillsMask;
        ShopEntrySkillSlots = SkillSlots;
        ShopEntrySkillLevels = SkillLevel0 | ((uint)SkillLevel1 << 4) | ((uint)SkillLevel2 << 8) | ((uint)SkillLevel3 << 12);
    }

    /// <summary>スキルを別の枠へ移したとき、品揃えの基準も入れ替え、並んでいる強化が同じスキルを指し続けるようにする。</summary>
    internal void SwapShopEntrySlots(int a, int b)
    {
        var difference = (uint)(GetShopEntrySkillLevel(a) ^ GetShopEntrySkillLevel(b));
        ShopEntrySkillLevels ^= (difference << (a * 4)) | (difference << (b * 4));
        ShopEntrySkillSlots = ShopEntrySkillSlots.Swap(a, b);
    }

    /// <summary>並んでいるカード（0〜2）。スキルの並ぶ枠と範囲外なら <see cref="UpgradeId.None"/>。</summary>
    public readonly UpgradeId GetDraftCard(int slot) => slot switch
    {
        0 => Draft0,
        1 => Draft1,
        2 => Draft2,
        _ => UpgradeId.None,
    };

    /// <summary>並んでいる未習得スキル（0〜2）の、スキル一覧での番号。その枠がスキルでなければ null。</summary>
    public readonly int? GetDraftSkill(int slot) => slot switch
    {
        0 => DraftSkill0,
        1 => DraftSkill1,
        2 => DraftSkill2,
        _ => 0,
    } is var skill and > 0 ? skill - 1 : null;

    /// <summary>その枠（0〜2）に、選べるカードかスキルが並んでいるか。</summary>
    public readonly bool HasDraftChoice(int slot) => GetDraftCard(slot) != UpgradeId.None || GetDraftSkill(slot) is not null;

    /// <summary>並んでいる3枚を片付ける。</summary>
    internal void ClearDraft()
    {
        Draft0 = Draft1 = Draft2 = UpgradeId.None;
        DraftSkill0 = DraftSkill1 = DraftSkill2 = 0;
    }

    /// <summary>並んでいる行き先（0〜2）。その位置になければ null。</summary>
    public readonly NodeKind? GetRouteNode(int slot) => slot < 0 || slot >= RouteCount ? null : slot switch
    {
        0 => Route0,
        1 => Route1,
        _ => Route2,
    };

    /// <summary>並んでいる行き先（0〜2）のレーン。その位置になければ 0。</summary>
    public readonly int GetRouteLane(int slot) => slot < 0 || slot >= RouteCount ? 0 : slot switch
    {
        0 => RouteLane0,
        1 => RouteLane1,
        _ => RouteLane2,
    };

    /// <summary>指定したフロア（1〜<see cref="RunRules.FloorCount"/>）で通ったレーン。未到達か範囲外なら <see cref="UnvisitedLane"/>。</summary>
    public readonly int GetVisitedLane(int floor)
    {
        if (floor is < 1 or > RunRules.FloorCount)
        {
            return UnvisitedLane;
        }

        var bits = (int)(VisitedLanes >> ((floor - 1) * 2)) & 3;
        return bits == 0 ? UnvisitedLane : bits - 1;
    }

    /// <summary>指定したフロア（1〜<see cref="RunRules.FloorCount"/>）で通ったレーンを記録する。</summary>
    /// <param name="lane">0〜2。<see cref="UnvisitedLane"/> なら未到達へ戻す。</param>
    public void SetVisitedLane(int floor, int lane)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(floor, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(floor, RunRules.FloorCount);
        ArgumentOutOfRangeException.ThrowIfNegative(lane);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lane, UnvisitedLane);
        var bits = lane == UnvisitedLane ? 0ul : (ulong)lane + 1ul;
        var shift = (floor - 1) * 2;
        VisitedLanes = (VisitedLanes & ~(3ul << shift)) | (bits << shift);
    }
}

/// <summary>ある時点のランの全状態。<see cref="CopyFrom"/> で保存も復元もできる。</summary>
public sealed class RunSnapshot
{
    public FighterState[] Fighters { get; } = new FighterState[RunRules.FighterCount];

    public ProjectileState[] Projectiles { get; } = new ProjectileState[CombatWorld.MaxProjectiles];

    public EnemyAiState[] MinionAi { get; } = new EnemyAiState[RunRules.MinionCount];

    /// <summary>エリアボスのステージギミック。</summary>
    public StageHazard[] Hazards { get; } = new StageHazard[StageHazardSim.MaxHazards];

    public StageGimmickState Gimmick;
    public BossAiState BossAi;
    public WorldState World = new();
    public RunState Run;

    /// <summary>全状態を写し取る。</summary>
    public void CopyFrom(RunSnapshot source)
    {
        source.Fighters.CopyTo(Fighters, 0);
        source.Projectiles.CopyTo(Projectiles, 0);
        source.MinionAi.CopyTo(MinionAi, 0);
        source.Hazards.CopyTo(Hazards, 0);
        Gimmick = source.Gimmick;
        BossAi = source.BossAi;
        World = source.World;
        Run = source.Run;
    }

    /// <summary>全状態から求めたチェックサム（FNV-1a 32bit）。</summary>
    public uint ComputeChecksum()
    {
        var hasher = new StateHasher();
        foreach (ref readonly var fighter in Fighters.AsSpan())
        {
            hasher.Add(fighter);
        }

        foreach (ref readonly var projectile in Projectiles.AsSpan())
        {
            hasher.Add(projectile);
        }

        foreach (ref readonly var ai in MinionAi.AsSpan())
        {
            hasher.Add(ai);
        }

        foreach (ref readonly var hazard in Hazards.AsSpan())
        {
            hasher.Add(hazard);
        }

        hasher.Add(Gimmick);
        hasher.Add(BossAi);
        hasher.Add(World);
        hasher.Add(Run);
        return hasher.Value;
    }
}
