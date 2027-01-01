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

    /// <summary>X-2 か X-3 の行き先を選ぶのを待っている。</summary>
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

    /// <summary>カード抽選の種。同じ種と同じ操作なら、同じカードが並ぶ。</summary>
    public uint Seed;

    public RunPhase Phase;

    /// <summary><see cref="RunPhase.Intermission"/> の間だけ <see cref="RunSubPhase.None"/> 以外になる。</summary>
    public RunSubPhase SubPhase;

    public WorldId WorldId;

    /// <summary>今のチャプター（1〜<see cref="RunRules.ChapterCount"/>）とステージ（1〜<see cref="RunRules.StagesPerChapter"/>）。次へ進むまでは、突破したステージ。</summary>
    public int Chapter;
    public int Stage;

    /// <summary>8-4 の後のエリアボスにいるか。このとき <see cref="Chapter"/> と <see cref="Stage"/> は 8-4 のまま。</summary>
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
    /// 各フロアで通ったレーン。フロア1から順に2ビットずつ、1〜32 を Lo、33 を Hi に詰める。
    /// 値はレーン+1 で、0 は未到達。読み書きは <see cref="GetVisitedLane"/> と <see cref="SetVisitedLane"/> で行う。
    /// </summary>
    public ulong VisitedLanesLo;
    public uint VisitedLanesHi;

    /// <summary>イベントで得た、報酬に足すシャード。</summary>
    public int BonusShards;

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

    /// <summary>並んでいる3枚。<see cref="RunSubPhase.Draft"/> の間だけ有効で、それ以外は <see cref="UpgradeId.None"/>。</summary>
    public UpgradeId Draft0;
    public UpgradeId Draft1;
    public UpgradeId Draft2;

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

    /// <summary>「1-1」〜「8-4」、または「AREA BOSS」。</summary>
    public readonly string StageLabel => RunRules.GetStageLabel(Chapter, Stage, IsAreaBoss);

    /// <summary>クリアか敗北で決着したか。</summary>
    public readonly bool IsFinished => Phase is RunPhase.StageClear or RunPhase.GameOver;

    /// <summary>並んでいるカード（0〜2）。範囲外なら <see cref="UpgradeId.None"/>。</summary>
    public readonly UpgradeId GetDraftCard(int slot) => slot switch
    {
        0 => Draft0,
        1 => Draft1,
        2 => Draft2,
        _ => UpgradeId.None,
    };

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

        var index = floor - 1;
        var bits = index < 32 ? (int)(VisitedLanesLo >> (index * 2)) & 3 : (int)(VisitedLanesHi >> ((index - 32) * 2)) & 3;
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
        var index = floor - 1;
        var bits = lane == UnvisitedLane ? 0u : (uint)lane + 1u;
        if (index < 32)
        {
            var shift = index * 2;
            VisitedLanesLo = (VisitedLanesLo & ~(3ul << shift)) | ((ulong)bits << shift);
        }
        else
        {
            var shift = (index - 32) * 2;
            VisitedLanesHi = (VisitedLanesHi & ~(3u << shift)) | (bits << shift);
        }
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
