namespace Els.Sim;

/// <summary>
/// 取得済みカード・恒久強化・2つ目の職業・スキル強化から決まる、1ラン中の性能補正。<see cref="FighterSpec.ApplyBuild"/> で性能へ反映する。
/// 倍率は 1、加算は 0 が「補正なし」（<see cref="None"/>）。
/// </summary>
public readonly record struct BuildModifiers
{
    public static readonly BuildModifiers None = new();

    /// <summary><see cref="ComboDamageMultiplier"/> が効き始めるコンボ数。</summary>
    public const int ComboDamageThreshold = 10;

    /// <summary><see cref="HealPerComboStep"/> で回復するコンボ数の間隔。</summary>
    public const int HealComboStep = 15;

    /// <summary>守護の結晶1枚で増える最大HPと、取った瞬間の回復量。</summary>
    public const int GuardCrystalHp = 60;

    // --- 恒久強化の1レベルあたりの効果 ---
    public const int MetaHpPerLevel = 20;
    public const float MetaDamagePerLevel = 0.05f;
    public const float MetaStartingMpPerLevel = 20f;

    // --- スキル強化の1レベルあたりの効果 ---
    public const float SkillUpgradeDamagePerLevel = 0.25f;
    public const float SkillUpgradeCooldownPerLevel = 0.1f;

    /// <summary>集中モードに入るまでを0.7秒に縮めたティック数。</summary>
    private const int FastMeditationTicks = 42;
    private const float DeepMeditationRegenScale = 5f;

    public BuildModifiers()
    {
    }

    // --- 火力 ---
    public float DamageMultiplier { get; init; } = 1f;

    /// <summary>スーパーアーマー中の相手への倍率。</summary>
    public float SaDamageMultiplier { get; init; } = 1f;

    /// <summary><see cref="ComboDamageThreshold"/> コンボ以上のときの倍率。</summary>
    public float ComboDamageMultiplier { get; init; } = 1f;

    /// <summary>空中で当てた近接攻撃と、空中から撃った弾の倍率。</summary>
    public float AirDamageMultiplier { get; init; } = 1f;
    public float SkillDamageMultiplier { get; init; } = 1f;

    // --- 耐久・回復 ---
    public int BonusMaxHp { get; init; }
    public float DamageTakenMultiplier { get; init; } = 1f;
    public int HealOnKill { get; init; }
    public int HealPerComboStep { get; init; }

    // --- MP・再使用待ち・機動力 ---
    public float BonusStartingMp { get; init; }
    public float BonusMpRegen { get; init; }
    public float MpGainMultiplier { get; init; } = 1f;
    public float CooldownMultiplier { get; init; } = 1f;
    public float MoveSpeedMultiplier { get; init; } = 1f;
    public int BonusAirJumps { get; init; }

    // --- 大剣 ---
    /// <summary>大剣の地上強攻撃の全体に、スーパーアーマーを付けるか。</summary>
    public bool HeavySuperArmor { get; init; }
    public float HeavyDamageMultiplier { get; init; } = 1f;

    /// <summary>Z4・X3・大剣スキルの、判定幅と与ダメージの倍率。</summary>
    public float WideSlashWidthMultiplier { get; init; } = 1f;
    public float WideSlashDamageMultiplier { get; init; } = 1f;

    // --- 弓 ---
    public bool TripleShot { get; init; }
    public bool ArrowsPierce { get; init; }

    /// <summary>矢の射程に足す距離(m)。真下へ降らせる矢の雨には効かない。</summary>
    public float BonusArrowRange { get; init; }

    /// <summary>溜められるスキルの、引き絞りと狙いの速さの倍率。</summary>
    public int ChargeSpeed { get; init; } = 1;

    // --- 杖 ---
    public bool TwinFire { get; init; }

    /// <summary>強攻撃のファイアボールの射程に足す距離(m)。</summary>
    public float BonusFireballRange { get; init; }

    /// <summary>集中モードに入るまでのティック数と、その間のMP自然回復の倍率。0 なら元の性能のまま。</summary>
    public int MeditationStartTicks { get; init; }
    public float MeditationMpRegenScale { get; init; }

    /// <summary>テレポート直後に与ダメージが増えるティック数と、その倍率。</summary>
    public int TeleportBuffTicks { get; init; }
    public float TeleportDamageMultiplier { get; init; } = 1f;

    /// <summary>転職で選んだ2つ目の職業の武器。スキルが <see cref="SkillEvolutionTable"/> に従って進化する。null なら未転職。</summary>
    public WeaponKind? SecondaryWeapon { get; init; }

    // --- スキル枠ごとの強化レベル（0〜RunState.MaxSkillUpgradeLevel） ---
    public byte SkillLevel0 { get; init; }
    public byte SkillLevel1 { get; init; }
    public byte SkillLevel2 { get; init; }
    public byte SkillLevel3 { get; init; }

    public int GetSkillLevel(int slot) => slot switch
    {
        0 => SkillLevel0,
        1 => SkillLevel1,
        2 => SkillLevel2,
        3 => SkillLevel3,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null),
    };

    /// <summary>ランの進行状態から、カード・恒久強化・デュアル職業・スキル強化をすべて合わせた補正を求める。</summary>
    /// <param name="primary">最初に選んだ職業の武器。</param>
    public static BuildModifiers Create(in RunState run, WeaponKind primary, in MetaUpgrades meta)
    {
        var build = Create(run.Cards, meta) with
        {
            SkillLevel0 = run.SkillLevel0,
            SkillLevel1 = run.SkillLevel1,
            SkillLevel2 = run.SkillLevel2,
            SkillLevel3 = run.SkillLevel3,
        };
        return run.SecondaryWeapon is { } secondary ? DualClassCatalog.Get(primary, secondary).Apply(build) : build;
    }

    /// <summary>
    /// カードと恒久強化から補正を求める。同じカードの増加は足し合わせ、減少（再使用待ち・被ダメージ）は掛け合わせる。
    /// 異なるカードの倍率同士は掛け合わせる。
    /// </summary>
    public static BuildModifiers Create(in UpgradeStackCounts cards, in MetaUpgrades meta)
    {
        var gale = cards[UpgradeId.GaleFeather];
        var vampiric = cards[UpgradeId.VampiricEdge];
        var overdrive = cards[UpgradeId.Overdrive];
        var iron = cards[UpgradeId.IronGreatsword];
        var wide = cards[UpgradeId.WideSlash];
        var guard = cards[UpgradeId.GuardCrystal];
        var piercing = cards[UpgradeId.PiercingPrecision] > 0;
        var twinFire = cards[UpgradeId.TwinFire] > 0;
        var deepMeditation = cards[UpgradeId.DeepMeditation] > 0;
        return new BuildModifiers
        {
            DamageMultiplier = (1f + (0.2f * cards[UpgradeId.PowerCrest])) * (1f + (MetaDamagePerLevel * meta.AttackLevel)),
            SaDamageMultiplier = 1f + (0.5f * cards[UpgradeId.ArmorBreaker]),
            ComboDamageMultiplier = 1f + (0.35f * cards[UpgradeId.ComboMastery]),
            AirDamageMultiplier = 1f + (0.25f * cards[UpgradeId.SkyWalker]),
            SkillDamageMultiplier = 1f + (0.3f * overdrive),
            BonusMaxHp = (GuardCrystalHp * guard) + (MetaHpPerLevel * meta.HpLevel),
            DamageTakenMultiplier = Repeat(0.85f, guard),
            HealOnKill = 25 * vampiric,
            HealPerComboStep = 10 * vampiric,
            BonusStartingMp = MetaStartingMpPerLevel * meta.MpLevel,
            BonusMpRegen = 1.2f * cards[UpgradeId.ManaSpring],
            MpGainMultiplier = 1f + (0.25f * cards[UpgradeId.ManaSpring]),
            CooldownMultiplier = Repeat(0.85f, gale) * Repeat(0.7f, overdrive),
            MoveSpeedMultiplier = 1f + (0.12f * gale),
            BonusAirJumps = cards[UpgradeId.SkyWalker],
            HeavySuperArmor = iron > 0,
            HeavyDamageMultiplier = 1f + (0.25f * iron),
            WideSlashWidthMultiplier = 1f + (0.3f * wide),
            WideSlashDamageMultiplier = 1f + (0.3f * wide),
            TripleShot = cards[UpgradeId.TripleShot] > 0,
            ArrowsPierce = piercing,
            BonusArrowRange = piercing ? 4f : 0f,
            ChargeSpeed = piercing ? 2 : 1,
            TwinFire = twinFire,
            BonusFireballRange = twinFire ? 3f : 0f,
            MeditationStartTicks = deepMeditation ? FastMeditationTicks : 0,
            MeditationMpRegenScale = deepMeditation ? DeepMeditationRegenScale : 0f,
            TeleportBuffTicks = deepMeditation ? FighterState.TeleportBuffDurationTicks : 0,
            TeleportDamageMultiplier = deepMeditation ? 1.4f : 1f,
        };
    }

    /// <summary>攻撃側の状態だけで決まる与ダメージ倍率。相手とコンボ数による分は、当たったときに掛ける。</summary>
    /// <param name="inAir">空中攻撃として扱うか。</param>
    internal float GetAttackScale(in FighterState attacker, MoveDef move, bool inAir) =>
        DamageMultiplier
        * move.DamageMultiplier
        * (inAir ? AirDamageMultiplier : 1f)
        * (attacker.TeleportBuffTimer > 0 ? TeleportDamageMultiplier : 1f)
        * (attacker.AttackBuffTimer > 0 ? FighterState.AttackBuffScale : 1f);

    /// <summary>補正を反映した技。技の動きや判定が変わらなければ、元の定義をそのまま返す。</summary>
    internal MoveDef Apply(MoveDef move)
    {
        if (move.IsSkill && SkillDamageMultiplier != 1f)
        {
            move = move with { DamageMultiplier = move.DamageMultiplier * SkillDamageMultiplier };
        }

        if (IsGreatswordHeavy(move.Id))
        {
            if (HeavyDamageMultiplier != 1f)
            {
                move = move with { DamageMultiplier = move.DamageMultiplier * HeavyDamageMultiplier };
            }

            if (HeavySuperArmor && !move.IsAirMove)
            {
                move = move with { SuperArmorStartTick = 1, SuperArmorEndTick = move.TotalTicks };
            }
        }

        if (WideSlashWidthMultiplier != 1f && IsWideSlashTarget(move.Id))
        {
            move = Widen(move);
        }

        if (move.Projectile is not { } shot)
        {
            return move;
        }

        if (IsArrow(shot.Kind))
        {
            return ApplyToArrow(move, shot);
        }

        return TwinFire && !move.IsSkill && shot.Kind is (ProjectileKind.Fireball or ProjectileKind.BigFireball)
            ? move with { Projectile = shot with { Count = 2, IntervalTicks = TwinFireIntervalTicks, LifeTicks = ExtendLife(shot, BonusFireballRange) } }
            : move;
    }

    /// <summary>2連火球の間隔。次の技へ最速で派生しても2発目が出る長さに収める。</summary>
    private const int TwinFireIntervalTicks = 3;

    private MoveDef ApplyToArrow(MoveDef move, ProjectileSpawnDef shot)
    {
        if (TripleShot && !move.IsSkill)
        {
            shot = shot with { Count = 3, IntervalTicks = 0, SpreadAngleDeg = 10f };
        }

        if (ArrowsPierce)
        {
            shot = shot with { Piercing = true };
        }

        if (BonusArrowRange > 0f && !IsFallingArrow(shot.Kind))
        {
            shot = shot with { LifeTicks = ExtendLife(shot, BonusArrowRange) };
        }

        if (ChargeSpeed <= 1 || move.ChargeHoldTick <= 0)
        {
            return move with { Projectile = shot };
        }

        // 引き絞りのティックを縮め、発射以降の動作はそのままの長さで前へ詰める。
        var hold = Math.Max(move.ChargeHoldTick / ChargeSpeed, 1);
        var saved = move.ChargeHoldTick - hold;
        return move with
        {
            TotalTicks = move.TotalTicks - saved,
            SuperArmorEndTick = move.SuperArmorEndTick - saved,
            ChargeHoldTick = hold,
            ChargeTicksPerTick = ChargeSpeed,
            AimStepDeg = move.AimStepDeg * ChargeSpeed,
            Hitbox = move.Hitbox with { StartTick = move.Hitbox.StartTick - saved, EndTick = move.Hitbox.EndTick - saved },
            Projectile = shot with { SpawnTick = shot.SpawnTick - saved },
        };
    }

    /// <summary>体を中心に広げるので、背中側の届く比率を変えずに前へも伸びる。</summary>
    private MoveDef Widen(MoveDef move)
    {
        var scale = WideSlashWidthMultiplier;
        return move with
        {
            DamageMultiplier = move.DamageMultiplier * WideSlashDamageMultiplier,
            Hitbox = WidenBox(move.Hitbox),
            SecondHitbox = move.SecondHitbox is { } second ? WidenBox(second) : null,
            Projectile = move.Projectile is { } shot ? shot with { HalfWidth = shot.HalfWidth * scale } : null,
        };

        HitboxDef WidenBox(HitboxDef box) => box with { OffsetS = box.OffsetS * scale, Width = box.Width * scale };
    }

    /// <summary>水平の射程を <paramref name="range"/> 以上伸ばす寿命。</summary>
    private static int ExtendLife(ProjectileSpawnDef shot, float range) =>
        shot.LifeTicks + (int)MathF.Ceiling(range * FighterSim.TicksPerSecond / shot.VelS);

    private static bool IsArrow(ProjectileKind kind) => kind
        is ProjectileKind.Arrow or ProjectileKind.PowerArrow or ProjectileKind.RainArrow or ProjectileKind.PhoenixArrow
        or ProjectileKind.LanceArrow or ProjectileKind.ThunderArrow or ProjectileKind.MeteorArrow or ProjectileKind.HellPhoenix;

    /// <summary>真下へ降らせるので、射程を伸ばさない矢か。</summary>
    private static bool IsFallingArrow(ProjectileKind kind) => kind is ProjectileKind.RainArrow or ProjectileKind.MeteorArrow;

    /// <summary>大剣のX系の技か。X派生の打ち上げと、X連携の締めも含む。</summary>
    private static bool IsGreatswordHeavy(MoveId id) => id
        is MoveId.X1 or MoveId.X2 or MoveId.X3 or MoveId.XXZ or MoveId.ZZX or MoveId.DashX
        or MoveId.JumpX or MoveId.DashJumpX1 or MoveId.DashJumpX2 or MoveId.DashJumpXZ;

    private static bool IsWideSlashTarget(MoveId id) => id
        is MoveId.Z4 or MoveId.X3
        or MoveId.SkillRush or MoveId.SkillRising or MoveId.SkillMeteor or MoveId.SkillGrandCross
        or MoveId.SkillMegaSlash or MoveId.SkillTripleGeyser or MoveId.SkillCounter or MoveId.SkillArmageddonBlade;

    private static float Repeat(float value, int count)
    {
        var result = 1f;
        for (var i = 0; i < count; i++)
        {
            result *= value;
        }

        return result;
    }
}
