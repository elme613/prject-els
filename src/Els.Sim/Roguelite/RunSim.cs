using System.Numerics;

namespace Els.Sim;

/// <summary>
/// ラン全体（敵の操作・戦闘・ステージ進行・ルート分岐・カード選択）を進める純粋関数。
/// 結果は <see cref="RunSnapshot"/> と引数だけで決まるので、写し取っておけばどのティックへも巻き戻せる。
/// </summary>
public static class RunSim
{
    /// <summary>1-1 から始める。</summary>
    /// <param name="seed">カード抽選の種。</param>
    public static void Start(RunRules rules, uint seed, RunSnapshot state)
    {
        state.World = new WorldState();
        state.Run = new RunState { Seed = seed, WorldId = rules.World.Id, Chapter = 1, Stage = 1, RerollsLeft = rules.StartingRerolls };
        SetSkills(ref state.Run, rules.StartingSkills);
        var map = rules.GetActiveMap(state.Run);
        Array.Fill(state.Fighters, FighterState.CreateVanished(map, map.MaxS));
        state.Fighters[RunRules.Player] = FighterState.CreateGrounded(map, map.MinS, rules.GetSpecs(state.Run)[RunRules.Player]);
        EnterStage(rules, state, 1, 1);
    }

    /// <summary>1ティック進める。カードや行き先を選んでいる間と、特殊ノードの中では何も進まない。</summary>
    /// <param name="input">プレイヤーの入力。戦闘中以外は無視する。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。長さは <see cref="RunRules.FighterCount"/>。</param>
    /// <param name="enemyAiEnabled">敵が自分で動くか。false なら立っているだけになる。</param>
    public static void Step(
        RunRules rules, RunSnapshot state, InputFrame input, Span<FighterEvents> events, bool enemyAiEnabled = true)
    {
        ref var run = ref state.Run;
        if (run.IsPaused)
        {
            events.Clear();
            return;
        }

        run.PhaseTicks++;
        if (run.Phase is RunPhase.Combat or RunPhase.BossIntro)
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
                DecideEnemyInputs(rules, specs, state, inputs);
            }
        }

        var isGimmickFight = run is { Phase: RunPhase.Combat, Node: NodeKind.AreaBoss };
        ref var boss = ref state.Fighters[RunRules.Boss];
        if (isGimmickFight && !boss.IsDefeated && !boss.IsCoreExposed)
        {
            // コアが露出するまで、常にスーパーアーマーで耐える。
            boss.SuperArmorTimer = 2;
        }

        var wasFrozen = state.World.IsSkillFreezing;
        var previousHp = state.Fighters[RunRules.Player].Hp;
        CombatWorld.Step(state.Fighters, inputs, specs, rules.GetActiveMap(run), events, ref state.World, state.Projectiles);
        if (run.IsFinished)
        {
            return;
        }

        if (run.SubPhase == RunSubPhase.WipeoutTransition)
        {
            if (run.PhaseTicks >= RunRules.WipeoutTicks)
            {
                LeaveClearedStage(rules, state);
            }

            return;
        }

        if (isGimmickFight && !wasFrozen)
        {
            StageHazardSim.Step(rules.GetActiveMap(run), specs, state, events, enemyAiEnabled);
        }

        UpdateRecords(specs, state.Fighters, events, previousHp, ref run);
        AdvancePhase(rules, state);
    }

    /// <summary>並んでいるカードかスキルを1つ取り、突破したステージの次（行き先の選択・大型ボス・次のチャプター・エリアボス）へ進む。</summary>
    /// <param name="slot">カードの位置（0〜2）。</param>
    /// <returns>カードを選ぶ場面でないか、その位置に何も並んでいなければ false で、何も変えない。</returns>
    public static bool ChooseDraft(RunRules rules, RunSnapshot state, int slot)
    {
        ref var run = ref state.Run;
        if (!run.IsAwaitingDraft || !run.HasDraftChoice(slot))
        {
            return false;
        }

        var card = run.GetDraftCard(slot);
        var skill = run.GetDraftSkill(slot);
        run.ClearDraft();
        if (skill is { } skillIndex)
        {
            LearnSkill(ref run, skillIndex);
        }
        else
        {
            GrantCard(rules, state, card);
        }

        AdvanceAfterStage(rules, state);
        return true;
    }

    /// <summary>並んでいる行き先を1つ選び、次のステージ（X-2〜X-7）のそのレーンへ進む。</summary>
    /// <param name="slot">行き先の位置（0〜2）。</param>
    /// <returns>行き先を選ぶ場面でないか、その位置に行き先がなければ false で、何も変えない。</returns>
    public static bool ChooseRoute(RunRules rules, RunSnapshot state, int slot)
    {
        ref var run = ref state.Run;
        if (!run.IsAwaitingRoute || run.GetRouteNode(slot) is not { } node)
        {
            return false;
        }

        EnterStage(rules, state, run.Chapter, run.Stage + 1, node: node, lane: run.GetRouteLane(slot));
        return true;
    }

    /// <summary>休憩マップのアクション。HPとMPを全回復し、全スキルの再使用待ちをなくす。</summary>
    /// <returns>休憩マップの中でないか、すでにアクションを使っていれば false で、何も変えない。</returns>
    public static bool UseRestHeal(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        if (!run.CanUseRestAction)
        {
            return false;
        }

        ref var player = ref state.Fighters[RunRules.Player];
        player.RefillResources(rules.GetSpecs(run)[RunRules.Player]);
        player.ResetSkillCooldowns();
        run.RestActionUsed = true;
        return true;
    }

    /// <summary>
    /// 休憩マップのアクション。2つ目の職業を決める（選び直しもできる）。最大HPが増えた分は回復する。
    /// 選んだ職業のスキルが、未習得としてカード選択とショップに並ぶようになる。選び直すと、前の2つ目の職業のスキルは失う。
    /// </summary>
    /// <returns>アクションを使えないか、すでにその職業なら false で、何も変えない。</returns>
    public static bool UseRestClassChange(RunRules rules, RunSnapshot state, WeaponKind secondary)
    {
        ref var run = ref state.Run;
        if (!run.CanUseRestAction || !Enum.IsDefined(secondary) || run.SecondaryWeapon == secondary)
        {
            return false;
        }

        var previousMaxHp = rules.GetSpecs(run)[RunRules.Player].MaxHp;
        ForgetSubClassSkills(ref run, rules.PrimarySkillPool.Count);
        run.SecondaryClass = (byte)((int)secondary + 1);
        run.RestActionUsed = true;

        ref var player = ref state.Fighters[RunRules.Player];
        var spec = rules.GetSpecs(run)[RunRules.Player];
        player.Hp = Math.Min(player.Hp + Math.Max(spec.MaxHp - previousMaxHp, 0), spec.MaxHp);

        // 転職前のスキルで得た強化は、別の職業へ持ち越さない。
        player.PhantomBladeTimer = 0;
        player.AttackBuffTimer = 0;
        return true;
    }

    /// <summary>休憩マップのアクション。スキル枠1つの強化レベルを1上げる。</summary>
    /// <param name="slot">スキル枠（0〜3）。</param>
    /// <returns>アクションを使えないか、枠がないか、すでに上限なら false で、何も変えない。</returns>
    public static bool UseRestUpgradeSkill(RunRules rules, RunSnapshot state, int slot)
    {
        ref var run = ref state.Run;
        if (!run.CanUseRestAction
            || slot is < 0 or >= SkillTable.SlotCount
            || rules.GetSpecs(run)[RunRules.Player].Skills[slot] is null
            || run.GetSkillLevel(slot) >= RunState.MaxSkillUpgradeLevel)
        {
            return false;
        }

        RaiseSkillLevel(ref run, slot, 1);
        run.RestActionUsed = true;
        return true;
    }

    /// <summary>
    /// 習得済みのスキルを枠に入れる。別の枠にあれば入れ替え、どの枠にもなければ元のスキルと置き換える。強化レベルと再使用待ちは
    /// 枠に残るが、空き枠へ移すときだけは一緒に移す（元の枠が空くので、強化が失われたり、待ちが消えたりしないようにする）。
    /// </summary>
    /// <param name="slot">スキル枠（0〜3）。</param>
    /// <param name="skillIndex">スキル一覧（<see cref="RunRules.GetSkillPool"/>）での番号。</param>
    /// <returns>枠がないか、未習得か、すでにその枠にあれば false で、何も変えない。</returns>
    public static bool EquipSkill(RunRules rules, RunSnapshot state, int slot, int skillIndex)
    {
        ref var run = ref state.Run;
        if (slot is < 0 or >= SkillTable.SlotCount
            || skillIndex < 0 || skillIndex >= rules.GetSkillPool(run).Count
            || !run.IsSkillUnlocked(skillIndex)
            || run.SkillSlots[slot] == skillIndex)
        {
            return false;
        }

        var from = run.SkillSlots.IndexOf(skillIndex);
        if (from < 0)
        {
            run.SkillSlots = run.SkillSlots.With(slot, skillIndex);
            return true;
        }

        if (run.SkillSlots[slot] == RunSkillSlots.Empty)
        {
            SwapSlotState(ref run, ref state.Fighters[RunRules.Player], from, slot);
        }

        run.SkillSlots = run.SkillSlots.Swap(from, slot);
        return true;
    }

    /// <summary>ランの外の準備エリア用。未習得の制限をなくし、出撃前に選んだ配置のスキルをすべて使えるようにする。</summary>
    public static void EquipAllSkills(SkillTable skills, RunSnapshot state) => SetSkills(ref state.Run, RunSkillSlots.FromTable(skills));

    /// <summary>ショップの商品を1つ買い、価格の分だけ <see cref="RunState.Coins"/> を減らして、効果をその場で反映する。</summary>
    /// <param name="slot">棚の位置（<see cref="ShopItemDef.Slot"/>）。</param>
    /// <returns>
    /// ショップの中でないか、その棚に商品がないか、購入済みか、コインが足りないか、買っても何も変わらなければ false で、何も変えない。
    /// </returns>
    public static bool TryBuyShopItem(RunRules rules, RunSnapshot state, int slot)
    {
        ref var run = ref state.Run;
        if (!run.IsInShop
            || Array.Find(ShopCatalog.GetStock(run, rules), i => i.Slot == slot) is not { } item
            || run.IsShopItemPurchased(slot)
            || run.Coins < item.Price
            || !ShopCatalog.IsUseful(item, rules.GetSpecs(run)[RunRules.Player], state.Fighters[RunRules.Player]))
        {
            return false;
        }

        switch (item.Kind)
        {
            case ShopItemKind.UpgradeCard:
                GrantCard(rules, state, item.CardId);
                break;
            case ShopItemKind.SkillUpgrade:
                RaiseSkillLevel(ref run, item.SkillSlot, item.SkillLevels);
                break;
            case ShopItemKind.SkillUnlock:
                LearnSkill(ref run, item.SkillIndex, item.SkillLevels);
                break;
            default:
                state.Fighters[RunRules.Player].RefillResources(rules.GetSpecs(run)[RunRules.Player]);
                break;
        }

        run.Coins -= item.Price;
        run.ShopPurchasedMask |= (byte)(1 << slot);
        return true;
    }

    /// <summary>休憩・イベント・ショップを終え、カード選択を挟まずに次へ進む。休憩の効果は、中で選んだアクションだけで決まる。</summary>
    /// <returns>特殊ノードの中でなければ false で、何も変えない。</returns>
    public static bool CompleteSpecialNode(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        if (!run.IsInSpecialNode)
        {
            return false;
        }

        if (run.Node == NodeKind.Event)
        {
            run.BonusShards += RunRules.EventShards;
        }

        AdvanceAfterStage(rules, state);
        return true;
    }

    /// <summary>
    /// デバッグ用。取得カードや戦績はそのままに、指定したステージのレーン 0 へ移る。倒れていれば全回復し、
    /// 地図の内容によらず X-2〜X-6 は雑魚戦、X-7 は精鋭戦になる。移った先より後ろの踏破履歴は消す。
    /// </summary>
    /// <param name="isAreaBoss">エリアボスへ移るか。true なら他の2つは無視する。</param>
    /// <returns>存在しないステージなら false で、何も変えない。</returns>
    public static bool DebugJumpToStage(RunRules rules, RunSnapshot state, int chapter, int stage, bool isAreaBoss = false)
    {
        if (isAreaBoss)
        {
            (chapter, stage) = (RunRules.ChapterCount, RunRules.StagesPerChapter);
        }
        else if (chapter is < 1 or > RunRules.ChapterCount || stage is < 1 or > RunRules.StagesPerChapter)
        {
            return false;
        }

        ref var run = ref state.Run;
        ref var player = ref state.Fighters[RunRules.Player];
        if (player.IsDefeated)
        {
            player.Hp = rules.GetSpecs(run)[RunRules.Player].MaxHp;
        }

        run.Rank = default;
        run.ClearDraft();
        EnterStage(rules, state, chapter, stage, isAreaBoss);
        for (var floor = run.Floor + 1; floor <= RunRules.FloorCount; floor++)
        {
            run.SetVisitedLane(floor, RunState.UnvisitedLane);
        }

        return true;
    }

    /// <summary>デバッグ用。指定したステージを突破してカードも選び終えたことにし、次のステージの行き先の選択へ移る。</summary>
    /// <returns>その次に分岐がなければ false で、何も変えない。</returns>
    public static bool DebugJumpToRoute(RunRules rules, RunSnapshot state, int chapter, int stage)
    {
        if (stage >= RunRules.StagesPerChapter - 1 || !DebugJumpToStage(rules, state, chapter, stage))
        {
            return false;
        }

        VanishEnemies(state, rules.GetActiveMap(state.Run));
        state.Run.EnemiesAlive = 0;
        AdvanceAfterStage(rules, state);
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
        rules.RollDraft(ref run);
        return true;
    }

    /// <summary>報酬の計算に使う戦績をまとめる。</summary>
    public static RunResult GetResult(RunRules rules, in RunState run) => new()
    {
        Weapon = rules.Weapon,
        Cleared = run.Phase == RunPhase.StageClear,
        FloorReached = run.Floor,
        EnemiesDefeated = run.TotalEnemiesDefeated,
        BonusShards = run.BonusShards,
        MaxCombo = run.MaxCombo,
        DamageTaken = run.DamageTaken,
        ElapsedTicks = run.ElapsedTicks,
        Rank = run.Rank,
    };

    private static void DecideEnemyInputs(RunRules rules, ReadOnlySpan<FighterSpec> specs, RunSnapshot state, Span<InputFrame> inputs)
    {
        ref readonly var player = ref state.Fighters[RunRules.Player];
        var elite = state.Run.Chapter >= rules.World.EliteAiFromChapter;
        for (var i = 0; i < RunRules.MinionCount; i++)
        {
            var index = RunRules.FirstMinion + i;
            inputs[index] = EnemyAi.DecideInput(state.Fighters[index], player, state.World, ref state.MinionAi[i], elite);
        }

        ref readonly var boss = ref state.Fighters[RunRules.Boss];
        inputs[RunRules.Boss] = state.Run.Node == NodeKind.AreaBoss
            ? BossAi.DecideAreaBossInput(boss, player, specs[RunRules.Boss], state.World, !state.Gimmick.IsRunning, ref state.BossAi)
            : BossAi.DecideInput(boss, player, specs[RunRules.Boss], state.World, ref state.BossAi, rules.GetActiveMap(state.Run));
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

        run.IsBossEnraged = run.Node.IsBoss() && BossAi.IsEnraged(fighters[RunRules.Boss], specs[RunRules.Boss]);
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
        else if (AreAllEnemiesDefeated(state.Fighters))
        {
            run.IsBossEnraged = false;
            run.Coins += RunRules.GetClearCoins(run.Node, run.Chapter);
            if (run.IsAreaBoss)
            {
                run.Rank = RunRules.CalculateRank(run.ElapsedTicks, run.MaxCombo, run.DamageTaken);
                SetPhase(ref run, RunPhase.StageClear);
            }
            else
            {
                if (run.Node == NodeKind.EliteBoss)
                {
                    HealPlayer(rules, state, RunRules.EliteClearHealPercent);
                }

                SetPhase(ref run, RunPhase.Intermission, RunSubPhase.WipeoutTransition);
            }
        }

        if (run.Phase is not (RunPhase.Combat or RunPhase.BossIntro))
        {
            StageHazardSim.Reset(state);
        }
    }

    /// <summary>WIPEOUT 演出の後、カードの選択へ移る。全カードを上限まで取り、全スキルを習得していれば、選択を飛ばして次へ進む。</summary>
    private static void LeaveClearedStage(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        if (!rules.CanDraft(run))
        {
            AdvanceAfterStage(rules, state);
            return;
        }

        SetPhase(ref run, RunPhase.Intermission, RunSubPhase.Draft);
        rules.RollDraft(ref run);
    }

    /// <summary>終えたステージの番号に応じて、行き先の選択・大型ボス・次のチャプター・エリアボスのいずれかへ進む。</summary>
    private static void AdvanceAfterStage(RunRules rules, RunSnapshot state)
    {
        ref var run = ref state.Run;
        if (run.Stage < RunRules.StagesPerChapter - 1)
        {
            SetPhase(ref run, RunPhase.Intermission, RunSubPhase.RouteSelect);
            RollRoutes(ref run);
        }
        else if (run.Stage < RunRules.StagesPerChapter)
        {
            EnterStage(rules, state, run.Chapter, RunRules.StagesPerChapter);
        }
        else if (run.Chapter < RunRules.ChapterCount)
        {
            EnterStage(rules, state, run.Chapter + 1, 1);
        }
        else
        {
            EnterStage(rules, state, run.Chapter, RunRules.StagesPerChapter, isAreaBoss: true);
        }
    }

    /// <summary>カードを1枚加える。最大HPの増えるカードなら、増えた分を回復する。</summary>
    private static void GrantCard(RunRules rules, RunSnapshot state, UpgradeId card)
    {
        ref var run = ref state.Run;
        run.Cards = run.Cards.Add(card);
        if (card == UpgradeId.GuardCrystal)
        {
            state.Fighters[RunRules.Player].Heal(BuildModifiers.GuardCrystalHp, rules.GetSpecs(run)[RunRules.Player]);
        }
    }

    /// <summary>枠の中身を <paramref name="slots"/> にし、そこに入っているスキルだけを習得済みにする。</summary>
    private static void SetSkills(ref RunState run, RunSkillSlots slots)
    {
        run.SkillSlots = slots;
        run.UnlockedSkillsMask = slots.SkillsMask;
    }

    /// <summary>スキルを習得する。空き枠があれば先頭の枠に入れ、その枠の強化レベルを <paramref name="levels"/> 上げる。</summary>
    private static void LearnSkill(ref RunState run, int skillIndex, int levels = 0)
    {
        run.UnlockedSkillsMask |= (ushort)(1 << skillIndex);
        if (run.SkillSlots.FirstEmptySlot is var slot and >= 0)
        {
            run.SkillSlots = run.SkillSlots.With(slot, skillIndex);
            RaiseSkillLevel(ref run, slot, levels);
        }
    }

    /// <summary>
    /// 2つ目の職業のスキルを、習得済みからも枠からも外す。空いた枠には、習得済みで装備していない最初の職業のスキルを先頭から入れ、
    /// 足りなければ空き枠にする。強化レベルは枠に残すので、次に入るスキルへ引き継がれる。
    /// </summary>
    private static void ForgetSubClassSkills(ref RunState run, int primaryCount)
    {
        run.UnlockedSkillsMask &= (ushort)((1 << primaryCount) - 1);
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            if (run.SkillSlots[slot] < primaryCount)
            {
                continue;
            }

            var spare = run.UnlockedSkillsMask & ~run.SkillSlots.SkillsMask;
            run.SkillSlots = run.SkillSlots.With(slot, spare == 0 ? RunSkillSlots.Empty : BitOperations.TrailingZeroCount(spare));
        }
    }

    /// <summary>空き枠へスキルを移すとき、枠の強化レベルと再使用待ちを入れ替える。ショップの中なら、品揃えの基準も入れ替える。</summary>
    private static void SwapSlotState(ref RunState run, ref FighterState player, int a, int b)
    {
        var (level, cooldown) = (run.GetSkillLevel(a), player.GetSkillCooldown(a));
        SetSkillLevel(ref run, a, run.GetSkillLevel(b));
        SetSkillLevel(ref run, b, level);
        player.SetSkillCooldown(a, player.GetSkillCooldown(b));
        player.SetSkillCooldown(b, cooldown);
        run.SwapShopEntrySlots(a, b);
    }

    private static void RaiseSkillLevel(ref RunState run, int slot, int levels) =>
        SetSkillLevel(ref run, slot, Math.Min(run.GetSkillLevel(slot) + levels, RunState.MaxSkillUpgradeLevel));

    private static void SetSkillLevel(ref RunState run, int slot, int value)
    {
        var level = (byte)value;
        switch (slot)
        {
            case 0: run.SkillLevel0 = level; break;
            case 1: run.SkillLevel1 = level; break;
            case 2: run.SkillLevel2 = level; break;
            default: run.SkillLevel3 = level; break;
        }
    }

    private static void HealPlayer(RunRules rules, RunSnapshot state, int percent)
    {
        var spec = rules.GetSpecs(state.Run)[RunRules.Player];
        state.Fighters[RunRules.Player].Heal(spec.MaxHp * percent / 100, spec);
    }

    private static bool AreAllEnemiesDefeated(ReadOnlySpan<FighterState> fighters)
    {
        for (var i = RunRules.FirstMinion; i < fighters.Length; i++)
        {
            if (!fighters[i].IsDefeated)
            {
                return false;
            }
        }

        return true;
    }

    private static void SetPhase(ref RunState run, RunPhase phase, RunSubPhase subPhase = RunSubPhase.None)
    {
        run.Phase = phase;
        run.SubPhase = subPhase;
        run.PhaseTicks = 0;
    }

    /// <summary>今のレーンから枝が伸びている、次のステージのノードだけを行き先に並べる。</summary>
    private static void RollRoutes(ref RunState run)
    {
        ClearRoutes(ref run);
        Span<NodeKind> nodes = stackalloc NodeKind[WorldMapGraph.MaxLanes];
        var count = WorldMapGraph.GetStageNodes(run.Seed, run.Chapter, run.Stage + 1, isAreaBoss: false, nodes);
        var mask = WorldMapGraph.GetOutgoingMask(run.Seed, run.Chapter, run.Stage, run.NodeLane);
        for (var lane = 0; lane < count; lane++)
        {
            if ((mask & (1 << lane)) == 0)
            {
                continue;
            }

            switch (run.RouteCount++)
            {
                case 0:
                    (run.Route0, run.RouteLane0) = (nodes[lane], (byte)lane);
                    break;
                case 1:
                    (run.Route1, run.RouteLane1) = (nodes[lane], (byte)lane);
                    break;
                default:
                    (run.Route2, run.RouteLane2) = (nodes[lane], (byte)lane);
                    break;
            }
        }
    }

    private static void ClearRoutes(ref RunState run)
    {
        run.RouteCount = 0;
        run.Route0 = run.Route1 = run.Route2 = default;
        run.RouteLane0 = run.RouteLane1 = run.RouteLane2 = 0;
    }

    /// <summary>プレイヤーをステージの入口へ移し、そのステージの敵を出す。</summary>
    /// <param name="node">null なら、ステージの番号で決まる種類。</param>
    /// <param name="lane">ノードのレーン。1つしかないステージでは 0。</param>
    private static void EnterStage(
        RunRules rules, RunSnapshot state, int chapter, int stage, bool isAreaBoss = false, NodeKind? node = null, int lane = 0)
    {
        ref var run = ref state.Run;
        (run.Chapter, run.Stage, run.IsAreaBoss) = (chapter, stage, isAreaBoss);
        run.Node = node ?? (isAreaBoss ? NodeKind.AreaBoss
            : stage == RunRules.StagesPerChapter - 1 ? NodeKind.EliteBoss
            : stage == RunRules.StagesPerChapter ? NodeKind.LargeBoss
            : NodeKind.Battle);
        run.NodeLane = (byte)lane;
        run.SetVisitedLane(run.Floor, lane);
        ClearRoutes(ref run);
        run.IsBossEnraged = false;
        run.RestActionUsed &= run.Node != NodeKind.Rest;
        if (run.Node == NodeKind.Shop)
        {
            run.EnterShop();
        }

        if (run.Node.IsSpecial())
        {
            SetPhase(ref run, RunPhase.Intermission, RunSubPhase.SpecialNode);
        }
        else
        {
            SetPhase(ref run, run.Node.IsBoss() ? RunPhase.BossIntro : RunPhase.Combat);
        }

        var map = rules.GetActiveMap(run);
        run.ActiveMinS = map.MinS;
        run.ActiveMaxS = map.MaxS;

        var specs = rules.GetSpecs(run);
        var layout = rules.World.GetLayout(chapter, stage, isAreaBoss);
        Array.Clear(state.Projectiles);
        StageHazardSim.Reset(state);
        state.World.EndSkillFreeze();
        state.Fighters[RunRules.Player] = MoveToStage(
            state.Fighters[RunRules.Player], map, layout.PlayerS, specs[RunRules.Player]);

        VanishEnemies(state, map);
        Array.Clear(state.MinionAi);
        state.BossAi = BossAiState.Create();
        run.EnemiesAlive = rules.World.GetMinionCount(chapter, stage, run.Node);
        for (var i = 0; i < run.EnemiesAlive; i++)
        {
            var (s, height) = rules.World.GetMinionSpawn(chapter, stage, run.Node, i);
            SpawnEnemy(state, specs, map, RunRules.FirstMinion + i, s, height);
            state.MinionAi[i] = EnemyAiState.Create(i);
        }

        if (run.Node.IsBoss())
        {
            SpawnEnemy(state, specs, map, RunRules.Boss, rules.World.GetBossSpawnS(chapter, stage, isAreaBoss, run.Node), 0f);
            run.EnemiesAlive++;
        }
    }

    private static void VanishEnemies(RunSnapshot state, LineMap map)
    {
        for (var i = RunRules.FirstMinion; i < RunRules.FighterCount; i++)
        {
            state.Fighters[i] = FighterState.CreateVanished(map, map.MaxS) with { AttackInstanceId = state.Fighters[i].AttackInstanceId };
        }
    }

    /// <summary>HP・MP・再使用待ち・強化の残りだけを引き継ぎ、動きや被弾の途中の状態は捨てて入口に立たせる。</summary>
    private static FighterState MoveToStage(in FighterState player, LineMap map, float s, FighterSpec spec) =>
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
            PhantomBladeTimer = player.PhantomBladeTimer,
            AttackBuffTimer = player.AttackBuffTimer,
        };

    /// <summary>プレイヤーのいる左を向いた敵を、地面からの高さ <paramref name="height"/> 以下で最も高い床の上に出す。</summary>
    private static void SpawnEnemy(RunSnapshot state, ReadOnlySpan<FighterSpec> specs, LineMap map, int index, float s, float height)
    {
        var enemy = FighterState.CreateGrounded(map, s, specs[index], -1, FighterState.EnemyTeam);

        // 起伏の上の水平な足場は、地面の低い側では段の高さより少し高くなる。
        var groundY = map.GetGroundY(enemy.S);
        var maxY = groundY + height + (height > 0f && map.GroundProfile.Count > 0 ? PlatformGenerator.MaxLevelRise : 0f);

        // 道中分岐では、指定の高さに奥ルートの床があれば奥へ、なければ手前の地面へ出す。
        var floorY = map.GetFloorBelow(enemy.S, maxY, depthLane: 1);
        enemy.Y = enemy.SpawnY = floorY <= maxY ? floorY : map.GetFloorBelow(enemy.S, maxY);
        enemy.DepthLane = map.MidSplit is { } split && split.ContainsS(enemy.S) && enemy.Y > groundY + 0.08f ? (byte)1 : (byte)0;

        // 前の敵に当たった攻撃と取り違えないよう、技の通し番号は同じ枠で引き継ぐ。
        enemy.AttackInstanceId = state.Fighters[index].AttackInstanceId;
        state.Fighters[index] = enemy;
    }
}
