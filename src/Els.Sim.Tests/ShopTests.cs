namespace Els.Sim.Tests;

/// <summary>ショップの時間帯ごとの品揃え・価格と、購入処理の検証。</summary>
public class ShopTests
{
    private const int Rich = 9999;

    private static readonly LineMap Map = new(1f, 59f, 0f);

    /// <summary>指定したチャプターの X-2 のショップに入ったところ。</summary>
    private static (RunRules Rules, RunSnapshot State) EnterShop(int chapter, uint seed = 1, WeaponKind weapon = WeaponKind.Greatsword)
    {
        var rules = new RunRules(Map, FighterSpec.ForWeapon(weapon));
        var state = new RunSnapshot();
        RunSim.Start(rules, seed, state);
        GoToShop(rules, state, chapter);
        return (rules, state);
    }

    private static void GoToShop(RunRules rules, RunSnapshot state, int chapter)
    {
        Assert.True(RunSim.DebugJumpToRoute(rules, state, chapter, 1));
        state.Run.Route0 = NodeKind.Shop;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        Assert.True(state.Run.IsInShop);
    }

    private static ShopItemDef[] GetStock(RunRules rules, RunSnapshot state) => ShopCatalog.GetStock(state.Run, rules);

    /// <summary>4枠すべてに先頭のスキルを入れ、残りのスキルを未習得として並べた品揃え。弓と杖には未習得がない。</summary>
    private static ShopItemDef[] Roll(int chapter, uint seed, WeaponKind weapon, UpgradeStackCounts owned = default, params byte[] levels) =>
        ShopCatalog.GetStock(
            seed, 2, chapter, weapon, owned, levels.Length == 0 ? new byte[SkillTable.SlotCount] : levels,
            RunSkillSlots.FromTable(SkillTable.ForWeapon(weapon)), (1u << SkillTable.ForWeapon(weapon).Pool.Count) - 16);

    [Theory]
    [InlineData(0, ShopTimeOfDay.Day)]
    [InlineData(1, ShopTimeOfDay.Day)]
    [InlineData(2, ShopTimeOfDay.Evening)]
    [InlineData(3, ShopTimeOfDay.Night)]
    [InlineData(4, ShopTimeOfDay.Night)]
    public void TimeOfDay_FollowsChapter(int chapter, ShopTimeOfDay expected) => Assert.Equal(expected, ShopCatalog.GetTimeOfDay(chapter));

    [Theory]
    [InlineData(1, 1, 100)]
    [InlineData(2, 1, 60)]
    [InlineData(3, 2, 150)]
    public void Stock_FillsEveryShelf_PricedByTimeOfDay(int chapter, int skillLevels, int percent)
    {
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            for (var seed = 0u; seed < 200; seed++)
            {
                var stock = Roll(chapter, seed, weapon);
                var hasLockedSkill = weapon == WeaponKind.Greatsword;
                Assert.Equal(Enumerable.Range(0, hasLockedSkill ? ShopCatalog.SlotCount : ShopCatalog.SkillUnlockSlot), stock.Select(i => i.Slot));
                Assert.Equal(hasLockedSkill, stock.Any(i => i.Kind == ShopItemKind.SkillUnlock));
                Assert.All(stock.Where(i => i.Kind != ShopItemKind.SkillUnlock), i =>
                {
                    Assert.Equal(i.OriginalPrice * percent, i.Price * 100);
                    Assert.Equal(percent < 100, i.IsDiscounted);
                });

                var cards = stock.Where(i => i.Kind == ShopItemKind.UpgradeCard).ToArray();
                Assert.Equal(3, cards.Select(i => i.CardId).Distinct().Count());
                Assert.All(cards, i =>
                {
                    var card = UpgradeCatalog.Get(i.CardId);
                    Assert.True(card.Weapon is null || card.Weapon == weapon);
                    Assert.Equal(ShopCatalog.GetCardPrice(card.Rarity), i.OriginalPrice);
                });

                var skill = Assert.Single(stock, i => i.Kind == ShopItemKind.SkillUpgrade);
                Assert.Equal((skillLevels, ShopCatalog.SkillLevelPrice * skillLevels), (skill.SkillLevels, skill.OriginalPrice));
                Assert.InRange(skill.SkillSlot, 0, SkillTable.SlotCount - 1);
                Assert.Equal(ShopItemKind.Heal, stock[ShopCatalog.HealSlot].Kind);
            }
        }
    }

    [Fact]
    public void OnlyNight_ExcludesCommonCards()
    {
        Assert.True(HasCommon(1));
        Assert.True(HasCommon(2));
        Assert.False(HasCommon(3));

        static bool HasCommon(int chapter) => Enumerable.Range(0, 300)
            .SelectMany(seed => Roll(chapter, (uint)seed, WeaponKind.Bow))
            .Any(i => i.CardId != UpgradeId.None && UpgradeCatalog.Get(i.CardId).Rarity == UpgradeRarity.Common);
    }

    [Fact]
    public void Stock_IsDeterministic_AndVariesBySeed()
    {
        Assert.Equal(Roll(1, 7, WeaponKind.Staff), Roll(1, 7, WeaponKind.Staff));
        Assert.True(Enumerable.Range(0, 20).Select(s => string.Join(",", Roll(1, (uint)s, WeaponKind.Staff).Select(i => i.CardId))).Distinct().Count() > 5);
    }

    [Fact]
    public void SkillUpgrade_PrefersFullGain_ClampsToMax_AndDisappearsWhenMaxed()
    {
        for (var seed = 0u; seed < 50; seed++)
        {
            Assert.Equal((1, 2), GetSkill(3, seed, 2, 1, 3, 2));
            var (slot, levels) = GetSkill(3, seed, 3, 2, 3, 2);
            Assert.True(slot is 1 or 3);
            Assert.Equal(1, levels);
            Assert.Equal((2, 1), GetSkill(1, seed, 3, 3, 2, 3));
        }

        var stock = Roll(3, 1, WeaponKind.Bow, default, 3, 3, 3, 3);
        Assert.DoesNotContain(stock, i => i.Kind == ShopItemKind.SkillUpgrade);
        Assert.Equal(ShopCatalog.HealSlot, stock[^1].Slot);

        static (int, int) GetSkill(int chapter, uint seed, params byte[] levels)
        {
            var item = Roll(chapter, seed, WeaponKind.Bow, default, levels).Single(i => i.Kind == ShopItemKind.SkillUpgrade);
            return (item.SkillSlot, item.SkillLevels);
        }
    }

    [Fact]
    public void MaxedCards_AreNotSold_AndMissingCandidatesLeaveSlotsEmpty()
    {
        var owned = default(UpgradeStackCounts);
        foreach (var card in UpgradeCatalog.All.Where(c => c.Rarity != UpgradeRarity.Common && c.Id != UpgradeId.Overdrive))
        {
            for (var i = 0; i < card.MaxStacks; i++)
            {
                owned = owned.Add(card.Id);
            }
        }

        var stock = Roll(3, 5, WeaponKind.Bow, owned);
        Assert.Equal(UpgradeId.Overdrive, Assert.Single(stock, i => i.Kind == ShopItemKind.UpgradeCard).CardId);
        Assert.Equal([0, ShopCatalog.SkillUpgradeSlot, ShopCatalog.HealSlot], stock.Select(i => i.Slot));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Buying_AppliesEveryItemOnce_WithoutChangingTheStock(int chapter)
    {
        for (var seed = 0u; seed < 40; seed++)
        {
            var (rules, state) = EnterShop(chapter, seed);
            var stock = GetStock(rules, state);
            state.Fighters[RunRules.Player].Hp = 10;
            state.Fighters[RunRules.Player].Mp = 1f;
            foreach (var item in stock)
            {
                var cards = state.Run.Cards;
                state.Run.Coins = item.Price + 7;
                Assert.True(RunSim.TryBuyShopItem(rules, state, item.Slot));
                Assert.Equal(7, state.Run.Coins);
                Assert.True(state.Run.IsShopItemPurchased(item.Slot));
                switch (item.Kind)
                {
                    case ShopItemKind.UpgradeCard:
                        Assert.Equal(cards[item.CardId] + 1, state.Run.Cards[item.CardId]);
                        break;
                    case ShopItemKind.SkillUpgrade:
                        Assert.Equal(item.SkillLevels, state.Run.GetSkillLevel(item.SkillSlot));
                        break;
                    case ShopItemKind.SkillUnlock:
                        Assert.Equal((true, item.SkillIndex, item.SkillLevels), (state.Run.IsSkillUnlocked(item.SkillIndex), state.Run.SkillSlots[2], state.Run.GetSkillLevel(2)));
                        break;
                    default:
                        var spec = rules.GetSpecs(state.Run)[RunRules.Player];
                        Assert.Equal((spec.MaxHp, spec.MaxMp), (state.Fighters[RunRules.Player].Hp, state.Fighters[RunRules.Player].Mp));
                        break;
                }

                Assert.Equal(stock, GetStock(rules, state));
                AssertRejected(rules, state, item.Slot);
            }

            Assert.Equal((1 << ShopCatalog.SlotCount) - 1, state.Run.ShopPurchasedMask);
        }
    }

    [Fact]
    public void GuardCrystal_HealsTheAddedHp()
    {
        for (var seed = 0u; seed < 100; seed++)
        {
            var (rules, state) = EnterShop(1, seed);
            if (Array.Find(GetStock(rules, state), i => i.CardId == UpgradeId.GuardCrystal) is { } item)
            {
                state.Fighters[RunRules.Player].Hp = 500;
                state.Run.Coins = Rich;
                Assert.True(RunSim.TryBuyShopItem(rules, state, item.Slot));
                Assert.Equal(500 + BuildModifiers.GuardCrystalHp, state.Fighters[RunRules.Player].Hp);
                return;
            }
        }

        Assert.Fail("守護の結晶が並ばなかった");
    }

    [Fact]
    public void Buying_IsRejected_WithoutEnoughCoins_ForBadSlots_AndOutsideTheShop()
    {
        var (rules, state) = EnterShop(2);
        state.Fighters[RunRules.Player].RefillResources(rules.GetSpecs(state.Run)[RunRules.Player]);
        foreach (var item in GetStock(rules, state))
        {
            AssertRejected(rules, state, item.Slot, item.Price - 1);
        }

        // 満タンのときの回復は、コインの無駄になるので売らない。
        AssertRejected(rules, state, ShopCatalog.HealSlot);
        AssertRejected(rules, state, -1);
        AssertRejected(rules, state, ShopCatalog.SlotCount);
        AssertRejected(rules, state, 32);

        Assert.True(RunSim.CompleteSpecialNode(rules, state));
        Assert.True(state.Run.IsAwaitingRoute);
        AssertRejected(rules, state, 0);

        Assert.True(RunSim.DebugJumpToRoute(rules, state, 1, 1));
        state.Run.Route0 = NodeKind.Rest;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        AssertRejected(rules, state, 0);
    }

    [Fact]
    public void NextShop_Restocks_AndChecksumCoversPurchases()
    {
        var (rules, state) = EnterShop(1);
        state.Run.Coins = Rich;
        var before = state.ComputeChecksum();
        Assert.True(RunSim.TryBuyShopItem(rules, state, 0));
        Assert.Equal(1, state.Run.ShopPurchasedMask);
        var bought = state.ComputeChecksum();
        Assert.NotEqual(before, bought);
        state.Run.ShopPurchasedMask = 0;
        Assert.NotEqual(bought, state.ComputeChecksum());
        state.Run.ShopPurchasedMask = 1;

        GoToShop(rules, state, 3);
        Assert.Equal(0, state.Run.ShopPurchasedMask);
        Assert.Equal(state.Run.Cards, state.Run.ShopEntryCards);
        state.Run.Coins = Rich;
        Assert.True(RunSim.TryBuyShopItem(rules, state, ShopCatalog.SkillUpgradeSlot));
        Assert.Equal(Rich - (ShopCatalog.SkillLevelPrice * 2 * 3 / 2), state.Run.Coins);
    }

    private static void AssertRejected(RunRules rules, RunSnapshot state, int slot, int coins = Rich)
    {
        state.Run.Coins = coins;
        var checksum = state.ComputeChecksum();
        Assert.False(RunSim.TryBuyShopItem(rules, state, slot));
        Assert.Equal((coins, checksum), (state.Run.Coins, state.ComputeChecksum()));
    }

    [Theory]
    [InlineData(NodeKind.Battle, 1, 20)]
    [InlineData(NodeKind.Battle, 2, 25)]
    [InlineData(NodeKind.Battle, 3, 30)]
    [InlineData(NodeKind.EliteBoss, 1, 40)]
    [InlineData(NodeKind.EliteBoss, 2, 50)]
    [InlineData(NodeKind.EliteBoss, 3, 60)]
    [InlineData(NodeKind.LargeBoss, 1, 60)]
    [InlineData(NodeKind.LargeBoss, 2, 75)]
    [InlineData(NodeKind.LargeBoss, 3, 90)]
    [InlineData(NodeKind.AreaBoss, 3, 90)]
    public void ClearingBattle_GrantsCoinsOnce(NodeKind node, int chapter, int expected)
    {
        var (rules, state) = Start();
        Assert.Equal(0, state.Run.Coins);
        var stage = node switch { NodeKind.Battle => 1, NodeKind.EliteBoss => RunRules.StagesPerChapter - 1, _ => RunRules.StagesPerChapter };
        Assert.True(RunSim.DebugJumpToStage(rules, state, chapter, stage, node == NodeKind.AreaBoss));
        Assert.Equal(node, state.Run.Node);
        state.Run.Coins = 5;
        Step(rules, state, DungeonRules.BossIntroTicks);
        Assert.Equal((RunPhase.Combat, 5), (state.Run.Phase, state.Run.Coins));

        foreach (ref var enemy in state.Fighters.AsSpan(RunRules.FirstMinion))
        {
            if (!enemy.IsDefeated)
            {
                (enemy.Hp, enemy.Locomotion, enemy.DownTimer) = (0, FighterLocomotionState.Down, 1);
            }
        }

        Step(rules, state, 1);
        Assert.Equal(5 + expected, state.Run.Coins);
        Step(rules, state, RunRules.WipeoutTicks + 5);
        Assert.Equal(node == NodeKind.AreaBoss, state.Run.IsFinished);
        Assert.Equal(5 + expected, state.Run.Coins);
    }

    [Theory]
    [InlineData(NodeKind.Rest)]
    [InlineData(NodeKind.Event)]
    [InlineData(NodeKind.Shop)]
    public void CompletingSpecialNode_GrantsNoCoins(NodeKind node)
    {
        var (rules, state) = Start();
        Assert.True(RunSim.DebugJumpToRoute(rules, state, 2, 1));
        state.Run.Route0 = node;
        state.Run.Coins = 5;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        Assert.True(RunSim.CompleteSpecialNode(rules, state));
        Assert.Equal(5, state.Run.Coins);
    }

    private static (RunRules Rules, RunSnapshot State) Start()
    {
        var rules = new RunRules(Map, FighterSpec.Default);
        var state = new RunSnapshot();
        RunSim.Start(rules, 1, state);
        return (rules, state);
    }

    private static void Step(RunRules rules, RunSnapshot state, int ticks)
    {
        var events = new FighterEvents[RunRules.FighterCount];
        for (var i = 0; i < ticks; i++)
        {
            RunSim.Step(rules, state, InputFrame.Empty, events, enemyAiEnabled: false);
        }
    }
}
