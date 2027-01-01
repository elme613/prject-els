using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

public class PlayerBalanceTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly LineMap Map = new(0f, 60f, 0f);

    [Fact]
    public void PlayerHpAndMp_Are1000And400()
    {
        Assert.Equal((1000, 400f), (Spec.MaxHp, Spec.MaxMp));
    }

    [Fact]
    public void DashButton_InAir_StartsAirDash_AndReleaseCancels()
    {
        var state = FighterState.CreateGrounded(Map, 10f, Spec);
        state = FighterSim.Step(state, new InputFrame(Jump), Spec, Map, out _);
        for (var i = 0; i < 10; i++)
        {
            state = FighterSim.Step(state, new InputFrame(None), Spec, Map, out _);
        }

        Assert.False(state.Grounded);
        state = FighterSim.Step(state, new InputFrame(Right | Dash), Spec, Map, out _);
        Assert.Equal(FighterLocomotionState.AirDash, state.Locomotion);
        Assert.True(state.DashMomentum);
        Assert.True(state.VelS >= Spec.AirDashSpeed);

        state = FighterSim.Step(state, new InputFrame(Right), Spec, Map, out _);
        Assert.False(state.DashMomentum);
    }

    [Fact]
    public void BalanceValues_Phoenix_GigaFlare_ManaPillar_StaffDashJumpAngle()
    {
        var phoenix = FighterSpec.ForWeapon(WeaponKind.Bow).Moves[MoveId.BowSkillPhoenixStrike].Projectile!;
        Assert.Equal((8.5f, 1.95f, 1.725f), (phoenix.VelS, phoenix.HalfWidth, phoenix.HalfHeight));

        var giga = FighterSpec.ForWeapon(WeaponKind.Staff).Moves[MoveId.StaffSkillGigaFlare];
        Assert.True(giga.Projectile!.MultiHitIntervalTicks > 0);
        Assert.False(giga.Hitbox.ForceKnockdown);
        Assert.True(giga.Hitbox.KnockbackS < 5f);

        var pillar = SkillTable.Staff[1]!;
        Assert.Equal((75f, 480), (pillar.MpCost, pillar.CooldownTicks));

        foreach (var id in (MoveId[])[MoveId.StaffDashJumpX1, MoveId.StaffDashJumpX2, MoveId.StaffDashJumpX3])
        {
            var shot = FighterSpec.ForWeapon(WeaponKind.Staff).Moves[id].Projectile!;
            Assert.Equal(shot.VelS, -shot.VelY);
        }
    }
}
