namespace Els.Sim;

/// <summary>
/// ファイター1体の全状態。参照型を含まない値型なので、代入だけでスナップショット／ロールバックでき、
/// record struct の等値比較で全フィールドの一致を検証できる。
/// </summary>
public record struct FighterState
{
    public int Tick;

    // --- 運動 ---
    public float S;
    public float Y;
    public float VelS;
    public float VelY;

    /// <summary>向き。+1 = s増加方向、-1 = s減少方向。</summary>
    public int Facing;

    public bool Grounded;

    // --- ステート ---
    public FighterLocomotionState Locomotion;

    /// <summary>現在のステートに入ってからの経過ティック。</summary>
    public int StateTicks;

    public int LandingTimer;

    /// <summary>
    /// ダッシュの勢いが残っているか。勢いの向きは <see cref="Facing"/> で表し、
    /// 空中で逆方向を入力すると解除される（<see cref="VelS"/> は一時的に逆向きに残る）。
    /// </summary>
    public bool DashMomentum;

    /// <summary>反転三角飛びを出せるか。ダッシュジャンプで得て、発動・上昇の減速（<see cref="FighterSpec.ReverseJumpMinVelY"/> 未満）・空中ダッシュ・急降下・着地で失う（1滞空1回）。</summary>
    public bool CanReverseJump;

    // --- 入力履歴 ---
    public InputButtons PrevButtons;

    /// <summary>左右同時押しを後押し優先で解決した移動方向（-1, 0, +1）。</summary>
    public int MoveDir;

    public int DoubleTapDir;
    public int DoubleTapTimer;
    public bool DoubleTapReleased;

    // --- 猶予・すり抜け ---
    public int JumpBufferTimer;
    public int CoyoteTimer;
    public int DropThroughTimer;

    /// <summary>すり抜け中の足場の高さ（<see cref="DropThroughTimer"/> &gt; 0 の間だけ有効）。</summary>
    public float DropThroughY;

    public readonly bool IsFastFalling => Locomotion == FighterLocomotionState.FastFall;

    /// <summary>本床の上に立った初期状態を作る。</summary>
    public static FighterState CreateGrounded(LineMap map, float s, int facing = 1) => new()
    {
        S = map.ClampS(s),
        Y = map.GroundY,
        Facing = facing < 0 ? -1 : 1,
        Grounded = true,
        Locomotion = FighterLocomotionState.Idle,
    };
}
