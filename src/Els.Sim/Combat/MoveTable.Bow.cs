namespace Els.Sim;

public sealed partial class MoveTable
{
    /// <summary>
    /// 弓の技。Z は大剣より速くて軽い蹴り、X は離れて当てられる代わりに威力を抑えた矢。
    /// 矢を放つ技の <see cref="MoveDef.Hitbox"/> は当たったときの効果だけを表し、判定の位置と大きさは <see cref="MoveDef.Projectile"/> が持つ。
    /// </summary>
    private static MoveDef[] CreateBowMoves() =>
    [
        // --- 地上Z連携（蹴り） ---
        new MoveDef
        {
            Id = MoveId.BowZ1, Name = "弓Z1 前蹴り", TotalTicks = 21,
            ComboCancelStartTick = 11, DashCancelStartTick = 12,
            StepSpeed = 3.5f, StepStartTick = 1, StepEndTick = 6,
            NextZ = MoveId.BowZ2, NextX = MoveId.BowX1,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 9,
                OffsetS = 0.7f, OffsetY = 0.65f, Width = 1.3f, Height = 0.9f,
                Damage = 8, MpGain = 4f, KnockdownValue = 9f,
                HitstunTicks = 23, HitstopTicks = 4, KnockbackS = 2.3f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowZ2, Name = "弓Z2 回し蹴り", TotalTicks = 24,
            ComboCancelStartTick = 12, DashCancelStartTick = 13, TurnCancelStartTick = 11,
            StepSpeed = 4f, StepStartTick = 2, StepEndTick = 7,
            NextZ = MoveId.BowZ3, NextX = MoveId.BowZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 10,
                OffsetS = 0.75f, OffsetY = 0.8f, Width = 1.5f, Height = 1f,
                Damage = 10, MpGain = 4f, KnockdownValue = 10f,
                HitstunTicks = 25, HitstopTicks = 4, KnockbackS = 2.4f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowZ3, Name = "弓Z3 二段蹴り", TotalTicks = 30,
            ComboCancelStartTick = 18, DashCancelStartTick = 19, TurnCancelStartTick = 17,
            StepSpeed = 4f, StepStartTick = 2, StepEndTick = 12,
            NextZ = MoveId.BowZ4, NextX = MoveId.BowZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 7,
                OffsetS = 0.75f, OffsetY = 0.7f, Width = 1.4f, Height = 1f,
                Damage = 6, MpGain = 2f, KnockdownValue = 6f,
                HitstunTicks = 24, HitstopTicks = 3, KnockbackS = 2f,
            },
            SecondHitbox = new HitboxDef
            {
                StartTick = 12, EndTick = 15,
                OffsetS = 0.85f, OffsetY = 0.85f, Width = 1.6f, Height = 1.2f,
                Damage = 8, MpGain = 3f, KnockdownValue = 8f,
                HitstunTicks = 27, HitstopTicks = 5, KnockbackS = 2.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowZ4, Name = "弓Z4 サマーソルト", TotalTicks = 34,
            StepSpeed = 4.5f, StepStartTick = 3, StepEndTick = 10,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 15,
                OffsetS = 0.85f, OffsetY = 1f, Width = 1.8f, Height = 2f,
                Damage = 21, MpGain = 8f, KnockdownValue = 45f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 8f, LaunchY = 8.5f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowZZX, Name = "弓ZZX 蹴り上げ", TotalTicks = 29,
            JumpCancelStartTick = 15, DashCancelStartTick = 16,
            StepSpeed = 4f, StepStartTick = 2, StepEndTick = 8,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 12,
                OffsetS = 0.8f, OffsetY = 1f, Width = 1.5f, Height = 2f,
                Damage = 16, MpGain = 6f, KnockdownValue = 16f,
                HitstunTicks = 38, HitstopTicks = 6, KnockbackS = 2f, LaunchY = 13f,
            },
        },

        // --- 地上X連携（矢。通常技の矢の射程は VelS * LifeTicks / 60 = 5m に揃える） ---
        new MoveDef
        {
            Id = MoveId.BowX1, Name = "弓X1 速射", TotalTicks = 26, MpCost = 7.5f,
            ComboCancelStartTick = 13, DashCancelStartTick = 14,
            NextX = MoveId.BowX2,
            RecoilVelS = 4f,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 12,
                Damage = 14, MpGain = 4f, KnockdownValue = 10f,
                HitstunTicks = 28, HitstopTicks = 4, KnockbackS = 2.2f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Arrow, SpawnTick = 9, LifeTicks = 12,
                OffsetS = 0.55f, OffsetY = 0.8f, VelS = 25f, HalfWidth = 0.35f, HalfHeight = 0.18f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowX2, Name = "弓X2 強矢", TotalTicks = 31, MpCost = 7.5f,
            ComboCancelStartTick = 16, DashCancelStartTick = 17,
            NextZ = MoveId.BowXXZ, NextX = MoveId.BowX3,
            RecoilVelS = 5f,
            Hitbox = new HitboxDef
            {
                StartTick = 12, EndTick = 15,
                Damage = 18, MpGain = 5f, KnockdownValue = 14f,
                HitstunTicks = 34, HitstopTicks = 6, KnockbackS = 2.8f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 12, LifeTicks = 12,
                OffsetS = 0.55f, OffsetY = 0.8f, VelS = 25f, HalfWidth = 0.42f, HalfHeight = 0.24f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowX3, Name = "弓X3 パワーアロー", TotalTicks = 42, MpCost = 10f,
            RecoilVelS = 8f,
            Hitbox = new HitboxDef
            {
                StartTick = 18, EndTick = 22,
                Damage = 30, MpGain = 8f, KnockdownValue = 50f,
                HitstunTicks = 38, HitstopTicks = 9, KnockbackS = 11f, LaunchY = 8f,
                ForceKnockdown = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 18, LifeTicks = 10,
                OffsetS = 0.6f, OffsetY = 0.8f, VelS = 30f, HalfWidth = 0.6f, HalfHeight = 0.36f,
                Piercing = true,
            },
        },
        new MoveDef
        {
            // 強矢を当てた間合いからでも届くよう、蹴りではなく矢で打ち上げる。
            Id = MoveId.BowXXZ, Name = "弓XXZ 打ち上げ矢", TotalTicks = 38, MpCost = 10f,
            JumpCancelStartTick = 15, DashCancelStartTick = 16,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 15,
                Damage = 22, MpGain = 7f, KnockdownValue = 18f,
                HitstunTicks = 42, HitstopTicks = 7, KnockbackS = 1.5f, LaunchY = 14f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 11, LifeTicks = 12,
                OffsetS = 0.55f, OffsetY = 0.55f, VelS = 25f, VelY = 3f, HalfWidth = 0.42f, HalfHeight = 0.34f,
            },
        },

        // --- ダッシュ攻撃 ---
        new MoveDef
        {
            Id = MoveId.BowDashZ, Name = "弓→→Z 飛び蹴り", TotalTicks = 25,
            ComboCancelStartTick = 13, DashCancelStartTick = 14,
            StepSpeed = 9.5f, StepStartTick = 1, StepEndTick = 9,
            NextZ = MoveId.BowZ2, NextX = MoveId.BowZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 10,
                OffsetS = 0.8f, OffsetY = 0.65f, Width = 1.5f, Height = 1f,
                Damage = 11, MpGain = 5f, KnockdownValue = 11f,
                HitstunTicks = 26, HitstopTicks = 5, KnockbackS = 2.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowDashX, Name = "弓→→X すり抜け射撃", TotalTicks = 48, MpCost = 7.5f,
            StepSpeed = 12f, StepStartTick = 1, StepEndTick = 21,
            PassThrough = true,
            FlipFacingTick = 10,
            RecoilVelS = 5f,
            DashCancelStartTick = 38,
            Hitbox = new HitboxDef
            {
                StartTick = 30, EndTick = 33,
                Damage = 20, MpGain = 6f, KnockdownValue = 20f,
                HitstunTicks = 34, HitstopTicks = 6, KnockbackS = 6f, LaunchY = 6f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 30, LifeTicks = 10,
                OffsetS = 0.55f, OffsetY = 0.7f, VelS = 30f, HalfWidth = 0.42f, HalfHeight = 0.24f,
            },
        },

        // --- 空中攻撃 ---
        new MoveDef
        {
            Id = MoveId.BowJumpZ, Name = "弓空中Z 空中蹴り", TotalTicks = 21,
            IsAirMove = true, CancelOnLanding = true,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 21,
                OffsetS = 0.6f, OffsetY = 0.45f, Width = 1.4f, Height = 1.2f,
                Damage = 10, MpGain = 4f, KnockdownValue = 9f,
                HitstunTicks = 24, HitstopTicks = 4, KnockbackS = 2f, LaunchY = 6.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowJumpX, Name = "弓空中X 水平射撃", TotalTicks = 28, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 3f, AirOverrideVelY = 4f,
            RecoilVelS = 5f,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 28,
                Damage = 17, MpGain = 5f, KnockdownValue = 16f,
                HitstunTicks = 32, HitstopTicks = 6, KnockbackS = 2.5f, LaunchY = 5f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Arrow, SpawnTick = 9, LifeTicks = 12,
                OffsetS = 0.45f, OffsetY = 0.6f, VelS = 25f, HalfWidth = 0.32f, HalfHeight = 0.3f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowDashJumpZ1, Name = "弓ダッシュ空中Z1 飛び膝", TotalTicks = 21,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 10,
            AirOverrideVelS = 5.6f, AirOverrideVelY = 6.4f,
            NextZ = MoveId.BowDashJumpZ2,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 21,
                OffsetS = 0.7f, OffsetY = 0.45f, Width = 1.6f, Height = 1.5f,
                Damage = 9, MpGain = 4f, KnockdownValue = 9f,
                HitstunTicks = 25, HitstopTicks = 4, KnockbackS = 2.6f, LaunchY = 6.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowDashJumpZ2, Name = "弓ダッシュ空中Z2 旋風脚", TotalTicks = 21,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 10,
            AirOverrideVelS = 5.6f, AirOverrideVelY = 6.4f,
            NextZ = MoveId.BowDashJumpZ3,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 21,
                OffsetS = 0.7f, OffsetY = 0.55f, Width = 1.7f, Height = 1.6f,
                Damage = 11, MpGain = 5f, KnockdownValue = 10f,
                HitstunTicks = 26, HitstopTicks = 4, KnockbackS = 2.8f, LaunchY = 7f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowDashJumpZ3, Name = "弓ダッシュ空中Z3 踵落とし", TotalTicks = 29,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 5.6f, AirOverrideVelY = 6.8f,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 29,
                OffsetS = 0.8f, OffsetY = 0.6f, Width = 1.9f, Height = 1.9f,
                Damage = 20, MpGain = 8f, KnockdownValue = 40f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 9f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },
        // 撃つたびに反動で後ろ上へ跳ね、浮きながら3連射する。
        new MoveDef
        {
            Id = MoveId.BowDashJumpX1, Name = "弓ダッシュ空中X1 空中射撃", TotalTicks = 26, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 13,
            AirOverrideVelS = 3f, AirOverrideVelY = 4f,
            RecoilVelS = 3f, RecoilVelY = 6.5f,
            NextX = MoveId.BowDashJumpX2,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 26,
                Damage = 14, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 34, HitstopTicks = 5, KnockbackS = 1f, LaunchY = 6f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Arrow, SpawnTick = 8, LifeTicks = 12,
                OffsetS = 0.5f, OffsetY = 0.5f, VelS = 25f, VelY = -8f, HalfWidth = 0.35f, HalfHeight = 0.28f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowDashJumpX2, Name = "弓ダッシュ空中X2 反動連射", TotalTicks = 26, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 13,
            AirOverrideVelS = 1f, AirOverrideVelY = 3f,
            RecoilVelS = 3f, RecoilVelY = 6.5f,
            NextX = MoveId.BowDashJumpX3,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 26,
                Damage = 15, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 34, HitstopTicks = 5, KnockbackS = 1f, LaunchY = 6f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Arrow, SpawnTick = 8, LifeTicks = 12,
                OffsetS = 0.5f, OffsetY = 0.5f, VelS = 25f, VelY = -6f, HalfWidth = 0.35f, HalfHeight = 0.28f,
            },
        },

        new MoveDef
        {
            Id = MoveId.BowDashJumpX3, Name = "弓ダッシュ空中X3 反動強射", TotalTicks = 34, MpCost = 10f,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 1f, AirOverrideVelY = 3f,
            RecoilVelS = 5f, RecoilVelY = 8f,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 34,
                Damage = 28, MpGain = 8f, KnockdownValue = 45f,
                HitstunTicks = 38, HitstopTicks = 8, KnockbackS = 10f, LaunchY = 8f,
                ForceKnockdown = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 10, LifeTicks = 12,
                OffsetS = 0.5f, OffsetY = 0.5f, VelS = 25f, VelY = -5f, HalfWidth = 0.6f, HalfHeight = 0.42f,
            },
        },

        // --- スキル（矢は暗転が明けてから放つ） ---
        new MoveDef
        {
            Id = MoveId.BowSkillRailStinger, Name = "レールスティンガー", TotalTicks = 36,
            IsSkill = true, SuperArmorStartTick = 1, SuperArmorEndTick = 36,

            // ボタンを押している間は引き絞ったまま止まり、上下キーで狙いを変える。離すと次のティックに放つ。
            ChargeHoldTick = 13, MaxChargeTicks = 90, AimStepDeg = 1.5f, MaxAimDeg = 45f, PreserveChargeInertia = true,
            Hitbox = new HitboxDef
            {
                StartTick = 14, EndTick = 18,
                Damage = 38, KnockdownValue = 16f,
                HitstunTicks = 38, HitstopTicks = 7, KnockbackS = 4f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PowerArrow, SpawnTick = 14, LifeTicks = 30,
                OffsetS = 0.7f, OffsetY = 0.8f, VelS = 42f, HalfWidth = 0.9f, HalfHeight = 0.32f,
                Piercing = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowSkillAssaultKick, Name = "アサルトキック", TotalTicks = 46,
            IsSkill = true, InvincibleTicks = 46, SkillFreezeTicks = 18,

            // 暗転明けに低く跳んで突っ込む。当たったときだけ蹴り上げへ続く。
            GroundLeapStartTick = 20, GroundLeapVelY = 5.5f,
            StepSpeed = 12f, StepStartTick = 20, StepEndTick = 34,
            NextOnHit = MoveId.BowSkillAssaultKickFinish,
            Hitbox = new HitboxDef
            {
                StartTick = 21, EndTick = 34,
                OffsetS = 0.7f, OffsetY = 0.7f, Width = 1.8f, Height = 1.6f,
                Damage = 25, KnockdownValue = 8f,
                HitstunTicks = 40, HitstopTicks = 6, TargetHitstopTicks = 12, KnockbackS = 1f, LaunchY = 3f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowSkillAssaultKickFinish, Name = "アサルトキック 蹴り上げ", TotalTicks = 26,
            IsSkill = true, InvincibleTicks = 26,
            StepSpeed = 4f, StepStartTick = 1, StepEndTick = 6,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 15,
                OffsetS = 1f, OffsetY = 1.5f, Width = 2.8f, Height = 3f,
                Damage = 52, KnockdownValue = 20f,
                HitstunTicks = 46, HitstopTicks = 7, TargetHitstopTicks = 26, KnockbackS = 2.2f, LaunchY = 16f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowSkillArrowRain, Name = "アローレイン", TotalTicks = 62,
            IsSkill = true, InvincibleTicks = 62, SkillFreezeTicks = 20,
            AirOverrideVelS = 0f, AirOverrideVelY = 8f,
            Hitbox = new HitboxDef
            {
                StartTick = 24, EndTick = 57,
                Damage = 24, KnockdownValue = 7f,
                HitstunTicks = 40, HitstopTicks = 4, TargetHitstopTicks = 6, KnockbackS = 0.4f, LaunchY = 4.5f,
            },
            Projectile = new ProjectileSpawnDef
            {
                // 5 と 12 は互いに素なので、手前と奥へ交互に散りながら範囲を埋める。
                Kind = ProjectileKind.RainArrow, SpawnTick = 24, LifeTicks = 60, Count = 12, IntervalTicks = 3,
                OffsetS = 0.9f, OffsetY = 5.4f, SpacingS = 0.44f, SpacingStride = 5,
                VelS = 3f, VelY = -20f, Gravity = 10f, HalfWidth = 0.42f, HalfHeight = 0.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BowSkillPhoenixStrike, Name = "フェニックスストライク", TotalTicks = 74,
            IsSkill = true, InvincibleTicks = 74, SkillFreezeTicks = 26,
            Hitbox = new HitboxDef
            {
                StartTick = 32, EndTick = 38,
                Damage = 155, KnockdownValue = 60f,
                HitstunTicks = 44, HitstopTicks = 9, TargetHitstopTicks = 30, KnockbackS = 12f, LaunchY = 11f,
                ForceKnockdown = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.PhoenixArrow, SpawnTick = 32, LifeTicks = 60,
                OffsetS = 0.9f, OffsetY = 1.2f, VelS = 8.5f, HalfWidth = 1.95f, HalfHeight = 1.725f,
                Piercing = true,
            },
        },
    ];
}
