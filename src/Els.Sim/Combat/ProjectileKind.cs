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
}
