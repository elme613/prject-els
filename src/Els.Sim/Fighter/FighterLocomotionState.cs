namespace Els.Sim;

public enum FighterLocomotionState : byte
{
    Idle,
    Walk,
    Dash,
    Jump,
    DashJump,
    AirDash,
    Fall,
    FastFall,
    Landing,

    /// <summary>技の動作中。どの技かは <see cref="FighterState.ActiveMove"/> で表す。</summary>
    Attack,

    /// <summary>地上のけぞり。</summary>
    Hitstun,

    /// <summary>攻撃で浮いている。着地するまで行動できない。</summary>
    Launch,
    Down,
    Wakeup,
}
