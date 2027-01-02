namespace Els.Sim;

/// <summary>
/// 技が発射する飛び道具の定義（不変）。当たったときの効果は、<see cref="Hitbox"/> がなければ発射した技の <see cref="MoveDef.Hitbox"/> が持つ。
/// 速さを 0 にすると、その場に立つ柱や衝撃波になる。
/// </summary>
public sealed record ProjectileSpawnDef
{
    public required ProjectileKind Kind { get; init; }

    /// <summary>当たったときの効果。null なら、発射した技の <see cref="MoveDef.Hitbox"/> を使う。位置とティックは使わない。</summary>
    public HitboxDef? Hitbox { get; init; }

    /// <summary>爆発で当たったときの効果。null なら、爆発でも弾と同じ効果になる。</summary>
    public HitboxDef? BlastHitbox { get; init; }

    /// <summary>1発目を発射するティック（1始まりの <see cref="FighterState.MoveTick"/> 基準）。</summary>
    public required int SpawnTick { get; init; }

    /// <summary>発射する数と、1発ごとの間隔のティック数。間隔が 0 なら同時に出す（3WAYなど）。</summary>
    public int Count { get; init; } = 1;
    public int IntervalTicks { get; init; }

    /// <summary>発射位置。S は向いている方向が正、Y は足元からの高さ。</summary>
    public float OffsetS { get; init; }
    public float OffsetY { get; init; }

    /// <summary>複数発を前後に並べる間隔(m)。0 なら全弾を同じ位置から出す。</summary>
    public float SpacingS { get; init; }

    /// <summary>複数発を上へ積み重ねる間隔(m)。並べる順は <see cref="SpacingStride"/> に従う。</summary>
    public float SpacingY { get; init; }

    /// <summary>並べる順の飛ばし幅。1 なら手前から順に、<see cref="Count"/> と互いに素な数なら散らして降らせる。</summary>
    public int SpacingStride { get; init; } = 1;

    /// <summary>初速。S は向いている方向が正。</summary>
    public float VelS { get; init; }
    public float VelY { get; init; }

    /// <summary>下向きの加速度。0 なら真っすぐ飛ぶ。</summary>
    public float Gravity { get; init; }

    /// <summary>複数発を扇状に開く、1発ごとの角度（度）。全体の開きは ±45° 以内にする。</summary>
    public float SpreadAngleDeg { get; init; }

    public float HalfWidth { get; init; }
    public float HalfHeight { get; init; }

    /// <summary>1発ごとに大きくなる割合。0.5 なら、2発目は1.5倍、3発目は2倍の大きさになる。底の高さは変えない。</summary>
    public float SizeGrowth { get; init; }

    /// <summary>最も近い生存敵へ向きを変える、1ティックあたりの角度（度、45 以下）。0 なら追わない。</summary>
    public float HomingDegPerTick { get; init; }

    /// <summary>何にも当たらないまま消えるまでのティック数。</summary>
    public required int LifeTicks { get; init; }

    /// <summary>当たっても消えずに突き抜けるか。同じ相手には1発につき1回だけ当たる。</summary>
    public bool Piercing { get; init; }

    /// <summary>多段ヒットの間隔ティック数。0 なら同じ相手に1回だけ当たる。貫通と組み合わせて使う。</summary>
    public int MultiHitIntervalTicks { get; init; }

    /// <summary>敵・床・壁に触れたときや寿命で爆発する範囲の半分の大きさ。0 なら爆発しない。</summary>
    public float BlastHalfWidth { get; init; }
    public float BlastHalfHeight { get; init; }

    /// <summary>最後の1発を発射するティック。</summary>
    public int LastSpawnTick => SpawnTick + ((Count - 1) * IntervalTicks);
}
