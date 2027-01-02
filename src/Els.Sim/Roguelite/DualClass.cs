namespace Els.Sim;

/// <summary>
/// 2つの職業の組み合わせ1つの定義（不変）。コマンドアクションと初期パッシブは最初の職業のままで、ここの補正だけが加わる。
/// 倍率は 1、加算は 0 が「補正なし」。組み合わせごとのスキルの性質は <see cref="SkillEvolutionTable"/> が持つ。
/// </summary>
public sealed record DualClassDef
{
    /// <summary>最初に選んだ職業の武器。</summary>
    public required WeaponKind Primary { get; init; }

    /// <summary>休憩マップで選んだ、2つ目の職業の武器。</summary>
    public required WeaponKind Secondary { get; init; }

    public required string DisplayName { get; init; }

    public float DamageMultiplier { get; init; } = 1f;
    public float SkillDamageMultiplier { get; init; } = 1f;
    public float CooldownMultiplier { get; init; } = 1f;
    public float MpGainMultiplier { get; init; } = 1f;

    /// <summary>1秒あたりのMP自然回復に足す量。</summary>
    public float BonusMpRegen { get; init; }

    /// <summary>歩き・ダッシュなど、移動速度全体の倍率。</summary>
    public float MoveSpeedMultiplier { get; init; } = 1f;
    public int BonusMaxHp { get; init; }
    public float DamageTakenMultiplier { get; init; } = 1f;

    /// <summary>カードと恒久強化の補正に、この組み合わせの補正を重ねる。倍率は掛け、加算は足す。スキルは <see cref="SkillEvolutionTable"/> に従って進化する。</summary>
    public BuildModifiers Apply(in BuildModifiers build) => build with
    {
        SecondaryWeapon = Secondary,
        DamageMultiplier = build.DamageMultiplier * DamageMultiplier,
        SkillDamageMultiplier = build.SkillDamageMultiplier * SkillDamageMultiplier,
        CooldownMultiplier = build.CooldownMultiplier * CooldownMultiplier,
        MpGainMultiplier = build.MpGainMultiplier * MpGainMultiplier,
        BonusMpRegen = build.BonusMpRegen + BonusMpRegen,
        MoveSpeedMultiplier = build.MoveSpeedMultiplier * MoveSpeedMultiplier,
        BonusMaxHp = build.BonusMaxHp + BonusMaxHp,
        DamageTakenMultiplier = build.DamageTakenMultiplier * DamageTakenMultiplier,
    };
}

/// <summary>職業の組み合わせの一覧。順番が違えば別の職業になる。</summary>
public static class DualClassCatalog
{
    private static readonly DualClassDef[] Defs =
    [
        new()
        {
            Primary = WeaponKind.Greatsword, Secondary = WeaponKind.Greatsword, DisplayName = "ソードマスター",
            DamageMultiplier = 1.25f, SkillDamageMultiplier = 1.25f, CooldownMultiplier = 0.85f,
        },
        new()
        {
            Primary = WeaponKind.Greatsword, Secondary = WeaponKind.Staff, DisplayName = "マジックナイト",
            DamageMultiplier = 1.12f, MpGainMultiplier = 1.35f, SkillDamageMultiplier = 1.15f,
        },
        new()
        {
            Primary = WeaponKind.Greatsword, Secondary = WeaponKind.Bow, DisplayName = "ブレイドレンジャー",
            DamageMultiplier = 1.12f, MoveSpeedMultiplier = 1.1f, CooldownMultiplier = 0.85f,
        },
        new()
        {
            Primary = WeaponKind.Bow, Secondary = WeaponKind.Bow, DisplayName = "スナイパーマスター",
            DamageMultiplier = 1.25f, SkillDamageMultiplier = 1.25f, CooldownMultiplier = 0.85f,
        },
        new()
        {
            Primary = WeaponKind.Bow, Secondary = WeaponKind.Greatsword, DisplayName = "バトルレンジャー",
            BonusMaxHp = 120, DamageMultiplier = 1.12f, DamageTakenMultiplier = 0.9f,
        },
        new()
        {
            Primary = WeaponKind.Bow, Secondary = WeaponKind.Staff, DisplayName = "アルカナアーチャー",
            MpGainMultiplier = 1.35f, SkillDamageMultiplier = 1.2f,
        },
        new()
        {
            Primary = WeaponKind.Staff, Secondary = WeaponKind.Staff, DisplayName = "アークメイジ",
            SkillDamageMultiplier = 1.35f, BonusMpRegen = 2f, CooldownMultiplier = 0.85f,
        },
        new()
        {
            Primary = WeaponKind.Staff, Secondary = WeaponKind.Greatsword, DisplayName = "バトルメイジ",
            BonusMaxHp = 120, DamageTakenMultiplier = 0.85f, DamageMultiplier = 1.15f,
        },
        new()
        {
            Primary = WeaponKind.Staff, Secondary = WeaponKind.Bow, DisplayName = "ルーンキャスター",
            CooldownMultiplier = 0.8f, SkillDamageMultiplier = 1.2f,
        },
    ];

    public static IReadOnlyList<DualClassDef> All { get; } = Array.AsReadOnly(Defs);

    public static DualClassDef Get(WeaponKind primary, WeaponKind secondary) =>
        Array.Find(Defs, d => d.Primary == primary && d.Secondary == secondary)
        ?? throw new ArgumentOutOfRangeException(nameof(secondary), (primary, secondary), null);
}
