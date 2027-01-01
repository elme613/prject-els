namespace Els.Sim;

/// <summary>
/// エリアボスのステージギミックを進める純粋関数。衝撃波と落下を交互に出し、避けきられるとコアが露出する。
/// </summary>
public static class StageHazardSim
{
    /// <summary>同時に存在できるギミックの数。</summary>
    public const int MaxHazards = 8;

    public const int GroundWaveWindupTicks = 55;

    /// <summary>衝撃波が当たる高さ。最も低い足場(2.3m)より下。</summary>
    public const float GroundWaveTopY = 1.8f;

    public const int CrystalWindupTicks = 50;

    /// <summary>隣のクリスタルが落ちるまでの時間差。</summary>
    public const int CrystalStaggerTicks = 10;

    /// <summary>コアが露出しているティック数。</summary>
    public const int CoreExposedTicks = 120;

    internal const int FirstIntervalTicks = 90;
    private const int IntervalTicks = 100;
    private const int EnragedIntervalTicks = 60;
    private const int ActiveTicks = 6;
    private const float CrystalHalfWidth = 0.75f;
    private const float CrystalTopY = 12f;

    /// <summary>クリスタル同士の間隔。間に体が収まる。</summary>
    private const float CrystalSpacing = 2.4f;

    private static readonly HitboxDef GroundWaveHit = new()
    {
        Damage = 140, KnockdownValue = 100f, HitstunTicks = 40, HitstopTicks = 9, KnockbackS = 9f, LaunchY = 10f, ForceKnockdown = true,
        KnockbackAwayFromAttacker = true,
    };

    private static readonly HitboxDef CrystalHit = new()
    {
        Damage = 90, KnockdownValue = 60f, HitstunTicks = 36, HitstopTicks = 8, KnockbackS = 6f, LaunchY = 7f, ForceKnockdown = true,
        KnockbackAwayFromAttacker = true,
    };

    /// <summary>1ティック進める。戦闘の解決の後に呼ぶ。</summary>
    /// <param name="canStart">新しいギミックを始めてよいか。</param>
    internal static void Step(
        LineMap map, ReadOnlySpan<FighterSpec> specs, RunSnapshot state, Span<FighterEvents> events, bool canStart)
    {
        ref var gimmick = ref state.Gimmick;
        ref var boss = ref state.Fighters[RunRules.Boss];
        if (boss.IsDefeated)
        {
            return;
        }

        var anyLeft = false;
        for (var i = 0; i < state.Hazards.Length; i++)
        {
            ref var hazard = ref state.Hazards[i];
            if (!hazard.IsPresent)
            {
                continue;
            }

            hazard.Ticks++;
            if (hazard.IsActive && !hazard.HasHit && TryHit(map, specs, state, events, hazard, i))
            {
                hazard.HasHit = true;
                gimmick.PlayerWasHit = true;
            }

            if (hazard.Ticks >= hazard.WindupTicks + hazard.ActiveTicks)
            {
                hazard = default;
            }
            else
            {
                anyLeft = true;
            }
        }

        if (anyLeft)
        {
            return;
        }

        if (gimmick.IsRunning)
        {
            gimmick.IsRunning = false;
            gimmick.Timer = BossAi.IsEnraged(boss, specs[RunRules.Boss]) ? EnragedIntervalTicks : IntervalTicks;
            if (!gimmick.PlayerWasHit)
            {
                ExposeCore(ref boss);
            }
        }
        else if (boss.IsCoreExposed)
        {
            boss.CoreExposedTimer--;
        }
        else if (canStart && --gimmick.Timer <= 0 && boss.ActiveMove == MoveId.None)
        {
            Start(map, state, BossAi.IsEnraged(boss, specs[RunRules.Boss]));
        }
    }

    /// <summary>出ているギミックをすべて消し、最初の待ち時間へ戻す。</summary>
    internal static void Reset(RunSnapshot state)
    {
        Array.Clear(state.Hazards);
        state.Gimmick = new StageGimmickState { Timer = FirstIntervalTicks };
    }

    private static void ExposeCore(ref FighterState boss)
    {
        FighterSim.InterruptByHit(ref boss);
        if (boss.Locomotion == FighterLocomotionState.Attack)
        {
            boss.Locomotion = FighterLocomotionState.Idle;
            boss.StateTicks = 0;
        }

        boss.SuperArmorTimer = 0;
        boss.CoreExposedTimer = CoreExposedTicks;
    }

    private static bool TryHit(
        LineMap map, ReadOnlySpan<FighterSpec> specs, RunSnapshot state, Span<FighterEvents> events, in StageHazard hazard, int slot)
    {
        ref readonly var player = ref state.Fighters[RunRules.Player];
        var groundY = map.GetGroundY(hazard.Kind == StageHazardKind.GroundWave ? player.S : hazard.S);
        if (player.IsInvincible || !hazard.GetBox(groundY).Overlaps(CombatBox.GetHurtbox(player, specs[RunRules.Player])))
        {
            return false;
        }

        var isWave = hazard.Kind == StageHazardKind.GroundWave;
        CombatWorld.ApplyStageHit(
            state.Fighters, specs, events, RunRules.Player, RunRules.Boss, isWave ? GroundWaveHit : CrystalHit,
            isWave ? state.Fighters[RunRules.Boss].S : hazard.S, (state.Gimmick.Count * MaxHazards) + slot, state.World.InfiniteHpMp);
        return true;
    }

    private static void Start(LineMap map, RunSnapshot state, bool enraged)
    {
        ref var gimmick = ref state.Gimmick;
        gimmick.IsRunning = true;
        gimmick.PlayerWasHit = false;
        if (gimmick.Count++ % 2 == 0)
        {
            state.Hazards[0] = new StageHazard
            {
                Kind = StageHazardKind.GroundWave,
                S = (map.MinS + map.MaxS) * 0.5f,
                HalfWidth = (map.MaxS - map.MinS) * 0.5f,
                TopY = GroundWaveTopY,
                WindupTicks = GroundWaveWindupTicks,
                ActiveTicks = ActiveTicks,
            };
            return;
        }

        // 足元から左右へ交互に広げ、ステージの外へ出る分は飛ばして反対側へ回す。
        var random = UpgradeCatalog.Mix(state.Run.Seed + UpgradeCatalog.Mix((uint)gimmick.Count));
        var count = enraged || (random & 2) != 0 ? 4 : 3;
        var side = (random & 1) == 0 ? 1 : -1;
        var center = map.ClampS(state.Fighters[RunRules.Player].S);
        for (int step = 0, placed = 0; placed < count && step < MaxHazards * 2; step++)
        {
            var offset = ((step + 1) / 2) * CrystalSpacing * (step % 2 == 0 ? side : -side);
            var s = center + offset;
            if (s < map.MinS || s > map.MaxS)
            {
                continue;
            }

            state.Hazards[placed] = new StageHazard
            {
                Kind = StageHazardKind.CrystalFall,
                S = s,
                HalfWidth = CrystalHalfWidth,
                TopY = CrystalTopY,
                WindupTicks = CrystalWindupTicks + (placed * CrystalStaggerTicks),
                ActiveTicks = ActiveTicks,
            };
            placed++;
        }
    }
}
