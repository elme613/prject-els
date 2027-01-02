namespace Els.Sim;

public static partial class SkillEvolutionTable
{
    /// <summary>弓のスキルの進化（すべて仮）。</summary>
    private static SkillEvolutionDef[] CreateBow() =>
    [
        // --- レールスティンガー ---
        new()
        {
            Id = SkillEvolution.BusterLance, MoveId = MoveId.BowSkillRailStinger, Secondary = Knight,
            Name = "バスターランス", DisplayName = "BUSTER LANCE",
            Description = "槍のように太い矢を放ち、射線上の敵をまとめて貫いて押し飛ばす。上下キーで角度が変わる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 62, KnockdownValue = 30f, HitstopTicks = 9, TargetHitstopTicks = 14, KnockbackS = 9f, LaunchY = 5f },
                Projectile = move.Projectile! with { Kind = ProjectileKind.LanceArrow, VelS = 36f, LifeTicks = 28, HalfWidth = 1.5f, HalfHeight = 0.7f },
            },
        },
        new()
        {
            Id = SkillEvolution.LightningStinger, MoveId = MoveId.BowSkillRailStinger, Secondary = Mage,
            Name = "ライトニングスティンガー", DisplayName = "LIGHTNING STINGER",
            Description = "雷をまとった矢を放つ。当たった場所で雷が爆発し、周りの敵も巻き込む。上下キーで角度が変わる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 52, HitstunTicks = 46, TargetHitstopTicks = 16, KnockbackS = 2f, LaunchY = 6f, KnockbackAwayFromAttacker = true },
                Projectile = move.Projectile! with { Kind = ProjectileKind.ThunderArrow, Piercing = false, BlastHalfWidth = 2.4f, BlastHalfHeight = 1.8f },
            },
        },
        new()
        {
            Id = SkillEvolution.HyperRailgun, MoveId = MoveId.BowSkillRailStinger, Secondary = Ranger,
            Name = "ハイパーレールガン", DisplayName = "HYPER RAILGUN",
            Description = "超高速の貫通矢を3連射する。上下キーで角度が変わる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 18, KnockdownValue = 6f, HitstopTicks = 3, TargetHitstopTicks = 4, KnockbackS = 1.5f },
                Projectile = move.Projectile! with { VelS = 58f, LifeTicks = 26, Count = 3, IntervalTicks = 4 },
            },
        },

        // --- アサルトキック ---
        new()
        {
            Id = SkillEvolution.BreakDrive, MoveId = MoveId.BowSkillAssaultKick, Secondary = Knight,
            Name = "ブレイクドライブ", DisplayName = "BREAK DRIVE",
            Description = "重い突撃蹴り。当たると蹴り上げと同時に、前方へ3段の衝撃波を走らせる。",
            Evolve = move => move with { StepSpeed = 14f, Hitbox = move.Hitbox with { Width = 2.4f, Height = 2f, Damage = 32 } },
            EvolveFollowUp = finish => finish with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.ShockwaveBurst, SpawnTick = 9, Count = 3, IntervalTicks = 6, LifeTicks = 9,
                    OffsetS = 1.4f, OffsetY = 1f, SpacingS = 1.8f, HalfWidth = 0.9f, HalfHeight = 1f, SizeGrowth = 0.25f,
                    Piercing = true,
                    Hitbox = finish.Hitbox with { Damage = 20, KnockdownValue = 8f, TargetHitstopTicks = 8, KnockbackS = 4f, LaunchY = 10f },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.FlareKick, MoveId = MoveId.BowSkillAssaultKick, Secondary = Mage,
            Name = "フレアキック", DisplayName = "FLARE KICK",
            Description = "炎の軌跡を残す突撃蹴り。当たると燃える脚の多段蹴りに続けて、爆発で打ち上げる。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.FlamePillar, SpawnTick = 21, Count = 4, IntervalTicks = 4, LifeTicks = 36,
                    OffsetY = 0.8f, HalfWidth = 0.55f, HalfHeight = 0.8f,
                    Piercing = true, MultiHitIntervalTicks = 12,
                    Hitbox = move.Hitbox with { Damage = 5, KnockdownValue = 2f, HitstunTicks = 20, TargetHitstopTicks = 3, LaunchY = 2f },
                },
            },
            EvolveFollowUp = finish => finish with
            {
                TotalTicks = 34,
                InvincibleTicks = 34,
                MeleeHitIntervalTicks = 4,
                Hitbox = finish.Hitbox with { EndTick = 16, Damage = 10, KnockdownValue = 4f, HitstopTicks = 2, TargetHitstopTicks = 5, KnockbackS = 0.5f, LaunchY = 4f },
                SecondHitbox = finish.Hitbox with { StartTick = 20, EndTick = 26, OffsetY = 1.8f, Width = 4.2f, Height = 4f, Damage = 42 },
            },
        },
        new()
        {
            Id = SkillEvolution.TwinAssault, MoveId = MoveId.BowSkillAssaultKick, Secondary = Ranger,
            Name = "ツインアサルト", DisplayName = "TWIN ASSAULT",
            Description = "すばやい突撃蹴り。当たると蹴り上げと同時に、敵を追う光の矢を5本放つ。",
            Evolve = move => move with { StepSpeed = 15f },
            EvolveFollowUp = finish => finish with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.StarShot, SpawnTick = 10, Count = 5, IntervalTicks = 2, LifeTicks = 90,
                    OffsetS = 0.3f, OffsetY = 1.3f, VelS = 11f, VelY = 9f, SpreadAngleDeg = 18f, HalfWidth = 0.35f, HalfHeight = 0.35f,
                    HomingDegPerTick = 10f,
                    Hitbox = finish.Hitbox with { Damage = 12, KnockdownValue = 3f, HitstopTicks = 2, TargetHitstopTicks = 4, KnockbackS = 0.8f, LaunchY = 5f },
                },
            },
        },

        // --- アローレイン ---
        new()
        {
            Id = SkillEvolution.SwordRain, MoveId = MoveId.BowSkillArrowRain, Secondary = Knight,
            Name = "ソードレイン", DisplayName = "SWORD RAIN",
            Description = "矢の代わりに重い剣を8本降らせる。剣は敵を貫き、地面に刺さると小さな衝撃波が出る。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 36, KnockdownValue = 12f, HitstopTicks = 5, TargetHitstopTicks = 10, KnockbackS = 1f, LaunchY = 6f },
                Projectile = move.Projectile! with
                {
                    Kind = ProjectileKind.FallingSword, Count = 8, IntervalTicks = 4, SpacingStride = 3,
                    OffsetS = 1f, OffsetY = 6.4f, SpacingS = 0.75f, VelS = 1.5f, VelY = -22f, HalfWidth = 0.5f, HalfHeight = 1f,
                    Piercing = true, BlastHalfWidth = 1.2f, BlastHalfHeight = 0.9f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.MeteorArrow, MoveId = MoveId.BowSkillArrowRain, Secondary = Mage,
            Name = "メテオアロー", DisplayName = "METEOR ARROW",
            Description = "燃える矢を8本降らせる。着弾すると爆発し、周りの敵も巻き込む。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 32, KnockdownValue = 9f, TargetHitstopTicks = 7, KnockbackS = 1.5f, LaunchY = 6f, KnockbackAwayFromAttacker = true },
                Projectile = move.Projectile! with
                {
                    Kind = ProjectileKind.MeteorArrow, Count = 8, IntervalTicks = 4, SpacingStride = 3,
                    SpacingS = 0.8f, BlastHalfWidth = 1.5f, BlastHalfHeight = 1.3f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.StardustRain, MoveId = MoveId.BowSkillArrowRain, Secondary = Ranger,
            Name = "スターダストレイン", DisplayName = "STARDUST RAIN",
            Description = "20個の星を広い範囲へ降らせる。星は近くの敵へ引き寄せられる。",
            Evolve = move => move with
            {
                TotalTicks = 70,
                InvincibleTicks = 70,
                Hitbox = move.Hitbox with { EndTick = 62, Damage = 10, KnockdownValue = 3f, TargetHitstopTicks = 4, LaunchY = 4f },
                Projectile = move.Projectile! with
                {
                    // 7 と 20 は互いに素なので、範囲の中へ散らして降らせる。
                    Kind = ProjectileKind.StarShot, Count = 20, IntervalTicks = 2, SpacingStride = 7,
                    SpacingS = 0.42f, VelS = 2f, VelY = -16f, Gravity = 0f, HalfWidth = 0.38f, HalfHeight = 0.38f, LifeTicks = 50,
                    HomingDegPerTick = 4f,
                },
            },
        },

        // --- フェニックスストライク ---
        new()
        {
            Id = SkillEvolution.PhoenixBlade, MoveId = MoveId.BowSkillPhoenixStrike, Secondary = Knight,
            Name = "フェニックスブレイド", DisplayName = "PHOENIX BLADE",
            Description = "さらに大きな不死鳥が、刃のような翼を広げて一気に駆け抜ける。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 195, KnockbackS = 15f },
                Projectile = move.Projectile! with { VelS = 17f, LifeTicks = 48, HalfWidth = 2.5f, HalfHeight = 2.3f, OffsetY = 1.6f },
            },
        },
        new()
        {
            Id = SkillEvolution.HellPhoenix, MoveId = MoveId.BowSkillPhoenixStrike, Secondary = Mage,
            Name = "ヘルフェニックス", DisplayName = "HELL PHOENIX",
            Description = "獄炎の不死鳥が敵を追いかけ、まとわりついて焼き続ける。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with
                {
                    Damage = 20, KnockdownValue = 5f, ForceKnockdown = false,
                    HitstunTicks = 30, TargetHitstopTicks = 6, KnockbackS = 0.5f, LaunchY = 3f,
                },
                Projectile = move.Projectile! with
                {
                    Kind = ProjectileKind.HellPhoenix, VelS = 9f, LifeTicks = 90, HalfWidth = 1.6f, HalfHeight = 1.45f,
                    MultiHitIntervalTicks = 9, HomingDegPerTick = 6f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.GodPhoenix, MoveId = MoveId.BowSkillPhoenixStrike, Secondary = Ranger,
            Name = "ゴッドフェニックス", DisplayName = "GOD PHOENIX",
            Description = "3羽の不死鳥を扇状に放ち、空も地上もまとめて貫く。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 70, KnockdownValue = 25f, TargetHitstopTicks = 12, KnockbackS = 9f },
                Projectile = move.Projectile! with { Count = 3, SpreadAngleDeg = 15f, VelS = 11f, HalfWidth = 1.5f, HalfHeight = 1.3f, OffsetY = 1.5f },
            },
        },
    ];

    /// <summary>杖のスキルの進化（すべて仮）。</summary>
    private static SkillEvolutionDef[] CreateStaff() =>
    [
        // --- テレポート ---
        new()
        {
            Id = SkillEvolution.BlinkSlash, MoveId = MoveId.StaffSkillTeleport, Secondary = Knight,
            Name = "ブリンクスラッシュ", DisplayName = "BLINK SLASH",
            Description = "瞬間移動した先で、周囲を斬り払う。空中でも出せる。",
            Evolve = move => move with
            {
                IsSupport = false,
                TotalTicks = 16,
                Hitbox = new HitboxDef
                {
                    StartTick = 2, EndTick = 8, OffsetY = 1f, Width = 4.4f, Height = 2.8f,
                    Damage = 26, KnockdownValue = 8f,
                    HitstunTicks = 30, HitstopTicks = 3, TargetHitstopTicks = 7, KnockbackS = 2.5f, LaunchY = 4f, KnockbackAwayFromAttacker = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.DimensionShift, MoveId = MoveId.StaffSkillTeleport, Secondary = Mage,
            Name = "ディメンションシフト", DisplayName = "DIMENSION SHIFT",
            Description = "8m先まで瞬間移動し、空間の歪みで周囲5mの敵を引き寄せて弾き飛ばす。空中でも出せる。",
            Evolve = move => move with
            {
                IsSupport = false,
                TotalTicks = 24,
                InvincibleTicks = 20,
                TeleportDistance = 8f,
                GravityField = new GravityFieldDef { StartTick = 1, EndTick = 13, Radius = 5f, PullSpeed = 16f },
                Hitbox = new HitboxDef
                {
                    StartTick = 14, EndTick = 18, OffsetY = 1.1f, Width = 4f, Height = 3f,
                    Damage = 22, KnockdownValue = 8f,
                    HitstunTicks = 32, HitstopTicks = 3, TargetHitstopTicks = 8, KnockbackS = 3f, LaunchY = 7f, KnockbackAwayFromAttacker = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.PhantomStep, MoveId = MoveId.StaffSkillTeleport, Secondary = Ranger,
            Name = "ファントムステップ", DisplayName = "PHANTOM STEP",
            Description = "瞬間移動した先から、敵を追う幻の矢を4本放つ。空中でも出せる。",
            Evolve = move => move with
            {
                IsSupport = false,
                TotalTicks = 14,
                Hitbox = new HitboxDef
                {
                    StartTick = 3, EndTick = 3,
                    Damage = 8, KnockdownValue = 2f, HitstunTicks = 22, HitstopTicks = 2, TargetHitstopTicks = 3, KnockbackS = 0.8f,
                },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.StarShot, SpawnTick = 3, Count = 4, LifeTicks = 90,
                    OffsetY = 1.1f, VelS = 12f, VelY = 5f, SpreadAngleDeg = 25f, HalfWidth = 0.35f, HalfHeight = 0.35f,
                    HomingDegPerTick = 10f,
                },
            },
        },

        // --- マナピラー ---
        new()
        {
            Id = SkillEvolution.WarcryPillar, MoveId = MoveId.StaffSkillManaPillar, Secondary = Knight,
            Name = "ウォークライピラー", DisplayName = "WARCRY PILLAR",
            Description = "MP回収量の増加に加えて、周囲の味方の与ダメージを20秒間、25%増やす。",
            Evolve = move => move with { AllyAttackBuffTicks = 20 * FighterSim.TicksPerSecond, AllyMpGainBuffRadius = 6f },
        },
        new()
        {
            Id = SkillEvolution.ManaSanctuary, MoveId = MoveId.StaffSkillManaPillar, Secondary = Mage,
            Name = "マナサンクチュアリ", DisplayName = "MANA SANCTUARY",
            Description = "半径10mの聖域を作る。MP回収量の増加が60秒に延び、味方のHPを最大値の10%回復する。",
            Evolve = move => move with { AllyMpGainBuffTicks = 60 * FighterSim.TicksPerSecond, AllyMpGainBuffRadius = 10f, AllyHealRatio = 0.1f },
        },
        new()
        {
            Id = SkillEvolution.ManaStorm, MoveId = MoveId.StaffSkillManaPillar, Secondary = Ranger,
            Name = "マナストーム", DisplayName = "MANA STORM",
            Description = "魔力の柱が嵐になり、周囲の敵に多段ヒットする。味方のMP回収量も増やす。",
            Evolve = move => move with
            {
                IsSupport = false,
                TotalTicks = 58,
                InvincibleTicks = 58,
                MeleeHitIntervalTicks = 5,
                Hitbox = move.Hitbox with
                {
                    EndTick = 48, Width = 6.4f, Height = 4.6f, OffsetY = 2.2f,
                    Damage = 16, KnockdownValue = 4f, HitstunTicks = 30, HitstopTicks = 1, TargetHitstopTicks = 4,
                    KnockbackS = 0.6f, LaunchY = 4f, KnockbackAwayFromAttacker = true,
                },
            },
        },

        // --- メテオドロップ ---
        new()
        {
            Id = SkillEvolution.GigantMeteor, MoveId = MoveId.StaffSkillMeteorDrop, Secondary = Knight,
            Name = "ギガントメテオ", DisplayName = "GIGANT METEOR",
            Description = "ひときわ巨大な隕石を1つ落とし、広い範囲を吹き飛ばす。空中でも出せる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 150, KnockdownValue = 60f, KnockbackS = 8f, LaunchY = 14f, ForceKnockdown = true },
                Projectile = move.Projectile! with
                {
                    OffsetS = 1.4f, OffsetY = 1.8f, HalfWidth = 1.5f, HalfHeight = 1.5f, BlastHalfWidth = 4.4f, BlastHalfHeight = 3f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.MeteorSwarm, MoveId = MoveId.StaffSkillMeteorDrop, Secondary = Mage,
            Name = "メテオスウォーム", DisplayName = "METEOR SWARM",
            Description = "6つの隕石を前方へ次々と落とし、一帯を焼き払う。空中でも出せる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { EndTick = 50, Damage = 36, KnockdownValue = 10f, TargetHitstopTicks = 8, KnockbackS = 2f, LaunchY = 7f },
                Projectile = move.Projectile! with
                {
                    Count = 6, IntervalTicks = 5, SpacingS = 0.9f, SpacingStride = 5,
                    HalfWidth = 0.55f, HalfHeight = 0.55f, BlastHalfWidth = 1.9f, BlastHalfHeight = 1.5f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.ShootingStar, MoveId = MoveId.StaffSkillMeteorDrop, Secondary = Ranger,
            Name = "シューティングスター", DisplayName = "SHOOTING STAR",
            Description = "敵を追う流れ星を5つ放つ。当たると小さく爆発する。空中でも出せる。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { EndTick = 40, Damage = 30, KnockdownValue = 8f, TargetHitstopTicks = 7, KnockbackS = 1.5f, LaunchY = 6f },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.StarShot, SpawnTick = 25, Count = 5, IntervalTicks = 3, LifeTicks = 100,
                    OffsetS = 0.9f, OffsetY = 1.3f, VelS = 13f, SpreadAngleDeg = 16f, HalfWidth = 0.55f, HalfHeight = 0.55f,
                    BlastHalfWidth = 1.2f, BlastHalfHeight = 1.1f, HomingDegPerTick = 8f,
                },
            },
        },

        // --- ギガフレア ---
        new()
        {
            Id = SkillEvolution.FlareBlade, MoveId = MoveId.StaffSkillGigaFlare, Secondary = Knight,
            Name = "フレアブレード", DisplayName = "FLARE BLADE",
            Description = "炎を巨大な剣に変えて撃ち出す。高速で貫きながら多段ヒットする。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 44, TargetHitstopTicks = 4, KnockbackS = 6f },
                Projectile = move.Projectile! with
                {
                    Kind = ProjectileKind.FlareBlade, VelS = 20f, LifeTicks = 55, HalfWidth = 2.4f, HalfHeight = 0.9f, MultiHitIntervalTicks = 4,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.SuperNova, MoveId = MoveId.StaffSkillGigaFlare, Secondary = Mage,
            Name = "スーパーノヴァ", DisplayName = "SUPER NOVA",
            Description = "ゆっくり進む超巨大な炎の球。敵を焼き続け、最後に大爆発する。",
            Evolve = move => move with
            {
                // 球と同じ速さで押し、最後の爆発まで球の中に留める。
                Hitbox = move.Hitbox with { Damage = 18, KnockdownValue = 4f, NeverKnockdown = true, HitstunTicks = 30, TargetHitstopTicks = 2, KnockbackS = 6.5f },
                Projectile = move.Projectile! with
                {
                    OffsetS = 2.2f, OffsetY = 2.1f, VelS = 6.5f, LifeTicks = 75, HalfWidth = 2.1f, HalfHeight = 2f, MultiHitIntervalTicks = 10,
                    BlastHalfWidth = 4.8f, BlastHalfHeight = 3.4f,
                    BlastHitbox = move.Hitbox with
                    {
                        Damage = 100, KnockdownValue = 50f, ForceKnockdown = true,
                        HitstunTicks = 42, TargetHitstopTicks = 24, KnockbackS = 9f, LaunchY = 13f, KnockbackAwayFromAttacker = true,
                    },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.HomingFlare, MoveId = MoveId.StaffSkillGigaFlare, Secondary = Ranger,
            Name = "ホーミングフレア", DisplayName = "HOMING FLARE",
            Description = "敵を追う炎の球を3つ放つ。当たると爆発し、周りの敵も巻き込む。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 62, KnockdownValue = 18f, HitstunTicks = 38, TargetHitstopTicks = 8, LaunchY = 7f, KnockbackAwayFromAttacker = true },
                Projectile = move.Projectile! with
                {
                    OffsetS = 1f, OffsetY = 1.5f, Count = 3, SpreadAngleDeg = 28f, VelS = 12f, LifeTicks = 110,
                    HalfWidth = 0.75f, HalfHeight = 0.75f, Piercing = false, MultiHitIntervalTicks = 0,
                    BlastHalfWidth = 1.8f, BlastHalfHeight = 1.6f, HomingDegPerTick = 7f,
                },
            },
        },
    ];
}
