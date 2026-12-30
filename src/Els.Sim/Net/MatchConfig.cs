namespace Els.Sim;

/// <summary>
/// 1試合の構成（不変）。<see cref="LocalPlayerIndex"/> と <see cref="MaxPredictionFrames"/> 以外は、全員が同じ値を使わないと結果がずれる。
/// </summary>
public sealed record MatchConfig
{
    public required MatchMode Mode { get; init; }

    /// <summary>ステージ。<see cref="MatchMode.CoopDungeon"/> ではステージ全体、<see cref="MatchMode.Pvp"/> では戦う範囲に狭めたもの。</summary>
    public required LineMap Map { get; init; }

    /// <summary>各プレイヤーの性能。長さがそのまま人数になる。</summary>
    public required IReadOnlyList<FighterSpec> PlayerSpecs { get; init; }

    /// <summary>対戦での各プレイヤーの陣営。null なら全員が敵同士になる。協力では使わない。</summary>
    public IReadOnlyList<byte>? Teams { get; init; }

    /// <summary>このマシンで操作するプレイヤーの番号。</summary>
    public int LocalPlayerIndex { get; init; }

    /// <summary>
    /// 入力してから反映されるまでのフレーム数。大きいほどロールバックが減り、操作は重くなる。
    /// 開始直後のこのフレーム数は、全員が何も押していないものとして進める。
    /// </summary>
    public int InputDelay { get; init; } = 2;

    /// <summary>相手の入力が届かないまま、予測で先へ進めるフレーム数。0 なら全員の入力が揃うまで待つ。</summary>
    public int MaxPredictionFrames { get; init; } = 30;

    /// <summary>協力でのプレイヤーの開始位置。</summary>
    public float SpawnS { get; init; } = 5f;

    /// <summary>協力で、敵が自分で動くか。</summary>
    public bool EnemyAiEnabled { get; init; } = true;

    public int PlayerCount => PlayerSpecs.Count;

    /// <summary>飛び道具の枠の数。3人以上では、全員の矢の雨が重なっても足りるよう増やす。</summary>
    public int ProjectileCapacity => Math.Max(CombatWorld.MaxProjectiles, PlayerCount * 16);
}
