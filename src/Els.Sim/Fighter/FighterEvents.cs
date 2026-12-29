namespace Els.Sim;

/// <summary>1ティック中に起きた出来事。演出用の出力であり、Simの状態には含めない。</summary>
[Flags]
public enum FighterEvents : uint
{
    None = 0,
    Jumped = 1u << 0,
    DashJumped = 1u << 1,
    DashStarted = 1u << 2,
    FastFallStarted = 1u << 3,
    Landed = 1u << 4,
    DroppedThrough = 1u << 5,
    LeftGround = 1u << 6,

    /// <summary>反転三角飛び。<see cref="Jumped"/> と同時に立つ。</summary>
    ReverseJumped = 1u << 7,
}
