namespace Els.Sim;

/// <summary>キャラクターの移動・戦闘性能（不変）。単位は m, m/s, m/s², ティック(1/60秒)。</summary>
public sealed record FighterSpec
{
    public static readonly FighterSpec Default = new();

    /// <summary>敵とボスの、既定の <see cref="DownDamageReduction"/>。</summary>
    public const float EnemyDownDamageReduction = 0.25f;

    private static readonly FighterSpec Bow = new() { Weapon = WeaponKind.Bow };
    private static readonly FighterSpec Staff = new() { Weapon = WeaponKind.Staff };

    /// <summary>敵AIが操作する、プレイヤーより遅くて脆い雑魚。スキルは持たない。</summary>
    public static readonly FighterSpec EnemyDefault = new()
    {
        IsEnemy = true,
        UsesSuperArmorDown = true,
        DownDamageReduction = EnemyDownDamageReduction,
        Skills = SkillTable.Empty,
        WalkSpeed = 3.2f,
        DashSpeed = 6.2f,
        MaxHp = 220,
    };

    /// <summary>大型ボス。スキル1で <see cref="MoveId.BossQuake"/> を出し、撃破されると復帰しない。</summary>
    public static readonly FighterSpec BossDefault = new()
    {
        IsEnemy = true,
        IsBoss = true,
        UsesSuperArmorDown = true,
        DownDamageReduction = EnemyDownDamageReduction,
        VanishesOnDefeat = true,
        Skills = SkillTable.Boss,
        MaxHp = 2700,
        KnockbackScale = 0.5f,
        WalkSpeed = 3f,
        DashSpeed = 6.5f,
        HurtboxWidth = 1.15f,
        HurtboxHeight = 1.95f,
        PushboxWidth = 1f,
        KdMax = 140f,
    };

    /// <summary>X-8 の大型ボス。<see cref="BossDefault"/> の技の強化版に加え、スキル2で <see cref="MoveId.LargeBossSlam"/> を出す。</summary>
    public static readonly FighterSpec LargeBossDefault = BossDefault with
    {
        Moves = MoveTable.Default.WithBossScale(1.35f, 1.3f),
        Skills = SkillTable.LargeBoss,
        MaxHp = 6750,
        HurtboxWidth = 1.55f,
        HurtboxHeight = 2.65f,
        PushboxWidth = 1.35f,
        KdMax = 180f,
    };

    /// <summary>超大型のエリアボス。その場から動かず、<see cref="StageHazardSim"/> のギミックを主に戦う。</summary>
    public static readonly FighterSpec AreaBossDefault = BossDefault with
    {
        IsImmovable = true,
        Moves = MoveTable.Default.WithBossScale(1.5f, 1.8f, immovable: true),
        Skills = SkillTable.Empty,
        MaxHp = 22000,
        WalkSpeed = 0f,
        DashSpeed = 0f,
        HurtboxWidth = 2.6f,
        HurtboxHeight = 4f,
        PushboxWidth = 2f,
        KdMax = 240f,
    };

    /// <summary>休憩マップに置く、技の練習用の巨大なカカシ。動かず、倒れない。</summary>
    public static readonly FighterSpec RestScarecrowDefault = new()
    {
        IsEnemy = true,
        Immovable = true,
        Skills = SkillTable.Empty,
        MaxHp = 5000,
        WalkSpeed = 0f,
        DashSpeed = 0f,
        HurtboxWidth = 1.6f,
        HurtboxHeight = 2.8f,
        PushboxWidth = 1.4f,
    };

    private readonly SkillTable? _skills;

    /// <summary>既定の性能に、武器種だけを変えたもの。</summary>
    public static FighterSpec ForWeapon(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Greatsword => Default,
        WeaponKind.Bow => Bow,
        WeaponKind.Staff => Staff,
        _ => throw new ArgumentOutOfRangeException(nameof(weapon), weapon, null),
    };

    /// <summary>武器種。敵の攻撃には影響しない。</summary>
    public WeaponKind Weapon { get; init; } = WeaponKind.Greatsword;

    /// <summary>ボスか。攻撃ボタンが <see cref="MoveId.BossCleaver"/> / <see cref="MoveId.BossCharge"/> になる。</summary>
    public bool IsBoss { get; init; }

    /// <summary>その場から動かない巨体か。のけぞりはするが、撃破されるまで押されも浮きもダウンもしない。</summary>
    public bool IsImmovable { get; init; }

    /// <summary>
    /// 練習用のカカシか。攻撃は普通に当たるが、操作・ノックバック・浮き・押し出し・ダウンでは一切動かず、HPが尽きると即座に全快する。
    /// 撃破できるエリアボスには <see cref="IsImmovable"/> を使う。
    /// </summary>
    public bool Immovable { get; init; }

    /// <summary>敵か。攻撃ボタンが <see cref="MoveId.EnemySlash"/> / <see cref="MoveId.EnemyHeavySa"/> になる。</summary>
    public bool IsEnemy { get; init; }

    // --- 地上 ---
    public float WalkSpeed { get; init; } = 4.5f;
    public float DashSpeed { get; init; } = 8.5f;

    /// <summary>1回目の押下から何ティック後の再押下までをダブルタップとみなすか。</summary>
    public int DoubleTapFrames { get; init; } = 10;

    /// <summary>着地硬直。ジャンプ・ダッシュで即時キャンセルできる。</summary>
    public int LandingFrames { get; init; } = 3;

    // --- ジャンプ ---
    /// <summary>立ち・歩きジャンプの初速。ダッシュジャンプより高く跳び、高さで差別化する。</summary>
    public float JumpVelocity { get; init; } = 16f;

    /// <summary>ダッシュジャンプの初速。低く速い弾道だが、1段目の足場には届く。</summary>
    public float DashJumpVelocity { get; init; } = 13.4f;

    /// <summary>ダッシュジャンプ発動時の水平速度。</summary>
    public float DashJumpSpeed { get; init; } = 10f;

    /// <summary>反転三角飛び（ダッシュジャンプ上昇中の逆方向入力）の初速。発動位置によらず通常ジャンプの最高点を超える。</summary>
    public float ReverseJumpVelocity { get; init; } = 16.8f;

    /// <summary>反転三角飛びで逆方向へ蹴り出す水平速度。</summary>
    public float ReverseJumpSpeed { get; init; } = 6f;

    /// <summary>反転三角飛びを受け付ける上昇速度の下限。既定値ではダッシュジャンプ後 0〜6 ティックが受付で、以降は通常の空中反転になる。</summary>
    public float ReverseJumpMinVelY { get; init; } = 9.4f;

    /// <summary>ジャンプ先行入力の有効ティック数（押したティックを含む）。</summary>
    public int JumpBufferFrames { get; init; } = 6;

    /// <summary>足場の端から落ちた後、地上扱いでジャンプできるティック数。</summary>
    public int CoyoteFrames { get; init; } = 4;

    /// <summary>1回の滞空中に出せる空中ジャンプの回数。素の状態では弓だけが二段ジャンプできる。</summary>
    public int AirJumps => (Weapon == WeaponKind.Bow && !IsEnemy ? 1 : 0) + Build.BonusAirJumps;

    /// <summary>空中ジャンプの初速の、<see cref="JumpVelocity"/> に対する倍率。</summary>
    public float AirJumpVelocityScale { get; init; } = 0.92f;

    // --- 空中 ---
    public float Gravity { get; init; } = 34f;
    public float MaxFallSpeed { get; init; } = 18f;

    /// <summary>急降下中の垂直速度（負の値）。</summary>
    public float FastFallVelocity { get; init; } = -22f;

    /// <summary>急降下を受け付ける上昇速度の上限。既定値では頂点の約15ティック前（三角飛びの受付が終わった直後）から出せ、ジャンプ直後の暴発は防ぐ。空中攻撃中の急降下には適用しない。</summary>
    public float FastFallMaxVelY { get; init; } = 8.5f;

    public float AirSpeed { get; init; } = 4.5f;

    /// <summary>空中ダッシュの水平速度。全移動の中で最も速い。</summary>
    public float AirDashSpeed { get; init; } = 12f;

    public float AirAcceleration { get; init; } = 70f;

    /// <summary>通常ジャンプ中、無入力時の減速。<see cref="AirSpeed"/> を超えた勢いの減衰にも使う。</summary>
    public float AirFriction { get; init; } = 35f;

    /// <summary>ダッシュ慣性中、無入力時の減速（小さいほど慣性が残る）。</summary>
    public float DashAirDrag { get; init; } = 5f;

    /// <summary>空中で向きと逆に残った速度を止める減速と、ダッシュ慣性中にダッシュ速度まで戻す加速に使う。</summary>
    public float DashAirBrake { get; init; } = 120f;

    // --- すり抜け足場 ---
    public int DropThroughFrames { get; init; } = 10;

    /// <summary>すり抜け開始時の垂直速度（負の値）。</summary>
    public float DropThroughVelocity { get; init; } = -2f;

    // --- 当たり判定 ---
    public float HurtboxWidth { get; init; } = 0.7f;
    public float HurtboxHeight { get; init; } = 1.22f;

    /// <summary>体同士の押し出しに使う幅。高さは <see cref="HurtboxHeight"/> を使う。</summary>
    public float PushboxWidth { get; init; } = 0.65f;

    // --- 戦闘 ---
    public MoveTable Moves { get; init; } = MoveTable.Default;

    /// <summary>攻撃とダッシュキャンセルの先行入力の有効ティック数（押したティックを含む）。</summary>
    public int AttackBufferFrames { get; init; } = 12;

    /// <summary>踏み込みが終わった後や、歩きから技を出したときの減速。</summary>
    public float AttackFriction { get; init; } = 60f;

    /// <summary>のけぞり・ダウン中に地面を滑る減速。</summary>
    public float HitstunFriction { get; init; } = 12f;

    /// <summary>蓄積するとダウンが確定するダウン値。</summary>
    public float KdMax { get; init; } = 100f;

    /// <summary>のけぞりから復帰した後、ダウン値が 0 に戻るまでのティック数。</summary>
    public int KdResetDelayFrames { get; init; } = 1;

    /// <summary>ダウンが確定してから行動できるようになるまで、無敵の代わりにスーパーアーマーで耐えるか。</summary>
    public bool UsesSuperArmorDown { get; init; }

    /// <summary><see cref="UsesSuperArmorDown"/> によるダウンの最中に、被ダメージを減らす割合（0〜1）。</summary>
    public float DownDamageReduction { get; init; }

    public int DownFrames { get; init; } = 24;
    public int WakeupFrames { get; init; } = 14;

    /// <summary>起き上がって動けるようになった後も続く無敵のティック数。</summary>
    public int WakeupInvincibleFrames { get; init; } = 10;

    /// <summary>叩き落とされて地面に当たったときに跳ね返る初速。</summary>
    public float GroundBounceVelocity { get; init; } = 7f;

    /// <summary>スキル枠の中身。指定しなければ <see cref="Weapon"/> に応じたものになる。</summary>
    public SkillTable Skills
    {
        get => _skills ?? SkillTable.ForWeapon(Weapon);
        init => _skills = value;
    }

    public float MaxMp { get; init; } = 400f;

    /// <summary>出現・復帰した時点のMP。</summary>
    public float StartingMp { get; init; } = 100f;
    public float MpRegenPerSecond { get; init; } = 1.5f;

    /// <summary>杖を持って立ち止まってから、集中モードに入るまでのティック数。</summary>
    public int MeditationStartTicks { get; init; } = FighterState.MeditationStartTicks;

    /// <summary>杖の集中モード中の、MP自然回復の倍率。</summary>
    public float MeditationMpRegenScale { get; init; } = 3f;
    public float MpGainOnHitReceived { get; init; } = 4f;

    public int MaxHp { get; init; } = 1000;

    /// <summary>攻撃を受けたときの、ノックバックと打ち上げの初速に掛ける倍率。</summary>
    public float KnockbackScale { get; init; } = 1f;

    /// <summary>撃破されて倒れてから復帰するまでのティック数と、復帰直後の無敵。</summary>
    public int RespawnFrames { get; init; } = 120;
    public int RespawnInvincibleFrames { get; init; } = 60;

    /// <summary>撃破されたら復帰せず、<see cref="RespawnFrames"/> の間倒れた後に消えるか（<see cref="FighterState.IsVanished"/>）。</summary>
    public bool VanishesOnDefeat { get; init; }

    /// <summary>反映済みのビルド補正。<see cref="ApplyBuild"/> で付ける。</summary>
    public BuildModifiers Build { get; private init; } = BuildModifiers.None;

    /// <summary>
    /// ビルド補正を反映した性能を作る。技とスキルの表も作り直すので、毎ティックではなくカードを取ったときに呼ぶ。
    /// </summary>
    /// <exception cref="InvalidOperationException">すでに補正済み。二重に掛からないよう、必ず元の性能から作り直す。</exception>
    public FighterSpec ApplyBuild(in BuildModifiers build)
    {
        if (Build != BuildModifiers.None)
        {
            throw new InvalidOperationException("ビルド補正は、補正前の性能にだけ反映できます。");
        }

        if (build == BuildModifiers.None)
        {
            return this;
        }

        var speed = build.MoveSpeedMultiplier;
        return this with
        {
            Build = build,
            Moves = Moves.WithBuild(build, Skills),
            Skills = Skills.WithBuild(build),
            WalkSpeed = WalkSpeed * speed,
            DashSpeed = DashSpeed * speed,
            DashJumpSpeed = DashJumpSpeed * speed,
            ReverseJumpSpeed = ReverseJumpSpeed * speed,
            AirSpeed = AirSpeed * speed,
            AirDashSpeed = AirDashSpeed * speed,
            MaxHp = MaxHp + build.BonusMaxHp,
            StartingMp = MathF.Min(StartingMp + build.BonusStartingMp, MaxMp),
            MpRegenPerSecond = MpRegenPerSecond + build.BonusMpRegen,
            MeditationStartTicks = build.MeditationStartTicks > 0 ? build.MeditationStartTicks : MeditationStartTicks,
            MeditationMpRegenScale = build.MeditationMpRegenScale > 0f ? build.MeditationMpRegenScale : MeditationMpRegenScale,
        };
    }
}
