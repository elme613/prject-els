namespace Els.Sim.Tests;

/// <summary>ラン中のスキルの習得・配置と、カード選択・ショップに並ぶ未習得スキルの検証。</summary>
public class RunSkillTests
{
    private const WeaponKind Knight = WeaponKind.Greatsword;
    private const WeaponKind Archer = WeaponKind.Bow;
    private const WeaponKind Mage = WeaponKind.Staff;

    /// <summary>大剣のスキル一覧での番号。</summary>
    private const int Meteor = 2;
    private const int Counter = 6;
    private const ushort StarterMask = (1 << Meteor) | (1 << Counter);

    private static readonly LineMap Map = new(1f, 59f, 0f);

    private static (RunRules Rules, RunSnapshot State) Start(WeaponKind weapon = Knight, uint seed = 1, MetaUpgrades meta = default)
    {
        var rules = new RunRules(Map, FighterSpec.ForWeapon(weapon), meta);
        var state = new RunSnapshot();
        RunSim.Start(rules, seed, state);
        return (rules, state);
    }

    /// <summary>1-1 を突破し、カードの選択まで進める。習得済みのスキルと取得カードは変えない。</summary>
    private static void ReachDraft(RunRules rules, RunSnapshot state)
    {
        Assert.True(RunSim.DebugJumpToStage(rules, state, 1, 1));
        foreach (ref var enemy in state.Fighters.AsSpan(RunRules.FirstMinion))
        {
            if (!enemy.IsDefeated)
            {
                (enemy.Hp, enemy.Locomotion, enemy.DownTimer) = (0, FighterLocomotionState.Down, 1);
            }
        }

        var events = new FighterEvents[RunRules.FighterCount];
        for (var i = 0; i <= RunRules.WipeoutTicks; i++)
        {
            RunSim.Step(rules, state, InputFrame.Empty, events, enemyAiEnabled: false);
        }
    }

    private static void GoToShop(RunRules rules, RunSnapshot state, int chapter)
    {
        Assert.True(RunSim.DebugJumpToRoute(rules, state, chapter, 1));
        state.Run.Route0 = NodeKind.Shop;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        Assert.True(state.Run.IsInShop);
    }

    /// <summary>休憩マップに入り、2つ目の職業を選ぶ。</summary>
    private static void ChangeClass(RunRules rules, RunSnapshot state, WeaponKind secondary)
    {
        Assert.True(RunSim.DebugJumpToRoute(rules, state, 1, 1));
        state.Run.Route0 = NodeKind.Rest;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        Assert.True(RunSim.UseRestClassChange(rules, state, secondary));
    }

    /// <summary>カード選択にそのスキルを並べて選ぶ。</summary>
    private static void Learn(RunRules rules, RunSnapshot state, int skillIndex)
    {
        ReachDraft(rules, state);
        state.Run.DraftSkill0 = (byte)(skillIndex + 1);
        Assert.True(RunSim.ChooseDraft(rules, state, 0));
        Assert.True(state.Run.IsSkillUnlocked(skillIndex));
    }

    public static TheoryData<WeaponKind, WeaponKind> ClassPairs()
    {
        var data = new TheoryData<WeaponKind, WeaponKind>();
        foreach (var def in DualClassCatalog.All)
        {
            data.Add(def.Primary, def.Secondary);
        }

        return data;
    }

    private static int[] Slots(RunSnapshot state) => [.. Enumerable.Range(0, SkillTable.SlotCount).Select(i => state.Run.SkillSlots[i])];

    private static int[] DraftSkills(RunSnapshot state) =>
        [.. Enumerable.Range(0, UpgradeCatalog.DraftSize).Select(state.Run.GetDraftSkill).OfType<int>()];

    private static MoveId?[] Equipped(RunRules rules, RunSnapshot state) =>
        [.. Enumerable.Range(0, SkillTable.SlotCount).Select(i => rules.GetSpecs(state.Run)[RunRules.Player].Skills[i]?.MoveId)];

    private static ShopItemDef? FindUnlock(RunRules rules, RunSnapshot state) =>
        Array.Find(ShopCatalog.GetStock(state.Run, rules), i => i.Kind == ShopItemKind.SkillUnlock);

    /// <summary>並んでいる未習得スキルを1つ選び、その番号を返す。</summary>
    private static int LearnFromDraft(RunRules rules, RunSnapshot state)
    {
        ReachDraft(rules, state);
        var slot = Enumerable.Range(0, UpgradeCatalog.DraftSize).First(i => state.Run.GetDraftSkill(i) is not null);
        var skill = state.Run.GetDraftSkill(slot)!.Value;
        Assert.True(RunSim.ChooseDraft(rules, state, slot));
        return skill;
    }

    // ---- 1. 配置の値型 ----

    [Fact]
    public void Slots_RepresentEmpty_AndRoundTrip()
    {
        var slots = default(RunSkillSlots);
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), i => Assert.Equal(RunSkillSlots.Empty, slots[i]));
        Assert.Equal((0, (ushort)0), (slots.FirstEmptySlot, slots.SkillsMask));

        slots = slots.With(0, 7).With(3, 0);
        Assert.Equal((7, RunSkillSlots.Empty, RunSkillSlots.Empty, 0), (slots[0], slots[1], slots[2], slots[3]));
        Assert.Equal((1, 3, -1, (ushort)0b1000_0001), (slots.FirstEmptySlot, slots.IndexOf(0), slots.IndexOf(5), slots.SkillsMask));
        Assert.Equal(slots.With(0, 0).With(3, 7), slots.Swap(0, 3));
        Assert.Equal(slots.With(0, RunSkillSlots.Empty).With(2, 7), slots.Swap(0, 2));
        Assert.False(slots.With(1, 1).With(2, 2).HasEmptySlot);
    }

    [Fact]
    public void Slots_HoldEverySkillOfTheLargestPool()
    {
        for (var index = 0; index < SkillTable.MaxPoolCount; index++)
        {
            for (var slot = 0; slot < SkillTable.SlotCount; slot++)
            {
                var slots = default(RunSkillSlots).With(0, 15).With(1, 14).With(2, 13).With(3, 12).With(slot, index);
                Assert.Equal(index, slots[slot]);
                Assert.All(Enumerable.Range(0, SkillTable.SlotCount).Where(i => i != slot), i => Assert.Equal(15 - i, slots[i]));
                Assert.NotEqual(0, slots.SkillsMask & (1 << index));
                Assert.Equal(RunSkillSlots.Empty, slots.With(slot, RunSkillSlots.Empty)[slot]);
            }
        }
    }

    // ---- 2. ラン開始時 ----

    [Fact]
    public void Knight_StartsWithCounterAndMeteor_WhateverTheSavedLoadout()
    {
        foreach (var loadout in (SkillLoadout[])[SkillLoadout.Default, SkillLoadout.Default.WithSlot(0, 4).WithSlot(3, Counter)])
        {
            var rules = new RunRules(Map, FighterSpec.Default with { Skills = loadout.ApplyTo(SkillTable.Default) });
            var state = new RunSnapshot();
            RunSim.Start(rules, 1, state);
            Assert.Equal([MoveId.SkillCounter, MoveId.SkillMeteor, null, null], Equipped(rules, state));
            Assert.Equal(StarterMask, state.Run.UnlockedSkillsMask);
            Assert.Equal(8, rules.GetSpecs(state.Run)[RunRules.Player].Skills.Pool.Count);
        }

        // ランの外では、今までどおり4枠とも使える。
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), i => Assert.NotNull(FighterSpec.Default.Skills[i]));
    }

    [Theory]
    [InlineData(Archer, MoveId.BowSkillRailStinger, MoveId.BowSkillAssaultKick, new[] { 2, 3 })]
    [InlineData(Mage, MoveId.StaffSkillTeleport, MoveId.StaffSkillGigaFlare, new[] { 1, 2 })]
    public void ArcherAndMage_StartWithTwoSkills_AndLearnTheRest(WeaponKind weapon, MoveId first, MoveId second, int[] locked)
    {
        var (drafted, sold) = (new HashSet<int>(), new HashSet<int>());
        for (var seed = 0u; seed < 30; seed++)
        {
            // 出撃前に選んだ配置によらず、同じ2つから始まる。
            var table = SkillLoadout.Default.WithSlot(0, (int)(seed % 4)).ApplyTo(SkillTable.ForWeapon(weapon));
            var rules = new RunRules(Map, FighterSpec.ForWeapon(weapon) with { Skills = table });
            var state = new RunSnapshot();
            RunSim.Start(rules, seed, state);
            Assert.Equal([first, second, null, null], Equipped(rules, state));
            Assert.Equal(2, System.Numerics.BitOperations.PopCount(state.Run.UnlockedSkillsMask));
            Assert.All(locked, i => Assert.False(state.Run.IsSkillUnlocked(i)));

            GoToShop(rules, state, 1);
            sold.Add(FindUnlock(rules, state)!.SkillIndex);
            drafted.Add(LearnFromDraft(rules, state));
            LearnFromDraft(rules, state);
            Assert.Equal((ushort)0b1111, state.Run.UnlockedSkillsMask);
            Assert.False(state.Run.SkillSlots.HasEmptySlot);
            GoToShop(rules, state, 1);
            Assert.Null(FindUnlock(rules, state));
        }

        Assert.Equal(locked, drafted.Order());
        Assert.Equal(locked, sold.Order());

        // ランの外では、今までどおり4枠とも使える。
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), i => Assert.NotNull(FighterSpec.ForWeapon(weapon).Skills[i]));
    }

    [Fact]
    public void EmptySlot_DoesNothingWhenPressed()
    {
        var (rules, state) = Start();
        var events = new FighterEvents[RunRules.FighterCount];
        state.Fighters[RunRules.Player].Mp = 400f;
        RunSim.Step(rules, state, new InputFrame(InputButtons.Skill3), events, enemyAiEnabled: false);
        Assert.Equal(MoveId.None, state.Fighters[RunRules.Player].ActiveMove);
        RunSim.Step(rules, state, InputFrame.Empty, events, enemyAiEnabled: false);
        RunSim.Step(rules, state, new InputFrame(InputButtons.Skill1), events, enemyAiEnabled: false);
        Assert.Equal(MoveId.SkillCounter, state.Fighters[RunRules.Player].ActiveMove);
    }

    [Fact]
    public void EquipAllSkills_LiftsTheLimit_ForThePrepCamp()
    {
        var (rules, state) = Start();
        RunSim.EquipAllSkills(SkillTable.Default, state);
        Assert.Equal([MoveId.SkillRush, MoveId.SkillRising, MoveId.SkillMeteor, MoveId.SkillGrandCross], Equipped(rules, state));
    }

    // ---- 3. カード選択 ----

    [Fact]
    public void Draft_AlwaysOffersOneLockedSkill_WhileASlotIsEmpty()
    {
        var positions = new HashSet<int>();
        var skills = new HashSet<int>();
        for (var seed = 0u; seed < 100; seed++)
        {
            var (rules, state) = Start(seed: seed);
            ReachDraft(rules, state);
            var skill = Assert.Single(DraftSkills(state));
            Assert.False(state.Run.IsSkillUnlocked(skill));
            skills.Add(skill);
            for (var i = 0; i < UpgradeCatalog.DraftSize; i++)
            {
                Assert.True(state.Run.HasDraftChoice(i));
                Assert.NotEqual(state.Run.GetDraftSkill(i) is null, state.Run.GetDraftCard(i) == UpgradeId.None);
                _ = state.Run.GetDraftSkill(i) is null || positions.Add(i);
            }
        }

        Assert.Equal([0, 1, 2], positions.Order());
        Assert.Equal([0, 1, 3, 4, 5, 7], skills.Order());
    }

    [Fact]
    public void Draft_TeachesSkillsIntoEmptySlots_ThenIntoThePool_WithoutDuplicates()
    {
        for (var seed = 0u; seed < 20; seed++)
        {
            var (rules, state) = Start(seed: seed);
            var third = LearnFromDraft(rules, state);
            Assert.Equal([Counter, Meteor, third, RunSkillSlots.Empty], Slots(state));
            Assert.Equal(rules.PrimarySkillPool[third].MoveId, Equipped(rules, state)[2]);
            Assert.Equal(0, state.Run.Cards.Total);
            Assert.Empty(DraftSkills(state));

            var fourth = LearnFromDraft(rules, state);
            Assert.NotEqual(third, fourth);
            Assert.Equal([Counter, Meteor, third, fourth], Slots(state));
            Assert.Equal(StarterMask | (1 << third) | (1 << fourth), state.Run.UnlockedSkillsMask);

            // 枠が埋まった後は、習得だけして配置は変えない。
            state.Run.DraftSkill0 = state.Run.DraftSkill1 = state.Run.DraftSkill2 = 0;
            ReachDraft(rules, state);
            var fifth = Enumerable.Range(0, rules.PrimarySkillPool.Count).First(i => !state.Run.IsSkillUnlocked(i));
            state.Run.DraftSkill0 = (byte)(fifth + 1);
            Assert.True(RunSim.ChooseDraft(rules, state, 0));
            Assert.True(state.Run.IsSkillUnlocked(fifth));
            Assert.Equal([Counter, Meteor, third, fourth], Slots(state));
        }
    }

    [Fact]
    public void Draft_OffersSkillsSometimes_WhenSlotsAreFull()
    {
        var offered = 0;
        for (var seed = 0u; seed < 300; seed++)
        {
            var (rules, state) = Start(seed: seed);
            RunSim.EquipAllSkills(SkillTable.Default, state);
            ReachDraft(rules, state);
            var skills = DraftSkills(state);
            Assert.True(skills.Length <= 1);
            Assert.All(skills, s => Assert.InRange(s, 4, 7));
            offered += skills.Length;
        }

        Assert.InRange(offered, 110, 190);
    }

    [Fact]
    public void Reroll_KeepsOfferingLockedSkills_Deterministically()
    {
        var (a, b) = (Start(meta: new MetaUpgrades { RerollLevel = 2 }), Start(meta: new MetaUpgrades { RerollLevel = 2 }));
        ReachDraft(a.Rules, a.State);
        ReachDraft(b.Rules, b.State);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(RunSim.RerollDraft(a.Rules, a.State));
            Assert.True(RunSim.RerollDraft(b.Rules, b.State));
            Assert.False(a.State.Run.IsSkillUnlocked(Assert.Single(DraftSkills(a.State))));
            Assert.Equal(a.State.Run, b.State.Run);
        }
    }

    [Fact]
    public void CanDraft_ChecksCardsAndSkills_AndSkillsFillMissingCards()
    {
        var (rules, state) = Start();
        foreach (var card in UpgradeCatalog.All.Where(c => c.Weapon is null or Knight))
        {
            for (var i = 0; i < card.MaxStacks; i++)
            {
                state.Run.Cards = state.Run.Cards.Add(card.Id);
            }
        }

        // カードが尽きても、未習得スキルだけで3枚を並べる。
        Assert.True(rules.CanDraft(state.Run));
        ReachDraft(rules, state);
        Assert.Equal(3, DraftSkills(state).Distinct().Count());

        // 残り1つなら1枚だけになり、空いた枠は選べない。
        state.Run.UnlockedSkillsMask = 0b0111_1111;
        ReachDraft(rules, state);
        Assert.Equal([7], DraftSkills(state));
        Assert.False(RunSim.ChooseDraft(rules, state, 1));
        Assert.True(RunSim.ChooseDraft(rules, state, 0));
        Assert.False(rules.CanDraft(state.Run));
        ReachDraft(rules, state);
        Assert.True(state.Run.IsAwaitingRoute);
    }

    // ---- 4. ショップ ----

    [Theory]
    [InlineData(1, 50, 0)]
    [InlineData(2, 30, 0)]
    [InlineData(3, 75, 1)]
    public void Shop_SellsALockedSkill_IntoAnEmptySlot(int chapter, int price, int levels)
    {
        for (var seed = 0u; seed < 30; seed++)
        {
            var (rules, state) = Start(seed: seed);
            GoToShop(rules, state, chapter);
            var item = FindUnlock(rules, state)!;
            Assert.Equal((ShopCatalog.SkillUnlockSlot, price, ShopCatalog.SkillUnlockPrice, levels), (item.Slot, item.Price, item.OriginalPrice, item.SkillLevels));
            Assert.False(state.Run.IsSkillUnlocked(item.SkillIndex));

            state.Run.Coins = price - 1;
            Assert.False(RunSim.TryBuyShopItem(rules, state, item.Slot));
            state.Run.Coins = price * 2;
            Assert.True(RunSim.TryBuyShopItem(rules, state, item.Slot));
            Assert.Equal(price, state.Run.Coins);
            Assert.Equal([Counter, Meteor, item.SkillIndex, RunSkillSlots.Empty], Slots(state));
            Assert.Equal((true, levels), (state.Run.IsSkillUnlocked(item.SkillIndex), state.Run.GetSkillLevel(2)));
            Assert.Equal(rules.PrimarySkillPool[item.SkillIndex].MoveId, Equipped(rules, state)[2]);

            // 売り切れのまま並び続け、次のショップでは別のスキルに替わる。
            Assert.Equal(item, FindUnlock(rules, state));
            Assert.False(RunSim.TryBuyShopItem(rules, state, item.Slot));
            GoToShop(rules, state, chapter);
            Assert.NotEqual(item.SkillIndex, FindUnlock(rules, state)!.SkillIndex);
        }
    }

    [Fact]
    public void NightShop_WithoutEmptySlot_SellsThePlainSkillAtTheDayPrice()
    {
        var (rules, state) = Start();
        RunSim.EquipAllSkills(SkillTable.Default, state);
        GoToShop(rules, state, 3);
        var item = FindUnlock(rules, state)!;
        Assert.Equal((ShopCatalog.SkillUnlockPrice, 0), (item.Price, item.SkillLevels));
        state.Run.Coins = item.Price;
        Assert.True(RunSim.TryBuyShopItem(rules, state, item.Slot));
        Assert.Equal([0, 1, 2, 3], Slots(state));
        Assert.True(state.Run.IsSkillUnlocked(item.SkillIndex));
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), i => Assert.Equal(0, state.Run.GetSkillLevel(i)));
    }

    [Fact]
    public void Shop_OffersUpgradesOnlyForEquippedSlots_AndNoUnlockWhenAllLearned()
    {
        for (var seed = 0u; seed < 60; seed++)
        {
            var (rules, state) = Start(seed: seed);
            GoToShop(rules, state, 1);
            Assert.InRange(ShopCatalog.GetStock(state.Run, rules).Single(i => i.Kind == ShopItemKind.SkillUpgrade).SkillSlot, 0, 1);
        }

        var (allRules, all) = Start();
        all.Run.UnlockedSkillsMask = byte.MaxValue;
        GoToShop(allRules, all, 1);
        Assert.Null(FindUnlock(allRules, all));
    }

    // ---- 5. 配置の変更 ----

    [Fact]
    public void EquipSkill_RejectsLockedSkills_AndSwapsOrReplacesLearnedOnes()
    {
        var (rules, state) = Start();
        var checksum = state.ComputeChecksum();
        Assert.False(RunSim.EquipSkill(rules, state, 0, 0));
        Assert.False(RunSim.EquipSkill(rules, state, 0, Counter));
        Assert.False(RunSim.EquipSkill(rules, state, -1, Counter));
        Assert.False(RunSim.EquipSkill(rules, state, SkillTable.SlotCount, Counter));
        Assert.False(RunSim.EquipSkill(rules, state, 0, -1));
        Assert.False(RunSim.EquipSkill(rules, state, 0, SkillTable.MaxPoolCount));
        Assert.Equal(checksum, state.ComputeChecksum());

        // 埋まった枠同士の入れ替えでは、強化と再使用待ちは枠に残る。
        state.Run.SkillLevel1 = 2;
        state.Fighters[RunRules.Player].SetSkillCooldown(1, 300);
        Assert.True(RunSim.EquipSkill(rules, state, 0, Meteor));
        Assert.Equal([Meteor, Counter, RunSkillSlots.Empty, RunSkillSlots.Empty], Slots(state));
        Assert.Equal((2, 300), (state.Run.GetSkillLevel(1), state.Fighters[RunRules.Player].GetSkillCooldown(1)));

        // 空き枠へ移すと、強化と再使用待ちも付いていく。
        Assert.True(RunSim.EquipSkill(rules, state, 3, Counter));
        Assert.Equal([Meteor, RunSkillSlots.Empty, RunSkillSlots.Empty, Counter], Slots(state));
        Assert.Equal((0, 2), (state.Run.GetSkillLevel(1), state.Run.GetSkillLevel(3)));
        Assert.Equal((0, 300), (state.Fighters[RunRules.Player].GetSkillCooldown(1), state.Fighters[RunRules.Player].GetSkillCooldown(3)));

        // 装備していない習得済みのスキルは、元のスキルと置き換わる。
        RunSim.EquipAllSkills(SkillTable.Default, state);
        state.Run.UnlockedSkillsMask |= 1 << Counter;
        Assert.True(RunSim.EquipSkill(rules, state, 0, Counter));
        Assert.Equal([Counter, 1, 2, 3], Slots(state));
        Assert.True(state.Run.IsSkillUnlocked(0));
    }

    [Fact]
    public void MovingToAnEmptySlot_InTheShop_KeepsTheUpgradeOnTheSameSkill()
    {
        for (var seed = 0u; seed < 40; seed++)
        {
            var (rules, state) = Start(seed: seed);
            state.Run.SkillLevel0 = 1;
            GoToShop(rules, state, 1);
            var before = GetUpgrade();
            var skill = state.Run.SkillSlots[before.SkillSlot];
            Assert.True(RunSim.EquipSkill(rules, state, 3, Counter));
            var after = GetUpgrade();
            Assert.Equal(skill, state.Run.SkillSlots[after.SkillSlot]);
            Assert.Equal(before.Price, after.Price);
            state.Run.Coins = after.Price;
            Assert.True(RunSim.TryBuyShopItem(rules, state, after.Slot));

            ShopItemDef GetUpgrade() => ShopCatalog.GetStock(state.Run, rules).Single(i => i.Kind == ShopItemKind.SkillUpgrade);
        }
    }

    // ---- 6. 転職で加わる、2つ目の職業のスキル ----

    [Theory]
    [MemberData(nameof(ClassPairs))]
    public void ClassChange_AppendsTheSubClassSkills_WithoutDuplicates(WeaponKind primary, WeaponKind secondary)
    {
        var (rules, state) = Start(primary);
        var (slots, unlocked) = (Slots(state), state.Run.UnlockedSkillsMask);
        Assert.Equal(rules.PrimarySkillPool, rules.GetSkillPool(state.Run));
        ChangeClass(rules, state, secondary);

        var pool = rules.GetSkillPool(state.Run);
        MoveId[] expected =
        [
            .. SkillTable.ForWeapon(primary).Pool.Select(s => s.MoveId),
            .. primary == secondary ? [] : SkillTable.ForWeapon(secondary).Pool.Select(s => s.MoveId),
        ];
        Assert.Equal(expected, pool.Select(s => s.MoveId));
        Assert.Equal(Enumerable.Range(0, expected.Length), pool.Select(s => s.Slot));
        Assert.Equal(slots, Slots(state));
        Assert.Equal(unlocked, state.Run.UnlockedSkillsMask);

        // 最初の職業のスキルは進化し、2つ目の職業のスキルは元の性質のまま加わる。
        var spec = rules.GetSpecs(state.Run)[RunRules.Player];
        Assert.Equal(expected, spec.Skills.Pool.Select(s => s.MoveId));
        Assert.All(spec.Skills.Pool, s => Assert.Equal(s.IsSubClass, spec.Moves[s.MoveId].Evolution == SkillEvolution.None));
        Assert.Equal(primary == secondary ? 0 : SkillTable.ForWeapon(secondary).Pool.Count, spec.Skills.Pool.Count(s => s.IsSubClass));
    }

    [Fact]
    public void ArcherWithKnight_IsOfferedEveryGreatswordSkill_InDraftAndShop()
    {
        var (drafted, sold) = (new HashSet<int>(), new HashSet<int>());
        for (var seed = 0u; seed < 150; seed++)
        {
            var (rules, state) = Start(Archer, seed);
            ChangeClass(rules, state, Knight);
            ReachDraft(rules, state);
            drafted.UnionWith(DraftSkills(state));
            GoToShop(rules, state, 1);
            sold.Add(FindUnlock(rules, state)!.SkillIndex);
        }

        Assert.Equal(Enumerable.Range(2, 10), drafted.Order());
        Assert.Equal(Enumerable.Range(2, 10), sold.Order());
    }

    [Fact]
    public void SubClassSkills_FillEmptySlots_ThenThePool_AndCanBeEquipped()
    {
        // 弓の4つの後ろに、大剣の8つが続く。
        const int KnightStart = 4;
        var (rules, state) = Start(Archer);
        ChangeClass(rules, state, Knight);
        Learn(rules, state, KnightStart + Meteor);
        Learn(rules, state, KnightStart + Counter);
        Assert.Equal(
            [MoveId.BowSkillRailStinger, MoveId.BowSkillAssaultKick, MoveId.SkillMeteor, MoveId.SkillCounter], Equipped(rules, state));

        // 枠が埋まった後は習得だけして、配置は自分で変える。
        const int Last = KnightStart + 7;
        Assert.False(RunSim.EquipSkill(rules, state, 0, Last));
        Learn(rules, state, Last);
        Assert.Equal([0, 1, KnightStart + Meteor, KnightStart + Counter], Slots(state));
        Assert.True(RunSim.EquipSkill(rules, state, 0, Last));
        Assert.Equal(MoveId.SkillArmageddonBlade, Equipped(rules, state)[0]);
        Assert.False(RunSim.EquipSkill(rules, state, 0, Last + 1));

        // 休憩マップの枠の強化も、2つ目の職業のスキルへ効く。
        state.Run.SkillLevel2 = 2;
        Assert.Equal(1.5f, rules.GetSpecs(state.Run)[RunRules.Player].Moves[MoveId.SkillMeteor].DamageMultiplier, 4);
    }

    [Fact]
    public void Shop_SellsSubClassSkills_IntoAnEmptySlot()
    {
        for (var seed = 0u; seed < 200; seed++)
        {
            var (rules, state) = Start(Mage, seed);
            ChangeClass(rules, state, Knight);
            GoToShop(rules, state, 1);
            var item = FindUnlock(rules, state)!;
            if (!rules.GetSkillPool(state.Run)[item.SkillIndex].IsSubClass)
            {
                continue;
            }

            state.Run.Coins = item.Price;
            Assert.True(RunSim.TryBuyShopItem(rules, state, item.Slot));
            Assert.Equal(rules.GetSkillPool(state.Run)[item.SkillIndex].MoveId, Equipped(rules, state)[2]);
            return;
        }

        Assert.Fail("2つ目の職業のスキルが、ショップに並びませんでした。");
    }

    /// <summary>どの職業の組み合わせでも、2つ目の職業のスキルをすべて、自分の職業で出すのと同じ技の流れで出し切れる。</summary>
    [Theory]
    [MemberData(nameof(ClassPairs))]
    public void SubClassSkills_PlayTheSameMoves_AsTheirOwnClass(WeaponKind primary, WeaponKind secondary)
    {
        var (rules, state) = Start(primary);
        ChangeClass(rules, state, secondary);
        foreach (var skill in rules.GetSkillPool(state.Run).Where(s => s.IsSubClass).ToArray())
        {
            state.Run.UnlockedSkillsMask |= (ushort)(1 << skill.Slot);
            _ = RunSim.EquipSkill(rules, state, 2, skill.Slot);
            var sub = Play(rules.GetSpecs(state.Run)[RunRules.Player], 2);
            var own = Play(FighterSpec.ForWeapon(secondary) with { Skills = SkillTable.ForWeapon(secondary).Rearranged(default(RunSkillSlots).With(2, skill.Slot - rules.PrimarySkillPool.Count)) }, 2);
            Assert.Equal(skill.MoveId, sub[0].Move);
            Assert.Equal(own, sub);
        }

        // 目の前の相手へ出し、技が終わるまでの流れを、技・経過ティック・位置・飛び道具の数で記録する。
        static List<(MoveId Move, int Tick, float S, int Shots)> Play(FighterSpec spec, int slot)
        {
            FighterSpec[] specs = [spec, FighterSpec.EnemyDefault with { MaxHp = 100000 }];
            FighterState[] fighters =
            [
                FighterState.CreateGrounded(Map, 20f, spec) with { Mp = spec.MaxMp },
                FighterState.CreateGrounded(Map, 21.5f, specs[1], -1, FighterState.EnemyTeam),
            ];
            var (events, projectiles, world) = (new FighterEvents[2], new ProjectileState[CombatWorld.MaxProjectiles], new WorldState());
            var log = new List<(MoveId, int, float, int)>();
            var inputs = new InputFrame[2];
            inputs[0] = new InputFrame((InputButtons)((uint)InputButtons.Skill1 << slot));
            do
            {
                CombatWorld.Step(fighters, inputs, specs, Map, events, ref world, projectiles);
                log.Add((fighters[0].ActiveMove, fighters[0].MoveTick, MathF.Round(fighters[0].S, 3), projectiles.Count(p => p.Active)));
                inputs[0] = InputFrame.Empty;
                Assert.True(log.Count < 1000, $"{log[0].Item1} が終わりません。");
            }
            while (fighters[0].ActiveMove != MoveId.None);

            return log;
        }
    }

    [Fact]
    public void ChangingClassAgain_ForgetsTheOldSubClassSkills_AndKeepsTheSlotsConsistent()
    {
        const int KnightStart = 4;
        var (rules, state) = Start(Archer);
        ChangeClass(rules, state, Knight);
        Learn(rules, state, KnightStart + Meteor);
        Learn(rules, state, KnightStart + Counter);
        Learn(rules, state, 3);
        Assert.True(RunSim.EquipSkill(rules, state, 0, KnightStart + Counter));
        Assert.Equal([KnightStart + Counter, 1, KnightStart + Meteor, 0], Slots(state));
        (state.Run.SkillLevel0, state.Run.SkillLevel2) = (1, 2);

        // 同じ番号が別のスキルを指さないよう外し、空いた枠には装備していない弓のスキルが入る。
        ChangeClass(rules, state, Mage);
        Assert.Equal([3, 1, RunSkillSlots.Empty, 0], Slots(state));
        Assert.Equal((ushort)0b1011, state.Run.UnlockedSkillsMask);
        Assert.Equal([MoveId.BowSkillPhoenixStrike, MoveId.BowSkillAssaultKick, null, MoveId.BowSkillRailStinger], Equipped(rules, state));
        Assert.Equal(8, rules.GetSkillPool(state.Run).Count);

        // 強化は枠に残り、空き枠へスキルを移しても失われない。
        Assert.Equal((1, 2), (state.Run.GetSkillLevel(0), state.Run.GetSkillLevel(2)));
        Assert.True(RunSim.EquipSkill(rules, state, 2, 1));
        Assert.Equal((2, 0), (state.Run.GetSkillLevel(1), state.Run.GetSkillLevel(2)));
        Learn(rules, state, 4);
        Assert.Equal(MoveId.StaffSkillTeleport, Equipped(rules, state)[1]);

        // 同じ職業を重ねると、2つ目の職業のスキルはなくなる。
        ChangeClass(rules, state, Archer);
        Assert.Equal([3, RunSkillSlots.Empty, 1, 0], Slots(state));
        Assert.Equal(4, rules.GetSkillPool(state.Run).Count);
    }
}
