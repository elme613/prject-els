namespace Els.Sim;

public sealed partial class MoveTable
{
    /// <summary>杖の技。Z は軽い殴り、X は矢より遅い代わりに判定が大きく、締めが爆発する火球。</summary>
    private static MoveDef[] CreateStaffMoves() =>
    [
        // --- 地上Z連携（殴り） ---
        new MoveDef
        {
            Id = MoveId.StaffZ1, Name = "杖Z1 ポコッ", TotalTicks = 22,
            ComboCancelStartTick = 11, DashCancelStartTick = 12,
            StepSpeed = 3f, StepStartTick = 1, StepEndTick = 6,
            NextZ = MoveId.StaffZ2, NextX = MoveId.StaffX1,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 9,
                OffsetS = 0.75f, OffsetY = 0.7f, Width = 1.4f, Height = 1.1f,
                Damage = 7, MpGain = 5f, KnockdownValue = 9f,
                HitstunTicks = 23, HitstopTicks = 3, KnockbackS = 2.2f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffZ2, Name = "杖Z2 ポコッ返し", TotalTicks = 23,
            ComboCancelStartTick = 12, DashCancelStartTick = 13, TurnCancelStartTick = 11,
            StepSpeed = 3.5f, StepStartTick = 1, StepEndTick = 7,
            NextZ = MoveId.StaffZ3, NextX = MoveId.StaffZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 10,
                OffsetS = 0.8f, OffsetY = 0.75f, Width = 1.5f, Height = 1.2f,
                Damage = 8, MpGain = 5f, KnockdownValue = 10f,
                HitstunTicks = 25, HitstopTicks = 3, KnockbackS = 2.4f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffZ3, Name = "杖Z3 くるっと叩き", TotalTicks = 27,
            ComboCancelStartTick = 14, DashCancelStartTick = 15, TurnCancelStartTick = 13,
            StepSpeed = 3.5f, StepStartTick = 2, StepEndTick = 9,
            NextZ = MoveId.StaffZ4, NextX = MoveId.StaffZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 12,
                OffsetS = 0.7f, OffsetY = 0.75f, Width = 2f, Height = 1.2f,
                Damage = 11, MpGain = 6f, KnockdownValue = 13f,
                HitstunTicks = 27, HitstopTicks = 4, KnockbackS = 2.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffZ4, Name = "杖Z4 魔力弾け", TotalTicks = 35,
            StepSpeed = 3.5f, StepStartTick = 3, StepEndTick = 9,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 16,
                OffsetS = 1.2f, OffsetY = 0.9f, Width = 2.2f, Height = 1.8f,
                Damage = 22, MpGain = 9f, KnockdownValue = 45f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 8.5f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffZZX, Name = "杖ZZX 振り上げ", TotalTicks = 30,
            JumpCancelStartTick = 16, DashCancelStartTick = 17,
            StepSpeed = 3.5f, StepStartTick = 2, StepEndTick = 8,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 13,
                OffsetS = 0.85f, OffsetY = 1f, Width = 1.6f, Height = 2f,
                Damage = 15, MpGain = 7f, KnockdownValue = 16f,
                HitstunTicks = 38, HitstopTicks = 6, KnockbackS = 2f, LaunchY = 13f,
            },
        },

        // --- 地上X連携（火球） ---
        new MoveDef
        {
            Id = MoveId.StaffX1, Name = "杖X1 ファイアボール", TotalTicks = 29, MpCost = 7.5f,
            ComboCancelStartTick = 15, DashCancelStartTick = 16,
            NextX = MoveId.StaffX2,
            RecoilVelS = 4f,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 14,
                Damage = 17, MpGain = 4f, KnockdownValue = 12f,
                HitstunTicks = 32, HitstopTicks = 5, KnockbackS = 2f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 11, LifeTicks = 40,
                OffsetS = 0.8f, OffsetY = 0.8f, VelS = 15f, HalfWidth = 0.32f, HalfHeight = 0.32f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffX2, Name = "杖X2 中ファイアボール", TotalTicks = 33, MpCost = 7.5f,
            ComboCancelStartTick = 18, DashCancelStartTick = 19,
            NextZ = MoveId.StaffXXZ, NextX = MoveId.StaffX3,
            RecoilVelS = 5f,
            Hitbox = new HitboxDef
            {
                StartTick = 13, EndTick = 16,
                Damage = 22, MpGain = 5f, KnockdownValue = 15f,
                HitstunTicks = 38, HitstopTicks = 7, KnockbackS = 2.4f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 13, LifeTicks = 40,
                OffsetS = 0.85f, OffsetY = 0.85f, VelS = 15f, HalfWidth = 0.46f, HalfHeight = 0.46f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffX3, Name = "杖X3 爆裂ファイアボール", TotalTicks = 46, MpCost = 10f,
            RecoilVelS = 8f,
            Hitbox = new HitboxDef
            {
                StartTick = 20, EndTick = 25,
                Damage = 36, MpGain = 9f, KnockdownValue = 50f,
                HitstunTicks = 38, HitstopTicks = 10, KnockbackS = 9.5f, LaunchY = 8.5f,
                ForceKnockdown = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.BigFireball, SpawnTick = 20, LifeTicks = 40,
                OffsetS = 1f, OffsetY = 0.95f, VelS = 15f, HalfWidth = 0.65f, HalfHeight = 0.65f,
                BlastHalfWidth = 1.6f, BlastHalfHeight = 1.4f,
            },
        },
        new MoveDef
        {
            // 火球を当てた間合いからでも届くよう、足元から炎を前へ長く噴き上げる。
            Id = MoveId.StaffXXZ, Name = "杖XXZ 炎の打ち上げ", TotalTicks = 38,
            JumpCancelStartTick = 19, DashCancelStartTick = 20,
            StepSpeed = 4f, StepStartTick = 2, StepEndTick = 8,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 17,
                OffsetS = 2f, OffsetY = 1.2f, Width = 3.6f, Height = 2.4f,
                Damage = 25, MpGain = 7f, KnockdownValue = 20f,
                HitstunTicks = 42, HitstopTicks = 7, KnockbackS = 1.2f, LaunchY = 14f,
            },
        },

        // --- ダッシュ攻撃 ---
        new MoveDef
        {
            Id = MoveId.StaffDashZ, Name = "杖→→Z 突きポコッ", TotalTicks = 25,
            ComboCancelStartTick = 13, DashCancelStartTick = 14,
            StepSpeed = 8.5f, StepStartTick = 1, StepEndTick = 8,
            NextZ = MoveId.StaffZ2, NextX = MoveId.StaffZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 10,
                OffsetS = 0.9f, OffsetY = 0.7f, Width = 1.6f, Height = 0.9f,
                Damage = 10, MpGain = 6f, KnockdownValue = 11f,
                HitstunTicks = 26, HitstopTicks = 4, KnockbackS = 2.6f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffDashX, Name = "杖→→X 高速ファイアボール", TotalTicks = 32, MpCost = 7.5f,
            StepSpeed = 7f, StepStartTick = 1, StepEndTick = 8,
            DashCancelStartTick = 17,
            RecoilVelS = 5f,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 13,
                Damage = 22, MpGain = 6f, KnockdownValue = 22f,
                HitstunTicks = 36, HitstopTicks = 7, KnockbackS = 5f, LaunchY = 7f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 10, LifeTicks = 25,
                OffsetS = 0.85f, OffsetY = 0.75f, VelS = 24f, HalfWidth = 0.42f, HalfHeight = 0.38f,
            },
        },

        // --- 空中攻撃 ---
        new MoveDef
        {
            Id = MoveId.StaffJumpZ, Name = "杖空中Z ポコッ", TotalTicks = 22,
            IsAirMove = true, CancelOnLanding = true,
            Hitbox = new HitboxDef
            {
                StartTick = 5, EndTick = 22,
                OffsetS = 0.65f, OffsetY = 0.55f, Width = 1.5f, Height = 1.5f,
                Damage = 9, MpGain = 5f, KnockdownValue = 9f,
                HitstunTicks = 24, HitstopTicks = 3, KnockbackS = 2f, LaunchY = 6.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffJumpX, Name = "杖空中X 水平ファイアボール", TotalTicks = 30, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 3f, AirOverrideVelY = 4f,
            RecoilVelS = 5f,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 30,
                Damage = 20, MpGain = 5f, KnockdownValue = 18f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 2.5f, LaunchY = 5.5f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 10, LifeTicks = 40,
                OffsetS = 0.6f, OffsetY = 0.5f, VelS = 15f, HalfWidth = 0.4f, HalfHeight = 0.4f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffDashJumpZ1, Name = "杖ダッシュ空中Z1 ポコッ", TotalTicks = 21,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 11,
            AirOverrideVelS = 5.4f, AirOverrideVelY = 6.6f,
            NextZ = MoveId.StaffDashJumpZ2,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 21,
                OffsetS = 0.75f, OffsetY = 0.45f, Width = 1.6f, Height = 1.6f,
                Damage = 8, MpGain = 5f, KnockdownValue = 9f,
                HitstunTicks = 25, HitstopTicks = 3, KnockbackS = 2.5f, LaunchY = 6.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffDashJumpZ2, Name = "杖ダッシュ空中Z2 ポコッ返し", TotalTicks = 21,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 11,
            AirOverrideVelS = 5.4f, AirOverrideVelY = 6.6f,
            NextZ = MoveId.StaffDashJumpZ3,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 21,
                OffsetS = 0.75f, OffsetY = 0.55f, Width = 1.7f, Height = 1.7f,
                Damage = 9, MpGain = 5f, KnockdownValue = 10f,
                HitstunTicks = 26, HitstopTicks = 3, KnockbackS = 2.7f, LaunchY = 7f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffDashJumpZ3, Name = "杖ダッシュ空中Z3 大ポコッ", TotalTicks = 30,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 5.4f, AirOverrideVelY = 7f,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 30,
                OffsetS = 0.9f, OffsetY = 0.65f, Width = 1.9f, Height = 1.9f,
                Damage = 19, MpGain = 9f, KnockdownValue = 40f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 9f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },
        // 撃つたびに反動で後ろ上へ跳ね、浮きながら3連射する。
        new MoveDef
        {
            Id = MoveId.StaffDashJumpX1, Name = "杖ダッシュ空中X1 空中火球", TotalTicks = 28, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 14,
            AirOverrideVelS = 3f, AirOverrideVelY = 4f,
            RecoilVelS = 3f, RecoilVelY = 6.5f,
            NextX = MoveId.StaffDashJumpX2,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 28,
                Damage = 16, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 38, HitstopTicks = 6, KnockbackS = 1f, LaunchY = 6f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 9, LifeTicks = 40,
                OffsetS = 0.7f, OffsetY = 0.45f, VelS = 15f, VelY = -15f, HalfWidth = 0.4f, HalfHeight = 0.4f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffDashJumpX2, Name = "杖ダッシュ空中X2 反動火球", TotalTicks = 28, MpCost = 7.5f,
            IsAirMove = true, CancelOnLanding = true, ComboCancelStartTick = 14,
            AirOverrideVelS = 1f, AirOverrideVelY = 3f,
            RecoilVelS = 3f, RecoilVelY = 6.5f,
            NextX = MoveId.StaffDashJumpX3,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 28,
                Damage = 17, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 38, HitstopTicks = 6, KnockbackS = 1f, LaunchY = 6f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.Fireball, SpawnTick = 9, LifeTicks = 40,
                OffsetS = 0.7f, OffsetY = 0.45f, VelS = 15f, VelY = -15f, HalfWidth = 0.4f, HalfHeight = 0.4f,
            },
        },

        new MoveDef
        {
            Id = MoveId.StaffDashJumpX3, Name = "杖ダッシュ空中X3 反動大火球", TotalTicks = 36, MpCost = 10f,
            IsAirMove = true, CancelOnLanding = true,
            AirOverrideVelS = 1f, AirOverrideVelY = 3f,
            RecoilVelS = 5f, RecoilVelY = 8f,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 36,
                Damage = 32, MpGain = 9f, KnockdownValue = 45f,
                HitstunTicks = 38, HitstopTicks = 9, KnockbackS = 9f, LaunchY = 8f,
                ForceKnockdown = true, KnockbackAwayFromAttacker = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.BigFireball, SpawnTick = 11, LifeTicks = 40,
                OffsetS = 0.8f, OffsetY = 0.5f, VelS = 15f, VelY = -15f, HalfWidth = 0.6f, HalfHeight = 0.6f,
                BlastHalfWidth = 1.5f, BlastHalfHeight = 1.3f,
            },
        },

        // --- スキル（弾は暗転が明けてから放つ） ---
        new MoveDef
        {
            Id = MoveId.StaffSkillTeleport, Name = "テレポート", TotalTicks = 12,
            IsSkill = true, IsSupport = true, InvincibleTicks = 8, TeleportDistance = 5f,
            Hitbox = new HitboxDef { StartTick = 1, EndTick = 1, OffsetY = 0.7f, Width = 1.6f, Height = 1.6f },
        },
        new MoveDef
        {
            Id = MoveId.StaffSkillManaPillar, Name = "マナピラー", TotalTicks = 48,
            IsSkill = true, IsSupport = true, InvincibleTicks = 48, SkillFreezeTicks = 18,
            AllyMpGainBuffTicks = 2700, AllyMpGainBuffRadius = 5f,
            Hitbox = new HitboxDef { StartTick = 24, EndTick = 34, OffsetY = 2.1f, Width = 3.2f, Height = 4.2f },
        },
        new MoveDef
        {
            Id = MoveId.StaffSkillMeteorDrop, Name = "メテオドロップ", TotalTicks = 58,
            IsSkill = true, InvincibleTicks = 58, SkillFreezeTicks = 20,

            // 暗転中に跳び上がり、頂点から隕石を投げ落とす。
            GroundLeapVelY = 14f, AirOverrideVelS = 0f, AirOverrideVelY = 9f,
            Hitbox = new HitboxDef
            {
                StartTick = 25, EndTick = 32,
                Damage = 98, KnockdownValue = 30f,
                HitstunTicks = 42, HitstopTicks = 8, TargetHitstopTicks = 30, KnockbackS = 4f, LaunchY = 12f,
                KnockbackAwayFromAttacker = true,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.MeteorOrb, SpawnTick = 25, LifeTicks = 90,
                OffsetS = 0.9f, OffsetY = 1.1f, VelS = 9f, VelY = -13f, Gravity = 12f, HalfWidth = 0.8f, HalfHeight = 0.8f,
                BlastHalfWidth = 2.9f, BlastHalfHeight = 2f,
            },
        },
        new MoveDef
        {
            Id = MoveId.StaffSkillGigaFlare, Name = "ギガフレア", TotalTicks = 78,
            IsSkill = true, InvincibleTicks = 78, SkillFreezeTicks = 26,

            // 大きな炎の球がゆっくり進みながら多段ヒットする。吹き飛ばさず、球の中に留めて削る。
            Hitbox = new HitboxDef
            {
                StartTick = 34, EndTick = 42,
                Damage = 55, KnockdownValue = 15f,
                HitstunTicks = 20, HitstopTicks = 9, TargetHitstopTicks = 6, KnockbackS = 2.5f, LaunchY = 3f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.GigaFlare, SpawnTick = 34, LifeTicks = 85,
                OffsetS = 1.7f, OffsetY = 1.6f, VelS = 11f, HalfWidth = 1.6f, HalfHeight = 1.55f,
                Piercing = true, MultiHitIntervalTicks = 8,
            },
        },
    ];
}
