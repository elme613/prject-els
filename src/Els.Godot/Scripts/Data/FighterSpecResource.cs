using Els.Sim;
using Godot;

namespace Els.Game.Data;

/// <summary>インスペクターで調整する移動・戦闘性能。Simへは不変の <see cref="FighterSpec"/> に変換して渡す。</summary>
[GlobalClass]
public partial class FighterSpecResource : Resource
{
    [ExportGroup("Ground")]
    [Export] public float WalkSpeed { get; set; } = FighterSpec.Default.WalkSpeed;
    [Export] public float DashSpeed { get; set; } = FighterSpec.Default.DashSpeed;
    [Export] public int DoubleTapFrames { get; set; } = FighterSpec.Default.DoubleTapFrames;
    [Export] public int LandingFrames { get; set; } = FighterSpec.Default.LandingFrames;

    [ExportGroup("Jump")]
    [Export] public float JumpVelocity { get; set; } = FighterSpec.Default.JumpVelocity;
    [Export] public float DashJumpVelocity { get; set; } = FighterSpec.Default.DashJumpVelocity;
    [Export] public float DashJumpSpeed { get; set; } = FighterSpec.Default.DashJumpSpeed;
    [Export] public float ReverseJumpVelocity { get; set; } = FighterSpec.Default.ReverseJumpVelocity;
    [Export] public float ReverseJumpSpeed { get; set; } = FighterSpec.Default.ReverseJumpSpeed;
    [Export] public float ReverseJumpMinVelY { get; set; } = FighterSpec.Default.ReverseJumpMinVelY;
    [Export] public int JumpBufferFrames { get; set; } = FighterSpec.Default.JumpBufferFrames;
    [Export] public int CoyoteFrames { get; set; } = FighterSpec.Default.CoyoteFrames;

    [ExportGroup("Air")]
    [Export] public float Gravity { get; set; } = FighterSpec.Default.Gravity;
    [Export] public float MaxFallSpeed { get; set; } = FighterSpec.Default.MaxFallSpeed;
    [Export] public float FastFallVelocity { get; set; } = FighterSpec.Default.FastFallVelocity;
    [Export] public float FastFallMaxVelY { get; set; } = FighterSpec.Default.FastFallMaxVelY;
    [Export] public float AirSpeed { get; set; } = FighterSpec.Default.AirSpeed;
    [Export] public float AirDashSpeed { get; set; } = FighterSpec.Default.AirDashSpeed;
    [Export] public float AirAcceleration { get; set; } = FighterSpec.Default.AirAcceleration;
    [Export] public float AirFriction { get; set; } = FighterSpec.Default.AirFriction;
    [Export] public float DashAirDrag { get; set; } = FighterSpec.Default.DashAirDrag;
    [Export] public float DashAirBrake { get; set; } = FighterSpec.Default.DashAirBrake;

    [ExportGroup("One-way Platform")]
    [Export] public int DropThroughFrames { get; set; } = FighterSpec.Default.DropThroughFrames;
    [Export] public float DropThroughVelocity { get; set; } = FighterSpec.Default.DropThroughVelocity;

    [ExportGroup("Body")]
    [Export] public float HurtboxWidth { get; set; } = FighterSpec.Default.HurtboxWidth;
    [Export] public float HurtboxHeight { get; set; } = FighterSpec.Default.HurtboxHeight;
    [Export] public float PushboxWidth { get; set; } = FighterSpec.Default.PushboxWidth;

    [ExportGroup("Combat")]
    [Export] public int AttackBufferFrames { get; set; } = FighterSpec.Default.AttackBufferFrames;
    [Export] public float AttackFriction { get; set; } = FighterSpec.Default.AttackFriction;
    [Export] public float HitstunFriction { get; set; } = FighterSpec.Default.HitstunFriction;
    [Export] public float KdMax { get; set; } = FighterSpec.Default.KdMax;
    [Export] public int KdResetDelayFrames { get; set; } = FighterSpec.Default.KdResetDelayFrames;
    [Export] public int DownFrames { get; set; } = FighterSpec.Default.DownFrames;
    [Export] public int WakeupFrames { get; set; } = FighterSpec.Default.WakeupFrames;
    [Export] public int WakeupInvincibleFrames { get; set; } = FighterSpec.Default.WakeupInvincibleFrames;
    [Export] public float GroundBounceVelocity { get; set; } = FighterSpec.Default.GroundBounceVelocity;
    [Export] public int MaxHp { get; set; } = FighterSpec.Default.MaxHp;
    [Export] public float MaxMp { get; set; } = FighterSpec.Default.MaxMp;
    [Export] public float StartingMp { get; set; } = FighterSpec.Default.StartingMp;
    [Export] public float MpRegenPerSecond { get; set; } = FighterSpec.Default.MpRegenPerSecond;
    [Export] public float MpGainOnHitReceived { get; set; } = FighterSpec.Default.MpGainOnHitReceived;
    [Export] public int RespawnFrames { get; set; } = FighterSpec.Default.RespawnFrames;
    [Export] public int RespawnInvincibleFrames { get; set; } = FighterSpec.Default.RespawnInvincibleFrames;

    public FighterSpec ToSpec() => new()
    {
        WalkSpeed = WalkSpeed,
        DashSpeed = DashSpeed,
        DoubleTapFrames = DoubleTapFrames,
        LandingFrames = LandingFrames,
        JumpVelocity = JumpVelocity,
        DashJumpVelocity = DashJumpVelocity,
        DashJumpSpeed = DashJumpSpeed,
        ReverseJumpVelocity = ReverseJumpVelocity,
        ReverseJumpSpeed = ReverseJumpSpeed,
        ReverseJumpMinVelY = ReverseJumpMinVelY,
        JumpBufferFrames = JumpBufferFrames,
        CoyoteFrames = CoyoteFrames,
        Gravity = Gravity,
        MaxFallSpeed = MaxFallSpeed,
        FastFallVelocity = FastFallVelocity,
        FastFallMaxVelY = FastFallMaxVelY,
        AirSpeed = AirSpeed,
        AirDashSpeed = AirDashSpeed,
        AirAcceleration = AirAcceleration,
        AirFriction = AirFriction,
        DashAirDrag = DashAirDrag,
        DashAirBrake = DashAirBrake,
        DropThroughFrames = DropThroughFrames,
        DropThroughVelocity = DropThroughVelocity,
        HurtboxWidth = HurtboxWidth,
        HurtboxHeight = HurtboxHeight,
        PushboxWidth = PushboxWidth,
        AttackBufferFrames = AttackBufferFrames,
        AttackFriction = AttackFriction,
        HitstunFriction = HitstunFriction,
        KdMax = KdMax,
        KdResetDelayFrames = KdResetDelayFrames,
        DownFrames = DownFrames,
        WakeupFrames = WakeupFrames,
        WakeupInvincibleFrames = WakeupInvincibleFrames,
        GroundBounceVelocity = GroundBounceVelocity,
        MaxHp = MaxHp,
        MaxMp = MaxMp,
        StartingMp = StartingMp,
        MpRegenPerSecond = MpRegenPerSecond,
        MpGainOnHitReceived = MpGainOnHitReceived,
        RespawnFrames = RespawnFrames,
        RespawnInvincibleFrames = RespawnInvincibleFrames,
    };
}
