namespace Els.Sim;

/// <summary>
/// 転職で選んだ2つ目の職業ごとの、スキルの進化の一覧。大剣のパワースラッシュ・グランドクロス・パワーゲイザーは仕様で決まった内容、
/// それ以外は仮の内容で、名前・説明・性能はここだけを直せば変えられる。
/// 技の性質は元の <see cref="MoveDef"/> からの差分で書くので、発生や消費MPなど、書いていない値は元のスキルと同じになる。
/// </summary>
public static partial class SkillEvolutionTable
{
    private const WeaponKind Knight = WeaponKind.Greatsword;
    private const WeaponKind Mage = WeaponKind.Staff;
    private const WeaponKind Ranger = WeaponKind.Bow;

    private static readonly SkillEvolutionDef[] Defs =
    [
        .. CreateGreatsword(),
        .. CreateBow(),
        .. CreateStaff(),
    ];

    public static IReadOnlyList<SkillEvolutionDef> All { get; } = Array.AsReadOnly(Defs);

    /// <summary>進化の定義を探す。スキルでなければ null。</summary>
    /// <param name="secondary">転職で選ぶ2つ目の職業の武器。</param>
    public static SkillEvolutionDef? Find(MoveId skill, WeaponKind secondary) =>
        Array.Find(Defs, d => d.MoveId == skill && d.Secondary == secondary);

    private static SkillEvolutionDef[] CreateGreatsword() =>
    [
        // --- パワースラッシュ ---
        new()
        {
            Id = SkillEvolution.ArmageddonBlade, MoveId = MoveId.SkillArmageddonBlade, Secondary = Knight,
            Name = "アルマゲドンブレード", DisplayName = "ARMAGEDDON BLADE",
            Description = "巨大な幻影の剣を15秒間纏う。その間、通常攻撃と近接斬撃の届く距離・判定の大きさ・与ダメージが増える。",
            Evolve = move => move with { PhantomBladeTicks = 15 * FighterSim.TicksPerSecond },
        },
        new()
        {
            Id = SkillEvolution.BigBangBlade, MoveId = MoveId.SkillArmageddonBlade, Secondary = Mage,
            Name = "ビッグバンブレード", DisplayName = "BIG BANG BLADE",
            Description = "巨大な剣を空から叩き落とす。落ちる剣と、突き刺さった後の爆発が多段ヒットする。",
            Evolve = move => move with
            {
                // 剣は57f前後に地面へ届く。続く爆発は、近接の判定として前方に出す。
                KeepsMeleeHitbox = true,
                MeleeHitIntervalTicks = 5,
                Hitbox = move.Hitbox with
                {
                    StartTick = 57, EndTick = 71, OffsetS = 3.4f, OffsetY = 1.9f, Width = 6.4f, Height = 4.2f,
                    Damage = 25, KnockdownValue = 5f, NeverKnockdown = true,
                    HitstopTicks = 2, TargetHitstopTicks = 5, KnockbackS = 0f, LaunchY = 3f,
                },
                SecondHitbox = move.Hitbox with
                {
                    StartTick = 76, EndTick = 82, OffsetS = 3.4f, OffsetY = 2.4f, Width = 7.4f, Height = 5.2f,
                    Damage = 85, ForceKnockdown = true,
                },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.GiantSword, SpawnTick = 36, LifeTicks = 60,
                    OffsetS = 3.4f, OffsetY = 9.5f, VelY = -27f, HalfWidth = 1.7f, HalfHeight = 3f,
                    Piercing = true, MultiHitIntervalTicks = 4,
                    Hitbox = move.Hitbox with
                    {
                        Damage = 15, KnockdownValue = 4f, NeverKnockdown = true,
                        HitstopTicks = 2, TargetHitstopTicks = 4, KnockbackS = 0f, LaunchY = 0f,
                    },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.BladeRain, MoveId = MoveId.SkillArmageddonBlade, Secondary = Ranger,
            Name = "ブレードレイン", DisplayName = "BLADE RAIN",
            Description = "背後に浮かべた16本の剣を、前方へ次々と撃ち出す。剣は敵を貫く。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with
                {
                    StartTick = 38, EndTick = 68,
                    Damage = 15, KnockdownValue = 4f,
                    HitstunTicks = 34, HitstopTicks = 2, TargetHitstopTicks = 4, KnockbackS = 1.2f, LaunchY = 0f,
                },
                Projectile = new ProjectileSpawnDef
                {
                    // 7 と 16 は互いに素なので、高さを散らしながら撃つ。
                    Kind = ProjectileKind.SwordShot, SpawnTick = 38, Count = 16, IntervalTicks = 2, LifeTicks = 38,
                    OffsetS = -0.5f, OffsetY = 0.4f, SpacingY = 0.09f, SpacingStride = 7,
                    VelS = 26f, HalfWidth = 0.6f, HalfHeight = 0.22f,
                    Piercing = true,
                },
            },
        },

        // --- グランドクロス ---
        new()
        {
            Id = SkillEvolution.GiganticSlash, MoveId = MoveId.SkillGrandCross, Secondary = Knight,
            Name = "ギガンティックスラッシュ", DisplayName = "GIGANTIC SLASH",
            Description = "2撃目で剣が巨大化し、前方へ3段階の衝撃波を走らせる。",
            Evolve = move => move with
            {
                TotalTicks = 132,
                InvincibleTicks = 132,
                KeepsMeleeHitbox = true,
                SecondHitbox = move.SecondHitbox!.Value with { OffsetS = 2.6f, OffsetY = 2.2f, Width = 8f, Height = 5f, Damage = 115 },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.ShockwaveBurst, SpawnTick = 103, Count = 3, IntervalTicks = 9, LifeTicks = 9,
                    OffsetS = 2.6f, OffsetY = 1.3f, SpacingS = 3f, HalfWidth = 1.4f, HalfHeight = 1.3f, SizeGrowth = 0.3f,
                    Piercing = true,
                    Hitbox = move.SecondHitbox!.Value with { Damage = 40, TargetHitstopTicks = 8, KnockbackS = 6f, LaunchY = 10f },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.GalaxyNova, MoveId = MoveId.SkillGrandCross, Secondary = Mage,
            Name = "ギャラクシーノヴァ", DisplayName = "GALAXY NOVA",
            Description = "1撃目で半径10mの重力場を作って敵を引き寄せ、2撃目で解き放って大爆発させる。",
            Evolve = move => move with
            {
                GravityField = new GravityFieldDef { StartTick = 36, EndTick = 99, OffsetS = 1.5f, Radius = 10f, PullSpeed = 12f },
                Hitbox = move.Hitbox with { Damage = 45 },
                SecondHitbox = move.SecondHitbox!.Value with
                {
                    EndTick = 108, OffsetS = 1.5f, OffsetY = 2.4f, Width = 14f, Height = 8f,
                    Damage = 145, KnockbackS = 9f, LaunchY = 14f, KnockbackAwayFromAttacker = true, ForceKnockdown = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.SwordBuster, MoveId = MoveId.SkillGrandCross, Secondary = Ranger,
            Name = "ソードバスター", DisplayName = "SWORD BUSTER",
            Description = "1撃目で前方10mの敵全員へ矢を放ってマークし、2撃目でマークした全員に必ず当たる斬撃を浴びせる。",
            Evolve = move => move with
            {
                MarkRange = 10f,
                Hitbox = move.Hitbox with { Damage = 40, KnockbackS = 0f },
                SecondHitbox = move.SecondHitbox!.Value with { Damage = 135 },
            },
        },

        // --- パワーゲイザー ---
        new()
        {
            Id = SkillEvolution.SwordWave, MoveId = MoveId.SkillTripleGeyser, Secondary = Knight,
            Name = "ソードウェーブ", DisplayName = "SWORD WAVE",
            Description = "敵を貫いて進む、大きな衝撃波を前方へ放つ。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with
                {
                    Damage = 125, KnockdownValue = 35f,
                    HitstunTicks = 42, HitstopTicks = 8, TargetHitstopTicks = 20, KnockbackS = 8f, LaunchY = 10f,
                },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.CrescentWave, SpawnTick = 26, LifeTicks = 62,
                    OffsetS = 1.4f, OffsetY = 1.7f, VelS = 16f, HalfWidth = 1.3f, HalfHeight = 1.7f,
                    Piercing = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.InfinitySword, MoveId = MoveId.SkillTripleGeyser, Secondary = Mage,
            Name = "インフィニティソード", DisplayName = "INFINITY SWORD",
            Description = "前方の地面から、7本の剣の柱を次々と突き出す。柱は多段ヒットする。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 16, KnockdownValue = 5f },
                Projectile = move.Projectile! with
                {
                    Kind = ProjectileKind.SwordPillar, Count = 7, IntervalTicks = 3, LifeTicks = 32,
                    OffsetS = 1.4f, OffsetY = 1.7f, SpacingS = 1.3f, HalfWidth = 0.7f, HalfHeight = 1.7f,
                    MultiHitIntervalTicks = 9,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.BladeDance, MoveId = MoveId.SkillTripleGeyser, Secondary = Ranger,
            Name = "ブレードダンス", DisplayName = "BLADE DANCE",
            Description = "最も近い敵をどこまでも追いかける斬撃を、6つ放つ。",
            Evolve = move => move with
            {
                Hitbox = move.Hitbox with { Damage = 25, KnockdownValue = 7f, TargetHitstopTicks = 6, KnockbackS = 1f, LaunchY = 4f },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.HomingSlash, SpawnTick = 26, Count = 6, IntervalTicks = 4, LifeTicks = 90,
                    OffsetS = 0.8f, OffsetY = 1.2f, VelS = 14f, SpreadAngleDeg = 18f, HalfWidth = 0.55f, HalfHeight = 0.45f,
                    HomingDegPerTick = 10f,
                },
            },
        },

        // --- ソニックラッシュ（仮） ---
        new()
        {
            Id = SkillEvolution.SonicBurst, MoveId = MoveId.SkillRush, Secondary = Knight,
            Name = "ソニックバースト", DisplayName = "SONIC BURST",
            Description = "突進の終わりに足元で衝撃波を爆発させ、駆け抜けた後の敵も吹き飛ばす。",
            Evolve = move => move with
            {
                TotalTicks = 38,
                SuperArmorEndTick = 38,
                SecondHitbox = move.Hitbox with
                {
                    StartTick = 22, EndTick = 28, OffsetS = 0f, OffsetY = 1.1f, Width = 5.6f, Height = 2.8f,
                    Damage = 28, KnockbackS = 6f, LaunchY = 7f, KnockbackAwayFromAttacker = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.FlameRush, MoveId = MoveId.SkillRush, Secondary = Mage,
            Name = "フレイムラッシュ", DisplayName = "FLAME RUSH",
            Description = "炎をまとって突進し、多段ヒットで斬り抜ける。通った跡には炎の柱が残る。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                MeleeHitIntervalTicks = 4,
                Hitbox = move.Hitbox with { Damage = 13, KnockdownValue = 5f, HitstopTicks = 2, TargetHitstopTicks = 5, KnockbackS = 1f },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.FlamePillar, SpawnTick = 8, Count = 4, IntervalTicks = 4, LifeTicks = 40,
                    OffsetY = 0.9f, HalfWidth = 0.6f, HalfHeight = 0.9f,
                    Piercing = true, MultiHitIntervalTicks = 18,
                    Hitbox = move.Hitbox with { Damage = 4, KnockdownValue = 3f, HitstunTicks = 18, TargetHitstopTicks = 3, KnockbackS = 0.5f },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.GaleRush, MoveId = MoveId.SkillRush, Secondary = Ranger,
            Name = "ゲイルラッシュ", DisplayName = "GALE RUSH",
            Description = "斬り抜けた勢いのまま、敵を貫く風の斬撃を前方へ飛ばす。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.CrescentWave, SpawnTick = 20, LifeTicks = 32,
                    OffsetS = 0.8f, OffsetY = 0.9f, VelS = 22f, HalfWidth = 0.7f, HalfHeight = 0.85f,
                    Piercing = true,
                    Hitbox = move.Hitbox with { Damage = 24 },
                },
            },
        },

        // --- ライジングスラッシュ（仮） ---
        new()
        {
            Id = SkillEvolution.DragonRise, MoveId = MoveId.SkillRising, Secondary = Knight,
            Name = "ドラゴンライズ", DisplayName = "DRAGON RISE",
            Description = "昇竜のような2段の斬り上げ。2段目は巨大な判定で、空高く打ち上げる。",
            Evolve = move => move with
            {
                TotalTicks = 58,
                InvincibleTicks = 58,
                Hitbox = move.Hitbox with { EndTick = 35, Damage = 45, HitstopTicks = 4, TargetHitstopTicks = 9, LaunchY = 9f },
                SecondHitbox = move.Hitbox with
                {
                    StartTick = 40, EndTick = 47, OffsetS = 1.5f, OffsetY = 2.7f, Width = 4.8f, Height = 5.4f,
                    Damage = 62, LaunchY = 17f,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.VolcanicRise, MoveId = MoveId.SkillRising, Secondary = Mage,
            Name = "ヴォルカニックライズ", DisplayName = "VOLCANIC RISE",
            Description = "斬り上げと同時に前方の地面から巨大な火柱を噴き上げ、巻き込んだ敵を焼き続ける。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Hitbox = move.Hitbox with { Damage = 50, TargetHitstopTicks = 10 },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.FlamePillar, SpawnTick = 33, LifeTicks = 40,
                    OffsetS = 1.9f, OffsetY = 2.3f, HalfWidth = 1.15f, HalfHeight = 2.3f,
                    Piercing = true, MultiHitIntervalTicks = 8,
                    Hitbox = move.Hitbox with { Damage = 12, KnockdownValue = 4f, TargetHitstopTicks = 5, KnockbackS = 0.3f, LaunchY = 5f },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.SkyPiercer, MoveId = MoveId.SkillRising, Secondary = Ranger,
            Name = "スカイピアサー", DisplayName = "SKY PIERCER",
            Description = "斬り上げながら5本の剣を斜め上へ撃ち出し、空中の敵を射抜く。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.SwordShot, SpawnTick = 33, Count = 5, LifeTicks = 36,
                    OffsetS = 0.9f, OffsetY = 1.6f, VelS = 14f, VelY = 15f, SpreadAngleDeg = 9f, HalfWidth = 0.45f, HalfHeight = 0.45f,
                    Hitbox = move.Hitbox with { Damage = 11, KnockdownValue = 4f, TargetHitstopTicks = 5, LaunchY = 6f },
                },
            },
        },

        // --- メテオブレイク（仮） ---
        new()
        {
            Id = SkillEvolution.GigantBreak, MoveId = MoveId.SkillMeteor, Secondary = Knight,
            Name = "ギガントブレイク", DisplayName = "GIGANT BREAK",
            Description = "着地の衝撃が足元から3段階に広がり、周囲の敵をまとめて吹き飛ばす。",
            Evolve = move => move with
            {
                TotalTicks = 68,
                InvincibleTicks = 68,
                KeepsMeleeHitbox = true,
                Hitbox = move.Hitbox with { Width = 6.4f, TargetHitstopTicks = 8 },
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.ShockwaveBurst, SpawnTick = 41, Count = 3, IntervalTicks = 9, LifeTicks = 8,
                    OffsetY = 1.1f, HalfWidth = 2.6f, HalfHeight = 1.1f, SizeGrowth = 0.5f,
                    Piercing = true,
                    Hitbox = move.Hitbox with { Damage = 26, KnockdownValue = 10f, TargetHitstopTicks = 7, KnockbackS = 2.5f, LaunchY = 9f },
                },
            },
        },
        new()
        {
            Id = SkillEvolution.MeteorFall, MoveId = MoveId.SkillMeteor, Secondary = Mage,
            Name = "メテオフォール", DisplayName = "METEOR FALL",
            Description = "隕石のように落ちて周囲7mの敵を引き寄せ、集めたところで大爆発を起こす。",
            Evolve = move => move with
            {
                TotalTicks = 78,
                InvincibleTicks = 78,
                GravityField = new GravityFieldDef { StartTick = 36, EndTick = 57, Radius = 7f, PullSpeed = 15f },
                Hitbox = move.Hitbox with { Damage = 60, TargetHitstopTicks = 20, KnockbackS = 0f, LaunchY = 4f },
                SecondHitbox = move.Hitbox with { StartTick = 58, EndTick = 66, OffsetS = 0f, OffsetY = 1.8f, Width = 8f, Height = 4.4f, Damage = 85, LaunchY = 14f },
            },
        },
        new()
        {
            Id = SkillEvolution.StardustBreak, MoveId = MoveId.SkillMeteor, Secondary = Ranger,
            Name = "スターダストブレイク", DisplayName = "STARDUST BREAK",
            Description = "着地の衝撃で6つの星を打ち上げる。星は近くの敵を追いかける。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.StarShot, SpawnTick = 37, Count = 6, LifeTicks = 100,
                    OffsetY = 1.2f, VelS = 4f, VelY = 12f, SpreadAngleDeg = 17f, HalfWidth = 0.4f, HalfHeight = 0.4f,
                    HomingDegPerTick = 9f,
                    Hitbox = move.Hitbox with { Damage = 12, KnockdownValue = 4f, TargetHitstopTicks = 5, KnockbackS = 1f, LaunchY = 5f },
                },
            },
        },

        // --- メガスラッシュ（仮） ---
        new()
        {
            Id = SkillEvolution.OverkillSlash, MoveId = MoveId.SkillMegaSlash, Secondary = Knight,
            Name = "オーバーキルスラッシュ", DisplayName = "OVERKILL SLASH",
            Description = "横薙ぎから、さらに踏み込んで斬り返す2段斬り。2段目は広い範囲を薙ぎ払う。",
            Evolve = move => move with
            {
                TotalTicks = 68,
                InvincibleTicks = 68,
                StepEndTick = 44,
                Hitbox = move.Hitbox with { EndTick = 33, Damage = 55, HitstopTicks = 5, TargetHitstopTicks = 14, KnockbackS = 1.5f, LaunchY = 0f },
                SecondHitbox = move.Hitbox with { StartTick = 42, EndTick = 50, OffsetS = 2f, OffsetY = 1.3f, Width = 6.4f, Height = 3.2f, Damage = 80, KnockbackS = 11f, LaunchY = 8f },
            },
        },
        new()
        {
            Id = SkillEvolution.GravitySlash, MoveId = MoveId.SkillMegaSlash, Secondary = Mage,
            Name = "グラビティスラッシュ", DisplayName = "GRAVITY SLASH",
            Description = "剣に宿した重力で周囲7mの敵を引き寄せ、渦を巻く多段の斬撃で切り刻む。",
            Evolve = move => move with
            {
                TotalTicks = 74,
                InvincibleTicks = 74,
                MeleeHitIntervalTicks = 4,
                GravityField = new GravityFieldDef { StartTick = 21, EndTick = 50, OffsetS = 1.6f, Radius = 7f, PullSpeed = 14f },
                Hitbox = move.Hitbox with
                {
                    StartTick = 35, EndTick = 50, Width = 5.4f, Height = 3f,
                    Damage = 18, KnockdownValue = 4f, NeverKnockdown = true, HitstopTicks = 2, TargetHitstopTicks = 5, KnockbackS = 0f, LaunchY = 2.5f,
                },
                SecondHitbox = move.Hitbox with { StartTick = 56, EndTick = 59, Width = 5.8f, Height = 3.4f, Damage = 48 },
            },
        },
        new()
        {
            Id = SkillEvolution.SonicWave, MoveId = MoveId.SkillMegaSlash, Secondary = Ranger,
            Name = "ソニックウェーブ", DisplayName = "SONIC WAVE",
            Description = "横薙ぎの剣圧が貫通する斬撃波になり、離れた敵まで斬り裂く。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.CrescentWave, SpawnTick = 29, LifeTicks = 40,
                    OffsetS = 1.6f, OffsetY = 1.3f, VelS = 24f, HalfWidth = 1f, HalfHeight = 1.3f,
                    Piercing = true,
                    Hitbox = move.Hitbox with { Damage = 50, TargetHitstopTicks = 12, KnockbackS = 5f },
                },
            },
        },

        // --- カウンター（仮）。成立してから切り上げが出る67f目以降だけを変える ---
        new()
        {
            Id = SkillEvolution.RevengeBlade, MoveId = MoveId.SkillCounter, Secondary = Knight,
            Name = "リベンジブレード", DisplayName = "REVENGE BLADE",
            Description = "受け止めた怒りを乗せた強烈な切り上げ。成立すると8秒間、与ダメージが25%増える。",
            Evolve = move => move with
            {
                SelfAttackBuffTicks = 8 * FighterSim.TicksPerSecond,
                Hitbox = move.Hitbox with { OffsetS = 1.5f, OffsetY = 1.5f, Width = 4f, Height = 3.8f, Damage = 90, LaunchY = 13f },
            },
        },
        new()
        {
            Id = SkillEvolution.ReflectNova, MoveId = MoveId.SkillCounter, Secondary = Mage,
            Name = "リフレクトノヴァ", DisplayName = "REFLECT NOVA",
            Description = "受け止めた力を全方位の爆発にして返す。周囲の敵に多段ヒットし、最後に吹き飛ばす。",
            Evolve = move => move with
            {
                MeleeHitIntervalTicks = 4,
                Hitbox = move.Hitbox with
                {
                    OffsetS = 0f, OffsetY = 1.4f, Width = 7f, Height = 4f,
                    Damage = 14, KnockdownValue = 4f, NeverKnockdown = true, HitstopTicks = 2, TargetHitstopTicks = 5, KnockbackS = 0f, LaunchY = 3f,
                },
                SecondHitbox = move.Hitbox with
                {
                    StartTick = 82, EndTick = 86, OffsetS = 0f, OffsetY = 1.6f, Width = 8f, Height = 4.6f,
                    Damage = 35, KnockbackS = 10f, LaunchY = 9f, KnockbackAwayFromAttacker = true,
                },
            },
        },
        new()
        {
            Id = SkillEvolution.ShadowCounter, MoveId = MoveId.SkillCounter, Secondary = Ranger,
            Name = "シャドウカウンター", DisplayName = "SHADOW COUNTER",
            Description = "切り上げと同時に影の刃を4つ放つ。影は逃げる敵を追いかける。",
            Evolve = move => move with
            {
                KeepsMeleeHitbox = true,
                Projectile = new ProjectileSpawnDef
                {
                    Kind = ProjectileKind.HomingSlash, SpawnTick = 69, Count = 4, IntervalTicks = 3, LifeTicks = 80,
                    OffsetS = 0.6f, OffsetY = 1.3f, VelS = 14f, SpreadAngleDeg = 22f, HalfWidth = 0.5f, HalfHeight = 0.42f,
                    HomingDegPerTick = 10f,
                    Hitbox = move.Hitbox with { Damage = 15, KnockdownValue = 4f, TargetHitstopTicks = 5, KnockbackS = 1f, LaunchY = 4f },
                },
            },
        },
    ];
}
