namespace Els.Sim;

public enum MoveId : byte
{
    None,
    Z1,
    Z2,
    Z3,
    Z4,

    /// <summary>打ち上げアッパー。Z2 / Z3 / DashZ からの X 派生。</summary>
    ZZX,
    X1,
    X2,
    X3,

    /// <summary>X2 からの Z 派生の打ち上げ。</summary>
    XXZ,
    DashZ,
    DashX,
    JumpZ,
    JumpX,
    DashJumpZ1,
    DashJumpZ2,
    DashJumpZ3,
    DashJumpX1,

    /// <summary>斜め下へ突っ込む急降下攻撃。</summary>
    DashJumpX2,

    // --- スキル ---
    SkillRush,
    SkillRising,
    SkillMeteor,
    SkillGrandCross,

    // --- 敵専用 ---
    EnemySlash,

    /// <summary>溜めの間スーパーアーマーが付く、赤く光る大振り。</summary>
    EnemyHeavySa,

    // --- ボス専用 ---
    /// <summary>大剣の薙ぎ払い。</summary>
    BossCleaver,

    /// <summary>スーパーアーマー付きの高速突進。</summary>
    BossCharge,

    /// <summary>跳び上がって叩きつける、全方位の衝撃波。</summary>
    BossQuake,
}
