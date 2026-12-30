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

    /// <summary>スーパーアーマー中の相手に当てた、硬い打撃音。</summary>
    SuperArmorHit,
}
