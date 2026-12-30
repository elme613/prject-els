namespace Els.Sim;

/// <summary>
/// ダンジョン全体（敵の操作・戦闘・エリア進行）を1ティック進める純粋関数。結果は引数だけで決まり、
/// 渡された状態をすべてコピーしておけば、どのティックへも巻き戻せる。
/// </summary>
public static class DungeonSim
{
    /// <summary>最初のエリアから始める。</summary>
    /// <param name="fighters">長さは <see cref="DungeonRules.FighterCount"/>。</param>
    /// <param name="minionAi">長さは <see cref="DungeonRules.MinionCount"/>。</param>
    public static void Start(
        DungeonRules rules,
        float playerS,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        out BossAiState bossAi,
        out WorldState world,
        out DungeonState dungeon)
    {
        dungeon = new DungeonState();
        world = new WorldState();
        bossAi = BossAiState.Create();
        minionAi.Clear();
        var map = rules.GetLockedMap(DungeonPhase.Wave1);
        fighters[DungeonRules.Player] = FighterState.CreateGrounded(map, playerS, rules.Specs[DungeonRules.Player]);
        for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
        {
            fighters[i] = FighterState.CreateVanished(map, map.MaxS);
        }

        EnterPhase(DungeonPhase.Wave1, rules, fighters, minionAi, ref bossAi, ref dungeon);
    }

    /// <param name="playerInput">プレイヤーの入力。登場演出中と決着後は無視する。</param>
    /// <param name="enemyAiEnabled">敵が自分で動くか。false なら立っているだけになる。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。<paramref name="fighters"/> と同じ並び。</param>
    public static void Step(
        DungeonRules rules,
        InputFrame playerInput,
        bool enemyAiEnabled,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        Span<FighterEvents> events,
        ref WorldState world,
        ref DungeonState dungeon)
    {
        dungeon.PhaseTicks++;
        if (!dungeon.IsFinished)
        {
            dungeon.ElapsedTicks++;
        }

        Span<InputFrame> inputs = stackalloc InputFrame[DungeonRules.FighterCount];
        inputs.Clear();
        if (dungeon.Phase != DungeonPhase.BossIntro && !dungeon.IsFinished)
        {
            inputs[DungeonRules.Player] = playerInput;
            if (enemyAiEnabled)
            {
                DecideEnemyInputs(rules, fighters, minionAi, ref bossAi, world, inputs);
            }
        }

        var previousHp = fighters[DungeonRules.Player].Hp;
        CombatWorld.Step(fighters, inputs, rules.Specs, rules.GetActiveMap(dungeon), events, ref world);
        if (dungeon.IsFinished)
        {
            return;
        }

        UpdateRecords(rules, fighters, events, previousHp, ref dungeon);
        if (GetNextPhase(fighters, dungeon) is var next && next != dungeon.Phase)
        {
            EnterPhase(next, rules, fighters, minionAi, ref bossAi, ref dungeon);
        }
    }

    private static void DecideEnemyInputs(
        DungeonRules rules,
        ReadOnlySpan<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        in WorldState world,
        Span<InputFrame> inputs)
    {
        ref readonly var player = ref fighters[DungeonRules.Player];
        for (var i = 0; i < DungeonRules.MinionCount; i++)
        {
            var index = DungeonRules.FirstMinion + i;
            inputs[index] = EnemyAi.DecideInput(fighters[index], player, world, ref minionAi[i]);
        }

        inputs[DungeonRules.Boss] = BossAi.DecideInput(
            fighters[DungeonRules.Boss], player, rules.Specs[DungeonRules.Boss], world, ref bossAi);
    }

    /// <summary>残りの敵の数と、評価に使う記録を更新する。</summary>
    private static void UpdateRecords(
        DungeonRules rules,
        ReadOnlySpan<FighterState> fighters,
        ReadOnlySpan<FighterEvents> events,
        int previousPlayerHp,
        ref DungeonState dungeon)
    {
        ref readonly var player = ref fighters[DungeonRules.Player];
        dungeon.MaxCombo = Math.Max(dungeon.MaxCombo, player.ComboCount);
        dungeon.DamageTaken += Math.Max(previousPlayerHp - player.Hp, 0);
        dungeon.WaveEnemiesAlive = 0;
        for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
        {
            dungeon.WaveEnemiesAlive += fighters[i].IsVanished ? 0 : 1;
            dungeon.TotalEnemiesDefeated += (events[i] & FighterEvents.Defeated) != 0 ? 1 : 0;
        }

        dungeon.IsBossEnraged = dungeon.Phase == DungeonPhase.BossFight
            && BossAi.IsEnraged(fighters[DungeonRules.Boss], rules.Specs[DungeonRules.Boss]);
    }

    /// <summary>相打ちで同時に倒れたときは、敗北を優先する。</summary>
    private static DungeonPhase GetNextPhase(ReadOnlySpan<FighterState> fighters, in DungeonState dungeon)
    {
        ref readonly var player = ref fighters[DungeonRules.Player];
        if (player.IsDefeated)
        {
            return DungeonPhase.GameOver;
        }

        return dungeon.Phase switch
        {
            DungeonPhase.Wave1 when dungeon.WaveEnemiesAlive == 0 => DungeonPhase.GoToWave2,
            DungeonPhase.GoToWave2 when player.S >= DungeonRules.Wave2TriggerS => DungeonPhase.Wave2,
            DungeonPhase.Wave2 when dungeon.WaveEnemiesAlive == 0 => DungeonPhase.GoToBoss,
            DungeonPhase.GoToBoss when player.S >= DungeonRules.BossTriggerS => DungeonPhase.BossIntro,
            DungeonPhase.BossIntro when dungeon.PhaseTicks >= DungeonRules.BossIntroTicks => DungeonPhase.BossFight,
            DungeonPhase.BossFight when fighters[DungeonRules.Boss].IsDefeated => DungeonPhase.StageClear,
            _ => dungeon.Phase,
        };
    }

    private static void EnterPhase(
        DungeonPhase phase,
        DungeonRules rules,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        ref DungeonState dungeon)
    {
        dungeon.Phase = phase;
        dungeon.PhaseTicks = 0;
        if (dungeon.IsFinished)
        {
            dungeon.IsBossEnraged = false;
            if (phase == DungeonPhase.StageClear)
            {
                dungeon.Rank = DungeonRules.CalculateRank(dungeon.ElapsedTicks, dungeon.MaxCombo, dungeon.DamageTaken);
            }

            return;
        }

        var map = rules.GetLockedMap(phase);
        dungeon.ActiveMinS = map.MinS;
        dungeon.ActiveMaxS = map.MaxS;

        var spawns = DungeonRules.GetMinionSpawns(phase);
        for (var i = 0; i < spawns.Length; i++)
        {
            var index = DungeonRules.FirstMinion + i;
            fighters[index] = Spawn(rules, map, fighters, index, spawns[i].S, spawns[i].Y);
            minionAi[i] = EnemyAiState.Create(i);
            dungeon.WaveEnemiesAlive++;
        }

        if (phase == DungeonPhase.BossIntro)
        {
            fighters[DungeonRules.Boss] = Spawn(rules, map, fighters, DungeonRules.Boss, DungeonRules.BossSpawnS, map.GroundY);
            bossAi = BossAiState.Create();
            dungeon.WaveEnemiesAlive++;
        }
    }

    /// <summary>プレイヤーの方を向いた敵を、<paramref name="maxY"/> 以下で最も高い床の上に出す。</summary>
    private static FighterState Spawn(
        DungeonRules rules, LineMap map, ReadOnlySpan<FighterState> fighters, int index, float s, float maxY)
    {
        var facing = s >= fighters[DungeonRules.Player].S ? -1 : 1;
        var state = FighterState.CreateGrounded(map, s, rules.Specs[index], facing, FighterState.EnemyTeam);
        state.Y = state.SpawnY = map.GetFloorBelow(state.S, maxY);

        // 前の敵に当たった攻撃と取り違えないよう、技の通し番号は同じ枠で引き継ぐ。
        state.AttackInstanceId = fighters[index].AttackInstanceId;
        return state;
    }
}
