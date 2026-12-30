namespace Els.Sim;

/// <summary>ボスAIの記憶。値型なので、<see cref="FighterState"/> と一緒にコピーすれば巻き戻せる。</summary>
public record struct BossAiState
{
    /// <summary>次の攻撃を出せるまでの残りティック。</summary>
    public int AttackCooldown;

    /// <summary>次に出す攻撃を決める通し番号。</summary>
    public int AttackCount;

    /// <summary>ダッシュを出すダブルタップの残り手順。0 なら操作中ではない。</summary>
    public int DashStep;

    /// <summary>怒りの間に殴られ、動けるようになり次第 <see cref="MoveId.BossQuake"/> で反撃するか。</summary>
    public bool Retaliating;

    /// <summary>戦闘開始の直後に、すぐ襲いかからない猶予を付けた初期状態。</summary>
    public static BossAiState Create() => new() { AttackCooldown = 30 };
}
