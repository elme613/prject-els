namespace Els.Sim;

/// <summary>
/// ダンジョン全体（敵の操作・戦闘・エリア進行）を1ティック進める純粋関数。結果は引数だけで決まり、
/// 渡された状態をすべてコピーしておけば、どのティックへも巻き戻せる。
/// </summary>
public static class DungeonSim
{
    /// <summary>最初のエリアから始める。</summary>
    /// <param name="playerS">プレイヤーの開始位置。複数人なら、ここを中心に少しずつ間隔を空けて並べる。</param>
    /// <param name="fighters">長さは <see cref="DungeonRules.TotalFighterCount"/>。</param>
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
        ValidateFighters(rules, fighters);
        dungeon = new DungeonState();
        world = new WorldState();
        bossAi = BossAiState.Create();
        minionAi.Clear();
        var map = rules.GetLockedMap(DungeonPhase.Wave1);

        // 端で始めても重ならないよう、列ごと内側へずらす。
        var width = (rules.PlayerCount - 1) * DungeonRules.PlayerSpacing;
        var firstS = Math.Clamp(playerS - (width * 0.5f), map.MinS, Math.Max(map.MaxS - width, map.MinS));
        for (var i = 0; i < rules.PlayerCount; i++)
        {
            fighters[i] = FighterState.CreateGrounded(map, firstS + (i * DungeonRules.PlayerSpacing), rules.Specs[i]);
        }

        for (var i = rules.FirstMinionIndex; i < rules.TotalFighterCount; i++)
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
        ref DungeonState dungeon) =>
        Step(rules, playerInput, enemyAiEnabled, fighters, minionAi, ref bossAi, events, ref world, ref dungeon, []);

    /// <param name="projectiles">飛び道具の枠。<see cref="Start"/> と合わせて空にしておく。</param>
    /// <inheritdoc cref="Step(DungeonRules, InputFrame, bool, Span{FighterState}, Span{EnemyAiState}, ref BossAiState, Span{FighterEvents}, ref WorldState, ref DungeonState)"/>
    public static void Step(
        DungeonRules rules,
        InputFrame playerInput,
        bool enemyAiEnabled,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        Span<FighterEvents> events,
        ref WorldState world,
        ref DungeonState dungeon,
        Span<ProjectileState> projectiles) =>
        Step(
            rules, new ReadOnlySpan<InputFrame>(in playerInput), enemyAiEnabled, fighters, minionAi, ref bossAi, events, ref world, ref dungeon, projectiles);

    /// <summary>複数人用の1ティック。飛び道具は使わない。</summary>
    /// <inheritdoc cref="Step(DungeonRules, ReadOnlySpan{InputFrame}, bool, Span{FighterState}, Span{EnemyAiState}, ref BossAiState, Span{FighterEvents}, ref WorldState, ref DungeonState, Span{ProjectileState})"/>
    public static void Step(
        DungeonRules rules,
        ReadOnlySpan<InputFrame> playerInputs,
        bool enemyAiEnabled,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        Span<FighterEvents> events,
        ref WorldState world,
        ref DungeonState dungeon) =>
        Step(rules, playerInputs, enemyAiEnabled, fighters, minionAi, ref bossAi, events, ref world, ref dungeon, []);

    /// <summary>複数人用の1ティック。全員が倒れるまで続き、倒れた人は復帰しない。</summary>
    /// <param name="playerInputs">各プレイヤーの入力。長さは <see cref="DungeonRules.PlayerCount"/>。登場演出中と決着後は無視する。</param>
    /// <param name="enemyAiEnabled">敵が自分で動くか。false なら立っているだけになる。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。<paramref name="fighters"/> と同じ並び。</param>
    /// <param name="projectiles">飛び道具の枠。<see cref="Start"/> と合わせて空にしておく。</param>
    public static void Step(
        DungeonRules rules,
        ReadOnlySpan<InputFrame> playerInputs,
        bool enemyAiEnabled,
        Span<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        Span<FighterEvents> events,
        ref WorldState world,
        ref DungeonState dungeon,
        Span<ProjectileState> projectiles)
    {
        ValidateFighters(rules, fighters);
        if (playerInputs.Length != rules.PlayerCount)
        {
            throw new ArgumentException($"入力は {rules.PlayerCount} 人分必要です: {playerInputs.Length}", nameof(playerInputs));
        }

        dungeon.PhaseTicks++;
        if (!dungeon.IsFinished)
        {
            dungeon.ElapsedTicks++;
        }

        Span<InputFrame> inputs = stackalloc InputFrame[rules.TotalFighterCount];
        inputs.Clear();
        if (dungeon.Phase != DungeonPhase.BossIntro && !dungeon.IsFinished)
        {
            playerInputs.CopyTo(inputs);
            if (enemyAiEnabled)
            {
                DecideEnemyInputs(rules, fighters, minionAi, ref bossAi, world, inputs);
            }
        }

        Span<int> previousHp = stackalloc int[rules.PlayerCount];
        for (var i = 0; i < previousHp.Length; i++)
        {
            previousHp[i] = fighters[i].Hp;
        }

        CombatWorld.Step(fighters, inputs, rules.Specs, rules.GetActiveMap(dungeon), events, ref world, projectiles);
        if (dungeon.IsFinished)
        {
            return;
        }

        UpdateRecords(rules, fighters, events, previousHp, ref dungeon);
        if (GetNextPhase(rules, fighters, dungeon) is var next && next != dungeon.Phase)
        {
            EnterPhase(next, rules, fighters, minionAi, ref bossAi, ref dungeon);
        }
    }

    private static void ValidateFighters(DungeonRules rules, ReadOnlySpan<FighterState> fighters)
    {
        if (fighters.Length != rules.TotalFighterCount)
        {
            throw new ArgumentException($"ファイターは {rules.TotalFighterCount} 枠必要です: {fighters.Length}", nameof(fighters));
        }
    }

    /// <summary>
    /// <paramref name="s"/> から水平距離が最も近い、戦えるプレイヤーの番号。同じ距離なら番号の若い方で、誰もいなければ 0。
    /// </summary>
    private static int FindNearestPlayer(DungeonRules rules, ReadOnlySpan<FighterState> fighters, float s)
    {
        var nearest = -1;
        var nearestDistance = 0f;
        for (var i = 0; i < rules.PlayerCount; i++)
        {
            var distance = MathF.Abs(fighters[i].S - s);
            if (IsAlive(fighters[i]) && (nearest < 0 || distance < nearestDistance))
            {
                (nearest, nearestDistance) = (i, distance);
            }
        }

        return Math.Max(nearest, 0);
    }

    private static bool IsAlive(in FighterState fighter) => !fighter.IsDefeated && !fighter.IsVanished;

    private static void DecideEnemyInputs(
        DungeonRules rules,
        ReadOnlySpan<FighterState> fighters,
        Span<EnemyAiState> minionAi,
        ref BossAiState bossAi,
        in WorldState world,
        Span<InputFrame> inputs)
    {
        for (var i = 0; i < DungeonRules.MinionCount; i++)
        {
            var index = rules.FirstMinionIndex + i;
            ref readonly var minion = ref fighters[index];
            inputs[index] = EnemyAi.DecideInput(minion, fighters[FindNearestPlayer(rules, fighters, minion.S)], world, ref minionAi[i]);
        }

        ref readonly var boss = ref fighters[rules.BossIndex];
        inputs[rules.BossIndex] = BossAi.DecideInput(
            boss, fighters[FindNearestPlayer(rules, fighters, boss.S)], rules.Specs[rules.BossIndex], world, ref bossAi);
    }

    /// <summary>残りの敵の数と、評価に使う記録を更新する。</summary>
    private static void UpdateRecords(
        DungeonRules rules,
        ReadOnlySpan<FighterState> fighters,
        ReadOnlySpan<FighterEvents> events,
        ReadOnlySpan<int> previousPlayerHp,
        ref DungeonState dungeon)
    {
        for (var i = 0; i < rules.PlayerCount; i++)
        {
            dungeon.MaxCombo = Math.Max(dungeon.MaxCombo, fighters[i].ComboCount);
            dungeon.DamageTaken += Math.Max(previousPlayerHp[i] - fighters[i].Hp, 0);
        }

        dungeon.WaveEnemiesAlive = 0;
        for (var i = rules.FirstMinionIndex; i < rules.TotalFighterCount; i++)
        {
            dungeon.WaveEnemiesAlive += fighters[i].IsVanished ? 0 : 1;
            dungeon.TotalEnemiesDefeated += (events[i] & FighterEvents.Defeated) != 0 ? 1 : 0;
        }

        dungeon.IsBossEnraged = dungeon.Phase == DungeonPhase.BossFight
            && BossAi.IsEnraged(fighters[rules.BossIndex], rules.Specs[rules.BossIndex]);
    }

    /// <summary>相打ちで同時に倒れたときは、敗北を優先する。</summary>
    private static DungeonPhase GetNextPhase(DungeonRules rules, ReadOnlySpan<FighterState> fighters, in DungeonState dungeon)
    {
        // 先へ進んでいるのは、戦えるプレイヤーのうち最も右の1人で判定する。
        var anyAlive = false;
        var frontS = float.NegativeInfinity;
        for (var i = 0; i < rules.PlayerCount; i++)
        {
            if (IsAlive(fighters[i]))
            {
                anyAlive = true;
                frontS = MathF.Max(frontS, fighters[i].S);
            }
        }

        if (!anyAlive)
        {
            return DungeonPhase.GameOver;
        }

        return dungeon.Phase switch
        {
            DungeonPhase.Wave1 when dungeon.WaveEnemiesAlive == 0 => DungeonPhase.GoToWave2,
            DungeonPhase.GoToWave2 when frontS >= DungeonRules.Wave2TriggerS => DungeonPhase.Wave2,
            DungeonPhase.Wave2 when dungeon.WaveEnemiesAlive == 0 => DungeonPhase.GoToBoss,
            DungeonPhase.GoToBoss when frontS >= DungeonRules.BossTriggerS => DungeonPhase.BossIntro,
            DungeonPhase.BossIntro when dungeon.PhaseTicks >= DungeonRules.BossIntroTicks => DungeonPhase.BossFight,
            DungeonPhase.BossFight when fighters[rules.BossIndex].IsDefeated => DungeonPhase.StageClear,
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
            var index = rules.FirstMinionIndex + i;
            fighters[index] = Spawn(rules, map, fighters, index, spawns[i].S, spawns[i].Y);
            minionAi[i] = EnemyAiState.Create(i);
            dungeon.WaveEnemiesAlive++;
        }

        if (phase == DungeonPhase.BossIntro)
        {
            fighters[rules.BossIndex] = Spawn(rules, map, fighters, rules.BossIndex, DungeonRules.BossSpawnS, map.GetGroundY(DungeonRules.BossSpawnS));
            bossAi = BossAiState.Create();
            dungeon.WaveEnemiesAlive++;
        }
    }

    /// <summary>最も近いプレイヤーの方を向いた敵を、<paramref name="maxY"/> 以下で最も高い床の上に出す。</summary>
    private static FighterState Spawn(
        DungeonRules rules, LineMap map, ReadOnlySpan<FighterState> fighters, int index, float s, float maxY)
    {
        var facing = s >= fighters[FindNearestPlayer(rules, fighters, s)].S ? -1 : 1;
        var state = FighterState.CreateGrounded(map, s, rules.Specs[index], facing, FighterState.EnemyTeam);
        state.Y = state.SpawnY = map.GetFloorBelow(state.S, maxY);

        // 前の敵に当たった攻撃と取り違えないよう、技の通し番号は同じ枠で引き継ぐ。
        state.AttackInstanceId = fighters[index].AttackInstanceId;
        return state;
    }
}
