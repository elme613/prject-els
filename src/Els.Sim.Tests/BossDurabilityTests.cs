namespace Els.Sim.Tests;

/// <summary>ボスの基本HPと、吹っ飛びにくさの検証。</summary>
public class BossDurabilityTests
{
    private static readonly FighterSpec Attacker = FighterSpec.Default;
    private static readonly LineMap Map = new(0f, 60f, 0f);

    /// <summary>倍率以外はボスと同じ性能。ヒットボックスの大きさなどの違いを比較に混ぜない。</summary>
    private static readonly FighterSpec Unscaled = FighterSpec.BossDefault with { KnockbackScale = 1f };

    private static readonly HitboxDef Light = Attacker.Moves[MoveId.Z1].Hitbox with
    {
        StartTick = 1, EndTick = 10, OffsetS = 1f, OffsetY = 1.5f, Width = 3f, Height = 5f,
        KnockbackS = 6f, LaunchY = 0f, KnockdownValue = 0f, ForceKnockdown = false, NeverKnockdown = false,
    };

    [Fact]
    public void BossSpecs_HaveRaisedHp_AndHalfKnockback()
    {
        Assert.Equal(
            (2700, 6750, 22000),
            (FighterSpec.BossDefault.MaxHp, FighterSpec.LargeBossDefault.MaxHp, FighterSpec.AreaBossDefault.MaxHp));
        Assert.All(
            [FighterSpec.BossDefault, FighterSpec.LargeBossDefault, FighterSpec.AreaBossDefault],
            spec => Assert.Equal(0.5f, spec.KnockbackScale));
        Assert.All(
            [FighterSpec.Default, FighterSpec.EnemyDefault, FighterSpec.RestScarecrowDefault],
            spec => Assert.Equal(1f, spec.KnockbackScale));
    }

    [Fact]
    public void GroundedHit_PushesBossHalfAsFast()
    {
        Assert.Equal((6f, 0f), Velocity(Hit(FighterSpec.EnemyDefault, Light)));
        Assert.Equal((3f, 0f), Velocity(Hit(FighterSpec.BossDefault, Light)));
        Assert.Equal((3f, 0f), Velocity(Hit(FighterSpec.LargeBossDefault, Light)));
    }

    [Theory]
    [InlineData(10f, false, false)] // 打ち上げ
    [InlineData(0f, true, false)] // ダウンの最低初速
    [InlineData(10f, true, false)] // ダウンしながらの打ち上げ
    [InlineData(0f, false, true)] // 空中追撃
    [InlineData(-14f, false, true)] // 叩きつけ
    public void Launch_MovesBossAtHalfVelocity(float launchY, bool knockdown, bool airborne)
    {
        var hitbox = Light with { LaunchY = launchY, ForceKnockdown = knockdown };
        var normal = Hit(Unscaled, hitbox, airborne);
        var enemy = Hit(FighterSpec.EnemyDefault, hitbox, airborne);
        var boss = Hit(FighterSpec.BossDefault, hitbox, airborne);
        Assert.Equal(Velocity(enemy), Velocity(normal));
        Assert.NotEqual(0f, normal.VelY);
        Assert.Equal((normal.VelS * 0.5f, normal.VelY * 0.5f), Velocity(boss));
        Assert.Equal((FighterLocomotionState.Launch, normal.BounceOnLanding), (boss.Locomotion, boss.BounceOnLanding));
    }

    [Fact]
    public void Juggle_DoesNotSlowRisingBoss()
    {
        // 追撃の浮き（通常 5.5 の半分）より速く上がっている間は、その速度を保つ。
        var boss = Hit(FighterSpec.BossDefault, Light, airborne: true, velY: 5f);
        Assert.Equal(Hit(FighterSpec.BossDefault with { KnockbackScale = 0f }, Light, airborne: true, velY: 5f).VelY, boss.VelY);
        Assert.InRange(boss.VelY, 3f, 5f);
    }

    [Fact]
    public void AreaBoss_IsStillNotPushed()
    {
        var spec = FighterSpec.AreaBossDefault;
        var boss = Hit(spec, Light with { LaunchY = 10f });
        Assert.True(boss.Hp < spec.MaxHp);
        Assert.Equal((0f, 0f), Velocity(boss));
    }

    private static (float S, float Y) Velocity(in FighterState state) => (state.VelS, state.VelY);

    /// <summary>1回だけ当てた直後の相手の状態。</summary>
    private static FighterState Hit(FighterSpec target, HitboxDef hitbox, bool airborne = false, float velY = 0f)
    {
        FighterState[] fighters =
        [
            FighterState.CreateGrounded(Map, 10f, Attacker),
            FighterState.CreateGrounded(Map, 11f, target, -1, FighterState.EnemyTeam),
        ];
        if (airborne)
        {
            fighters[1].Y = 2f;
            fighters[1].VelY = velY;
            fighters[1].Grounded = false;
            fighters[1].Locomotion = FighterLocomotionState.Launch;
        }

        // Z1 の判定だけを差し替えて、実際に攻撃を当てる。
        var moves = new MoveTable(Enum.GetValues<MoveId>()
            .Where(id => id != MoveId.None)
            .Select(id => id == MoveId.Z1 ? Attacker.Moves[id] with { Hitbox = hitbox } : Attacker.Moves[id]));
        var events = new FighterEvents[2];
        var world = new WorldState();
        FighterSpec[] specs = [Attacker with { Moves = moves }, target];
        for (var i = 0; i < 10 && fighters[1].Hp == target.MaxHp; i++)
        {
            CombatWorld.Step(
                fighters, [new InputFrame(i == 0 ? InputButtons.AttackZ : InputButtons.None), InputFrame.Empty], specs, Map, events, ref world);
        }

        Assert.True(fighters[1].Hp < target.MaxHp);
        return fighters[1];
    }
}
