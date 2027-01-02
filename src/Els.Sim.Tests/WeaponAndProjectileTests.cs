using System.Runtime.CompilerServices;
using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class WeaponAndProjectileTests
{
    private static readonly MoveTable Moves = MoveTable.Default;
    private static readonly LineMap FlatMap = new(0f, 60f, 0f);

    /// <summary>武器を持ったプレイヤー(0番)と、何もしない敵(1番以降)を、飛び道具つきの対戦ルールで進める実行器。</summary>
    private sealed class Battle
    {
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;
        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public WorldState World = new();
        private readonly InputFrame[] _inputs;
        private readonly FighterSpec[] _specs;
        private readonly LineMap _map;

        public Battle(WeaponKind weapon, params float[] enemyDistances)
            : this(FlatMap, weapon, 20f, enemyDistances)
        {
        }

        public Battle(LineMap map, WeaponKind weapon, float playerS, float[] enemyDistances)
        {
            _map = map;
            Spec = FighterSpec.ForWeapon(weapon);
            Fighters =
            [
                FighterState.CreateGrounded(map, playerS, Spec) with { Mp = Spec.MaxMp },
                .. enemyDistances.Select(d => FighterState.CreateGrounded(map, playerS + d, Dummy, -1, FighterState.EnemyTeam)),
            ];
            _specs = [Spec, .. enemyDistances.Select(_ => Dummy)];
            _inputs = new InputFrame[Fighters.Length];
            Events = new FighterEvents[Fighters.Length];
        }

        /// <summary>途中で倒れないカカシ。</summary>
        private static readonly FighterSpec Dummy = FighterSpec.EnemyDefault with { MaxHp = 5000 };

        public FighterSpec Spec { get; }

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState Enemy => ref Fighters[1];

        public IEnumerable<ProjectileState> Live => Projectiles.Where(p => p.Active);

        /// <summary>これまでに出した技。</summary>
        public List<MoveId> Started { get; } = [];

        public Battle Hold(InputButtons buttons, int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
            {
                _inputs[0] = new InputFrame(buttons);
                CombatWorld.Step(Fighters, _inputs, _specs, _map, Events, ref World, Projectiles);
                if ((Events[0] & FighterEvents.AttackStarted) != 0 && Player.ActiveMove != MoveId.None)
                {
                    Started.Add(Player.ActiveMove);
                }
            }

            return this;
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

        /// <summary>今の技が次へ派生できるまで待ってから、ボタンを押す。</summary>
        public Battle Chain(InputButtons button)
        {
            Until(b => b.Player.HitstopTimer == 0 && b.Player.MoveTick >= Moves[b.Player.ActiveMove].ComboCancelStartTick - 1);
            return Hold(button).Hold(None);
        }

        public Battle DashRight() => Hold(Right).Hold(None).Hold(Right);

        /// <summary>ダッシュジャンプして、頂点の近くまで上がる。</summary>
        public Battle DashJump() => DashRight().Hold(Right | Jump).Hold(Right, 8);
    }

    private static InputButtons SkillButton(int slot) => (InputButtons)((uint)Skill1 << slot);

    /// <summary>大剣の技と同じ役割の、武器ごとの技。</summary>
    private static MoveId Of(WeaponKind weapon, string name) => Enum.Parse<MoveId>(weapon + name);

    public static TheoryData<WeaponKind> RangedWeapons => [WeaponKind.Bow, WeaponKind.Staff];

    public static TheoryData<WeaponKind, int> RangedSkills()
    {
        var data = new TheoryData<WeaponKind, int>();
        foreach (var weapon in (WeaponKind[])[WeaponKind.Bow, WeaponKind.Staff])
        {
            for (var slot = 0; slot < SkillTable.SlotCount; slot++)
            {
                data.Add(weapon, slot);
            }
        }

        return data;
    }

    public static TheoryData<MoveId> ProjectileMoves() =>
        [.. Enum.GetValues<MoveId>().Where(id => id != MoveId.None && Moves[id].Projectile is not null)];

    // ---- 武器種 ----

    [Fact]
    public void ForWeapon_SwitchesSkills_AndDefaultStaysGreatsword()
    {
        Assert.Equal(WeaponKind.Greatsword, FighterSpec.Default.Weapon);
        Assert.Same(FighterSpec.Default, FighterSpec.ForWeapon(WeaponKind.Greatsword));
        Assert.Same(SkillTable.Default, FighterSpec.Default.Skills);
        Assert.Same(SkillTable.Bow, FighterSpec.ForWeapon(WeaponKind.Bow).Skills);
        Assert.Same(SkillTable.Staff, (FighterSpec.Default with { Weapon = WeaponKind.Staff }).Skills);
        Assert.Same(SkillTable.Empty, FighterSpec.EnemyDefault.Skills);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void Starters_DependOnWeapon(WeaponKind weapon)
    {
        Assert.Equal(Of(weapon, "Z1"), new Battle(weapon).Hold(AttackZ).Player.ActiveMove);
        Assert.Equal(Of(weapon, "X1"), new Battle(weapon).Hold(AttackX).Player.ActiveMove);
        Assert.Equal(Of(weapon, "DashZ"), new Battle(weapon).DashRight().Hold(Right | AttackZ).Player.ActiveMove);
        Assert.Equal(Of(weapon, "DashX"), new Battle(weapon).DashRight().Hold(Right | AttackX).Player.ActiveMove);
        Assert.Equal(Of(weapon, "JumpZ"), new Battle(weapon).Hold(Jump).Hold(None, 5).Hold(AttackZ).Player.ActiveMove);
        Assert.Equal(Of(weapon, "JumpX"), new Battle(weapon).Hold(Jump).Hold(None, 5).Hold(AttackX).Player.ActiveMove);
        Assert.Equal(Of(weapon, "DashJumpZ1"), new Battle(weapon).DashJump().Hold(Right | AttackZ).Player.ActiveMove);
        Assert.Equal(Of(weapon, "DashJumpX1"), new Battle(weapon).DashJump().Hold(Right | AttackX).Player.ActiveMove);
    }

    [Fact]
    public void EnemyAttacks_IgnoreWeapon()
    {
        FighterState[] fighters = [FighterState.CreateGrounded(FlatMap, 10f, FighterSpec.EnemyDefault)];
        FighterSpec[] specs = [FighterSpec.EnemyDefault with { Weapon = WeaponKind.Bow }];
        var world = new WorldState();
        CombatWorld.Step(fighters, [new InputFrame(AttackZ)], specs, FlatMap, new FighterEvents[1], ref world, new ProjectileState[4]);
        Assert.Equal(MoveId.EnemySlash, fighters[0].ActiveMove);
    }

    // ---- 地上連携 ----

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void ZCombo_FourStages_AllHit_AndFinishKnocksDown(WeaponKind weapon)
    {
        var b = new Battle(weapon, 0.9f).Hold(AttackZ).Chain(AttackZ).Chain(AttackZ).Chain(AttackZ);
        b.Until(x => x.Player.ActiveMove == MoveId.None);
        Assert.Equal([Of(weapon, "Z1"), Of(weapon, "Z2"), Of(weapon, "Z3"), Of(weapon, "Z4")], b.Started);

        // 弓の3段目は二段蹴りなので、1ヒット多い。
        Assert.Equal(weapon == WeaponKind.Bow ? 5 : 4, b.Player.ComboCount);
        Assert.Empty(b.Live);
        b.Until(x => x.Enemy.Locomotion == Loco.Down);
        Assert.True(Moves[Of(weapon, "Z4")].Hitbox.ForceKnockdown);
    }

    [Theory]
    [InlineData(WeaponKind.Bow, "Z2")]
    [InlineData(WeaponKind.Bow, "Z3")]
    [InlineData(WeaponKind.Staff, "Z2")]
    [InlineData(WeaponKind.Staff, "Z3")]
    public void Z2AndZ3_CanTurnCancel_IntoZ1(WeaponKind weapon, string from)
    {
        var id = Of(weapon, from);
        var start = Moves[id].TurnCancelStartTick;
        Assert.True(start > (Moves[id].SecondHitbox ?? Moves[id].Hitbox).EndTick);
        var b = new Battle(weapon).Hold(AttackZ).Chain(AttackZ);
        if (from == "Z3")
        {
            b.Chain(AttackZ);
        }

        b.Until(x => x.Player.ActiveMove == id && x.Player.MoveTick == start - 2);
        b.Hold(Left);
        Assert.Equal((id, 1), (b.Player.ActiveMove, b.Player.Facing));
        b.Hold(Left | AttackZ);
        Assert.Equal((Of(weapon, "Z1"), -1), (b.Player.ActiveMove, b.Player.Facing));
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void Launchers_JumpCancelOnHit(WeaponKind weapon)
    {
        // Z → Z → X
        var zzx = new Battle(weapon, 0.9f).Hold(AttackZ).Chain(AttackZ).Chain(AttackX);
        zzx.Until(b => b.Player.ActiveMove == Of(weapon, "ZZX") && b.Player.MoveHitConnected);
        Assert.True(zzx.Enemy.VelY > 10f);
        zzx.Until(b => (b.Events[0] & FighterEvents.Jumped) != 0, Jump);

        // X → X → Z は、火球や矢を当てた離れた間合いからでも届く。
        var xxz = new Battle(weapon, 2.5f).Hold(AttackX).Chain(AttackX).Chain(AttackZ);
        xxz.Until(b => b.Player.ActiveMove == Of(weapon, "XXZ") && b.Player.MoveHitConnected);
        Assert.Equal(3, xxz.Player.ComboCount);
        Assert.True(xxz.Enemy.VelY > 10f);
        xxz.Until(b => (b.Events[0] & FighterEvents.Jumped) != 0, Jump);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void DashZ_ChainsIntoZ2OrLauncher(WeaponKind weapon)
    {
        var z = new Battle(weapon).DashRight().Hold(Right | AttackZ).Hold(None).Chain(AttackZ);
        Assert.Equal([Of(weapon, "DashZ"), Of(weapon, "Z2")], z.Started);
        var x = new Battle(weapon).DashRight().Hold(Right | AttackZ).Hold(None).Chain(AttackX);
        Assert.Equal([Of(weapon, "DashZ"), Of(weapon, "ZZX")], x.Started);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void XCombo_ShootsProjectiles_ThatHitFromDistance(WeaponKind weapon)
    {
        var b = new Battle(weapon, 4f).Hold(AttackX);
        var first = Moves[Of(weapon, "X1")];
        b.Until(x => x.Live.Any());
        Assert.Equal(first.Projectile!.SpawnTick, b.Player.MoveTick);
        Assert.False(CombatBox.TryGetHitbox(b.Player, b.Spec, out _));

        var (hp, mp) = (b.Enemy.Hp, b.Player.Mp = 0f);
        b.Until(x => (x.Events[1] & FighterEvents.HitReceived) != 0);
        Assert.Equal(hp - first.Hitbox.Damage, b.Enemy.Hp);
        Assert.Equal(1, b.Player.ComboCount);
        Assert.True((b.Events[0] & FighterEvents.HitLanded) != 0);
        Assert.True(b.Player.Mp >= mp + first.Hitbox.MpGain);
        Assert.Equal(first.Hitbox.HitstopTicks, b.Enemy.HitstopTimer);
        Assert.Equal(first.Hitbox.KnockdownValue, b.Enemy.Kd);
        Assert.Equal(0, b.Player.HitstopTimer);
        Assert.Equal(b.Player.AttackInstanceId, b.Enemy.LastHitAttackId);

        var full = new Battle(weapon, 3f).Hold(AttackX).Chain(AttackX).Chain(AttackX);
        full.Until(x => x.Player.ActiveMove == MoveId.None && !x.Live.Any());
        Assert.Equal([Of(weapon, "X1"), Of(weapon, "X2"), Of(weapon, "X3")], full.Started);
        Assert.Equal(3, full.Player.ComboCount);
        Assert.True(full.Enemy.WillKnockdown || full.Enemy.Locomotion == Loco.Down);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void DashX_ShootsWhileStepping(WeaponKind weapon)
    {
        var b = new Battle(weapon, 5f).DashRight().Hold(Right | AttackX);
        var from = b.Player.S;
        b.Until(x => (x.Events[1] & FighterEvents.Launched) != 0);
        Assert.Equal(Of(weapon, "DashX"), b.Started.Single());
        Assert.True(b.Player.S > from + 0.5f);
    }

    // ---- 空中 ----

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void DashJumpZ_ThreeStages_FloatEachTime_AndFinishKnocksDown(WeaponKind weapon)
    {
        var b = new Battle(weapon).DashJump().Hold(Right | AttackZ);
        for (var stage = 1; stage <= 3; stage++)
        {
            var move = Moves[Of(weapon, $"DashJumpZ{stage}")];
            Assert.Equal(move.Id, b.Player.ActiveMove);
            Assert.False(b.Player.Grounded);
            Assert.InRange(b.Player.VelY, 5f, move.AirOverrideVelY!.Value);
            if (stage < 3)
            {
                b.Until(x => x.Player.MoveTick == move.ComboCancelStartTick - 1).Hold(AttackZ);
            }
        }

        Assert.True(Moves[Of(weapon, "DashJumpZ3")].Hitbox.ForceKnockdown);
        b.Until(x => x.Player.Grounded);
        Assert.Equal(MoveId.None, b.Player.ActiveMove);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void DashJumpX_ThreeStages_RecoilBackAndUp_AndFinishKnocksDown(WeaponKind weapon)
    {
        var b = new Battle(weapon, 6f).DashJump().Hold(Right | AttackX);
        for (var stage = 1; stage <= 3; stage++)
        {
            var move = Moves[Of(weapon, $"DashJumpX{stage}")];
            Assert.Equal(0, move.DiveStartTick);
            b.Until(x => x.Live.Any(p => p.SourceMove == move.Id));
            Assert.All(b.Live.Where(p => p.SourceMove == move.Id), p => Assert.True(p.VelS > 0f && p.VelY < 0f));
            Assert.Equal(-move.RecoilVelS, b.Player.VelS);
            Assert.True(b.Player.VelY > 5f);
            Assert.Equal(1, b.Player.Facing);
            if (stage < 3)
            {
                b.Chain(AttackX);
            }
        }

        Assert.Equal([Of(weapon, "DashJumpX1"), Of(weapon, "DashJumpX2"), Of(weapon, "DashJumpX3")], b.Started);
        Assert.True(Moves[Of(weapon, "DashJumpX3")].Hitbox.ForceKnockdown);
        b.Until(x => x.Player.Grounded && !x.Live.Any());

        // 杖は45度で撃ち下ろすので、この距離では締めの大火球が手前に落ちる。
        Assert.Equal(weapon == WeaponKind.Staff ? 2 : 3, b.Player.ComboCount);
        if (weapon != WeaponKind.Staff)
        {
            Assert.True(b.Enemy.WillKnockdown || b.Enemy.Locomotion is Loco.Down or Loco.Wakeup);
        }
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void JumpX_ShootsHorizontally_AndRecoilsBack(WeaponKind weapon)
    {
        var b = new Battle(weapon).Hold(Jump).Hold(None, 8).Hold(AttackX);
        b.Until(x => x.Live.Any());
        var (s, y) = (b.Player.S, b.Live.Single().Y);
        Assert.True(b.Player.VelS < 0f);
        b.Hold(None, 10);
        Assert.Equal((0f, y), (b.Live.Single().VelY, b.Live.Single().Y));
        Assert.InRange(b.Player.S, s - 1f, s - 0.1f);
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void JumpX_OverridesInertia_LikeDashJumpX1(WeaponKind weapon)
    {
        var move = Moves[Of(weapon, "JumpX")];
        var dash = Moves[Of(weapon, "DashJumpX1")];
        Assert.NotNull(move.AirOverrideVelS);
        Assert.Equal((dash.AirOverrideVelS, dash.AirOverrideVelY), (move.AirOverrideVelS, move.AirOverrideVelY));

        // 後ろへ流れながら速く落ちている途中でも、出した瞬間に前へ浮き直す。
        var b = new Battle(weapon);
        b.Player = b.Player with { Y = 6f, VelS = -4f, VelY = -12f, Grounded = false, Locomotion = Loco.Fall };
        b.Hold(Right | AttackX);
        Assert.Equal((move.Id, move.AirOverrideVelS), (b.Player.ActiveMove, b.Player.VelS));
        Assert.Equal(move.AirOverrideVelY!.Value - (b.Spec.Gravity * FighterSim.Dt), b.Player.VelY, 0.001f);
    }

    /// <summary>通常技の矢は 5m、火球は 10m 飛ぶ。</summary>
    [Theory]
    [InlineData(WeaponKind.Bow, 5f)]
    [InlineData(WeaponKind.Staff, 10f)]
    public void StrongShots_HaveFixedRange_AndRecoil(WeaponKind weapon, float range)
    {
        foreach (var name in (string[])["X1", "X2", "X3", "DashX", "JumpX", "DashJumpX1", "DashJumpX2", "DashJumpX3"])
        {
            var move = Moves[Of(weapon, name)];
            Assert.Equal(range, move.Projectile!.VelS * move.Projectile.LifeTicks * FighterSim.Dt, 0.05f);
            Assert.True(move.RecoilVelS > 0f);
        }

        var b = new Battle(weapon).Hold(AttackX);
        var from = b.Player.S;
        b.Until(x => x.Live.Any());
        var start = b.Live.Single().S;
        b.Until(x => !x.Live.Any());
        Assert.Equal(range, b.Projectiles[0].S - start, 0.5f);
        Assert.InRange(b.Player.S, from - 1f, from - 0.05f);
    }

    [Fact]
    public void EveryNonSkillArrow_FliesFiveMeters()
    {
        var arrows = Enum.GetValues<MoveId>().Where(id => id != MoveId.None).Select(id => Moves[id])
            .Where(m => !m.IsSkill && m.Projectile?.Kind is ProjectileKind.Arrow or ProjectileKind.PowerArrow).ToArray();
        Assert.Equal(9, arrows.Length);
        Assert.All(arrows, m => Assert.Equal(5f, m.Projectile!.VelS * m.Projectile.LifeTicks / 60f, 0.001f));
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void Recoil_StopsAtPlatformEdge_AndStillShoots(WeaponKind weapon)
    {
        var map = new LineMap(0f, 60f, 0f, [new PlatformDef(20f, 30f, 2.3f)]);
        var b = new Battle(map, weapon, 20f, []);
        b.Player.Y = 2.3f;
        b.Hold(AttackX).Until(x => x.Live.Any()).Hold(None, 10);
        Assert.Equal((true, 2.3f, Of(weapon, "X1")), (b.Player.Grounded, b.Player.Y, b.Player.ActiveMove));
    }

    // ---- 強攻撃の消費MP ----

    [Fact]
    public void Teleport_Costs35Mp_AndNeedsAllOfIt()
    {
        Assert.Equal(35f, FighterSpec.ForWeapon(WeaponKind.Staff).Skills.Find(MoveId.StaffSkillTeleport)!.MpCost);

        var enough = new Battle(WeaponKind.Staff);
        enough.Player.Mp = 35f;
        enough.Hold(Skill1);
        Assert.Equal(MoveId.StaffSkillTeleport, enough.Player.ActiveMove);
        Assert.Equal(enough.Spec.MpRegenPerSecond * FighterSim.Dt, enough.Player.Mp, 3);

        var lacking = new Battle(WeaponKind.Staff);
        lacking.Player.Mp = 34f;
        Assert.Empty(lacking.Hold(Skill1).Hold(None, 20).Started);
    }

    /// <summary>MPを使うのは飛び道具を出す強攻撃だけで、最終段は10、それ以外は7.5。</summary>
    [Fact]
    public void MpCost_IsSetOnlyOnProjectileHeavyAttacks()
    {
        MoveId[] finishers =
            [MoveId.BowX3, MoveId.BowXXZ, MoveId.BowDashJumpX3, MoveId.StaffX3, MoveId.StaffDashJumpX3];
        foreach (var id in Enum.GetValues<MoveId>().Where(id => id != MoveId.None))
        {
            var move = Moves[id];
            var expected = move.IsSkill || move.Projectile is null ? 0f : finishers.Contains(id) ? 10f : 7.5f;
            Assert.True(expected == move.MpCost, $"{id}: {move.MpCost}");
        }
    }

    public static TheoryData<WeaponKind, string> HeavyShots() => new()
    {
        { WeaponKind.Bow, "X1" }, { WeaponKind.Bow, "X2" }, { WeaponKind.Bow, "X3" }, { WeaponKind.Bow, "XXZ" },
        { WeaponKind.Bow, "DashX" }, { WeaponKind.Bow, "JumpX" },
        { WeaponKind.Bow, "DashJumpX1" }, { WeaponKind.Bow, "DashJumpX2" }, { WeaponKind.Bow, "DashJumpX3" },
        { WeaponKind.Staff, "X1" }, { WeaponKind.Staff, "X2" }, { WeaponKind.Staff, "X3" },
        { WeaponKind.Staff, "DashX" }, { WeaponKind.Staff, "JumpX" },
        { WeaponKind.Staff, "DashJumpX1" }, { WeaponKind.Staff, "DashJumpX2" }, { WeaponKind.Staff, "DashJumpX3" },
    };

    /// <summary>目的の強攻撃を出す直前まで進め、最後に押すボタンを返す。</summary>
    private static (Battle Battle, InputButtons Button) BeforeHeavyShot(WeaponKind weapon, string name)
    {
        var b = new Battle(weapon);
        switch (name)
        {
            case "DashX":
                b.DashRight();
                break;
            case "JumpX":
                b.Hold(Jump).Hold(None, 8);
                break;
            case "DashJumpX1" or "DashJumpX2" or "DashJumpX3":
                b.DashJump();
                break;
        }

        var previous = name switch { "X2" or "DashJumpX2" => 1, "X3" or "XXZ" or "DashJumpX3" => 2, _ => 0 };
        for (var i = 0; i < previous; i++)
        {
            b.Hold(AttackX).Hold(None);
            b.Until(x => x.Player.MoveTick >= Moves[x.Player.ActiveMove].ComboCancelStartTick);
        }

        return (b, name == "XXZ" ? AttackZ : AttackX);
    }

    [Theory]
    [MemberData(nameof(HeavyShots))]
    public void HeavyShot_ConsumesMp_AndWithoutItOnlyTheMotionPlays(WeaponKind weapon, string name)
    {
        var id = Of(weapon, name);
        var cost = name is "X3" or "XXZ" or "DashJumpX3" ? 10f : 7.5f;

        // ちょうど足りていれば、発動した瞬間に一度だけ消費する。
        var (enough, button) = BeforeHeavyShot(weapon, name);
        enough.Player.Mp = cost;
        enough.Hold(button);
        var regen = enough.Spec.MpRegenPerSecond * FighterSim.Dt;
        Assert.Equal(id, enough.Player.ActiveMove);
        Assert.Equal(regen, enough.Player.Mp, 3);
        enough.Hold(None);
        Assert.Equal(regen * 2f, enough.Player.Mp, 3);

        // 足りなければMPは減らず、弾が出ないだけでモーションは取る（派生も同じ）。
        var (lacking, _) = BeforeHeavyShot(weapon, name);
        lacking.Player.Mp = cost - 1f;
        lacking.Hold(button);
        Assert.Equal(id, lacking.Player.ActiveMove);
        Assert.True(lacking.Player.MoveProjectileSuppressed);
        Assert.Equal(cost - 1f + regen, lacking.Player.Mp, 3);
        var instance = lacking.Player.AttackInstanceId;
        for (var i = 0; i < 60; i++)
        {
            lacking.Hold(None);
            Assert.DoesNotContain(lacking.Live, p => p.AttackInstanceId == instance && p.OwnerIndex == 0);
        }
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void MeleeAttacks_StillWorkWithoutMp(WeaponKind weapon)
    {
        var b = new Battle(weapon);
        b.Player.Mp = 0f;
        b.Hold(AttackZ).Chain(AttackZ).Chain(AttackX);
        Assert.Equal([Of(weapon, "Z1"), Of(weapon, "Z2"), Of(weapon, "ZZX")], b.Started);
    }

    // ---- スキル ----

    [Theory]
    [MemberData(nameof(RangedSkills))]
    public void Skills_HaveSpecifiedCost_FreezeAndProtection(WeaponKind weapon, int slot)
    {
        var (cost, cooldown, freeze) = slot switch
        {
            0 when weapon == WeaponKind.Staff => (35f, 42, 0),
            0 => (35f, 240, 0),
            1 when weapon == WeaponKind.Staff => (75f, 480, 18),
            1 => (100f, 420, 18),
            2 => (120f, 480, 20),
            _ => (200f, 720, 26),
        };
        var b = new Battle(weapon, 2.2f).Hold(SkillButton(slot));
        var skill = b.Spec.Skills[slot]!;
        var move = Moves[skill.MoveId];
        Assert.Equal(move.Id, b.Player.ActiveMove);
        Assert.Equal(b.Spec.MaxMp - cost + (b.Spec.MpRegenPerSecond / 60f), b.Player.Mp, 3);
        Assert.Equal((cooldown, freeze), (b.Player.GetSkillCooldown(slot), b.World.SkillFreezeTicks));
        Assert.Equal(slot == 2 || move.TeleportDistance > 0f, skill.AllowAir);
        if (move.IsSupport)
        {
            b.Until(x => x.Player.ActiveMove == MoveId.None);
            Assert.Equal((0, 5000), (b.Player.ComboCount, b.Enemy.Hp));
            return;
        }

        for (; b.Player.ActiveMove == move.Id; b.Hold(None))
        {
            Assert.True(slot == 0 ? b.Player.IsSuperArmor : b.Player.IsInvincible);
        }

        b.Until(x => !x.Live.Any());
        Assert.True(b.Player.ComboCount > 0);
        Assert.True(b.Enemy.Hp < 5000);
    }

    [Theory]
    [MemberData(nameof(RangedSkills))]
    public void Skills_AreAirUsable_OnlyInSlot3AndTeleport(WeaponKind weapon, int slot)
    {
        var b = new Battle(weapon).Hold(Jump).Hold(None, 6).Hold(SkillButton(slot));
        Assert.False(b.Player.Grounded);
        var usable = slot == 2 || (weapon, slot) == (WeaponKind.Staff, 0);
        Assert.Equal(usable, (b.Events[0] & FighterEvents.SkillActivated) != 0);
        if (slot == 2)
        {
            b.Until(x => x.Live.Any());
            b.Until(x => x.Player is { Grounded: true, ActiveMove: MoveId.None } && !x.Live.Any());
        }
    }

    [Fact]
    public void ArrowRain_CoversAreaAhead_AndHitsRepeatedly()
    {
        var b = new Battle(WeaponKind.Bow, 1.5f, 4.5f).Hold(Skill3);
        var seen = new HashSet<int>();
        b.Until(x =>
        {
            seen.UnionWith(x.Live.Select(p => p.ShotIndex));
            return x.Player.ActiveMove == MoveId.None && !x.Live.Any();
        });
        var def = Moves[MoveId.BowSkillArrowRain];
        Assert.Equal(def.Projectile!.Count, seen.Count);
        Assert.All(b.Fighters.Skip(1), e => Assert.True(e.Hp <= 5000 - (2 * def.Hitbox.Damage), $"{e.Hp}"));
    }

    [Theory]
    [InlineData(0.7f)]
    [InlineData(1.6f)]
    [InlineData(3f)]
    public void AssaultKick_OnHit_ChainsIntoFinish_AndLaunches(float distance)
    {
        var b = new Battle(WeaponKind.Bow, distance).Hold(Skill2);
        b.Until(x => x.Player.ActiveMove == MoveId.BowSkillAssaultKickFinish);
        Assert.Equal(1, b.Player.ComboCount);
        for (; b.Player.ActiveMove != MoveId.None; b.Hold(None))
        {
            Assert.True(b.Player.IsInvincible);
        }

        Assert.Equal([MoveId.BowSkillAssaultKick, MoveId.BowSkillAssaultKickFinish], b.Started);
        Assert.Equal((2, 5000 - 25 - 52), (b.Player.ComboCount, b.Enemy.Hp));
        b.Until(x => x.Enemy.Y > 3f);
    }

    [Fact]
    public void AssaultKick_OnWhiff_EndsAfterTheCharge()
    {
        var b = new Battle(WeaponKind.Bow, 15f).Hold(Skill2);
        var from = b.Player.S;
        b.Until(x => !x.Player.Grounded);
        Assert.False(b.World.IsSkillFreezing);
        b.Until(x => x.Player.ActiveMove == MoveId.None);
        Assert.Equal([MoveId.BowSkillAssaultKick], b.Started);
        Assert.True(b.Player.S > from + 2f);
        Assert.True(b.Player.Grounded);
    }

    // ---- 弓: 二段ジャンプ・レールスティンガー ----

    [Fact]
    public void Bow_CanAirJumpOnce_PerAirtime_OnPressOnly()
    {
        var b = new Battle(WeaponKind.Bow).Hold(Jump, 15);
        Assert.Equal(0, b.Player.AirJumpsUsed);
        b.Hold(None).Hold(Left | Jump);
        Assert.True((b.Events[0] & FighterEvents.Jumped) != 0);
        Assert.Equal((1, -1), (b.Player.AirJumpsUsed, b.Player.Facing));
        Assert.Equal(16f * 0.92f, b.Player.VelY, 0.6f);
        Assert.True(b.Player.VelS < 0f);

        b.Hold(None).Hold(Jump);
        Assert.True((b.Events[0] & FighterEvents.Jumped) == 0);
        b.Until(x => x.Player.Grounded);
        Assert.Equal(0, b.Player.AirJumpsUsed);
        b.Hold(None, 10).Hold(Jump).Hold(None, 5).Hold(Jump);
        Assert.Equal(1, b.Player.AirJumpsUsed);
    }

    [Theory]
    [InlineData(WeaponKind.Greatsword)]
    [InlineData(WeaponKind.Staff)]
    public void OtherWeapons_CannotAirJump(WeaponKind weapon)
    {
        var b = new Battle(weapon).Hold(Jump).Hold(None, 5).Hold(Jump);
        Assert.True((b.Events[0] & FighterEvents.Jumped) == 0);
    }

    [Theory]
    [InlineData(Up, 45f)]
    [InlineData(Down, -45f)]
    [InlineData(None, 0f)]
    public void RailStinger_HoldsAndAims_ThenFiresOnRelease(InputButtons aim, float angle)
    {
        var b = new Battle(WeaponKind.Bow).Hold(Skill1).Hold(Skill1 | aim, 40);
        Assert.Equal((13, angle), (b.Player.MoveTick, b.Player.AimAngleDeg));
        Assert.True(b.Player.IsSuperArmor);
        Assert.Empty(b.Live);

        b.Hold(None);
        var shot = b.Live.Single();
        Assert.Equal(42f * MathF.Cos(angle * MathF.PI / 180f), shot.VelS, 0.05f);
        Assert.Equal(42f * MathF.Sin(angle * MathF.PI / 180f), shot.VelY, 0.05f);
        b.Until(x => x.Player.ActiveMove == MoveId.None);
        Assert.Equal((0f, 0, true), (b.Player.AimAngleDeg, b.Player.ChargeTicks, b.Player.Grounded));
    }

    [Fact]
    public void RailStinger_AimMovesGradually_AndFiresAtMaxCharge()
    {
        var b = new Battle(WeaponKind.Bow).Hold(Skill1).Hold(Skill1 | Up, 4);
        Assert.Equal(6f, b.Player.AimAngleDeg);
        b.Hold(Skill1 | Down, 2);
        Assert.Equal(3f, b.Player.AimAngleDeg);
        b.Hold(Skill1, 83);
        Assert.Empty(b.Live);
        b.Hold(Skill1);
        Assert.Single(b.Live);

        // 押してすぐ離せば、溜めずに出る。
        var tap = new Battle(WeaponKind.Bow).Hold(Skill1).Hold(None, 13);
        Assert.Single(tap.Live);
    }

    [Fact]
    public void RailStinger_KeepsDashInertia_ThenSlowsToAFullStopAtMaxCharge()
    {
        var b = new Battle(WeaponKind.Bow).DashRight().Hold(Right, 5);
        var speed = b.Player.VelS;
        Assert.Equal(b.Spec.DashSpeed, speed);
        var from = b.Player.S;
        b.Hold(Skill1);
        Assert.Equal((MoveId.BowSkillRailStinger, speed), (b.Player.ActiveMove, b.Player.VelS));

        // 溜めた割合だけ、毎ティック同じ幅で遅くなる。
        var max = Moves[MoveId.BowSkillRailStinger].MaxChargeTicks;
        for (var charge = 1; charge < max; charge++)
        {
            b.Hold(Skill1);
            Assert.Equal(charge, b.Player.ChargeTicks);
            Assert.Equal(speed * (max - charge) / max, b.Player.VelS, 0.001f);
            Assert.Empty(b.Live);
        }

        b.Hold(Skill1);
        Assert.Equal((max, 0f), (b.Player.ChargeTicks, b.Player.VelS));
        Assert.Single(b.Live);
        Assert.InRange(b.Player.S - from, 5f, 7f);
        var stopped = b.Player.S;
        b.Until(x => x.Player.ActiveMove == MoveId.None, Skill1);
        Assert.Equal(stopped, b.Player.S);
    }

    [Fact]
    public void RailStinger_ReleasedEarly_FiresWithTheRemainingInertia_ThenBrakes()
    {
        var b = new Battle(WeaponKind.Bow).DashRight().Hold(Right, 5).Hold(Skill1).Hold(Skill1, 45);
        var remaining = b.Player.VelS;
        Assert.Equal(b.Spec.DashSpeed * 0.5f, remaining, 0.001f);
        b.Hold(None);
        Assert.Single(b.Live);
        Assert.Equal(remaining, b.Player.VelS);
        b.Hold(None);
        Assert.Equal(remaining - (b.Spec.AttackFriction / 60f), b.Player.VelS, 0.001f);
        b.Until(x => x.Player.VelS == 0f, limit: 5);
        Assert.Equal(MoveId.BowSkillRailStinger, b.Player.ActiveMove);

        // すぐ離せば、ほとんど遅くならずに撃つ。
        var tap = new Battle(WeaponKind.Bow).DashRight().Hold(Right, 5).Hold(Skill1).Hold(None, 13);
        Assert.Single(tap.Live);
        Assert.Equal(tap.Spec.DashSpeed, tap.Player.VelS);
    }

    [Fact]
    public void RailStinger_CarriesWalkAndDashAttackSpeed_AndStaysPutFromStanding()
    {
        var walk = new Battle(WeaponKind.Bow).Hold(Left, 5);
        Assert.Equal(-walk.Spec.WalkSpeed, walk.Player.VelS);
        Assert.Equal(-walk.Spec.WalkSpeed, walk.Hold(Skill1).Player.VelS);

        var attack = new Battle(WeaponKind.Bow).DashRight().Hold(Right, 3).Hold(Right | AttackZ).Until(x => x.Player.MoveTick >= 8);
        var speed = attack.Player.VelS;
        Assert.Equal(MoveId.BowDashZ, attack.Player.ActiveMove);
        Assert.True(speed > 0f);
        Assert.Equal(speed, attack.Hold(Skill1).Player.VelS);

        var stand = new Battle(WeaponKind.Bow).Hold(Skill1, 60);
        Assert.Equal((20f, 0f), (stand.Player.S, stand.Player.VelS));
    }

    [Theory]
    [InlineData(WeaponKind.Greatsword)]
    [InlineData(WeaponKind.Bow)]
    [InlineData(WeaponKind.Staff)]
    public void RailStinger_KeepsInertia_AfterEvolving(WeaponKind secondary)
    {
        var spec = FighterSpec.ForWeapon(WeaponKind.Bow).ApplyBuild(new BuildModifiers { SecondaryWeapon = secondary });
        Assert.NotEqual(SkillEvolution.None, spec.Moves[MoveId.BowSkillRailStinger].Evolution);
        Assert.True(spec.Moves[MoveId.BowSkillRailStinger].PreserveChargeInertia);
        Assert.Equal([MoveId.BowSkillRailStinger], Enum.GetValues<MoveId>().Where(id => id != MoveId.None && Moves[id].PreserveChargeInertia));
    }

    [Fact]
    public void RailStinger_StopsAtTheEdgeOfAPlatform()
    {
        var map = new LineMap(0f, 60f, 0f, [new PlatformDef(10f, 22f, 2.3f)]);
        var b = new Battle(map, WeaponKind.Bow, 17f, []);
        b.Player.Y = 2.3f;
        b.DashRight().Hold(Right, 5).Hold(Skill1).Hold(Skill1, 95);
        Assert.Equal((2.3f, true, MoveId.BowSkillRailStinger), (b.Player.Y, b.Player.Grounded, b.Player.ActiveMove));
        Assert.InRange(b.Player.S, 21.5f, 22f);
    }

    // ---- 杖: テレポート・マナピラー・集中モード ----

    [Theory]
    [InlineData(None, 5f, 0f)]
    [InlineData(Left, -5f, 0f)]
    [InlineData(Right, 5f, 0f)]
    [InlineData(Up, 0f, 5f)]
    [InlineData(Right | Up, 3.536f, 3.536f)]
    [InlineData(Left | Down, -3.536f, 0f)]
    public void Teleport_MovesFiveMeters_InInputDirection(InputButtons direction, float ds, float dy)
    {
        var b = new Battle(WeaponKind.Staff, 12f).Hold(direction | Skill1);
        Assert.True((b.Events[0] & FighterEvents.Teleported) != 0);
        Assert.Equal(20f + ds, b.Player.S, 0.01f);
        Assert.Equal(dy, b.Player.Y, 0.02f);
        Assert.Equal(dy == 0f, b.Player.Grounded);
        Assert.True(b.Player.IsInvincible);
        b.Hold(None, 8);
        Assert.False(b.Player.IsInvincible);
        Assert.Equal(MoveId.StaffSkillTeleport, b.Player.ActiveMove);
        b.Hold(None, 4);
        Assert.Equal(MoveId.None, b.Player.ActiveMove);
        b.Until(x => x.Player.Grounded);
    }

    [Fact]
    public void Teleport_ClampsToStage_AndLandsFromAir()
    {
        var map = new LineMap(0f, 60f, 0f, [new PlatformDef(45f, 60f, 2.3f)]);
        var b = new Battle(map, WeaponKind.Staff, 57f, []).Hold(Right | Skill1);
        Assert.Equal((60f, 0f, true), (b.Player.S, b.Player.Y, b.Player.Grounded));

        var down = new Battle(map, WeaponKind.Staff, 55f, []).Hold(Jump).Hold(None, 10).Hold(Down | Skill1);
        Assert.Equal((0f, true, MoveId.StaffSkillTeleport), (down.Player.Y, down.Player.Grounded, down.Player.ActiveMove));

        // 足場の上で横へ移れば足場に残り、足場の外なら落ちる。
        var stay = new Battle(map, WeaponKind.Staff, 58f, []);
        stay.Player.Y = 2.3f;
        stay.Hold(Left | Skill1);
        Assert.Equal((2.3f, true), (stay.Player.Y, stay.Player.Grounded));
        var fall = new Battle(map, WeaponKind.Staff, 48f, []);
        fall.Player.Y = 2.3f;
        fall.Hold(Left | Skill1);
        Assert.False(fall.Player.Grounded);
        fall.Until(x => x.Player is { Grounded: true, Y: 0f });
    }

    [Fact]
    public void ManaPillar_DoublesMpGain_ForNearbyAllies()
    {
        var b = new Battle(WeaponKind.Staff, 3f, 4.9f, 5.1f);
        b.Fighters[2].Team = b.Fighters[3].Team = FighterState.PlayerTeam;
        b.Hold(Skill2);
        Assert.Equal([2700, 0, 2700, 0], b.Fighters.Select(f => f.MpGainBuffTimer));

        // 当てたときも、受けたときも2倍になる。
        foreach (var (timer, scale) in ((int, float)[])[(0, 1f), (100, 2f)])
        {
            var hit = WithShot(Shot(21f), 3f);
            hit.Player.Mp = 0f;
            hit.Player.MpGainBuffTimer = hit.Enemy.MpGainBuffTimer = timer;
            var regen = hit.Spec.MpRegenPerSecond * FighterSim.Dt;
            hit.Until(x => (x.Events[1] & FighterEvents.HitReceived) != 0);
            Assert.Equal((Moves[MoveId.BowX1].Hitbox.MpGain * scale) + (regen * hit.Player.Tick), hit.Player.Mp, 0.001f);
            Assert.Equal((hit.Spec.MpGainOnHitReceived * scale) + (regen * hit.Player.Tick), hit.Enemy.Mp - FighterSpec.EnemyDefault.StartingMp, 0.001f);
        }
    }

    [Fact]
    public void ManaPillar_BuffExpiresAfter45Seconds()
    {
        var b = new Battle(WeaponKind.Staff).Hold(Skill2).Hold(None, 2699);
        Assert.Equal((1, 2f), (b.Player.MpGainBuffTimer, b.Player.MpGainScale));
        b.Hold(None);
        Assert.Equal((0, 1f), (b.Player.MpGainBuffTimer, b.Player.MpGainScale));
    }

    [Fact]
    public void Staff_MeditatesAfterStandingStill_AndRegensThreeTimesFaster()
    {
        var b = new Battle(WeaponKind.Staff);
        b.Player.Mp = 0f;
        b.Hold(None, 89);
        Assert.False(b.Player.IsMeditating);
        Assert.Equal(1.5f * 89f / 60f, b.Player.Mp, 0.001f);
        b.Hold(None);
        Assert.True(b.Player.IsMeditating);
        var mp = b.Player.Mp;
        b.Hold(None, 60);
        Assert.Equal(4.5f, b.Player.Mp - mp, 0.001f);

        foreach (var button in (InputButtons[])[Right, Jump, AttackZ, Skill1])
        {
            var c = new Battle(WeaponKind.Staff).Hold(None, 100);
            Assert.True(c.Player.IsMeditating);
            Assert.False(c.Hold(button).Player.IsMeditating);
        }

        // 他の武器では入らない。
        Assert.False(new Battle(WeaponKind.Bow).Hold(None, 200).Player.IsMeditating);
        Assert.False(new Battle(WeaponKind.Greatsword).Hold(None, 200).Player.IsMeditating);
    }

    [Fact]
    public void Meditation_EndsWhenHit()
    {
        var b = new Battle(WeaponKind.Staff, 1f).Hold(None, 100);
        Assert.True(b.Player.IsMeditating);
        b.Projectiles[0] = Shot(21f, -24f) with { Team = FighterState.EnemyTeam, OwnerIndex = 1 };
        b.Until(x => (x.Events[0] & FighterEvents.HitReceived) != 0, limit: 5);
        Assert.False(b.Player.IsMeditating);
    }

    // ---- デバッグ用の設定 ----

    [Fact]
    public void ZeroCooldowns_AllowsRepeatedSkills_AndSurvivesSkillFreeze()
    {
        var b = new Battle(WeaponKind.Staff);
        b.World.ZeroCooldowns = true;
        b.Player.SkillCd1 = 500;
        b.Hold(Skill2);
        Assert.Equal(MoveId.StaffSkillManaPillar, b.Player.ActiveMove);
        Assert.Equal(0, b.Player.SkillCd1);
        b.Until(x => x.Player.ActiveMove == MoveId.None);
        Assert.True(b.World is { ZeroCooldowns: true, InfiniteHpMp: false, IsSkillFreezing: false });
        b.Hold(Skill2);
        Assert.Equal(MoveId.StaffSkillManaPillar, b.Player.ActiveMove);
        FighterSim.CancelAttack(ref b.Player, 0, b.Spec, ref b.World);
        Assert.True(b.World is { ZeroCooldowns: true, IsSkillFreezing: false });
    }

    [Fact]
    public void InfiniteHpMp_KeepsPlayerFull_ButNotEnemies()
    {
        var b = new Battle(WeaponKind.Bow, 0.9f);
        b.World.InfiniteHpMp = true;
        b.Player.Mp = 0f;
        b.Hold(Skill4);
        Assert.Equal((MoveId.BowSkillPhoenixStrike, b.Spec.MaxMp), (b.Player.ActiveMove, b.Player.Mp));
        b.Until(x => x.Player is { ActiveMove: MoveId.None, InvincibleTimer: 0 });
        Assert.True(b.Enemy.Hp < 5000);

        // 致死量を受けても倒れない。
        b.Player.Hp = 1;
        b.Projectiles[0] = Shot(b.Player.S + 1f, -24f) with { Team = FighterState.EnemyTeam, OwnerIndex = 1 };
        b.Until(x => (x.Events[0] & FighterEvents.HitReceived) != 0, limit: 5);
        Assert.True((b.Events[0] & FighterEvents.Defeated) == 0);
        Assert.Equal((b.Spec.MaxHp, b.Spec.MaxMp), (b.Player.Hp, b.Player.Mp));
    }

    [Theory]
    [MemberData(nameof(RangedWeapons))]
    public void UltimateSkill_PiercesWholeLine_AndKnocksDownOrMultiHits(WeaponKind weapon)
    {
        var b = new Battle(weapon, 1.5f, 4f, 7f).Hold(Skill4);
        b.Until(x => x.Player.ActiveMove == MoveId.None && !x.Live.Any());
        var damage = Moves[b.Started.Single()].Hitbox.Damage;
        if (weapon == WeaponKind.Staff)
        {
            // ギガフレアは多段ヒットで、吹き飛ばさずに削る。
            Assert.True(b.Player.ComboCount > 3, $"combo {b.Player.ComboCount}");
            Assert.All(b.Fighters.Skip(1), e => Assert.True(e.Hp < 5000 - damage));
            return;
        }

        Assert.Equal(3, b.Player.ComboCount);
        Assert.All(b.Fighters.Skip(1), e => Assert.Equal(5000 - damage, e.Hp));
        Assert.All(b.Fighters.Skip(1), e => Assert.True(e.WillKnockdown || e.Locomotion is Loco.Down or Loco.Wakeup));
    }

    [Fact]
    public void MeteorDrop_BlastHitsEveryoneAround()
    {
        var b = new Battle(WeaponKind.Staff, 3.5f, 5.2f).Hold(Skill3);
        b.Until(x => x.Player.ActiveMove == MoveId.None && !x.Live.Any());
        Assert.Equal(2, b.Player.ComboCount);
    }

    // ---- 飛び道具の基本 ----

    /// <summary>プレイヤーが <paramref name="shot"/> を撃った後の状態を直接作る。</summary>
    private static Battle WithShot(ProjectileState shot, params float[] enemies)
    {
        var b = new Battle(WeaponKind.Bow, enemies);
        b.Player.AttackInstanceId = 7;
        b.Projectiles[0] = shot;
        return b;
    }

    private static ProjectileState Shot(float s, float velS = 24f, bool piercing = false) => new()
    {
        Active = true, Team = FighterState.PlayerTeam, OwnerIndex = 0, AttackInstanceId = 7,
        Kind = ProjectileKind.Arrow, SourceMove = MoveId.BowX1, S = s, Y = 0.8f, VelS = velS, Facing = Math.Sign(velS),
        LifeTicks = 60, HalfWidth = 0.35f, HalfHeight = 0.18f, Piercing = piercing,
    };

    [Fact]
    public void Projectile_State_IsPureValue() =>
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ProjectileState>());

    [Fact]
    public void Projectile_MovesWithGravity_AndExpiresAfterLifeTicks()
    {
        var b = WithShot(Shot(22f, 6f) with { Y = 5f, Gravity = 6f, LifeTicks = 10 });
        b.Hold(None);
        Assert.Equal(22.1f, b.Projectiles[0].S, 4);
        Assert.Equal(-0.1f, b.Projectiles[0].VelY, 4);
        b.Hold(None, 8);
        Assert.True(b.Projectiles[0].Active);
        b.Hold(None);
        Assert.False(b.Projectiles[0].Active);
    }

    [Fact]
    public void Projectile_DisappearsAtStageEdgeAndFloor()
    {
        var right = WithShot(Shot(59.5f));
        right.Hold(None, 3);
        Assert.Equal((false, 60f), (right.Projectiles[0].Active, right.Projectiles[0].S));

        var left = WithShot(Shot(0.5f, -24f));
        left.Hold(None, 3);
        Assert.Equal((false, 0f), (left.Projectiles[0].Active, left.Projectiles[0].S));

        var floor = WithShot(Shot(30f, 0f) with { Y = 1f, VelY = -30f });
        floor.Hold(None, 3);
        Assert.Equal((false, 0f), (floor.Projectiles[0].Active, floor.Projectiles[0].Y));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Projectile_PassesOneWayPlatforms_ButStopsOnSolidOnes(bool oneWay)
    {
        var map = new LineMap(0f, 60f, 0f, [new PlatformDef(25f, 35f, 2.3f, oneWay)]);
        var b = new Battle(map, WeaponKind.Bow, 5f, []);
        b.Projectiles[0] = Shot(30f, 0f) with { Y = 3f, VelY = -20f };
        b.Hold(None, 4);
        Assert.Equal(oneWay, b.Projectiles[0].Active);
    }

    [Fact]
    public void NonPiercing_StopsAtFirstEnemy_PiercingHitsAll_OnceEach()
    {
        var normal = WithShot(Shot(21f), 3f, 5f);
        normal.Hold(None, 30);
        Assert.False(normal.Projectiles[0].Active);
        Assert.Equal((4986, 5000), (normal.Fighters[1].Hp, normal.Fighters[2].Hp));

        // 遅い弾が長く重なり続けても、1体につき1回しか当たらない。
        var piercing = WithShot(Shot(21f, 8f, piercing: true), 3f, 5f);
        piercing.Hold(None, 45);
        Assert.True(piercing.Projectiles[0].Active);
        Assert.Equal((4986, 4986), (piercing.Fighters[1].Hp, piercing.Fighters[2].Hp));
        Assert.Equal(2, piercing.Player.ComboCount);
    }

    [Fact]
    public void PiercingShot_DoesNotRehit_AfterAnotherAttackOverwritesHistory()
    {
        // 弾がめり込んでいる間に近接を当てても、弾も近接も重ねて当たらない。
        var b = new Battle(WeaponKind.Bow, 0.8f);
        b.Projectiles[0] = Shot(20.8f, 0.5f, piercing: true) with { AttackInstanceId = 0, HalfWidth = 2f, HalfHeight = 2f };
        b.Hold(AttackZ);
        Assert.Equal(4986, b.Enemy.Hp);
        b.Hold(None, 30);
        Assert.Equal(4986 - Moves[MoveId.BowZ1].Hitbox.Damage, b.Enemy.Hp);
        Assert.Equal(2, b.Player.ComboCount);
        Assert.True(b.Projectiles[0].Active);
    }

    [Fact]
    public void Projectile_IgnoresOwnerTeam_AndInvincibleTargets()
    {
        var ally = WithShot(Shot(21f), 3f, 5f);
        ally.Fighters[1].Team = FighterState.PlayerTeam;
        ally.Hold(None, 30);
        Assert.Equal((5000, 4986), (ally.Fighters[1].Hp, ally.Fighters[2].Hp));

        var invincible = WithShot(Shot(21f), 3f, 5f);
        invincible.Fighters[1].InvincibleTimer = 100;
        invincible.Hold(None, 30);
        Assert.Equal((5000, 4986), (invincible.Fighters[1].Hp, invincible.Fighters[2].Hp));
    }

    [Fact]
    public void SuperArmor_AbsorbsProjectile()
    {
        var b = WithShot(Shot(21f), 3f);
        b.Enemy.SuperArmorTimer = 100;
        b.Until(x => (x.Events[1] & FighterEvents.SuperArmorAbsorbed) != 0);
        Assert.Equal((4986, Loco.Idle), (b.Enemy.Hp, b.Enemy.Locomotion));
        Assert.True((b.Events[1] & FighterEvents.HitReceived) == 0);
        Assert.Equal(1, b.Player.ComboCount);
        Assert.False(b.Projectiles[0].Active);
    }

    [Fact]
    public void OldProjectile_DoesNotUnlockCancel_OfTheCurrentMove()
    {
        var b = new Battle(WeaponKind.Bow, 5f);
        b.Projectiles[0] = Shot(24f) with { AttackInstanceId = 0 };
        b.Hold(AttackX);
        b.Until(x => (x.Events[1] & FighterEvents.HitReceived) != 0, limit: 5);
        Assert.Equal((MoveId.BowX1, false, 1), (b.Player.ActiveMove, b.Player.MoveHitConnected, b.Player.ComboCount));
    }

    [Theory]
    [MemberData(nameof(ProjectileMoves))]
    public void EveryProjectileMove_SpawnsExactCount_EvenThroughHitstop(MoveId id)
    {
        var move = Moves[id];
        var b = new Battle(id.ToString().StartsWith("Bow", StringComparison.Ordinal) ? WeaponKind.Bow : WeaponKind.Staff);
        b.Player = b.Player with
        {
            Y = 3f, VelY = 9f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = id, MoveTick = 1, AttackInstanceId = 1,
        };
        var shots = new HashSet<int>();
        var spawns = 0;
        for (var i = 0; i < move.TotalTicks * 3 && b.Player.ActiveMove == id; i++)
        {
            if (i % 4 == 0)
            {
                b.Player.HitstopTimer = 2;
            }

            var before = b.Projectiles.ToArray();
            b.Hold(None);
            for (var p = 0; p < before.Length; p++)
            {
                if (b.Projectiles[p].AttackInstanceId == 1 && !(before[p].AttackInstanceId == 1 && before[p].IsSameShot(b.Projectiles[p])))
                {
                    spawns++;
                    shots.Add(b.Projectiles[p].ShotIndex);
                }
            }
        }

        Assert.Equal((move.Projectile!.Count, move.Projectile.Count), (spawns, shots.Count));
    }

    [Fact]
    public void Projectiles_FreezeDuringSkillFreeze()
    {
        var b = new Battle(WeaponKind.Bow, 15f).Hold(AttackX);
        b.Until(x => x.Live.Any()).Hold(Skill2);
        var frozen = b.Projectiles[0];
        b.Hold(None, 10);
        Assert.True(b.World.IsSkillFreezing);
        Assert.Equal(frozen, b.Projectiles[0]);
        b.Until(x => !x.World.IsSkillFreezing).Hold(None);
        Assert.True(b.Projectiles[0].S > frozen.S);
    }

    [Fact]
    public void FullOrMissingSlots_DropShotsSafely()
    {
        var b = new Battle(WeaponKind.Bow);
        Array.Fill(b.Projectiles, Shot(30f, 0f) with { LifeTicks = 1000 });
        b.Hold(AttackX).Hold(None, 20);
        Assert.DoesNotContain(b.Projectiles, p => p.VelS != 0f);

        FighterState[] fighters = [FighterState.CreateGrounded(FlatMap, 10f, b.Spec)];
        var world = new WorldState();
        for (var i = 0; i < 20; i++)
        {
            CombatWorld.Step(fighters, [new InputFrame(i == 0 ? AttackX : None)], [b.Spec], FlatMap, new FighterEvents[1], ref world);
        }

        Assert.Equal(MoveId.BowX1, fighters[0].ActiveMove);
    }

    // ---- 持ち替え ----

    [Fact]
    public void CancelAttack_ClearsMoveFreezeAndInvincibility_ButKeepsCooldown()
    {
        var b = new Battle(WeaponKind.Staff).Hold(Skill4).Hold(AttackZ, 3);
        FighterSim.CancelAttack(ref b.Player, 0, b.Spec, ref b.World);
        Assert.Equal((MoveId.None, Loco.Idle, 0, 0), (b.Player.ActiveMove, b.Player.Locomotion, b.Player.InvincibleTimer, b.Player.AttackBufferTimer));
        Assert.False(b.World.IsSkillFreezing);
        Assert.True(b.Player.SkillCd3 > 0);

        var air = new Battle(WeaponKind.Bow).Hold(Jump).Hold(None, 5).Hold(AttackX);
        FighterSim.CancelAttack(ref air.Player, 0, air.Spec, ref air.World);
        Assert.Equal((MoveId.None, Loco.Fall), (air.Player.ActiveMove, air.Player.Locomotion));
        air.Until(x => x.Player.Grounded);
    }

    // ---- 決定論・ロールバック・ゼロGC ----

    private sealed class Melee
    {
        public static readonly FighterSpec[] Specs =
        [
            FighterSpec.ForWeapon(WeaponKind.Bow), FighterSpec.ForWeapon(WeaponKind.Staff), FighterSpec.Default, FighterSpec.EnemyDefault,
        ];

        public readonly FighterState[] Fighters =
        [
            FighterState.CreateGrounded(FlatMap, 26f, Specs[0]),
            FighterState.CreateGrounded(FlatMap, 34f, Specs[1], -1, FighterState.EnemyTeam),
            FighterState.CreateGrounded(FlatMap, 28f, Specs[2]),
            FighterState.CreateGrounded(FlatMap, 32f, Specs[3], -1, FighterState.EnemyTeam),
        ];

        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public readonly FighterEvents[] Events = new FighterEvents[4];
        public WorldState World = new();

        public void Step(ReadOnlySpan<InputFrame> inputs)
        {
            // どのスキルも満遍なく出るよう、定期的に全快させる。状態だけで決まるので、巻き戻しても結果は変わらない。
            for (var i = 0; i < Fighters.Length; i++)
            {
                if (Fighters[i].Tick % 60 == 59 && !Fighters[i].IsDefeated)
                {
                    Fighters[i].RefillResources(Specs[i]);
                    Fighters[i].ResetSkillCooldowns();
                }
            }

            CombatWorld.Step(Fighters, inputs, Specs, FlatMap, Events, ref World, Projectiles);
        }

        public (FighterState[], ProjectileState[], WorldState) Save() => ([.. Fighters], [.. Projectiles], World);

        public void Load((FighterState[] Fighters, ProjectileState[] Projectiles, WorldState World) saved)
        {
            saved.Fighters.CopyTo(Fighters, 0);
            saved.Projectiles.CopyTo(Projectiles, 0);
            World = saved.World;
        }

        public void AssertSame((FighterState[] Fighters, ProjectileState[] Projectiles, WorldState World) expected)
        {
            Assert.Equal(expected.Fighters, Fighters);
            Assert.Equal(expected.Projectiles, Projectiles);
            Assert.Equal(expected.World, World);
        }
    }

    private static InputFrame[][] RandomInputs(int count)
    {
        var random = new Random(777);
        var held = new InputButtons[4];
        var inputs = new InputFrame[count][];
        InputButtons[] choices = [Left, Right, Jump, Up, Down, AttackZ, AttackZ, AttackX, AttackX, Skill1, Skill2, Skill3, Skill4];
        for (var i = 0; i < count; i++)
        {
            for (var f = 0; f < held.Length; f++)
            {
                if (random.Next(3) == 0)
                {
                    held[f] ^= choices[random.Next(choices.Length)];
                }
            }

            inputs[i] = [.. held.Select(buttons => new InputFrame(buttons))];

            // でたらめな入力では連携の3段目まで届きにくいので、連打するだけの区間を混ぜる。
            if (i % 900 < 150)
            {
                var mash = new InputFrame(i % 8 < 4 ? i % 1800 < 900 ? AttackX : AttackZ : None);
                Array.Fill(inputs[i], mash);
            }
        }

        return inputs;
    }

    [Fact]
    public void World_WithProjectiles_IsDeterministic_AndCoversWeapons()
    {
        var inputs = RandomInputs(30000);
        var a = new Melee();
        var b = new Melee();
        var kinds = new HashSet<ProjectileKind>();
        var moves = new HashSet<MoveId>();
        foreach (var input in inputs)
        {
            a.Step(input);
            kinds.UnionWith(a.Projectiles.Where(p => p.Active).Select(p => p.Kind));
            moves.Add(a.Fighters[0].ActiveMove);
            moves.Add(a.Fighters[1].ActiveMove);
        }

        foreach (var input in inputs)
        {
            b.Step(input);
        }

        b.AssertSame(a.Save());
        // MagicMissile は今どの技も使っていない。GeyserWave は初期配置にない追加スキルの弾。SwordShot 以降は転職で進化したスキルの弾。
        Assert.Empty(Enum.GetValues<ProjectileKind>().TakeWhile(kind => kind < ProjectileKind.SwordShot).Except(kinds)
            .Except([ProjectileKind.MagicMissile, ProjectileKind.GeyserWave]));

        // 技ごとの動作は個別のテストで見ているので、ここでは大半の技が混ざっていればよい。
        Assert.True(moves.Count(id => id >= MoveId.BowZ1) >= 30, $"出た技: {moves.Count}");
    }

    [Fact]
    public void World_WithProjectiles_RollbackMatches()
    {
        var inputs = RandomInputs(3000);
        var melee = new Melee();
        var history = new List<(FighterState[], ProjectileState[], WorldState)> { melee.Save() };
        foreach (var input in inputs)
        {
            melee.Step(input);
            history.Add(melee.Save());
        }

        for (var start = 0; start + 8 < history.Count; start++)
        {
            melee.Load(history[start]);
            for (var i = 0; i < 8; i++)
            {
                melee.Step(inputs[start + i]);
            }

            melee.AssertSame(history[start + 8]);
        }
    }

    [Fact]
    public void World_WithProjectiles_DoesNotAllocate()
    {
        var inputs = RandomInputs(5000);
        var melee = new Melee();
        melee.Step(inputs[0]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var input in inputs)
        {
            melee.Step(input);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Dungeon_AcceptsProjectiles()
    {
        var rules = new DungeonRules(FlatMap, FighterSpec.ForWeapon(WeaponKind.Bow));
        var fighters = new FighterState[DungeonRules.FighterCount];
        var ai = new EnemyAiState[DungeonRules.SoloMinionCount];
        var events = new FighterEvents[DungeonRules.FighterCount];
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        DungeonSim.Start(rules, 8f, fighters, ai, out var boss, out var world, out var dungeon);
        for (var i = 0; i < 60; i++)
        {
            DungeonSim.Step(
                rules, new InputFrame(i == 0 ? AttackX : None), false, fighters, ai, ref boss, events, ref world, ref dungeon, projectiles);
        }

        Assert.Equal(1, dungeon.MaxCombo);
        Assert.Contains(fighters, f => f.Hp == FighterSpec.EnemyDefault.MaxHp - Moves[MoveId.BowX1].Hitbox.Damage);
    }
}
