namespace Els.Sim;

/// <summary>飛び道具の発射と移動。当たりは <see cref="CombatWorld"/> が解決する。</summary>
internal static class ProjectileSim
{
    /// <summary>
    /// 技がこのティックで発射ティックに達していれば、空いている枠へ弾を出す。枠が足りない分は出さない。
    /// </summary>
    /// <param name="previousAttackId">このティックを進める前の <see cref="FighterState.AttackInstanceId"/>。</param>
    /// <param name="previousMoveTick">同じく <see cref="FighterState.MoveTick"/>。ヒットストップや最後のポーズの維持で止まっている間に、重ねて発射するのを防ぐ。</param>
    public static void Spawn(
        in FighterState owner,
        int ownerIndex,
        FighterSpec spec,
        LineMap map,
        int previousAttackId,
        int previousMoveTick,
        Span<ProjectileState> projectiles)
    {
        if (projectiles.IsEmpty || owner.ActiveMove == MoveId.None || owner.MoveProjectileSuppressed
            || spec.Moves[owner.ActiveMove].Projectile is not { } def)
        {
            return;
        }

        var from = previousAttackId == owner.AttackInstanceId ? previousMoveTick : 0;
        for (var shot = 0; shot < def.Count; shot++)
        {
            var tick = def.SpawnTick + (shot * def.IntervalTicks);
            if (tick <= from || tick > owner.MoveTick)
            {
                continue;
            }

            var slot = FindFreeSlot(projectiles);
            if (slot < 0)
            {
                return;
            }

            projectiles[slot] = Create(owner, ownerIndex, map, def, shot);
        }
    }

    /// <summary>1ティック移動する。</summary>
    /// <returns>壁か床に触れたら true。位置は触れた所で止める。</returns>
    public static bool Move(ref ProjectileState projectile, LineMap map)
    {
        projectile.VelY -= projectile.Gravity * FighterSim.Dt;
        var nextS = projectile.S + (projectile.VelS * FighterSim.Dt);
        var nextY = projectile.Y + (projectile.VelY * FighterSim.Dt);
        var previousS = projectile.S;
        projectile.S = map.ClampS(nextS);
        if (projectile is { VelY: 0f, Gravity: 0f })
        {
            var shift = map.GetTerrainShift(previousS, projectile.S, projectile.Y, projectile.DepthLane);
            projectile.Y += shift;
            nextY += shift;
        }

        var hitsFloor = map.TryFindSolidFloor(projectile.S, projectile.Y, nextY, out var floorY, projectile.DepthLane);
        projectile.Y = hitsFloor ? floorY : nextY;
        return hitsFloor || projectile.S != nextS;
    }

    private static int FindFreeSlot(ReadOnlySpan<ProjectileState> projectiles)
    {
        for (var i = 0; i < projectiles.Length; i++)
        {
            if (!projectiles[i].Active)
            {
                return i;
            }
        }

        return -1;
    }

    private static ProjectileState Create(in FighterState owner, int ownerIndex, LineMap map, ProjectileSpawnDef def, int shot)
    {
        var (sin, cos) = SinCos(((shot - ((def.Count - 1) * 0.5f)) * def.SpreadAngleDeg) + owner.AimAngleDeg);
        var offsetS = def.OffsetS + (shot * def.SpacingStride % def.Count * def.SpacingS);
        var s = map.ClampS(owner.S + (owner.Facing * offsetS));
        return new ProjectileState
        {
            Active = true,
            Team = owner.Team,
            OwnerIndex = ownerIndex,
            AttackInstanceId = owner.AttackInstanceId,
            ShotIndex = shot,
            Kind = def.Kind,
            SourceMove = owner.ActiveMove,
            FiredInAir = !owner.Grounded,
            S = s,
            Y = owner.Y + def.OffsetY + map.GetTerrainShift(owner.S, s, owner.Y, owner.DepthLane),
            DepthLane = owner.DepthLane,
            VelS = owner.Facing * ((def.VelS * cos) - (def.VelY * sin)),
            VelY = (def.VelS * sin) + (def.VelY * cos),
            Gravity = def.Gravity,
            Facing = owner.Facing,
            LifeTicks = def.LifeTicks,
            HalfWidth = def.HalfWidth,
            HalfHeight = def.HalfHeight,
            Piercing = def.Piercing,
            MultiHitIntervalTicks = def.MultiHitIntervalTicks,
            BlastHalfWidth = def.BlastHalfWidth,
            BlastHalfHeight = def.BlastHalfHeight,
        };
    }

    /// <summary>
    /// ±45°の範囲の正弦と余弦。<see cref="MathF"/> の三角関数は実行環境で末尾の桁が変わり得るので、
    /// どの環境でも同じ結果になる四則演算だけの多項式で求める。
    /// </summary>
    private static (float Sin, float Cos) SinCos(float degrees)
    {
        var x = degrees * (MathF.PI / 180f);
        var x2 = x * x;
        return (x * (1f - (x2 / 6f * (1f - (x2 / 20f)))), 1f - (x2 / 2f * (1f - (x2 / 12f))));
    }
}
