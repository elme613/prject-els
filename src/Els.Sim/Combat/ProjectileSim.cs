namespace Els.Sim;

/// <summary>飛び道具の発射と移動。当たりは <see cref="CombatWorld"/> が解決する。</summary>
internal static class ProjectileSim
{
    /// <summary>追尾する弾が敵を見つけられる距離(m)。</summary>
    private const float HomingRange = 16f;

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

            if (def is { VelS: 0f, VelY: 0f } && IsOutside(owner, map, def, shot))
            {
                // その場に立つ柱は、壁の向こうの分を壁際へ重ねずに出さない。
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

    /// <summary>追尾する弾の向きを、最も近い生存敵の方へ少しだけ変える。速さは変えず、敵がいなければそのまま飛ぶ。</summary>
    /// <returns>追っている相手のいる側（+1 = s の増加方向）。追っていなければ 0。</returns>
    public static int Steer(ref ProjectileState projectile, ReadOnlySpan<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map)
    {
        var target = projectile.Homing > 0f ? FindHomingTarget(projectile, fighters, specs, map) : -1;
        if (target < 0)
        {
            return 0;
        }

        var (toS, toY) = GetOffset(projectile, fighters[target], specs[target]);
        var side = toS < 0f ? -1 : 1;
        var distance = MathF.Sqrt((toS * toS) + (toY * toY));
        var speed = MathF.Sqrt((projectile.VelS * projectile.VelS) + (projectile.VelY * projectile.VelY));
        if (distance < 0.01f || speed < 0.01f)
        {
            return side;
        }

        var (dirS, dirY) = (projectile.VelS / speed, projectile.VelY / speed);
        (toS, toY) = (toS / distance, toY / distance);
        var (sin, cos) = SinCos(projectile.Homing);
        if ((dirS * toS) + (dirY * toY) >= cos)
        {
            (dirS, dirY) = (toS, toY);
        }
        else
        {
            // 敵のいる側へ回る。真後ろなら上から回り込む。
            var cross = (dirS * toY) - (dirY * toS);
            sin = cross > 0f || (cross == 0f && dirS >= 0f) ? sin : -sin;
            (dirS, dirY) = ((dirS * cos) - (dirY * sin), (dirS * sin) + (dirY * cos));
        }

        projectile.VelS = dirS * speed;
        projectile.VelY = dirY * speed;
        projectile.Facing = projectile.VelS < 0f ? -1 : 1;
        return side;
    }

    /// <summary>追尾する相手。撃破された敵と、当たらない無敵中の敵は追わない。同じ相手に1回しか当たらない弾は、まだ当てていない敵だけを追う。いなければ -1。</summary>
    private static int FindHomingTarget(
        in ProjectileState projectile, ReadOnlySpan<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map)
    {
        var nearest = -1;
        var nearestDistance = HomingRange * HomingRange;
        for (var i = 0; i < fighters.Length; i++)
        {
            if (fighters[i].Team == projectile.Team
                || fighters[i].IsInvincible
                || (projectile.MultiHitIntervalTicks == 0 && projectile.HasHit(i))
                || !map.AreDepthsAligned(projectile.S, projectile.DepthLane, fighters[i].S, fighters[i].DepthLane))
            {
                continue;
            }

            var (ds, dy) = GetOffset(projectile, fighters[i], specs[i]);
            var distance = (ds * ds) + (dy * dy);
            if (distance < nearestDistance)
            {
                nearest = i;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    /// <summary>弾から相手の体の中心までのずれ。</summary>
    private static (float S, float Y) GetOffset(in ProjectileState projectile, in FighterState target, FighterSpec spec) =>
        (target.S - projectile.S, target.Y + (spec.HurtboxHeight * 0.5f) - projectile.Y);

    /// <summary>1ティック移動する。</summary>
    /// <param name="homingSide"><see cref="Steer"/> の結果。敵を追っている間は、床に触れても止まらずに床を滑る。</param>
    /// <returns>壁か床に触れたら true。位置は触れた所で止める。</returns>
    public static bool Move(ref ProjectileState projectile, LineMap map, int homingSide = 0)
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
        if (hitsFloor && homingSide != 0)
        {
            // 速さを保ったまま、床のすぐ上を滑る。ほぼ真下へ落ちてきたときは、敵のいる側へ滑る。
            projectile.Facing = MathF.Abs(projectile.VelS) < MathF.Abs(projectile.VelY) ? homingSide : projectile.Facing;
            projectile.VelS = projectile.Facing * MathF.Sqrt((projectile.VelS * projectile.VelS) + (projectile.VelY * projectile.VelY));
            projectile.VelY = 0f;
            projectile.Y = floorY + projectile.HalfHeight;
            hitsFloor = false;
        }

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

    /// <summary>ステージの範囲に収める前の発射位置。</summary>
    private static float GetSpawnS(in FighterState owner, ProjectileSpawnDef def, int shot) =>
        owner.S + (owner.Facing * (def.OffsetS + (GetOrder(def, shot) * def.SpacingS)));

    /// <summary>並べる順番（0始まり）。</summary>
    private static int GetOrder(ProjectileSpawnDef def, int shot) => shot * def.SpacingStride % def.Count;

    private static bool IsOutside(in FighterState owner, LineMap map, ProjectileSpawnDef def, int shot)
    {
        var s = GetSpawnS(owner, def, shot);
        return map.ClampS(s) != s;
    }

    private static ProjectileState Create(in FighterState owner, int ownerIndex, LineMap map, ProjectileSpawnDef def, int shot)
    {
        var (sin, cos) = SinCos(((shot - ((def.Count - 1) * 0.5f)) * def.SpreadAngleDeg) + owner.AimAngleDeg);
        var s = map.ClampS(GetSpawnS(owner, def, shot));
        var size = 1f + (shot * def.SizeGrowth);
        var offsetY = (def.OffsetY * size) + (GetOrder(def, shot) * def.SpacingY);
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
            Y = owner.Y + offsetY + map.GetTerrainShift(owner.S, s, owner.Y, owner.DepthLane),
            DepthLane = owner.DepthLane,
            VelS = owner.Facing * ((def.VelS * cos) - (def.VelY * sin)),
            VelY = (def.VelS * sin) + (def.VelY * cos),
            Gravity = def.Gravity,
            Facing = owner.Facing,
            LifeTicks = def.LifeTicks,
            HalfWidth = def.HalfWidth * size,
            HalfHeight = def.HalfHeight * size,
            Piercing = def.Piercing,
            MultiHitIntervalTicks = def.MultiHitIntervalTicks,
            BlastHalfWidth = def.BlastHalfWidth,
            BlastHalfHeight = def.BlastHalfHeight,
            Homing = def.HomingDegPerTick,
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
