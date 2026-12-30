namespace Els.Sim;

/// <summary>
/// プレイヤー同士の対戦全体を1ティック進める純粋関数。結果は引数だけで決まり、
/// 渡された状態をすべてコピーしておけば、どのティックへも巻き戻せる。
/// </summary>
public static class PvpSim
{
    /// <summary>開始の合図から始める。</summary>
    /// <param name="fighters">長さは <see cref="PvpRules.PlayerCount"/>。</param>
    public static void Start(PvpRules rules, Span<FighterState> fighters, out WorldState world, out PvpState pvp)
    {
        Validate(rules, fighters.Length);
        world = new WorldState();
        pvp = new PvpState();
        for (var i = 0; i < fighters.Length; i++)
        {
            fighters[i] = FighterState.CreateGrounded(
                rules.Map, rules.GetSpawnS(i), rules.Specs[i], rules.GetSpawnFacing(i), rules.Teams[i]);
        }
    }

    /// <param name="playerInputs">各プレイヤーの入力。開始の合図の間と決着後は無視する。</param>
    /// <param name="events">各プレイヤーに起きた出来事の出力先。</param>
    /// <param name="projectiles">飛び道具の枠。<see cref="Start"/> と合わせて空にしておく。</param>
    public static void Step(
        PvpRules rules,
        ReadOnlySpan<InputFrame> playerInputs,
        Span<FighterState> fighters,
        Span<FighterEvents> events,
        ref WorldState world,
        ref PvpState pvp,
        Span<ProjectileState> projectiles)
    {
        Validate(rules, fighters.Length);
        Validate(rules, playerInputs.Length);
        pvp.PhaseTicks++;

        // 操作できない間も、待機や倒れる動きは進める。
        Span<InputFrame> inputs = stackalloc InputFrame[playerInputs.Length];
        inputs.Clear();
        if (pvp.Phase == PvpPhase.Fighting)
        {
            pvp.ElapsedTicks++;
            playerInputs.CopyTo(inputs);
        }

        CombatWorld.Step(fighters, inputs, rules.Specs, rules.Map, events, ref world, projectiles);

        if (pvp.Phase == PvpPhase.Countdown && pvp.PhaseTicks >= PvpRules.CountdownTicks)
        {
            pvp.Phase = PvpPhase.Fighting;
            pvp.PhaseTicks = 0;
        }
        else if (pvp.Phase == PvpPhase.Fighting && TryGetWinner(fighters, out var team, out var player))
        {
            pvp.Phase = PvpPhase.Finished;
            pvp.PhaseTicks = 0;
            pvp.WinnerTeam = team;
            pvp.WinnerPlayerIndex = player;
        }
    }

    private static void Validate(PvpRules rules, int count)
    {
        if (count != rules.PlayerCount)
        {
            throw new ArgumentException($"ファイターと入力は {rules.PlayerCount} 人分必要です: {count}");
        }
    }

    /// <summary>戦える陣営が1つ以下になったら決着とする。全員が同時に倒れたら引き分け。</summary>
    private static bool TryGetWinner(ReadOnlySpan<FighterState> fighters, out int team, out int player)
    {
        team = player = -1;
        foreach (ref readonly var fighter in fighters)
        {
            if (fighter.IsDefeated)
            {
                continue;
            }

            if (team >= 0 && fighter.Team != team)
            {
                team = -1;
                return false;
            }

            team = fighter.Team;
        }

        // 倒れた味方も一緒に勝ったものとし、1人だけの陣営が勝ったときに限って番号を決める。
        for (var i = 0; i < fighters.Length; i++)
        {
            if (fighters[i].Team == team)
            {
                if (player >= 0)
                {
                    player = -1;
                    break;
                }

                player = i;
            }
        }

        return true;
    }
}
