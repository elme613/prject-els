namespace Els.Sim;

/// <summary>キャラクターの移動性能（不変）。単位は m, m/s, m/s², ティック(1/60秒)。</summary>
public sealed record FighterSpec
{
    public static readonly FighterSpec Default = new();

    // --- 地上 ---
    public float WalkSpeed { get; init; } = 4.5f;
    public float DashSpeed { get; init; } = 8.5f;

    /// <summary>1回目の押下から何ティック後の再押下までをダブルタップとみなすか。</summary>
    public int DoubleTapFrames { get; init; } = 10;

    /// <summary>着地硬直。ジャンプ・ダッシュで即時キャンセルできる。</summary>
    public int LandingFrames { get; init; } = 3;

    // --- ジャンプ ---
    /// <summary>立ち・歩きジャンプの初速。ダッシュジャンプより高く跳び、高さで差別化する。</summary>
    public float JumpVelocity { get; init; } = 16f;

    /// <summary>ダッシュジャンプの初速。低く速い弾道だが、1段目の足場には届く。</summary>
    public float DashJumpVelocity { get; init; } = 13.4f;

    /// <summary>ダッシュジャンプ発動時の水平速度。</summary>
    public float DashJumpSpeed { get; init; } = 10f;

    /// <summary>反転三角飛び（ダッシュジャンプ上昇中の逆方向入力）の初速。発動位置によらず通常ジャンプの最高点を超える。</summary>
    public float ReverseJumpVelocity { get; init; } = 16.8f;

    /// <summary>反転三角飛びで逆方向へ蹴り出す水平速度。</summary>
    public float ReverseJumpSpeed { get; init; } = 6f;

    /// <summary>反転三角飛びを受け付ける上昇速度の下限。既定値ではダッシュジャンプ後 0〜6 ティックが受付で、以降は通常の空中反転になる。</summary>
    public float ReverseJumpMinVelY { get; init; } = 9.4f;

    /// <summary>ジャンプ先行入力の有効ティック数（押したティックを含む）。</summary>
    public int JumpBufferFrames { get; init; } = 6;

    /// <summary>足場の端から落ちた後、地上扱いでジャンプできるティック数。</summary>
    public int CoyoteFrames { get; init; } = 4;

    // --- 空中 ---
    public float Gravity { get; init; } = 34f;
    public float MaxFallSpeed { get; init; } = 18f;

    /// <summary>急降下中の垂直速度（負の値）。</summary>
    public float FastFallVelocity { get; init; } = -22f;

    public float AirSpeed { get; init; } = 4.5f;

    /// <summary>空中ダッシュの水平速度。全移動の中で最も速い。</summary>
    public float AirDashSpeed { get; init; } = 12f;

    public float AirAcceleration { get; init; } = 70f;

    /// <summary>通常ジャンプ中、無入力時の減速。<see cref="AirSpeed"/> を超えた勢いの減衰にも使う。</summary>
    public float AirFriction { get; init; } = 35f;

    /// <summary>ダッシュ慣性中、無入力時の減速（小さいほど慣性が残る）。</summary>
    public float DashAirDrag { get; init; } = 5f;

    /// <summary>空中で向きと逆に残った速度を止める減速と、ダッシュ慣性中にダッシュ速度まで戻す加速に使う。</summary>
    public float DashAirBrake { get; init; } = 120f;

    // --- すり抜け足場 ---
    public int DropThroughFrames { get; init; } = 10;

    /// <summary>すり抜け開始時の垂直速度（負の値）。</summary>
    public float DropThroughVelocity { get; init; } = -2f;

    // --- 当たり判定 ---
    public float HurtboxWidth { get; init; } = 0.7f;
    public float HurtboxHeight { get; init; } = 1.22f;
}
