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

    // --- 攻撃 ---
    public MoveId ActiveMove;

    /// <summary>技の経過ティック。出した瞬間が 1。空中技は <see cref="MoveDef.TotalTicks"/> で止まり、着地まで最後のポーズを保つ。</summary>
    public int MoveTick;

    /// <summary>今の技が1体以上に当たったか。ダッシュ・ジャンプキャンセルの条件になる。</summary>
    public bool MoveHitConnected;

    /// <summary>技を出すたびに増える番号。同じ攻撃が同じ相手に重ねて当たるのを防ぐ。</summary>
    public int AttackInstanceId;

    /// <summary>空中攻撃の動作と判定を保ったまま急降下しているか。次段への派生・着地・被弾で解ける。</summary>
    public bool AttackFastFalling;

    // --- 戦闘の先行入力 ---
    public InputButtons AttackBufferButton;
    public int AttackBufferTimer;

    /// <summary>技・ヒットストップ中に成立したダブルタップの方向（<see cref="DashBufferTimer"/> &gt; 0 の間だけ有効）。</summary>
    public int DashBufferDir;
    public int DashBufferTimer;

    // --- 被弾 ---
    /// <summary>残りヒットストップ。この間は入力の記録だけを行い、他は一切進まない。</summary>
    public int HitstopTimer;
    public int HitstunTimer;
    public int DownTimer;
    public int WakeupTimer;
    public int InvincibleTimer;

    /// <summary>蓄積ダウン値。</summary>
    public float Kd;
    public int KdResetTimer;

    /// <summary>次に着地したときダウンするか。</summary>
    public bool WillKnockdown;

    /// <summary>次に着地したとき一度跳ね返るか（叩き落とし）。</summary>
    public bool BounceOnLanding;

    /// <summary>最後に受けた攻撃の <see cref="AttackInstanceId"/>。</summary>
    public int LastHitAttackId;

    // --- コンボ・MP ---
    public int ComboCount;
    public int ComboTimer;
    public float Mp;

    /// <summary>急降下中か。空中攻撃を出しながらの急降下も含む。</summary>
    public readonly bool IsFastFalling => Locomotion == FighterLocomotionState.FastFall || AttackFastFalling;

    public readonly bool IsInvincible =>
        InvincibleTimer > 0 || Locomotion is FighterLocomotionState.Down or FighterLocomotionState.Wakeup;

    /// <summary>のけぞり〜起き上がりの、操作を受け付けない状態か。</summary>
    public readonly bool IsReacting => Locomotion is FighterLocomotionState.Hitstun or FighterLocomotionState.Launch
        or FighterLocomotionState.Down or FighterLocomotionState.Wakeup;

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
