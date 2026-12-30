namespace Els.Sim;

/// <summary>
/// 試合の種類によらず、<see cref="SimSnapshot"/> を1フレーム進める窓口。自分では状態を持たないので、同じ入力を与えれば必ず同じ結果になる。
/// </summary>
public sealed class MatchSimulation
{
    private readonly DungeonRules? _dungeonRules;
    private readonly PvpRules? _pvpRules;

    public MatchSimulation(MatchConfig config)
    {
        Config = config;
        FighterSpec[] specs = [.. config.PlayerSpecs];
        switch (config.Mode)
        {
            case MatchMode.CoopDungeon:
                _dungeonRules = new DungeonRules(config.Map, specs);
                FighterCount = _dungeonRules.TotalFighterCount;
                break;
            case MatchMode.Pvp:
                _pvpRules = new PvpRules(config.Map, specs, config.Teams is null ? default : config.Teams.ToArray());
                FighterCount = _pvpRules.PlayerCount;
                break;
            default:
                throw new ArgumentException($"試合の種類が不正です: {config.Mode}", nameof(config));
        }
    }

    public MatchConfig Config { get; }

    /// <summary>敵を含む、ファイターの枠の数。</summary>
    public int FighterCount { get; }

    /// <summary>各ファイターの性能。</summary>
    public ReadOnlySpan<FighterSpec> Specs => _dungeonRules is null ? _pvpRules!.Specs : _dungeonRules.Specs;

    /// <summary>協力の構成。対戦では null。</summary>
    public DungeonRules? DungeonRules => _dungeonRules;

    /// <summary>対戦の構成。協力では null。</summary>
    public PvpRules? PvpRules => _pvpRules;

    /// <summary>この試合の状態を入れられる、空の入れ物を作る。</summary>
    public SimSnapshot CreateEmptyState() =>
        new(FighterCount, Config.ProjectileCapacity, _dungeonRules is null ? 0 : Els.Sim.DungeonRules.MinionCount);

    /// <summary>開始時点の状態を作る。</summary>
    public SimSnapshot CreateInitialState()
    {
        var state = CreateEmptyState();
        if (_dungeonRules is not null)
        {
            DungeonSim.Start(
                _dungeonRules, Config.SpawnS, state.Fighters, state.MinionAi, out state.BossAi, out state.World, out state.Dungeon);
        }
        else
        {
            PvpSim.Start(_pvpRules!, state.Fighters, out state.World, out state.Pvp);
        }

        return state;
    }

    /// <summary>1フレーム進める。</summary>
    /// <param name="state">その場で次のフレームへ更新する。</param>
    /// <param name="playerInputs">各プレイヤーの入力。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。長さは <see cref="FighterCount"/>。</param>
    public void Step(SimSnapshot state, ReadOnlySpan<InputFrame> playerInputs, Span<FighterEvents> events)
    {
        if (_dungeonRules is not null)
        {
            DungeonSim.Step(
                _dungeonRules, playerInputs, Config.EnemyAiEnabled, state.Fighters, state.MinionAi, ref state.BossAi,
                events, ref state.World, ref state.Dungeon, state.Projectiles);
        }
        else
        {
            PvpSim.Step(_pvpRules!, playerInputs, state.Fighters, events, ref state.World, ref state.Pvp, state.Projectiles);
        }

        state.Frame++;
    }
}
