using Els.Sim;
using Godot;

namespace Els.Game.Data;

/// <summary>インスペクターで調整する移動性能。Simへは不変の <see cref="FighterSpec"/> に変換して渡す。</summary>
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
    [Export] public float AirSpeed { get; set; } = FighterSpec.Default.AirSpeed;
    [Export] public float AirDashSpeed { get; set; } = FighterSpec.Default.AirDashSpeed;
    [Export] public float AirAcceleration { get; set; } = FighterSpec.Default.AirAcceleration;
    [Export] public float AirFriction { get; set; } = FighterSpec.Default.AirFriction;
    [Export] public float DashAirDrag { get; set; } = FighterSpec.Default.DashAirDrag;
    [Export] public float DashAirBrake { get; set; } = FighterSpec.Default.DashAirBrake;

    [ExportGroup("One-way Platform")]
    [Export] public int DropThroughFrames { get; set; } = FighterSpec.Default.DropThroughFrames;
    [Export] public float DropThroughVelocity { get; set; } = FighterSpec.Default.DropThroughVelocity;

    [ExportGroup("Hurtbox")]
    [Export] public float HurtboxWidth { get; set; } = FighterSpec.Default.HurtboxWidth;
    [Export] public float HurtboxHeight { get; set; } = FighterSpec.Default.HurtboxHeight;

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
    };
}
