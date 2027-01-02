namespace Els.Sim;

/// <summary>
/// 飛び道具1発の全状態。参照型を含まない値型なので、配列をコピーするだけで巻き戻せる。
/// 消えた後も、演出が着弾点を読めるよう <see cref="Active"/> 以外の値は次の発射まで残す。
/// </summary>
public record struct ProjectileState
{
    public bool Active;

    /// <summary>発射したファイターの陣営・番号と、その技の通し番号。</summary>
    public byte Team;
    public int OwnerIndex;
    public int AttackInstanceId;

    /// <summary>同じ技の何発目か（0始まり）。</summary>
    public int ShotIndex;

    public ProjectileKind Kind;

    /// <summary>発射した技。当たったときの効果はこの技の <see cref="MoveDef.ProjectileHitbox"/> から引く。</summary>
    public MoveId SourceMove;

    /// <summary>空中から撃った弾か。空中攻撃の与ダメージ補正（<see cref="BuildModifiers.AirDamageMultiplier"/>）に使う。</summary>
    public bool FiredInAir;

    /// <summary>判定の中心。</summary>
    public float S;
    public float Y;

    /// <summary>発射したファイターから引き継いだ奥行きレーン（<see cref="FighterState.DepthLane"/>）。飛んでいる間は変わらない。</summary>
    public byte DepthLane;

    /// <summary>速度。S は s の増加方向が正（向きは掛け合わせ済み）。</summary>
    public float VelS;
    public float VelY;
    public float Gravity;
    public int Facing;
    public int LifeTicks;
    public float HalfWidth;
    public float HalfHeight;
    public bool Piercing;
    public float BlastHalfWidth;
    public float BlastHalfHeight;

    /// <summary>
    /// すでに当たったファイターの番号のビット集合。相手側の <see cref="HitHistory"/> は攻撃者ごとに最新の1件しか残らず、
    /// 貫通中に別の攻撃が当たると忘れてしまうので、弾の側でも覚えておく。
    /// </summary>
    public uint HitTargets;

    /// <summary>多段ヒットの間隔ティック数。0 なら同じ相手に1回だけ当たる。</summary>
    public int MultiHitIntervalTicks;

    /// <summary>次に <see cref="HitTargets"/> を消して当て直せるようになるまでのティック数。</summary>
    public int HitResetTimer;

    /// <summary>最も近い生存敵へ向きを変える、1ティックあたりの角度（度）。0 なら追わない。</summary>
    public float Homing;

    public readonly bool HasHit(int fighterIndex) => (HitTargets & (1u << fighterIndex)) != 0;

    /// <summary>同じ1発か。スロットが使い回されたかどうかの判別に使う。</summary>
    public readonly bool IsSameShot(in ProjectileState other) =>
        OwnerIndex == other.OwnerIndex && AttackInstanceId == other.AttackInstanceId
        && ShotIndex == other.ShotIndex && SourceMove == other.SourceMove;

    public readonly CombatBox GetBox() => CreateBox(HalfWidth, HalfHeight);

    /// <summary>爆発したときの判定。爆発しない弾では通常の判定と同じ。</summary>
    public readonly CombatBox GetBlastBox() => BlastHalfWidth > 0f ? CreateBox(BlastHalfWidth, BlastHalfHeight) : GetBox();

    private readonly CombatBox CreateBox(float halfWidth, float halfHeight) =>
        new(S - halfWidth, S + halfWidth, Y - halfHeight, Y + halfHeight);
}
