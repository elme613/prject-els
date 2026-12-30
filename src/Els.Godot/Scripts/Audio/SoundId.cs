namespace Els.Game.Audio;

/// <summary>効果音の種類。名前は差し替え用の音声ファイル名にもなる（<see cref="SoundBank"/> 参照）。</summary>
public enum SoundId
{
    SwingLight,
    SwingHeavy,
    SwingDive,
    HitLight,
    HitMedium,
    HitHeavy,
    Land,
    Wakeup,

    /// <summary>スキルの暗転発動。</summary>
    SkillFreeze,

    /// <summary>2段技の、1段目から2段目への溜め。</summary>
    SkillCharge,

    /// <summary>暗転付きスキルの最後の一撃が炸裂する音。</summary>
    SkillBurst,

    /// <summary>スーパーアーマー中の相手に当てた、鈍く重い打撃音。</summary>
    SuperArmorHit,

    /// <summary>ボスが攻撃の溜めに入ったことを知らせる警告音。</summary>
    BossTelegraph,

    /// <summary>弓の弦が鳴り、矢が飛び出す音。</summary>
    BowShot,

    /// <summary>杖から火球や魔法弾を放つ音。</summary>
    MagicCast,

    /// <summary>火球や隕石が爆発する音。</summary>
    Explosion,
}
