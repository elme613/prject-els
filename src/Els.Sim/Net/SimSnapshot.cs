namespace Els.Sim;

/// <summary>
/// ある時点のシミュレーションの全状態。<see cref="CopyFrom"/> で保存も復元もできる。使わない種類の状態は初期値のまま残る。
/// </summary>
public sealed class SimSnapshot
{
    public SimSnapshot(int fighterCount, int projectileCount, int minionCount)
    {
        Fighters = new FighterState[fighterCount];
        Projectiles = new ProjectileState[projectileCount];
        MinionAi = new EnemyAiState[minionCount];
    }

    /// <summary>これまでに進めたフレーム数。次に進めるフレームの番号でもある。</summary>
    public int Frame;

    public FighterState[] Fighters { get; }

    public ProjectileState[] Projectiles { get; }

    public EnemyAiState[] MinionAi { get; }

    public BossAiState BossAi;
    public WorldState World = new();
    public DungeonState Dungeon;
    public PvpState Pvp = new();

    /// <summary>全状態を写し取る。配列の長さは同じである必要がある。</summary>
    public void CopyFrom(SimSnapshot source)
    {
        if (source.Fighters.Length != Fighters.Length
            || source.Projectiles.Length != Projectiles.Length
            || source.MinionAi.Length != MinionAi.Length)
        {
            throw new ArgumentException("枠の数が違うスナップショットは写し取れません。", nameof(source));
        }

        Frame = source.Frame;
        source.Fighters.CopyTo(Fighters, 0);
        source.Projectiles.CopyTo(Projectiles, 0);
        source.MinionAi.CopyTo(MinionAi, 0);
        BossAi = source.BossAi;
        World = source.World;
        Dungeon = source.Dungeon;
        Pvp = source.Pvp;
    }

    public SimSnapshot Clone()
    {
        var clone = new SimSnapshot(Fighters.Length, Projectiles.Length, MinionAi.Length);
        clone.CopyFrom(this);
        return clone;
    }

    /// <summary>全状態から求めたチェックサム（FNV-1a 32bit）。同じフレームで相手と違っていれば、同期がずれている。</summary>
    public uint ComputeChecksum()
    {
        var hasher = new StateHasher();
        hasher.Add(Frame);
        hasher.Add(Fighters.Length);
        foreach (ref readonly var fighter in Fighters.AsSpan())
        {
            hasher.Add(fighter);
        }

        hasher.Add(Projectiles.Length);
        foreach (ref readonly var projectile in Projectiles.AsSpan())
        {
            hasher.Add(projectile);
        }

        hasher.Add(MinionAi.Length);
        foreach (ref readonly var ai in MinionAi.AsSpan())
        {
            hasher.Add(ai);
        }

        hasher.Add(BossAi);
        hasher.Add(World);
        hasher.Add(Dungeon);
        hasher.Add(Pvp);
        return hasher.Value;
    }
}
