using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class Phase3CombatTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly FighterSpec EnemySpec = FighterSpec.EnemyDefault;
    private static readonly MoveTable Moves = Spec.Moves;
    private static readonly SkillTable Skills = Spec.Skills;
    private static readonly LineMap FlatMap = new(0f, 60f, 0f);
    private static readonly LineMap CompactMap = new(0f, 24f, 0f, [new PlatformDef(1f, 6f, 2.3f), new PlatformDef(9f, 15f, 2.3f)]);

    /// <summary>プレイヤー(0番)と敵(1番以降)を、暗転つきの対戦ルールで進める実行器。</summary>
    private sealed class Battle
    {
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;
        public readonly EnemyAiState[] Ai;
        public WorldState World = new();
        private readonly InputFrame[] _inputs;
        private readonly FighterSpec[] _specs;
        private readonly LineMap _map;

        public Battle(params float[] enemyS)
            : this(FlatMap, 30f, enemyS)
        {
        }

        public Battle(LineMap map, float playerS, float[] enemyS)
        {
            _map = map;
            Fighters =
            [
                FighterState.CreateGrounded(map, playerS, Spec) with { Mp = Spec.MaxMp },
                .. enemyS.Select(s => FighterState.CreateGrounded(map, s, EnemySpec, -1, FighterState.EnemyTeam)),
            ];
            _specs = [Spec, .. enemyS.Select(_ => EnemySpec)];
            _inputs = new InputFrame[Fighters.Length];
            Events = new FighterEvents[Fighters.Length];
            Ai = [.. enemyS.Select((_, i) => EnemyAiState.Create(i))];
        }

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState Enemy => ref Fighters[1];

        public bool AiEnabled { get; set; }

        public Battle Hold(InputButtons buttons, int ticks = 1, InputButtons enemyButtons = None)
        {
            for (var i = 0; i < ticks; i++)
            {
                Step(new InputFrame(buttons), new InputFrame(enemyButtons));
            }

            return this;
        }

        public void Step(InputFrame player, InputFrame enemy)
        {
            _inputs[0] = player;
            for (var i = 1; i < Fighters.Length; i++)
            {
                _inputs[i] = AiEnabled ? EnemyAi.DecideInput(Fighters[i], Fighters[0], World, ref Ai[i - 1]) : enemy;
            }

            CombatWorld.Step(Fighters, _inputs, _specs, _map, Events, ref World);
        }

        public Battle Until(Func<Battle, bool> condition, InputButtons buttons = None, int limit = 400)
        {
            for (var i = 0; i < limit; i++)
            {
                if (condition(this))
                {
                    return this;
                }

                Hold(buttons);
            }

            throw new Xunit.Sdk.XunitException($"{limit}ティック以内に条件が成立しませんでした: {Player}");
        }

        public Battle UntilEvent(int index, FighterEvents e) => Until(b => (b.Events[index] & e) != 0);

        /// <summary>敵の技を、指定のティックまで進んだ状態にする。</summary>
        public Battle EnemyAttacking(MoveId id, int moveTick)
        {
            Hold(None, 1, id == MoveId.EnemySlash ? AttackZ : AttackX);
            Assert.Equal(id, Enemy.ActiveMove);
            return Until(b => b.Enemy.MoveTick == moveTick);
        }

        public (FighterState[] Fighters, EnemyAiState[] Ai, WorldState World) Save() => ([.. Fighters], [.. Ai], World);

        public void Load((FighterState[] Fighters, EnemyAiState[] Ai, WorldState World) saved)
        {
            saved.Fighters.CopyTo(Fighters, 0);
            saved.Ai.CopyTo(Ai, 0);
            World = saved.World;
        }
    }

    private static InputButtons SkillButton(int slot) => (InputButtons)((uint)Skill1 << slot);

    // ---- 1. 発動・MP・クールダウン ----

    [Theory]
    [InlineData(0, MoveId.SkillRush, 35f, 240, 0)]
    [InlineData(1, MoveId.SkillRising, 100f, 420, 24)]
    [InlineData(2, MoveId.SkillMeteor, 120f, 480, 28)]
    [InlineData(3, MoveId.SkillGrandCross, 200f, 720, 32)]
    public void Skill_ConsumesMp_SetsCooldown_AndFreezes(int slot, MoveId id, float cost, int cooldown, int freeze)
    {
        var b = new Battle().Hold(SkillButton(slot));
        Assert.Equal((id, 1), (b.Player.ActiveMove, b.Player.MoveTick));
        Assert.True((b.Events[0] & FighterEvents.SkillActivated) != 0);
        Assert.Equal(Spec.MaxMp - cost + (Spec.MpRegenPerSecond / 60f), b.Player.Mp, 3);
        Assert.Equal(cooldown, b.Player.GetSkillCooldown(slot));
        Assert.Equal(freeze, b.World.SkillFreezeTicks);
        Assert.Equal(freeze > 0 ? (0, id) : (-1, MoveId.None), (b.World.SkillFreezeOwnerIndex, b.World.SkillFreezeMove));
        for (var other = 0; other < SkillTable.SlotCount; other++)
        {
            Assert.Equal(other == slot ? cooldown : 0, b.Player.GetSkillCooldown(other));
        }

        // 再使用待ちは毎ティック 1 ずつ減り、明けるまで出ない。明けたティックから出せる。
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        b.Player.Mp = Spec.MaxMp;
        var instance = b.Player.AttackInstanceId;
        b.Hold(SkillButton(slot)).Until(x => x.Player.GetSkillCooldown(slot) == 1, limit: 800);
        Assert.Equal(instance, b.Player.AttackInstanceId);
        b.Hold(SkillButton(slot));
        Assert.Equal((id, instance + 1), (b.Player.ActiveMove, b.Player.AttackInstanceId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Skill_WithoutEnoughMp_DoesNothing(int slot)
    {
        var b = new Battle();
        b.Player.Mp = Skills[slot]!.MpCost - 2f;
        b.Hold(SkillButton(slot), 5);
        Assert.Equal((MoveId.None, Loco.Idle, 0), (b.Player.ActiveMove, b.Player.Locomotion, b.Player.GetSkillCooldown(slot)));
        Assert.False(b.World.IsSkillFreezing);
    }

    [Fact]
    public void Mp_RegeneratesOverTime_UpToMax()
    {
        var b = new Battle();
        b.Player.Mp = 100f;
        b.Hold(None, 120);
        Assert.Equal(103f, b.Player.Mp, 2);
        b.Player.Mp = Spec.MaxMp - 1f;
        b.Hold(None, 60);
        Assert.Equal(Spec.MaxMp, b.Player.Mp);
    }

    [Fact]
    public void SkillCooldown_AccessorsCoverEachSlot()
    {
        var state = new FighterState();
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            state.SetSkillCooldown(slot, 10 + slot);
        }

        Assert.Equal((10, 11, 12, 13), (state.SkillCd0, state.SkillCd1, state.SkillCd2, state.SkillCd3));
        Assert.Equal(12, state.GetSkillCooldown(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.GetSkillCooldown(4));
    }

    [Fact]
    public void DebugHelpers_ResetCooldowns_AndRefillResources()
    {
        var b = new Battle().Hold(Skill1).Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.True(b.Player.GetSkillCooldown(0) > 0);
        for (var slot = 1; slot < SkillTable.SlotCount; slot++)
        {
            b.Player.SetSkillCooldown(slot, 100);
        }

        (b.Player.Hp, b.Player.Mp) = (1, 0f);
        b.Player.ResetSkillCooldowns();
        b.Player.RefillResources(Spec);
        Assert.All(Enumerable.Range(0, SkillTable.SlotCount), slot => Assert.Equal(0, b.Player.GetSkillCooldown(slot)));
        Assert.Equal((Spec.MaxHp, Spec.MaxMp), (b.Player.Hp, b.Player.Mp));

        b.Hold(Skill1);
        Assert.Equal(MoveId.SkillRush, b.Player.ActiveMove);
    }

    // ---- 2. スキルキャンセル ----

    [Theory]
    [InlineData(AttackZ, 0)]
    [InlineData(AttackZ, 1)]
    [InlineData(AttackX, 2)]
    [InlineData(AttackX, 3)]
    public void Skill_CancelsNormalAttack_AtAnyTick(InputButtons attack, int slot)
    {
        var total = Moves[attack == AttackZ ? MoveId.Z1 : MoveId.X1].TotalTicks;
        for (var tick = 1; tick <= total; tick++)
        {
            var b = new Battle().Hold(attack).Until(x => x.Player.MoveTick == tick).Hold(SkillButton(slot));
            Assert.Equal((Skills[slot]!.MoveId, 1), (b.Player.ActiveMove, b.Player.MoveTick));
        }
    }

    [Fact]
    public void Skill_PressedDuringHitstop_ComesOutWhenHitstopEnds_AndHits()
    {
        var b = new Battle(31.2f).Hold(AttackZ).UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal(4, b.Player.HitstopTimer);
        b.Hold(Skill1).Hold(None, 3);
        Assert.Equal(MoveId.Z1, b.Player.ActiveMove);
        b.Hold(None);
        Assert.Equal(MoveId.SkillRush, b.Player.ActiveMove);
        b.UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal(2, b.Player.ComboCount);
        Assert.Equal(EnemySpec.MaxHp - 10 - 35, b.Enemy.Hp);
    }

    [Fact]
    public void Skill_DoesNotCancelAnotherSkill()
    {
        var b = new Battle().Hold(Skill1).Hold(None).Hold(Skill2);
        Assert.Equal(MoveId.SkillRush, b.Player.ActiveMove);
        Assert.Equal(0, b.Player.GetSkillCooldown(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void GroundSkill_StopsAtPlatformEdge(int slot)
    {
        var b = new Battle(CompactMap, 5.9f, []);
        b.Player.Y = 2.3f;
        b.Hold(SkillButton(slot));
        for (var i = 0; b.Player.Locomotion == Loco.Attack; i++)
        {
            Assert.Equal((Skills[slot]!.MoveId, i + 1), (b.Player.ActiveMove, b.Player.MoveTick));
            Assert.Equal((true, 2.3f), (b.Player.Grounded, b.Player.Y));
            b.Hold(None);
        }

        Assert.InRange(b.Player.S, 5.9f, 6f);
    }

    [Fact]
    public void Skill_TurnsTowardHeldDirection()
    {
        var b = new Battle(28.5f).Hold(Left | Skill1);
        Assert.Equal((MoveId.SkillRush, -1), (b.Player.ActiveMove, b.Player.Facing));
        b.UntilEvent(0, FighterEvents.HitLanded);
    }

    [Theory]
    [InlineData(30.65f, false, false)]
    [InlineData(30.65f, false, true)]
    [InlineData(31.5f, false, false)]
    [InlineData(31.5f, false, true)]
    [InlineData(33.5f, false, false)]
    [InlineData(29.35f, true, false)]
    [InlineData(26.5f, true, false)]
    public void SonicRush_PassesThroughTarget_AndHitsOnce(float enemyS, bool left, bool dashing)
    {
        var b = new Battle(enemyS);
        var dir = left ? -1 : 1;
        if (dashing)
        {
            // ダッシュの勢いが乗り、判定が出る前に最も深く追い越す条件。
            b.Player.VelS = Spec.DashSpeed;
        }

        b.Hold(left ? Left | Skill1 : Skill1);
        var hits = 0;
        for (; b.Player.ActiveMove == MoveId.SkillRush; b.Hold(None))
        {
            hits += (b.Events[0] & FighterEvents.HitLanded) != 0 ? 1 : 0;
        }

        Assert.Equal((1, EnemySpec.MaxHp - 35), (hits, b.Enemy.Hp));

        // 技が終わった時点で、体が重ならない位置まで反対側へ抜けている。
        Assert.True((b.Player.S - b.Enemy.S) * dir >= Spec.PushboxWidth, $"player={b.Player.S} enemy={b.Enemy.S}");
    }

    [Fact]
    public void SonicRush_StopsTargetLongerThanAttacker()
    {
        var b = new Battle(32f).Hold(Skill1).UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((5, 8), (b.Player.HitstopTimer, b.Enemy.HitstopTimer));
    }

    [Fact]
    public void SonicRush_ChargesThenTravelsTwiceAsFar()
    {
        // 変更前は突進 1.83m、止まるまでの滑りを含めて 2.75m。
        const float oldStep = 11f * 10 / 60f;
        const float oldTotal = 2.75f;
        var move = Moves[MoveId.SkillRush];
        var b = new Battle().Hold(Skill1).Until(x => x.Player.MoveTick == move.StepStartTick - 1);
        Assert.Equal(30f, b.Player.S);

        b.Until(x => x.Player.MoveTick == move.StepEndTick);
        Assert.InRange(b.Player.S - 30f, 3.5f, oldStep * 2.1f);
        b.Until(x => x.Player.Locomotion == Loco.Idle && x.Player.VelS == 0f);
        Assert.InRange(b.Player.S - 30f, oldTotal * 1.9f, oldTotal * 2.1f);
    }

    [Fact]
    public void SonicRush_IntoCorneredTarget_SeparatesAfterwards()
    {
        var b = new Battle(FlatMap, 57f, [59.6f]).Hold(Skill1).UntilEvent(0, FighterEvents.HitLanded);
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.True(MathF.Abs(b.Player.S - b.Enemy.S) >= Spec.PushboxWidth - 0.001f, $"player={b.Player.S} enemy={b.Enemy.S}");
    }

    [Fact]
    public void InAir_OnlyMeteorComesOut_EvenFromAirAttack()
    {
        foreach (var slot in (int[])[0, 1, 3])
        {
            var b = new Battle().Hold(Jump).Hold(None, 5).Hold(SkillButton(slot), 3);
            Assert.Equal((Loco.Jump, MoveId.None), (b.Player.Locomotion, b.Player.ActiveMove));
        }

        var air = new Battle().Hold(Jump).Hold(None, 5).Hold(AttackZ).Hold(None, 3);
        Assert.Equal(MoveId.JumpZ, air.Player.ActiveMove);
        air.Hold(Skill3);
        Assert.Equal((MoveId.SkillMeteor, 1), (air.Player.ActiveMove, air.Player.MoveTick));
    }

    [Theory]
    [InlineData(false, 31.5f)]
    [InlineData(false, 28.9f)]
    [InlineData(true, 31.5f)]
    public void Meteor_DivesAndLaunchesWithShockwaveOnLanding(bool fromAir, float enemyS)
    {
        var b = new Battle(enemyS);
        if (fromAir)
        {
            b.Hold(Jump).Hold(None, 12);
        }

        b.Hold(Skill3);
        var start = b.Player.Y;
        var peak = 0f;
        while (!b.Player.Grounded || b.Player.MoveTick < Moves[MoveId.SkillMeteor].LandingImpactTick)
        {
            Assert.Equal(MoveId.SkillMeteor, b.Player.ActiveMove);
            Assert.True(b.Player.IsInvincible);
            Assert.Equal(EnemySpec.MaxHp, b.Enemy.Hp);
            peak = MathF.Max(peak, b.Player.Y);
            b.Hold(None);
        }

        Assert.True(peak > start + (fromAir ? 0.3f : 2.5f));
        Assert.True((b.Events[0] & FighterEvents.FastFallLanded) != 0);
        Assert.Equal(EnemySpec.MaxHp - 95, b.Enemy.Hp);
        Assert.Equal((Loco.Launch, false, 12f), (b.Enemy.Locomotion, b.Enemy.WillKnockdown, b.Enemy.VelY));

        // 衝撃波は攻撃者から離れる向きへ飛ばす。
        Assert.Equal(MathF.Sign(b.Enemy.S - b.Player.S) * 4f, b.Enemy.VelS);
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.False(b.Player.IsInvincible);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(2.3f)]
    public void Meteor_FromGround_LandsBackOnTheSameFloor(float floorY)
    {
        // 頭上に足場がある地面からは足場をすり抜けて地面へ、足場の上からは足場へ落ちる。
        var b = new Battle(CompactMap, 11f, []);
        b.Player.Y = floorY;
        b.Hold(Skill3).Until(x => x.Player.Grounded);
        Assert.Equal((floorY, MoveId.SkillMeteor), (b.Player.Y, b.Player.ActiveMove));
    }

    // ---- 3. 暗転・無敵 ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SkillFreeze_StopsEveryoneButOwner_AndOwnerIsInvincible(int slot)
    {
        var id = Skills[slot]!.MoveId;
        var freeze = Moves[id].SkillFreezeTicks;

        // 敵の判定が出ている目の前で発動する。
        var b = new Battle(31.2f, 35f).EnemyAttacking(MoveId.EnemySlash, 10);
        b.Hold(SkillButton(slot));
        var frozen = b.Fighters[1..];
        for (var i = 1; i <= freeze; i++)
        {
            Assert.True(b.World.IsSkillFreezing);
            b.Hold(None, 1, Left | AttackX);
            Assert.Equal(frozen, b.Fighters[1..]);
            Assert.Equal((FighterEvents.None, FighterEvents.None), (b.Events[1], b.Events[2]));
            Assert.Equal((id, i + 1), (b.Player.ActiveMove, b.Player.MoveTick));
            Assert.True(b.Player.IsInvincible);
        }

        Assert.Equal(new WorldState(), b.World);
        b.Hold(None);
        Assert.Equal(frozen[0].Tick + 1, b.Enemy.Tick);

        while (b.Player.ActiveMove == id)
        {
            Assert.True(b.Player.IsInvincible);
            b.Hold(None);
            Assert.Equal(FighterEvents.None, b.Events[0] & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed));
        }

        Assert.Equal(Spec.MaxHp, b.Player.Hp);
        Assert.False(b.Player.IsInvincible);
    }

    [Fact]
    public void Rising_LaunchesHighAfterFreeze()
    {
        var b = new Battle(32f).Hold(Skill2);
        b.Until(x => !x.World.IsSkillFreezing);
        Assert.Equal(EnemySpec.MaxHp, b.Enemy.Hp);
        b.UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((EnemySpec.MaxHp - 75, Loco.Launch, 14.5f), (b.Enemy.Hp, b.Enemy.Locomotion, b.Enemy.VelY));
    }

    // ---- 4. 多段ヒット ----

    [Theory]
    [InlineData(30.7f)]
    [InlineData(31.5f)]
    [InlineData(33f)]
    public void GrandCross_HitsTwice_AndLaunchesWithoutKnockdown(float enemyS)
    {
        var b = new Battle(enemyS).Hold(Skill4);
        b.UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((EnemySpec.MaxHp - 55, false), (b.Enemy.Hp, b.Enemy.WillKnockdown));
        b.Hold(None).UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((EnemySpec.MaxHp - 160, false), (b.Enemy.Hp, b.Enemy.WillKnockdown));
        Assert.Equal((Loco.Launch, 12.5f, 45f), (b.Enemy.Locomotion, b.Enemy.VelY, b.Enemy.Kd));
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.Equal((2, EnemySpec.MaxHp - 160), (b.Player.ComboCount, b.Enemy.Hp));

        // 追撃しなければ、ダウンせずに着地して立ち直る。
        b.Until(x =>
        {
            Assert.NotEqual(Loco.Down, x.Enemy.Locomotion);
            return x.Enemy.Locomotion == Loco.Idle;
        });
    }

    [Theory]
    [InlineData(30.7f)]
    [InlineData(31.5f)]
    [InlineData(33.5f)]
    public void GrandCross_ChargesBetweenHits_WhileTargetStaysInReach(float enemyS)
    {
        var move = Moves[MoveId.SkillGrandCross];
        var second = move.SecondHitbox!.Value;
        Assert.Equal(100, second.StartTick);
        Assert.InRange(second.StartTick - move.Hitbox.EndTick - 1, 55, 65);

        // 端の相手も巻き込めるよう、もう1体を射程の先端に置く。
        var b = new Battle(enemyS, 33.6f).Hold(Skill4).UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((8, 62), (b.Player.HitstopTimer, b.Enemy.HitstopTimer));

        // 溜めている間は当たらず、相手は落ちきらずに浮いたまま。最初の判定ティックで2体とも2段目を受ける。
        while (b.Player.MoveTick < second.StartTick - 1)
        {
            b.Hold(None);
            Assert.Equal(MoveId.SkillGrandCross, b.Player.ActiveMove);
            Assert.True(b.Player.IsInvincible);
            Assert.All(b.Fighters[1..], f => Assert.Equal((EnemySpec.MaxHp - 55, Loco.Launch), (f.Hp, f.Locomotion)));
        }

        Assert.All(b.Fighters[1..], f => Assert.True(f.Y > 0.1f && f.VelY > 0f));
        b.Hold(None);
        Assert.Equal(second.StartTick, b.Player.MoveTick);
        Assert.All(b.Fighters[1..], f => Assert.Equal((EnemySpec.MaxHp - 160, 36, false), (f.Hp, f.HitstopTimer, f.WillKnockdown)));
    }

    public static TheoryData<int, float> GrandCrossFirstHits()
    {
        // 背中側へ抜けかけた相手から射程の先端の相手まで。
        var data = new TheoryData<int, float>();
        var hitbox = Moves[MoveId.SkillGrandCross].Hitbox;
        for (var tick = hitbox.StartTick; tick <= hitbox.EndTick; tick++)
        {
            foreach (var distance in (float[])[-0.9f, -0.5f, 0.7f, 2f, 3.7f])
            {
                data.Add(tick, distance);
            }
        }

        return data;
    }

    /// <summary>グランドクロスの1段目を、指定のティックで、プレイヤーから指定の距離へ踏み込んできた相手に当てる。</summary>
    private static Battle LandGrandCrossFirstHit(int tick, float distance, params float[] otherS)
    {
        var b = new Battle([50f, .. otherS]).Hold(Skill4)
            .Until(x => x.Player.MoveTick == tick - 1 && x.Player.HitstopTimer == 0);
        b.Enemy.S = b.Player.S + distance;
        b.Hold(None);
        Assert.Equal((tick, EnemySpec.MaxHp - 55), (b.Player.MoveTick, b.Enemy.Hp));
        return b;
    }

    [Theory]
    [MemberData(nameof(GrandCrossFirstHits))]
    public void GrandCross_SecondHitConnects_WhicheverTickTheFirstHitLands(int tick, float distance)
    {
        // 長い溜めの間に落ちて立ち直ることなく、2段目の最初の判定ティックで必ず当たる。
        var b = LandGrandCrossFirstHit(tick, distance);
        while (b.Enemy.Hp == EnemySpec.MaxHp - 55)
        {
            Assert.Equal(Loco.Launch, b.Enemy.Locomotion);
            b.Hold(None);
        }

        Assert.Equal((100, EnemySpec.MaxHp - 160, Loco.Launch), (b.Player.MoveTick, b.Enemy.Hp, b.Enemy.Locomotion));

        // 当て終えた後は、相手が止まっているうちに先に動ける。
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.InRange(b.Enemy.HitstopTimer, 1, 36);
        Assert.Equal((Loco.Launch, false), (b.Enemy.Locomotion, b.Enemy.WillKnockdown));
    }

    [Fact]
    public void GrandCross_SecondHitConnects_WhenAnotherTargetProlongsTheCharge()
    {
        // 1段目が別々のティックで2体に当たると、攻撃側のヒットストップが2回かかって溜めが延びる。それでも先の相手を逃さない。
        var b = LandGrandCrossFirstHit(36, 2f, 50f);
        b.Until(x => x.Player.MoveTick == 39 && x.Player.HitstopTimer == 0);
        b.Fighters[2].S = b.Player.S + 2f;
        b.Until(x => x.Player.MoveTick == 100);
        Assert.All(b.Fighters[1..], f => Assert.Equal((EnemySpec.MaxHp - 160, Loco.Launch), (f.Hp, f.Locomotion)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(30)]
    public void Meteor_FromAir_NeverLandsBeforeFreezeEnds(int ticksAfterJump)
    {
        // 地面すれすれで出しても、溜め終わる前に着地して暗転中に衝撃波が出ることはない。
        var b = new Battle(31.5f).Hold(Jump).Hold(None, ticksAfterJump);
        Assert.False(b.Player.Grounded);
        b.Hold(Skill3);
        while (b.World.IsSkillFreezing)
        {
            Assert.False(b.Player.Grounded);
            b.Hold(None);
        }

        b.UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal(EnemySpec.MaxHp - 95, b.Enemy.Hp);
    }

    // ---- 暗転スキルの非対称ヒットストップと追撃 ----

    /// <summary>暗転スキルを出し、最後の一撃が当たった瞬間まで進める。</summary>
    private static Battle LandFreezeSkill(int slot, float enemyS)
    {
        var b = new Battle(enemyS).Hold(SkillButton(slot)).UntilEvent(0, FighterEvents.HitLanded);
        return Moves[Skills[slot]!.MoveId].SecondHitbox is null ? b : b.Hold(None).UntilEvent(0, FighterEvents.HitLanded);
    }

    [Theory]
    [InlineData(1, 31.5f, 7, 30)]
    [InlineData(2, 33f, 8, 32)]
    [InlineData(3, 31.5f, 9, 36)]
    public void FreezeSkill_HoldsTargetLonger_SoAttackerMovesFirst(int slot, float startS, int attackerHitstop, int targetHitstop)
    {
        // メテオは真下の相手と重なって着地し、動けるようになると押し離すので、離れた相手で位置を確かめる。
        var b = LandFreezeSkill(slot, startS);
        Assert.Equal((attackerHitstop, targetHitstop), (b.Player.HitstopTimer, b.Enemy.HitstopTimer));

        // 攻撃側は、相手がまだ当たった位置で止まっているうちに技を終えて動き出せる。
        var (moveTick, enemyS, enemyY) = (b.Player.MoveTick, b.Enemy.S, b.Enemy.Y);
        b.Hold(None, attackerHitstop);
        Assert.Equal(moveTick, b.Player.MoveTick);
        b.Hold(None);
        Assert.Equal(moveTick + 1, b.Player.MoveTick);
        b.Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.InRange(b.Enemy.HitstopTimer, 1, targetHitstop);
        b.Until(x => x.Enemy.HitstopTimer == 0);
        Assert.Equal((0, enemyS, enemyY), (b.Enemy.HitstopTimer, b.Enemy.S, b.Enemy.Y));
        b.Hold(None);
        Assert.True(b.Enemy.Y > enemyY);
    }

    [Theory]
    [InlineData(1, 30.7f)]
    [InlineData(1, 32f)]
    [InlineData(2, 28.9f)]
    [InlineData(2, 31.5f)]
    [InlineData(2, 33f)]
    [InlineData(3, 30.7f)]
    [InlineData(3, 33f)]
    public void FreezeSkill_CanBeFollowedUp_BeforeTargetLands(int slot, float enemyS)
    {
        var b = LandFreezeSkill(slot, enemyS).Until(x => x.Player.Locomotion == Loco.Idle);
        Assert.Equal((Loco.Launch, false), (b.Enemy.Locomotion, b.Enemy.WillKnockdown));
        var combo = b.Player.ComboCount;

        // 先に動けるので、相手が浮き上がるのを待ってから追いかけられる。
        Assert.True(b.Enemy.HitstopTimer > 0);
        b.Until(x => x.Enemy.HitstopTimer == 0);
        var toward = b.Enemy.S > b.Player.S ? Right : Left;

        // 浮き上がり始めた時点で、相手が落ちてくるまでに30F以上の余裕がある。
        var airborne = b.Save();
        b.Hold(None, 30);
        Assert.Equal(Loco.Launch, b.Enemy.Locomotion);
        b.Load(airborne);

        // 近ければジャンプ、遠ければダッシュジャンプで追いかけ、空中Zを当てる。
        if (MathF.Abs(b.Enemy.S - b.Player.S) > 2f)
        {
            b.Hold(toward).Hold(None).Hold(toward);
        }

        b.Hold(toward | Jump).Hold(toward, 8).Hold(toward | AttackZ);
        b.Until(x =>
        {
            Assert.Equal(Loco.Launch, x.Enemy.Locomotion);
            return (x.Events[0] & FighterEvents.HitLanded) != 0;
        }, toward);
        Assert.Equal(combo + 1, b.Player.ComboCount);
        Assert.False(b.Enemy.WillKnockdown);
    }

    [Fact]
    public void TargetHitstop_DefaultsToAttackerHitstop_AndSuperArmorStillShortensIt()
    {
        Assert.Equal(6, new HitboxDef { HitstopTicks = 6 }.EffectiveTargetHitstopTicks);
        Assert.Equal(14, new HitboxDef { HitstopTicks = 6, TargetHitstopTicks = 14 }.EffectiveTargetHitstopTicks);

        var normal = new Battle(31.2f).Hold(AttackZ).UntilEvent(0, FighterEvents.HitLanded);
        Assert.Equal((4, 4), (normal.Player.HitstopTimer, normal.Enemy.HitstopTimer));

        var armored = new Battle(31.5f);
        armored.Enemy.SuperArmorTimer = 200;
        armored.Hold(Skill2).UntilEvent(1, FighterEvents.SuperArmorAbsorbed);
        Assert.Equal((7, 3), (armored.Player.HitstopTimer, armored.Enemy.HitstopTimer));
    }

    // ---- 5. スーパーアーマー ----

    [Fact]
    public void SuperArmor_TakesDamageButKeepsAttacking()
    {
        var b = new Battle(31.2f).EnemyAttacking(MoveId.EnemyHeavySa, 3);
        b.Player.Mp = 0f;
        b.Hold(AttackZ).UntilEvent(0, FighterEvents.HitLanded);

        Assert.Equal(FighterEvents.SuperArmorAbsorbed, b.Events[1]);
        Assert.Equal(EnemySpec.MaxHp - 10, b.Enemy.Hp);
        Assert.Equal((MoveId.EnemyHeavySa, Loco.Attack, 0f, true), (b.Enemy.ActiveMove, b.Enemy.Locomotion, b.Enemy.Kd, b.Enemy.Grounded));
        Assert.True(b.Player.Mp >= 4f);
        Assert.Equal((1, 4), (b.Player.ComboCount, b.Player.HitstopTimer));
        Assert.InRange(b.Enemy.HitstopTimer, 1, 3);

        // そのまま技が進み、殴っていたプレイヤーへ当たる。
        b.UntilEvent(0, FighterEvents.HitReceived);
        Assert.Equal((Spec.MaxHp - 28, true), (b.Player.Hp, b.Player.WillKnockdown));
        Assert.Equal(EnemySpec.MaxHp - 10, b.Enemy.Hp);
    }

    [Fact]
    public void SuperArmor_CoversOnlyItsWindow_AndMatchesMoveDef()
    {
        var b = new Battle(40f).EnemyAttacking(MoveId.EnemyHeavySa, 1);
        while (b.Enemy.ActiveMove != MoveId.None)
        {
            Assert.Equal(b.Enemy.MoveTick <= 24, b.Enemy.IsSuperArmor);
            b.Hold(None);
        }

        Assert.False(b.Enemy.IsSuperArmor);

        b.Hold(Skill1);
        for (; b.Player.ActiveMove == MoveId.SkillRush; b.Hold(None))
        {
            Assert.True(b.Player.IsSuperArmor);
            Assert.False(b.Player.IsInvincible);
        }

        Assert.False(b.Player.IsSuperArmor);
    }

    [Fact]
    public void RollingAttack_AbsorbsEnemyHit_AndKeepsDivingUntilLanding()
    {
        var b = new Battle(31f).EnemyAttacking(MoveId.EnemySlash, Moves[MoveId.EnemySlash].Hitbox.StartTick - 1);
        b.Player = b.Player with
        {
            Y = 0.9f, VelY = 0f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = MoveId.DashJumpXZ, MoveTick = 1, AttackInstanceId = 1,
        };
        b.UntilEvent(0, FighterEvents.SuperArmorAbsorbed);
        Assert.True(b.Player.Hp < Spec.MaxHp);
        Assert.Equal((Loco.Attack, MoveId.DashJumpXZ, true), (b.Player.Locomotion, b.Player.ActiveMove, b.Player.IsSuperArmor));

        // 怯まずに急降下を続け、敵へ当てながら着地する。
        b.UntilEvent(1, FighterEvents.HitReceived);
        Assert.Equal((MoveId.DashJumpXZ, Moves[MoveId.DashJumpXZ].DiveVelY), (b.Player.ActiveMove, b.Player.VelY));
        b.Until(x => x.Player.Grounded);
        Assert.Equal(Loco.Landing, b.Player.Locomotion);
    }

    [Fact]
    public void SuperArmorTimer_WorksWithoutMove_AndExpires()
    {
        var b = new Battle(31.2f);
        b.Enemy.SuperArmorTimer = 60;
        b.Hold(AttackZ).UntilEvent(1, FighterEvents.SuperArmorAbsorbed);
        Assert.Equal(Loco.Idle, b.Enemy.Locomotion);
        b.Until(x => !x.Enemy.IsSuperArmor, limit: 70);
        b.Until(x => x.Player.Locomotion == Loco.Idle).Hold(AttackZ).UntilEvent(1, FighterEvents.HitReceived);
    }

    [Fact]
    public void SuperArmor_IsBrokenByDefeat_ThenRespawnsAtFullHp()
    {
        var b = new Battle(31.2f).EnemyAttacking(MoveId.EnemyHeavySa, 3);
        b.Enemy.Hp = 10;
        b.Hold(AttackZ).UntilEvent(1, FighterEvents.Defeated);
        Assert.Equal(FighterEvents.None, b.Events[1] & FighterEvents.SuperArmorAbsorbed);
        Assert.Equal((0, Loco.Launch, MoveId.None, false), (b.Enemy.Hp, b.Enemy.Locomotion, b.Enemy.ActiveMove, b.Enemy.IsSuperArmor));

        b.Until(x => x.Enemy.Locomotion == Loco.Down);
        b.Hold(None, EnemySpec.RespawnFrames - 1);
        Assert.Equal((true, Loco.Down), (b.Enemy.IsDefeated, b.Enemy.Locomotion));
        b.Hold(None);
        Assert.True((b.Events[1] & FighterEvents.Respawned) != 0);
        Assert.Equal((EnemySpec.MaxHp, 31.2f, 0f, Loco.Idle), (b.Enemy.Hp, b.Enemy.S, b.Enemy.Y, b.Enemy.Locomotion));
        Assert.Equal(FighterState.EnemyTeam, b.Enemy.Team);
        Assert.True(b.Enemy.IsInvincible);
    }

    [Fact]
    public void Player_RespawnsAfterDefeat()
    {
        var b = new Battle(31.2f);
        b.Player.Hp = 1;
        b.EnemyAttacking(MoveId.EnemySlash, 1).UntilEvent(0, FighterEvents.Defeated);
        b.UntilEvent(0, FighterEvents.Respawned);
        Assert.Equal((Spec.MaxHp, Spec.StartingMp, 30f), (b.Player.Hp, MathF.Floor(b.Player.Mp), b.Player.S));
        b.Hold(Right);
        Assert.Equal(Loco.Walk, b.Player.Locomotion);
    }

    // ---- 6. 敵AI・陣営 ----

    [Theory]
    [InlineData(38f)]
    [InlineData(18f)]
    public void EnemyAi_ApproachesAndLandsBothAttacks(float enemyS)
    {
        var b = new Battle(enemyS) { AiEnabled = true };
        b.Ai[0].Alerted = true;
        var used = new HashSet<MoveId>();
        var dashed = false;
        for (var i = 0; i < 1500; i++)
        {
            b.Hold(None);
            dashed |= b.Enemy.Locomotion == Loco.Dash;
            if ((b.Events[1] & FighterEvents.AttackStarted) != 0)
            {
                Assert.True(MathF.Abs(b.Enemy.S - b.Player.S) <= EnemyAi.AttackRange + 0.1f);
                Assert.Equal(MathF.Sign(b.Player.S - b.Enemy.S), b.Enemy.Facing);
            }

            if ((b.Events[0] & FighterEvents.HitReceived) != 0)
            {
                used.Add(b.Enemy.ActiveMove);
            }
        }

        Assert.True(dashed);
        Assert.Equal([MoveId.EnemySlash, MoveId.EnemyHeavySa], used.Order());
        Assert.True(b.Player.Hp < Spec.MaxHp);
    }

    [Fact]
    public void EnemyAi_ReturnsEmpty_WhileUnableToAct()
    {
        var player = FighterState.CreateGrounded(FlatMap, 30f, Spec);
        var enemy = FighterState.CreateGrounded(FlatMap, 40f, EnemySpec, -1, FighterState.EnemyTeam);
        Assert.Equal(new InputFrame(Left), Decide(enemy, new WorldState()));
        Assert.Equal(InputFrame.Empty, Decide(enemy, new WorldState { SkillFreezeTicks = 5, SkillFreezeOwnerIndex = 0 }));
        Assert.Equal(InputFrame.Empty, Decide(enemy with { Hp = 0 }, new WorldState()));
        Assert.Equal(InputFrame.Empty, Decide(enemy with { Locomotion = Loco.Hitstun }, new WorldState()));
        Assert.Equal(InputFrame.Empty, Decide(enemy with { Locomotion = Loco.Down }, new WorldState()));

        InputFrame Decide(in FighterState self, in WorldState world)
        {
            var ai = new EnemyAiState { Alerted = true };
            return EnemyAi.DecideInput(self, player, world, ref ai);
        }
    }

    [Theory]
    [InlineData(34.6f, -1)] // 前方だが範囲外
    [InlineData(25.4f, 1)]
    [InlineData(33f, 1)] // 範囲内だが背後
    [InlineData(27f, -1)]
    [InlineData(31f, 1)] // 攻撃が届く距離でも、背後なら気づかない
    public void EnemyAi_StaysIdle_WhenPlayerIsOutOfDetection(float enemyS, int facing)
    {
        var b = new Battle(enemyS) { AiEnabled = true };
        b.Enemy.Facing = facing;
        for (var i = 0; i < 300; i++)
        {
            b.Hold(None);
            Assert.Equal((None, Loco.Idle), (b.Enemy.PrevButtons, b.Enemy.Locomotion));
        }

        Assert.False(b.Ai[0].Alerted);
        Assert.Equal((enemyS, facing), (b.Enemy.S, b.Enemy.Facing));
    }

    [Theory]
    [InlineData(34.5f, -1, Left)] // ちょうど 4.5m
    [InlineData(25.5f, 1, Right)]
    [InlineData(33f, -1, Left)]
    public void EnemyAi_Chases_WhenPlayerIsInFrontWithinDetection(float enemyS, int facing, InputButtons expected)
    {
        var b = new Battle(enemyS) { AiEnabled = true };
        b.Enemy.Facing = facing;
        b.Hold(None);
        Assert.True(b.Ai[0].Alerted);
        Assert.Equal(expected, b.Enemy.PrevButtons);
        b.UntilEvent(0, FighterEvents.HitReceived);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void EnemyAi_Notices_WhenOverlapping(int facing)
    {
        var b = new Battle(30f) { AiEnabled = true };
        b.Enemy.Facing = facing;
        b.Hold(None);
        Assert.True(b.Ai[0].Alerted);
    }

    [Fact]
    public void EnemyAi_DoesNotNotice_DefeatedPlayer()
    {
        var b = new Battle(32f) { AiEnabled = true };
        b.Player.Hp = 0;
        b.Hold(None);
        Assert.False(b.Ai[0].Alerted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnemyAi_Notices_WhenHitFromBehind(bool superArmor)
    {
        var b = new Battle(31.2f) { AiEnabled = true };
        b.Enemy.Facing = 1;
        b.Enemy.SuperArmorTimer = superArmor ? 60 : 0;
        b.Hold(None, 30);
        Assert.False(b.Ai[0].Alerted);

        b.Hold(AttackZ).UntilEvent(1, superArmor ? FighterEvents.SuperArmorAbsorbed : FighterEvents.HitReceived);
        b.Hold(None);
        Assert.True(b.Ai[0].Alerted);
        b.UntilEvent(0, FighterEvents.HitReceived);
        Assert.Equal(-1, b.Enemy.Facing);
    }

    [Fact]
    public void EnemyAi_KeepsChasing_AfterPlayerLeavesDetection()
    {
        var b = new Battle(34f) { AiEnabled = true };
        b.Hold(None);
        Assert.True(b.Ai[0].Alerted);

        // 範囲外の、しかも背後へ離れても追い続ける。
        b.Player.S = 50f;
        b.Hold(None);
        Assert.Equal(Right, b.Enemy.PrevButtons);
        b.Until(x => MathF.Abs(x.Enemy.S - x.Player.S) <= EnemyAi.AttackRange, limit: 900);
    }

    [Fact]
    public void SameTeam_NeverHitsEachOther()
    {
        // プレイヤーは遠く、敵同士は殴れば届く距離にいる。
        var b = new Battle(40f, 39f, 41f);
        for (var i = 0; i < 300; i++)
        {
            b.Hold(None, 1, i % 50 == 0 ? AttackX : i % 50 == 25 ? AttackZ : None);
            Assert.All(b.Fighters, f => Assert.Equal(0, f.LastHitAttackId));
        }

        Assert.True(b.Enemy.AttackInstanceId > 3);
        Assert.All(b.Fighters[1..], f => Assert.Equal(EnemySpec.MaxHp, f.Hp));
    }

    // ---- 7. 多対多 ----

    [Fact]
    public void SimultaneousAttackers_EachHitExactlyOnce()
    {
        // 4人が同じ攻撃番号・同じティックで、SA中のプレイヤーを囲んで殴る。
        var b = new Battle(29f, 31f, 28.6f, 31.4f);
        b.Player.SuperArmorTimer = 600;
        b.Fighters[1].Facing = b.Fighters[3].Facing = 1;
        b.Hold(None, 1, AttackZ);
        var hits = 0;
        for (var i = 0; i < 40; i++)
        {
            b.Hold(None);
            hits += (b.Events[0] & FighterEvents.SuperArmorAbsorbed) != 0 ? 1 : 0;
        }

        Assert.Equal(1, hits);
        Assert.Equal(Spec.MaxHp - (14 * 4), b.Player.Hp);
        Assert.All(b.Fighters[1..], f => Assert.Equal(1, f.ComboCount));
    }

    [Fact]
    public void StaggeredAttackers_DoNotEraseEachOthersRecord()
    {
        // 2人の判定が重なって出続ける間、記録を上書きし合って二重に当たらないこと。
        var b = new Battle(29f, 31f);
        b.Player.SuperArmorTimer = 600;
        b.Fighters[1].Facing = 1;
        b.Fighters[1] = b.Fighters[1] with { Locomotion = Loco.Attack, ActiveMove = MoveId.EnemySlash, MoveTick = 5, AttackInstanceId = 7 };
        b.Fighters[2] = b.Fighters[2] with { Locomotion = Loco.Attack, ActiveMove = MoveId.EnemySlash, MoveTick = 3, AttackInstanceId = 7 };
        b.Hold(None, 60);
        Assert.Equal(Spec.MaxHp - (14 * 2), b.Player.Hp);
        Assert.Equal((1, 1), (b.Fighters[1].ComboCount, b.Fighters[2].ComboCount));
    }

    [Fact]
    public void HitHistory_KeepsLatestPerAttacker()
    {
        var history = new HitHistory();
        for (var attacker = 0; attacker < 4; attacker++)
        {
            history.Add(new HitRecord(attacker, 1, 0));
        }

        history.Add(new HitRecord(1, 2, 0));
        Assert.True(history.Contains(new HitRecord(0, 1, 0)));
        Assert.True(history.Contains(new HitRecord(2, 1, 0)));
        Assert.True(history.Contains(new HitRecord(3, 1, 0)));
        Assert.True(history.Contains(new HitRecord(1, 2, 0)));
        Assert.False(history.Contains(new HitRecord(1, 1, 0)));

        // 次の段はまだ受けていない。受けた後は、前の段も済みとみなす。
        Assert.False(history.Contains(new HitRecord(1, 2, 1)));
        history.Add(new HitRecord(1, 2, 1));
        Assert.True(history.Contains(new HitRecord(1, 2, 0)));
        Assert.True(history.Contains(new HitRecord(0, 1, 0)));
    }

    // ---- 8. 決定論・ロールバック・ゼロGC ----

    [Fact]
    public void Determinism_FullBattle_SameInputsSameWorld()
    {
        var inputs = CreateInputs(seed: 31, count: 30000);
        var (a, b) = (CreateBattle(), CreateBattle());
        var seen = FighterEvents.None;
        var seenMoves = new HashSet<MoveId>();

        // どのスキルも出るよう、定期的にMPを満たす。
        static void StepWithRefill(Battle battle, InputFrame input)
        {
            if (battle.Player.Tick % 300 == 0)
            {
                battle.Player.Mp = Spec.MaxMp;
            }

            battle.Step(input, InputFrame.Empty);
        }

        foreach (var input in inputs)
        {
            StepWithRefill(a, input);
            seen |= a.Events[0] | a.Events[1] | a.Events[2];
            seenMoves.UnionWith(a.Fighters.Select(f => f.ActiveMove));
        }

        foreach (var input in inputs)
        {
            StepWithRefill(b, input);
        }

        AssertSame(a.Save(), b);
        const FighterEvents expected = FighterEvents.SkillActivated | FighterEvents.SuperArmorAbsorbed | FighterEvents.HitReceived
            | FighterEvents.Defeated | FighterEvents.Respawned;
        Assert.Equal(expected, seen & expected);
        // 追加スキルは初期配置に入っていないので除く。
        for (var id = MoveId.SkillRush; id <= MoveId.EnemyHeavySa; id++)
        {
            if (id is >= MoveId.SkillMegaSlash and <= MoveId.SkillArmageddonBlade)
            {
                continue;
            }

            Assert.Contains(id, seenMoves);
        }
    }

    [Fact]
    public void Determinism_FullBattle_RollbackMatches()
    {
        var inputs = CreateInputs(seed: 77, count: 4000);
        var battle = CreateBattle();
        var history = new List<(FighterState[] Fighters, EnemyAiState[] Ai, WorldState World)> { battle.Save() };
        foreach (var input in inputs)
        {
            battle.Step(input, InputFrame.Empty);
            history.Add(battle.Save());
        }

        Assert.Contains(history, h => h.World.IsSkillFreezing);
        for (var start = 0; start + 8 < history.Count; start++)
        {
            battle.Load(history[start]);
            for (var i = 0; i < 8; i++)
            {
                battle.Step(inputs[start + i], InputFrame.Empty);
            }

            AssertSame(history[start + 8], battle);
        }
    }

    [Fact]
    public void FullBattle_StepDoesNotAllocate()
    {
        var inputs = CreateInputs(seed: 5, count: 4000);
        var battle = CreateBattle();
        void Run()
        {
            foreach (var input in inputs)
            {
                battle.Step(input, InputFrame.Empty);
            }
        }

        Run();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(battle.Player.AttackInstanceId > 10);
    }

    private static Battle CreateBattle() => new(CompactMap, 8f, [11f, 14f]) { AiEnabled = true };

    private static void AssertSame((FighterState[] Fighters, EnemyAiState[] Ai, WorldState World) expected, Battle actual)
    {
        Assert.Equal(expected.Fighters, actual.Fighters);
        Assert.Equal(expected.Ai, actual.Ai);
        Assert.Equal(expected.World, actual.World);
    }

    /// <summary>移動・攻撃・スキルを数ティックずつ押す、人の操作に近い擬似乱数入力列。</summary>
    private static InputFrame[] CreateInputs(int seed, int count)
    {
        InputButtons[] choices =
        [
            None, Right, None, Left, Right | Jump, Left | Jump, Down,
            AttackZ, None, AttackZ, None, AttackX, None, Right | AttackZ, Left | AttackX,
            Skill1, Skill2, Skill3, Skill4, None,
        ];
        var random = new Random(seed);
        var frames = new InputFrame[count];
        for (var i = 0; i < count;)
        {
            var buttons = choices[random.Next(choices.Length)];
            for (var n = random.Next(1, 8); n > 0 && i < count; n--)
            {
                frames[i++] = new InputFrame(buttons);
            }
        }

        return frames;
    }
}
