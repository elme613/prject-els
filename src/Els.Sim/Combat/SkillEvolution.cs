namespace Els.Sim;

/// <summary>転職で進化したスキルの種類。内容は <see cref="SkillEvolutionTable"/> が持つ。</summary>
public enum SkillEvolution : byte
{
    /// <summary>未転職の基本スキル。</summary>
    None,

    // --- 大剣 ---
    SonicBurst,
    FlameRush,
    GaleRush,
    DragonRise,
    VolcanicRise,
    SkyPiercer,
    GigantBreak,
    MeteorFall,
    StardustBreak,
    GiganticSlash,
    GalaxyNova,
    SwordBuster,
    OverkillSlash,
    GravitySlash,
    SonicWave,
    SwordWave,
    InfinitySword,
    BladeDance,
    RevengeBlade,
    ReflectNova,
    ShadowCounter,
    ArmageddonBlade,
    BigBangBlade,
    BladeRain,

    // --- 弓 ---
    BusterLance,
    LightningStinger,
    HyperRailgun,
    BreakDrive,
    FlareKick,
    TwinAssault,
    SwordRain,
    MeteorArrow,
    StardustRain,
    PhoenixBlade,
    HellPhoenix,
    GodPhoenix,

    // --- 杖 ---
    BlinkSlash,
    DimensionShift,
    PhantomStep,
    WarcryPillar,
    ManaSanctuary,
    ManaStorm,
    GigantMeteor,
    MeteorSwarm,
    ShootingStar,
    FlareBlade,
    SuperNova,
    HomingFlare,
}

/// <summary>
/// 転職によるスキルの進化1つの定義（不変）。<see cref="MoveId"/>・消費MP・再使用待ちは元のスキルのまま、
/// 名前・説明と、技の性質（<see cref="MoveDef"/>）だけが変わる。
/// </summary>
public sealed record SkillEvolutionDef
{
    public required SkillEvolution Id { get; init; }

    /// <summary>進化する前のスキルと、転職で選んだ2つ目の職業の武器。</summary>
    public required MoveId MoveId { get; init; }
    public required WeaponKind Secondary { get; init; }

    /// <summary>スキル枠や休憩メニューに出す名前。</summary>
    public required string Name { get; init; }

    /// <summary>暗転時のカットインに出す名前。</summary>
    public required string DisplayName { get; init; }
    public required string Description { get; init; }

    /// <summary>元の技から進化した技を作る。</summary>
    internal Func<MoveDef, MoveDef> Evolve { get; init; } = static move => move;

    /// <summary>当たると自動で派生する技（<see cref="MoveDef.NextOnHit"/>）の変え方。null なら性質を変えない。</summary>
    internal Func<MoveDef, MoveDef>? EvolveFollowUp { get; init; }

    /// <summary>進化した技（派生を含む）を列挙する。</summary>
    internal IEnumerable<MoveDef> Apply(MoveTable moves)
    {
        var move = moves[MoveId];
        yield return Evolve(move) with { Evolution = Id, Name = Name };
        if (move.NextOnHit != MoveId.None)
        {
            var followUp = moves[move.NextOnHit];
            yield return (EvolveFollowUp?.Invoke(followUp) ?? followUp) with
            {
                Evolution = Id,
                Name = followUp.Name.Replace(move.Name, Name, StringComparison.Ordinal),
            };
        }
    }
}
