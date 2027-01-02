namespace Els.Sim.Tests;

/// <summary>デュアル職業・スキル強化・休憩マップのアクションの検証。</summary>
public class DualClassAndRestTests
{
    private const WeaponKind Knight = WeaponKind.Greatsword;
    private const WeaponKind Archer = WeaponKind.Bow;
    private const WeaponKind Mage = WeaponKind.Staff;

    private static readonly LineMap Map = new(1f, 59f, 0f);

    /// <summary>1-2 の休憩マップに入ったところ。</summary>
    private static (RunRules Rules, RunSnapshot State) EnterRest(WeaponKind weapon = Knight)
    {
        var rules = new RunRules(Map, FighterSpec.ForWeapon(weapon));
        var state = new RunSnapshot();
        RunSim.Start(rules, 1, state);
        GoToRest(rules, state);
        return (rules, state);
    }

    private static void GoToRest(RunRules rules, RunSnapshot state)
    {
        Assert.True(RunSim.DebugJumpToRoute(rules, state, 1, 1));
        state.Run.Route0 = NodeKind.Rest;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        Assert.True(state.Run.CanUseRestAction);
    }

    private static FighterSpec PlayerSpec(RunRules rules, RunSnapshot state) => rules.GetSpecs(state.Run)[RunRules.Player];

    [Theory]
    [InlineData(Knight, Knight, "ソードマスター", 1.25f, 1.25f, 0.85f, 1f, 0f, 1f, 0, 1f)]
    [InlineData(Knight, Mage, "マジックナイト", 1.12f, 1.15f, 1f, 1.35f, 0f, 1f, 0, 1f)]
    [InlineData(Knight, Archer, "ブレイドレンジャー", 1.12f, 1f, 0.85f, 1f, 0f, 1.1f, 0, 1f)]
    [InlineData(Archer, Archer, "スナイパーマスター", 1.25f, 1.25f, 0.85f, 1f, 0f, 1f, 0, 1f)]
    [InlineData(Archer, Knight, "バトルレンジャー", 1.12f, 1f, 1f, 1f, 0f, 1f, 120, 0.9f)]
    [InlineData(Archer, Mage, "アルカナアーチャー", 1f, 1.2f, 1f, 1.35f, 0f, 1f, 0, 1f)]
    [InlineData(Mage, Mage, "アークメイジ", 1f, 1.35f, 0.85f, 1f, 2f, 1f, 0, 1f)]
    [InlineData(Mage, Knight, "バトルメイジ", 1.15f, 1f, 1f, 1f, 0f, 1f, 120, 0.85f)]
    [InlineData(Mage, Archer, "ルーンキャスター", 1f, 1.2f, 0.8f, 1f, 0f, 1f, 0, 1f)]
    public void ClassChange_AppliesCombination(
        WeaponKind primary, WeaponKind secondary, string name, float damage, float skill, float cooldown,
        float mpGain, float mpRegen, float speed, int hp, float taken)
    {
        Assert.Equal(name, DualClassCatalog.Get(primary, secondary).DisplayName);
        var (rules, state) = EnterRest(primary);
        var before = PlayerSpec(rules, state);
        state.Fighters[0].Hp = 500;
        Assert.Null(state.Run.SecondaryWeapon);
        Assert.True(RunSim.UseRestClassChange(rules, state, secondary));
        Assert.Equal(((WeaponKind?)secondary, true), (state.Run.SecondaryWeapon, state.Run.RestActionUsed));

        var after = PlayerSpec(rules, state);
        Assert.Equal(
            (damage, skill, cooldown, mpGain, mpRegen, speed, hp, taken),
            (after.Build.DamageMultiplier, after.Build.SkillDamageMultiplier, after.Build.CooldownMultiplier, after.Build.MpGainMultiplier,
                after.Build.BonusMpRegen, after.Build.MoveSpeedMultiplier, after.Build.BonusMaxHp, after.Build.DamageTakenMultiplier));
        Assert.Equal((primary, before.MaxHp + hp, 500 + hp), (after.Weapon, after.MaxHp, state.Fighters[0].Hp));
        Assert.Equal(before.Skills[1]!.MoveId, after.Skills[1]!.MoveId);
        Assert.Equal((int)MathF.Round(before.Skills[1]!.CooldownTicks * cooldown), after.Skills[1]!.CooldownTicks);
    }

    [Fact]
    public void Catalog_CoversEveryPairOnce()
    {
        Assert.Equal(9, DualClassCatalog.All.Select(d => (d.Primary, d.Secondary)).Distinct().Count());
        Assert.Equal(9, DualClassCatalog.All.Select(d => d.DisplayName).Distinct().Count());
    }

    [Fact]
    public void DualClass_StacksWithCards()
    {
        var run = new RunState { Cards = default(UpgradeStackCounts).Add(UpgradeId.PowerCrest), SecondaryClass = 1 };
        Assert.Equal(1.2f * 1.25f, BuildModifiers.Create(run, Knight, default).DamageMultiplier, 4);
    }

    [Fact]
    public void UpgradeSkill_BoostsOnlyThatSlot_UpToThreeLevels()
    {
        var (rules, state) = EnterRest();
        var before = PlayerSpec(rules, state);
        for (var level = 1; level <= RunState.MaxSkillUpgradeLevel; level++)
        {
            Assert.True(RunSim.UseRestUpgradeSkill(rules, state, 1));
            Assert.Equal((level, true), (state.Run.GetSkillLevel(1), state.Run.RestActionUsed));
            var after = PlayerSpec(rules, state);
            Assert.Equal(1f + (0.25f * level), after.Moves[before.Skills[1]!.MoveId].DamageMultiplier, 4);
            Assert.Equal((int)MathF.Round(before.Skills[1]!.CooldownTicks * (1f - (0.1f * level))), after.Skills[1]!.CooldownTicks);
            Assert.Equal(before.Moves[before.Skills[0]!.MoveId], after.Moves[before.Skills[0]!.MoveId]);
            Assert.Equal(before.Skills[0], after.Skills[0]);

            Assert.False(RunSim.UseRestUpgradeSkill(rules, state, 0));
            GoToRest(rules, state);
        }

        var checksum = state.ComputeChecksum();
        Assert.False(RunSim.UseRestUpgradeSkill(rules, state, 1));
        Assert.False(RunSim.UseRestUpgradeSkill(rules, state, -1));
        Assert.False(RunSim.UseRestUpgradeSkill(rules, state, SkillTable.SlotCount));

        // ナイトの3枠目は、スキルを習得するまで空いている。
        Assert.False(RunSim.UseRestUpgradeSkill(rules, state, 2));
        Assert.Equal(checksum, state.ComputeChecksum());
    }

    [Fact]
    public void UpgradeSkill_FollowsLoadout_AndAutomaticFollowUps()
    {
        var spec = FighterSpec.Default with { Skills = SkillLoadout.Default.WithSlot(0, 7).ApplyTo(SkillTable.Default) };
        var upgraded = spec.ApplyBuild(new BuildModifiers { SkillLevel0 = 2 });
        Assert.Equal(1.5f, upgraded.Moves[MoveId.SkillArmageddonBlade].DamageMultiplier, 4);
        Assert.Equal(1f, upgraded.Moves[MoveId.SkillRush].DamageMultiplier);

        var bow = FighterSpec.ForWeapon(Archer).ApplyBuild(new BuildModifiers { SkillLevel1 = 1 });
        Assert.Equal(1.25f, bow.Moves[MoveId.BowSkillAssaultKick].DamageMultiplier);
        Assert.Equal(1.25f, bow.Moves[MoveId.BowSkillAssaultKickFinish].DamageMultiplier);
    }

    [Fact]
    public void RestHeal_RestoresEverything_Once_AndSurvivesLeaving()
    {
        var (rules, state) = EnterRest();
        ref var player = ref state.Fighters[0];
        (player.Hp, player.Mp) = (100, 5f);
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            player.SetSkillCooldown(slot, 300);
        }

        Assert.True(RunSim.UseRestHeal(rules, state));
        Assert.Equal((1000, 400f), (player.Hp, player.Mp));
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), slot => Assert.Equal(0, state.Fighters[0].GetSkillCooldown(slot)));

        player.Hp = 600;
        Assert.False(RunSim.UseRestHeal(rules, state));
        Assert.False(RunSim.UseRestClassChange(rules, state, Mage));
        Assert.False(RunSim.UseRestUpgradeSkill(rules, state, 0));
        Assert.True(RunSim.CompleteSpecialNode(rules, state));
        Assert.Equal(600, state.Fighters[0].Hp);

        GoToRest(rules, state);
        Assert.False(state.Run.RestActionUsed);
    }

    [Fact]
    public void RestActions_AreRejectedOutsideRest_AndForSameClass()
    {
        var rules = new RunRules(Map, FighterSpec.Default);
        var state = new RunSnapshot();
        RunSim.Start(rules, 1, state);
        AssertRejected();
        Assert.True(RunSim.DebugJumpToRoute(rules, state, 1, 1));
        state.Run.Route0 = NodeKind.Shop;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        AssertRejected();

        GoToRest(rules, state);
        Assert.False(RunSim.UseRestClassChange(rules, state, (WeaponKind)9));
        Assert.True(RunSim.UseRestClassChange(rules, state, Knight));
        GoToRest(rules, state);
        Assert.False(RunSim.UseRestClassChange(rules, state, Knight));
        Assert.True(RunSim.UseRestClassChange(rules, state, Mage));

        void AssertRejected()
        {
            var checksum = state.ComputeChecksum();
            Assert.False(RunSim.UseRestHeal(rules, state));
            Assert.False(RunSim.UseRestClassChange(rules, state, Mage));
            Assert.False(RunSim.UseRestUpgradeSkill(rules, state, 0));
            Assert.Equal(checksum, state.ComputeChecksum());
        }
    }
}
