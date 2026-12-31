namespace Els.Sim;

public enum StageHazardKind : byte
{
    None,

    /// <summary>地面全体の衝撃波。足場の上にいれば当たらない。</summary>
    GroundWave,

    /// <summary>頭上から落ちるクリスタル。横へ動けば当たらない。</summary>
    CrystalFall,
}

/// <summary>ステージギミック1個。予告（<see cref="WindupTicks"/>）の後、<see cref="ActiveTicks"/> の間だけ当たる。</summary>
public record struct StageHazard
{
    public StageHazardKind Kind;

    /// <summary>範囲の中心と、左右の半分の幅。</summary>
    public float S;
    public float HalfWidth;

    /// <summary>当たる高さの上端（地面から）。</summary>
    public float TopY;

    /// <summary>予告が出てからの経過ティック。</summary>
    public int Ticks;
    public int WindupTicks;
    public int ActiveTicks;

    /// <summary>もう当たったか。1個につき1回だけ当たる。</summary>
    public bool HasHit;

    public readonly bool IsPresent => Kind != StageHazardKind.None;

    /// <summary>予告中か。</summary>
    public readonly bool IsTelegraphing => IsPresent && Ticks <= WindupTicks;

    /// <summary>当たり判定が出ているか。</summary>
    public readonly bool IsActive => IsPresent && Ticks > WindupTicks && Ticks <= WindupTicks + ActiveTicks;

    public readonly CombatBox GetBox(float groundY) => new(S - HalfWidth, S + HalfWidth, groundY, groundY + TopY);
}

/// <summary>エリアボスがギミックを出す周期の記憶。</summary>
public record struct StageGimmickState
{
    /// <summary>次のギミックまでの残りティック。</summary>
    public int Timer;

    /// <summary>出したギミックの通し番号。種類と落下位置を決める。</summary>
    public int Count;

    /// <summary>ギミックの最中か。</summary>
    public bool IsRunning;

    /// <summary>今のギミックがプレイヤーに当たったか。当たっていれば、終わってもコアは露出しない。</summary>
    public bool PlayerWasHit;
}
