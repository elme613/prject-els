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

    /// <summary>ダウンから方向入力で転がって起き上がる。無敵で、入力方向へ移動する。</summary>
    Roll,
}
