namespace Els.Sim;

/// <summary>飛び道具の見た目の種類。動きと当たりは <see cref="ProjectileSpawnDef"/> が決める。</summary>
public enum ProjectileKind : byte
{
    Arrow,
    PowerArrow,
    RainArrow,
    PhoenixArrow,
    Fireball,
    BigFireball,
    MagicMissile,
    MeteorOrb,
    GigaFlare,
    GeyserWave,

    // --- 転職で進化したスキルの弾（並びは見た目の表と音の判定に使うので、末尾へ足す） ---
    /// <summary>真っすぐ飛ぶ光の剣。</summary>
    SwordShot,

    /// <summary>空から落ちてくる巨大な剣。</summary>
    GiantSword,

    /// <summary>大きな三日月形の斬撃波。</summary>
    CrescentWave,

    /// <summary>敵を追う小さな斬撃。</summary>
    HomingSlash,

    /// <summary>地面から突き出る剣の柱。</summary>
    SwordPillar,

    /// <summary>その場で弾ける、段階的な衝撃波。</summary>
    ShockwaveBurst,

    /// <summary>その場に立つ炎の柱。</summary>
    FlamePillar,

    /// <summary>敵を追う星の弾。</summary>
    StarShot,

    /// <summary>槍のように太い強矢。</summary>
    LanceArrow,

    /// <summary>雷をまとった強矢。</summary>
    ThunderArrow,

    /// <summary>雨のように降る剣。</summary>
    FallingSword,

    /// <summary>着弾で爆発する、燃える矢。</summary>
    MeteorArrow,

    /// <summary>敵を追い、焼き続ける不死鳥。</summary>
    HellPhoenix,

    /// <summary>剣の形をした炎。</summary>
    FlareBlade,
}
