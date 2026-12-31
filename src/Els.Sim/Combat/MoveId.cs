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

    /// <summary>真下へ突き下ろす急降下攻撃。</summary>
    DashJumpX2,

    /// <summary>DashJumpX1 からの Z 派生。前転しながら落ちる回転斬り。</summary>
    DashJumpXZ,

    /// <summary>ダッシュ空中連携の締めで着地した瞬間に出る衝撃波。</summary>
    DashJumpLandingShockwave,

    /// <summary>攻撃起き上がり。その場で起き上がってから全方位を攻撃する。</summary>
    WakeupAttack,

    // --- スキル ---
    SkillRush,
    SkillRising,
    SkillMeteor,
    SkillGrandCross,

    // --- 大剣の追加スキル（エルソードのエルス参考） ---
    SkillMegaSlash,
    SkillTripleGeyser,
    SkillCounter,
    SkillArmageddonBlade,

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

    // --- 弓（Z は蹴り、X は矢） ---
    BowZ1,
    BowZ2,

    /// <summary>左右の脚で続けて蹴る二段蹴り。</summary>
    BowZ3,

    /// <summary>サマーソルト蹴り。</summary>
    BowZ4,
    BowZZX,
    BowX1,
    BowX2,
    BowX3,
    BowXXZ,
    BowDashZ,
    BowDashX,
    BowJumpZ,
    BowJumpX,
    BowDashJumpZ1,
    BowDashJumpZ2,
    BowDashJumpZ3,
    BowDashJumpX1,

    BowDashJumpX2,
    BowDashJumpX3,
    BowSkillRailStinger,

    /// <summary>跳びながらの突撃。当たると <see cref="BowSkillAssaultKickFinish"/> へ自動で派生する。</summary>
    BowSkillAssaultKick,
    BowSkillAssaultKickFinish,
    BowSkillArrowRain,
    BowSkillPhoenixStrike,

    // --- 杖（Z は殴り、X は火球） ---
    StaffZ1,
    StaffZ2,
    StaffZ3,
    StaffZ4,
    StaffZZX,
    StaffX1,
    StaffX2,
    StaffX3,
    StaffXXZ,
    StaffDashZ,
    StaffDashX,
    StaffJumpZ,
    StaffJumpX,
    StaffDashJumpZ1,
    StaffDashJumpZ2,
    StaffDashJumpZ3,
    StaffDashJumpX1,

    StaffDashJumpX2,

    /// <summary>着弾すると爆発する大火球。</summary>
    StaffDashJumpX3,

    /// <summary>入力方向への瞬間移動。</summary>
    StaffSkillTeleport,

    /// <summary>周囲の味方のMP回収量を増やす魔力の柱。</summary>
    StaffSkillManaPillar,
    StaffSkillMeteorDrop,
    StaffSkillGigaFlare,

    /// <summary>ナイトのダッシュ弱2段目。1.5m前進する突進斬り。</summary>
    DashZ2,

    /// <summary>ナイトのダッシュ弱3段目。4m前進し、相手をすり抜ける突進斬り。</summary>
    DashZ3,

    /// <summary>大型ボスの叩きつけ。長い溜めの後、手前から奥へ2段の衝撃波が走る。</summary>
    LargeBossSlam,
}
