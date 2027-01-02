namespace Els.Sim;

/// <summary>
/// 状態の全フィールドを順に混ぜる FNV-1a（32bit）。構造体の詰め物のバイトは値が定まらないので、メモリをそのまま読まずに1つずつ加える。
/// 状態の型にフィールドを足したら、ここにも足す（漏れはテストが検出する）。
/// </summary>
internal struct StateHasher
{
    private const uint OffsetBasis = 2166136261;
    private const uint Prime = 16777619;

    private uint _hash = OffsetBasis;

    public StateHasher()
    {
    }

    public readonly uint Value => _hash;

    public void Add(uint value)
    {
        for (var shift = 0; shift < 32; shift += 8)
        {
            _hash = (_hash ^ ((value >> shift) & 0xFF)) * Prime;
        }
    }

    public void Add(int value) => Add((uint)value);

    public void Add(float value) => Add(BitConverter.SingleToUInt32Bits(value));

    public void Add(bool value) => Add(value ? 1u : 0u);

    public void Add(in FighterState fighter)
    {
        Add(fighter.Tick);
        Add((uint)fighter.Team);
        Add(fighter.SpawnS);
        Add(fighter.SpawnY);
        Add(fighter.S);
        Add(fighter.Y);
        Add(fighter.VelS);
        Add(fighter.VelY);
        Add((uint)fighter.DepthLane);
        Add(fighter.Facing);
        Add(fighter.Grounded);
        Add((uint)fighter.Locomotion);
        Add(fighter.StateTicks);
        Add(fighter.LandingTimer);
        Add(fighter.DashMomentum);
        Add(fighter.SkillInertiaVelS);
        Add(fighter.AttackStepDir);
        Add(fighter.CanReverseJump);
        Add(fighter.AirJumpsUsed);
        Add((uint)fighter.PrevButtons);
        Add(fighter.MoveDir);
        Add(fighter.DoubleTapDir);
        Add(fighter.DoubleTapTimer);
        Add(fighter.DoubleTapReleased);
        Add(fighter.JumpBufferTimer);
        Add(fighter.CoyoteTimer);
        Add(fighter.DropThroughTimer);
        Add(fighter.DropThroughY);
        Add((uint)fighter.ActiveMove);
        Add(fighter.MoveTick);
        Add(fighter.MoveHitConnected);
        Add(fighter.AttackInstanceId);
        Add(fighter.AttackFastFalling);
        Add(fighter.MoveProjectileSuppressed);
        Add(fighter.AttackStartY);
        Add(fighter.MoveSuperArmor);
        Add(fighter.SuperArmorTimer);
        Add(fighter.ChargeTicks);
        Add(fighter.AimAngleDeg);
        Add(fighter.SkillCd0);
        Add(fighter.SkillCd1);
        Add(fighter.SkillCd2);
        Add(fighter.SkillCd3);
        Add((uint)fighter.SkillBufferButton);
        Add(fighter.SkillBufferTimer);
        Add((uint)fighter.AttackBufferButton);
        Add(fighter.AttackBufferTimer);
        Add(fighter.DashBufferDir);
        Add(fighter.DashBufferTimer);
        Add(fighter.Hp);
        Add(fighter.HitstopTimer);
        Add(fighter.HitstunTimer);
        Add(fighter.DownTimer);
        Add(fighter.WakeupTimer);
        Add(fighter.InvincibleTimer);
        Add(fighter.Kd);
        Add(fighter.KdResetTimer);
        Add(fighter.WillKnockdown);
        Add(fighter.SuperArmorDown);
        Add(fighter.BounceOnLanding);
        Add(fighter.RecentHits);
        Add(fighter.ComboCount);
        Add(fighter.ComboTimer);
        Add(fighter.Mp);
        Add(fighter.MpGainBuffTimer);
        Add(fighter.PendingLandingShockwave);
        Add(fighter.CounterTriggered);
        Add(fighter.PhantomBladeTimer);
        Add(fighter.AttackBuffTimer);
        Add(fighter.GravityFieldTicks);
        Add(fighter.GravityFieldS);
        Add(fighter.GravityFieldY);
        Add(fighter.MarkedTargets);
        Add(fighter.MeditationTicks);
        Add(fighter.TeleportBuffTimer);
        Add(fighter.CoreExposedTimer);
    }

    public void Add(in ProjectileState projectile)
    {
        Add(projectile.Active);
        Add((uint)projectile.Team);
        Add(projectile.OwnerIndex);
        Add(projectile.AttackInstanceId);
        Add(projectile.ShotIndex);
        Add((uint)projectile.Kind);
        Add((uint)projectile.SourceMove);
        Add(projectile.FiredInAir);
        Add(projectile.S);
        Add(projectile.Y);
        Add((uint)projectile.DepthLane);
        Add(projectile.VelS);
        Add(projectile.VelY);
        Add(projectile.Gravity);
        Add(projectile.Facing);
        Add(projectile.LifeTicks);
        Add(projectile.HalfWidth);
        Add(projectile.HalfHeight);
        Add(projectile.Piercing);
        Add(projectile.BlastHalfWidth);
        Add(projectile.BlastHalfHeight);
        Add(projectile.HitTargets);
        Add(projectile.MultiHitIntervalTicks);
        Add(projectile.HitResetTimer);
        Add(projectile.Homing);
    }

    public void Add(in EnemyAiState ai)
    {
        Add(ai.AttackCooldown);
        Add(ai.AttackCount);
        Add(ai.ApproachTicks);
        Add(ai.DashStep);
        Add(ai.Alerted);
    }

    public void Add(in BossAiState ai)
    {
        Add(ai.AttackCooldown);
        Add(ai.AttackCount);
        Add(ai.DashStep);
        Add(ai.Retaliating);
    }

    public void Add(in StageHazard hazard)
    {
        Add((uint)hazard.Kind);
        Add(hazard.S);
        Add(hazard.HalfWidth);
        Add(hazard.TopY);
        Add(hazard.Ticks);
        Add(hazard.WindupTicks);
        Add(hazard.ActiveTicks);
        Add(hazard.HasHit);
    }

    public void Add(in StageGimmickState gimmick)
    {
        Add(gimmick.Timer);
        Add(gimmick.Count);
        Add(gimmick.IsRunning);
        Add(gimmick.PlayerWasHit);
    }

    public void Add(in WorldState world)
    {
        Add(world.SkillFreezeTicks);
        Add(world.SkillFreezeOwnerIndex);
        Add((uint)world.SkillFreezeMove);
        Add(world.ZeroCooldowns);
        Add(world.InfiniteHpMp);
    }

    public void Add(in DungeonState dungeon)
    {
        Add((uint)dungeon.Phase);
        Add(dungeon.PhaseTicks);
        Add(dungeon.ElapsedTicks);
        Add(dungeon.ActiveMinS);
        Add(dungeon.ActiveMaxS);
        Add(dungeon.WaveEnemiesAlive);
        Add(dungeon.TotalEnemiesDefeated);
        Add(dungeon.MaxCombo);
        Add(dungeon.DamageTaken);
        Add(dungeon.IsBossEnraged);
        Add((uint)dungeon.Rank);
    }

    public void Add(in RunState run)
    {
        Add(run.Seed);
        Add((uint)run.Phase);
        Add((uint)run.SubPhase);
        Add((uint)run.WorldId);
        Add(run.Chapter);
        Add(run.Stage);
        Add(run.IsAreaBoss);
        Add((uint)run.Node);
        Add((uint)run.NodeLane);
        Add(run.RouteCount);
        Add((uint)run.Route0);
        Add((uint)run.Route1);
        Add((uint)run.Route2);
        Add((uint)run.RouteLane0);
        Add((uint)run.RouteLane1);
        Add((uint)run.RouteLane2);
        Add((uint)run.VisitedLanes);
        Add((uint)(run.VisitedLanes >> 32));
        Add(run.BonusShards);
        Add(run.Coins);
        Add(run.PhaseTicks);
        Add(run.ElapsedTicks);
        Add(run.ActiveMinS);
        Add(run.ActiveMaxS);
        Add(run.EnemiesAlive);
        Add(run.TotalEnemiesDefeated);
        Add(run.MaxCombo);
        Add(run.DamageTaken);
        Add(run.IsBossEnraged);
        Add((uint)run.Rank);
        Add((uint)run.Cards.Packed);
        Add((uint)(run.Cards.Packed >> 32));
        Add(run.RerollsLeft);
        Add(run.RerollsUsed);
        Add((uint)run.Draft0);
        Add((uint)run.Draft1);
        Add((uint)run.Draft2);
        Add((uint)run.DraftSkill0);
        Add((uint)run.DraftSkill1);
        Add((uint)run.DraftSkill2);
        Add((uint)run.UnlockedSkillsMask);
        Add(run.SkillSlots.Packed);
        Add((uint)run.SecondaryClass);
        Add((uint)run.SkillLevel0);
        Add((uint)run.SkillLevel1);
        Add((uint)run.SkillLevel2);
        Add((uint)run.SkillLevel3);
        Add(run.RestActionUsed);
        Add((uint)run.ShopPurchasedMask);
        Add((uint)run.ShopEntryCards.Packed);
        Add((uint)(run.ShopEntryCards.Packed >> 32));
        Add(run.ShopEntrySkillLevels);
        Add((uint)run.ShopEntryUnlockedSkillsMask);
        Add(run.ShopEntrySkillSlots.Packed);
    }

    public void Add(in PvpState pvp)
    {
        Add((uint)pvp.Phase);
        Add(pvp.PhaseTicks);
        Add(pvp.ElapsedTicks);
        Add(pvp.WinnerTeam);
        Add(pvp.WinnerPlayerIndex);
    }

    private void Add(in HitHistory history)
    {
        Add(history.Slot0);
        Add(history.Slot1);
        Add(history.Slot2);
        Add(history.Slot3);
        Add(history.Slot4);
        Add(history.Slot5);
        Add(history.Slot6);
        Add(history.Slot7);
        Add(history.Slot8);
        Add(history.Slot9);
        Add(history.Slot10);
        Add(history.Slot11);
        Add(history.Slot12);
        Add(history.Slot13);
        Add(history.Slot14);
        Add(history.Slot15);
        Add(history.Slot16);
        Add(history.Slot17);
        Add(history.Slot18);
        Add(history.Slot19);
    }

    private void Add(in HitRecord record)
    {
        Add(record.AttackerIndex);
        Add(record.AttackInstanceId);
        Add(record.HitIndex);
    }
}
