namespace Els.Sim;

/// <summary>技の攻撃判定と、当たったときの効果（不変）。位置は攻撃者の足元と向きが基準。</summary>
public readonly record struct HitboxDef
{
    /// <summary>判定が出る最初と最後のティック（1始まりの <see cref="FighterState.MoveTick"/> 基準、両端を含む）。空中技は最後のティックのまま着地を待つので、着地まで出続ける。</summary>
    public int StartTick { get; init; }
    public int EndTick { get; init; }

    /// <summary>判定の中心。S は向いている方向が正、Y は足元からの高さ。</summary>
    public float OffsetS { get; init; }
    public float OffsetY { get; init; }
    public float Width { get; init; }
    public float Height { get; init; }

    public int Damage { get; init; }
    public float MpGain { get; init; }
    public float KnockdownValue { get; init; }

    /// <summary>ダウン値が溜まっていても吹っ飛ばさず、その場でのけぞらせるか。</summary>
    public bool NeverKnockdown { get; init; }
    public int HitstunTicks { get; init; }

    /// <summary>当てた側のヒットストップ。<see cref="TargetHitstopTicks"/> が 0 なら、当てられた側にも同じ長さがかかる。</summary>
    public int HitstopTicks { get; init; }

    /// <summary>当てられた側だけのヒットストップ。<see cref="HitstopTicks"/> より長くすると、当てた側が先に動き出せる。0 なら同じ長さ。</summary>
    public int TargetHitstopTicks { get; init; }

    /// <summary>当てられた側に実際にかかるヒットストップ。当たりの重さとして演出にも使う。</summary>
    public int EffectiveTargetHitstopTicks => TargetHitstopTicks > 0 ? TargetHitstopTicks : HitstopTicks;

    /// <summary>攻撃者の向きへ押し出す水平速度。負なら手前へ引き寄せる。</summary>
    public float KnockbackS { get; init; }

    /// <summary>攻撃者の向きではなく、攻撃者から離れる向きへ押し出すか（全方位の衝撃波）。</summary>
    public bool KnockbackAwayFromAttacker { get; init; }

    /// <summary>正なら浮かせの初速、0 なら地上のけぞり、負なら空中の相手を叩き落とす速度。</summary>
    public float LaunchY { get; init; }

    /// <summary>蓄積したダウン値に関わらず必ずダウンさせる。</summary>
    public bool ForceKnockdown { get; init; }

    public bool IsActiveAt(int moveTick) => moveTick >= StartTick && moveTick <= EndTick;
}
