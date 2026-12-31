namespace Els.Sim;

/// <summary>
/// 4フロアのラン全体（敵の操作・戦闘・フロア進行・カード選択）を進める純粋関数。
/// 結果は <see cref="RunSnapshot"/> と引数だけで決まるので、写し取っておけばどのティックへも巻き戻せる。
/// </summary>
public static class RunSim
{
    /// <summary>フロア1から始める。</summary>
    /// <param name="seed">カード抽選の種。</param>
    public static void Start(RunRules rules, uint seed, RunSnapshot state)
    {
        state.World = new WorldState();
        state.Run = new RunState { Seed = seed, Floor = 1, RerollsLeft = rules.StartingRerolls };
        var map = rules.GetActiveMap(state.Run);
        Array.Fill(state.Fighters, FighterState.CreateVanished(map, map.MaxS));
        state.Fighters[RunRules.Player] = FighterState.CreateGrounded(map, map.MinS, rules.GetSpecs(state.Run)[RunRules.Player]);
        EnterFloor(rules, state, 1);
    }

    /// <summary>1ティック進める。カードを選んでいる間は何も進まない。</summary>
    /// <param name="input">プレイヤーの入力。ボスの登場演出中と決着後は無視する。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。長さは <see cref="RunRules.FighterCount"/>。</param>
    /// <param name="enemyAiEnabled">敵が自分で動くか。false なら立っているだけになる。</param>
    public static void Step(
        RunRules rules, RunSnapshot state, InputFrame input, Span<FighterEvents> events, bool enemyAiEnabled = true)
    {
        ref var run = ref state.Run;
        if (run.IsAwaitingDraft)
        {
            events.Clear();
            return;
        }

        run.PhaseTicks++;
        if (!run.IsFinished)
        {
            run.ElapsedTicks++;
        }

        var specs = rules.GetSpecs(run);
        Span<InputFrame> inputs = stackalloc InputFrame[RunRules.FighterCount];
        inputs.Clear();
        if (run.Phase == RunPhase.Combat)
        {
            inputs[RunRules.Player] = input;
            if (enemyAiEnabled)
            {
                DecideEnemyInputs(specs, state, inputs);
            }
        }

        var previousHp = state.Fighters[RunRules.Player].Hp;
        CombatWorld.Step(state.Fighters, inputs, specs, rules.GetActiveMap(run), events, ref state.World, state.Projectiles);
        if (run.IsFinished)
        {
            return;
        }

        UpdateRecords(specs, state.Fighters, events, previousHp, ref run);
        AdvancePhase(rules, state);
    }

    /// <summary>並んでいるカードを1枚取り、次のフロアを始める。</summary>
    /// <param name="slot">カードの位置（0〜2）。</param>
    /// <returns>カードを選ぶ場面でないか、その位置にカードがなければ false で、何も変えない。</returns>
    public static bool ChooseDraft(RunRules rules, RunSnapshot state, int slot)
    {
        ref var run = ref state.Run;
        var card = run.GetDraftCard(slot);
        if (!run.IsAwaitingDraft || card == UpgradeId.None)
        {
            return false;
        }

        run.Cards = run.Cards.Add(card);
        run.Draft0 = run.Draft1 = run.Draft2 = UpgradeId.None;
        if (card == UpgradeId.GuardCrystal)
        {
            state.Fighters[RunRules.Player].Heal(BuildModifiers.GuardCrystalHp, rules.GetSpecs(run)[RunRules.Player]);
        }

        EnterFloor(rules, state, run.Floor + 1);
        return true;
    }

    /// <summary>引き直しを1回使い、3枚を並べ直す。</summary>
    /// <returns>カードを選ぶ場面でないか、回数が残っていなければ false で、何も変えない。</returns>
    public static bool RerollDraft(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        if (!run.IsAwaitingDraft || run.RerollsLeft <= 0)
        {
            return false;
        }

        run.RerollsLeft--;
        run.RerollsUsed++;
        RollDraft(rules, ref run);
        return true;
    }

    /// <summary>報酬の計算に使う戦績をまとめる。</summary>
    public static RunResult GetResult(RunRules rules, in RunState run) => new()
    {
        Weapon = rules.Weapon,
        Cleared = run.Phase == RunPhase.StageClear,
        FloorReached = run.Floor,
        EnemiesDefeated = run.TotalEnemiesDefeated,
        MaxCombo = run.MaxCombo,
        DamageTaken = run.DamageTaken,
        ElapsedTicks = run.ElapsedTicks,
        Rank = run.Rank,
    };

    private static void DecideEnemyInputs(ReadOnlySpan<FighterSpec> specs, RunSnapshot state, Span<InputFrame> inputs)
    {
        ref readonly var player = ref state.Fighters[RunRules.Player];
        var elite = state.Run.Floor == RunRules.EliteFloor;
        for (var i = 0; i < RunRules.MinionCount; i++)
        {
            var index = RunRules.FirstMinion + i;
            inputs[index] = EnemyAi.DecideInput(state.Fighters[index], player, state.World, ref state.MinionAi[i], elite);
        }

        inputs[RunRules.Boss] = BossAi.DecideInput(
            state.Fighters[RunRules.Boss], player, specs[RunRules.Boss], state.World, ref state.BossAi);
    }

    private static void UpdateRecords(
        ReadOnlySpan<FighterSpec> specs,
        ReadOnlySpan<FighterState> fighters,
        ReadOnlySpan<FighterEvents> events,
        int previousPlayerHp,
        ref RunState run)
    {
        ref readonly var player = ref fighters[RunRules.Player];
        run.MaxCombo = Math.Max(run.MaxCombo, player.ComboCount);
        run.DamageTaken += Math.Max(previousPlayerHp - player.Hp, 0);
        run.EnemiesAlive = 0;
        for (var i = RunRules.FirstMinion; i < fighters.Length; i++)
        {
            run.EnemiesAlive += fighters[i].IsVanished ? 0 : 1;
            run.TotalEnemiesDefeated += (events[i] & FighterEvents.Defeated) != 0 ? 1 : 0;
        }

        run.IsBossEnraged = run.Floor == RunRules.BossFloor && BossAi.IsEnraged(fighters[RunRules.Boss], specs[RunRules.Boss]);
    }

    /// <summary>条件を満たしていれば次の段階へ移る。相打ちで同時に倒れたときは、敗北を優先する。</summary>
    private static void AdvancePhase(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        ref var player = ref state.Fighters[RunRules.Player];
        if (player.IsDefeated)
        {
            run.IsBossEnraged = false;
            SetPhase(ref run, RunPhase.GameOver);
        }
        else if (run.Phase == RunPhase.BossIntro)
        {
            if (run.PhaseTicks >= DungeonRules.BossIntroTicks)
            {
                SetPhase(ref run, RunPhase.Combat);
            }
        }
        else if (run.Floor == RunRules.BossFloor)
        {
            if (state.Fighters[RunRules.Boss].IsDefeated)
            {
                run.Rank = RunRules.CalculateRank(run.ElapsedTicks, run.MaxCombo, run.DamageTaken);
                SetPhase(ref run, RunPhase.StageClear);
            }
        }
        else if (run.EnemiesAlive == 0)
        {
            if (run.Floor == RunRules.EliteFloor)
            {
                var spec = rules.GetSpecs(run)[RunRules.Player];
                player.Heal(spec.MaxHp * RunRules.EliteClearHealPercent / 100, spec);
            }

            SetPhase(ref run, RunPhase.Draft);
            RollDraft(rules, ref run);
        }
    }

    private static void SetPhase(ref RunState run, RunPhase phase)
    {
        run.Phase = phase;
        run.PhaseTicks = 0;
    }

    /// <summary>種・フロア・引き直した回数から、その場の3枚を決める。</summary>
    private static void RollDraft(RunRules rules, ref RunState run)
    {
        var seed = UpgradeCatalog.Mix(run.Seed + UpgradeCatalog.Mix((uint)((run.Floor << 8) | run.RerollsUsed)));
        UpgradeCatalog.RollDraft(seed, rules.Weapon, run.Cards, out run.Draft0, out run.Draft1, out run.Draft2);
    }

    /// <summary>プレイヤーをフロアの入口へ移し、そのフロアの敵を出す。</summary>
    private static void EnterFloor(RunRules rules, RunSnapshot state, int floor)
    {
        ref var run = ref state.Run;
        run.Floor = floor;
        SetPhase(ref run, floor == RunRules.BossFloor ? RunPhase.BossIntro : RunPhase.Combat);
        var map = rules.GetActiveMap(run);
        run.ActiveMinS = map.MinS;
        run.ActiveMaxS = map.MaxS;

        var specs = rules.GetSpecs(run);
        Array.Clear(state.Projectiles);
        state.World.EndSkillFreeze();
        state.Fighters[RunRules.Player] = MoveToFloor(
            state.Fighters[RunRules.Player], map, RunRules.GetPlayerStartS(floor), specs[RunRules.Player]);

        for (var i = RunRules.FirstMinion; i < RunRules.FighterCount; i++)
        {
            state.Fighters[i] = FighterState.CreateVanished(map, map.MaxS) with { AttackInstanceId = state.Fighters[i].AttackInstanceId };
        }

        Array.Clear(state.MinionAi);
        state.BossAi = BossAiState.Create();
        var spawns = RunRules.GetMinionSpawns(floor);
        for (var i = 0; i < spawns.Length; i++)
        {
            SpawnEnemy(state, specs, map, RunRules.FirstMinion + i, spawns[i].S, spawns[i].Y);
            state.MinionAi[i] = EnemyAiState.Create(i);
        }

        run.EnemiesAlive = spawns.Length;
        if (floor == RunRules.BossFloor)
        {
            SpawnEnemy(state, specs, map, RunRules.Boss, RunRules.BossSpawnS, map.GroundY);
            run.EnemiesAlive = 1;
        }
    }

    /// <summary>HP・MP・再使用待ち・強化の残りだけを引き継ぎ、動きや被弾の途中の状態は捨てて入口に立たせる。</summary>
    private static FighterState MoveToFloor(in FighterState player, LineMap map, float s, FighterSpec spec) =>
        FighterState.CreateGrounded(map, s, spec) with
        {
            Tick = player.Tick,
            Hp = Math.Min(player.Hp, spec.MaxHp),
            Mp = MathF.Min(player.Mp, spec.MaxMp),
            PrevButtons = player.PrevButtons,
            AttackInstanceId = player.AttackInstanceId,
            SkillCd0 = player.SkillCd0,
            SkillCd1 = player.SkillCd1,
            SkillCd2 = player.SkillCd2,
            SkillCd3 = player.SkillCd3,
            MpGainBuffTimer = player.MpGainBuffTimer,
            TeleportBuffTimer = player.TeleportBuffTimer,
            GiantSwordTimer = player.GiantSwordTimer,
            MotivationGauge = player.MotivationGauge,
            MotivationStacks = player.MotivationStacks,
            SeriousModeTimer = player.SeriousModeTimer,
        };

    /// <summary>プレイヤーのいる左を向いた敵を、<paramref name="maxY"/> 以下で最も高い床の上に出す。</summary>
    private static void SpawnEnemy(RunSnapshot state, ReadOnlySpan<FighterSpec> specs, LineMap map, int index, float s, float maxY)
    {
        var enemy = FighterState.CreateGrounded(map, s, specs[index], -1, FighterState.EnemyTeam);
        enemy.Y = enemy.SpawnY = map.GetFloorBelow(enemy.S, maxY);

        // 前の敵に当たった攻撃と取り違えないよう、技の通し番号は同じ枠で引き継ぐ。
        enemy.AttackInstanceId = state.Fighters[index].AttackInstanceId;
        state.Fighters[index] = enemy;
    }
}
