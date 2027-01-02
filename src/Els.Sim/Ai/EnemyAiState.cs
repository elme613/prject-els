namespace Els.Sim;

/// <summary>敵AIの記憶。値型なので、<see cref="FighterState"/> と一緒にコピーすれば巻き戻せる。</summary>
public record struct EnemyAiState
{
    /// <summary>次の攻撃を出せるまでの残りティック。</summary>
    public int AttackCooldown;

    /// <summary>次に出す攻撃を決める通し番号。</summary>
    public int AttackCount;

    /// <summary>歩いて接近しているティック数。一定ごとにダッシュへ切り替える。</summary>
    public int ApproachTicks;

    /// <summary>ダッシュを出すダブルタップの残り手順。0 なら操作中ではない。</summary>
    public int DashStep;

    /// <summary>プレイヤーに気づいているか。一度気づいたら、作り直されるまで追い続ける。</summary>
    public bool Alerted;

    /// <summary>
    /// 複数の敵が同時に同じ行動を取らないよう、番号ごとに最初の待ち時間と攻撃の順番をずらす。
    /// 数が多くても、番号の大きい敵がいつまでも攻撃しなかったり、一斉にダッシュしたりしないよう、ずれは一定の数で一巡させる。
    /// </summary>
    public static EnemyAiState Create(int index) => new()
    {
        AttackCooldown = 40 + (index % 6 * 35),
        AttackCount = index,
        ApproachTicks = index % 3 * 50,
    };
}
