using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class PvpSimTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly LineMap Arena = new LineMap(0f, 60f, 0f).WithBounds(DungeonRules.Area1MinS, DungeonRules.Area1MaxS);

    private sealed class Match
    {
        public readonly PvpRules Rules;
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;
        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public WorldState World;
        public PvpState State;

        public Match(int players, params byte[] teams)
            : this([.. Enumerable.Repeat(Spec, players)], teams)
        {
        }

        public Match(FighterSpec[] specs, params byte[] teams)
        {
            Rules = new PvpRules(Arena, specs, teams);
            Fighters = new FighterState[specs.Length];
            Events = new FighterEvents[specs.Length];
            PvpSim.Start(Rules, Fighters, out World, out State);
        }

        public Match Hold(int ticks, params InputButtons[] buttons)
        {
            var inputs = new InputFrame[Fighters.Length];
            for (var i = 0; i < buttons.Length; i++)
            {
                inputs[i] = new InputFrame(buttons[i]);
            }

            for (var i = 0; i < ticks; i++)
            {
                PvpSim.Step(Rules, inputs, Fighters, Events, ref World, ref State, Projectiles);
            }

            return this;
        }

        public Match SkipCountdown() => Hold(PvpRules.CountdownTicks);

        public Match Defeat(params int[] players)
        {
            foreach (var i in players)
            {
                Fighters[i].Hp = 0;
                Fighters[i].Locomotion = Loco.Down;
                Fighters[i].DownTimer = 1;
            }

            return this;
        }
    }

    // ---- 1. 構成・初期配置 ----

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Start_PlacesPlayersEvenlyAndSymmetrically_FacingCenter(int players)
    {
        var m = new Match(players);
        var center = (Arena.MinS + Arena.MaxS) / 2f;
        for (var i = 0; i < players; i++)
        {
            var f = m.Fighters[i];
            Assert.Equal(((byte)i, Spec.MaxHp, true), (f.Team, f.Hp, f.Grounded));
            Assert.InRange(f.S, Arena.MinS + 1f, Arena.MaxS - 1f);
            Assert.Equal(center - f.S, m.Fighters[players - 1 - i].S - center, 4);
            Assert.Equal(f.S <= center ? 1 : -1, f.Facing);
            if (i > 0)
            {
                Assert.Equal((Arena.MaxS - Arena.MinS) / (players + 1), f.S - m.Fighters[i - 1].S, 4);
            }
        }

        Assert.Equal((PvpPhase.Countdown, -1, -1), (m.State.Phase, m.State.WinnerTeam, m.State.WinnerPlayerIndex));
    }

    [Fact]
    public void Rules_RejectInvalidSetups()
    {
        Assert.Throws<ArgumentException>(() => new PvpRules(Arena, [Spec]));
        Assert.Throws<ArgumentException>(() => new PvpRules(Arena, [Spec, Spec, Spec, Spec, Spec]));
        Assert.Throws<ArgumentException>(() => new PvpRules(Arena, [Spec, Spec], [0]));
        Assert.Throws<ArgumentException>(() => new PvpRules(Arena, [Spec, Spec], [1, 1]));
    }

    // ---- 2. カウントダウン ----

    [Fact]
    public void Countdown_IgnoresInput_ThenFightStarts()
    {
        var m = new Match(2);
        var start = m.Fighters.Select(f => f.S).ToArray();
        Assert.Equal(PvpRules.CountdownTicks, m.State.CountdownRemainingTicks);
        m.Hold(PvpRules.CountdownTicks - 1, Right, Left | AttackZ);
        Assert.Equal((PvpPhase.Countdown, 1), (m.State.Phase, m.State.CountdownRemainingTicks));

        m.Hold(1, Right, Left | AttackZ);
        Assert.Equal((PvpPhase.Fighting, 0, 0), (m.State.Phase, m.State.PhaseTicks, m.State.ElapsedTicks));
        Assert.Equal(start, m.Fighters.Select(f => f.S));
        Assert.All(m.Fighters, f => Assert.Equal(MoveId.None, f.ActiveMove));

        m.Hold(1, Right, Left | AttackZ);
        Assert.True(m.Fighters[0].S > start[0]);
        Assert.NotEqual(MoveId.None, m.Fighters[1].ActiveMove);
        Assert.Equal(1, m.State.ElapsedTicks);
    }

    // ---- 3. 勝敗 ----

    [Fact]
    public void Duel_EndsWhenOpponentIsKnockedOut_AndResultStays()
    {
        var m = new Match(2).SkipCountdown();
        m.Fighters[1].S = m.Fighters[0].S + 1f;
        m.Fighters[1].Hp = 1;
        m.Hold(1, AttackZ);
        for (var i = 0; i < 60 && !m.State.IsFinished; i++)
        {
            m.Hold(1);
        }

        Assert.Equal((PvpPhase.Finished, 0, 0, false), (m.State.Phase, m.State.WinnerTeam, m.State.WinnerPlayerIndex, m.State.IsDraw));

        // 決着後は操作できず、敗者は復帰せず、結果も変わらない。
        m.Hold(120);
        var (state, s) = (m.State, m.Fighters[0].S);
        m.Hold(300, Right, Right);
        Assert.Equal(state with { PhaseTicks = m.State.PhaseTicks }, m.State);
        Assert.Equal(s, m.Fighters[0].S);
        Assert.True(m.Fighters[1].IsVanished);
        m.Defeat(0).Hold(1);
        Assert.Equal((0, 0), (m.State.WinnerTeam, m.State.WinnerPlayerIndex));
    }

    [Fact]
    public void FreeForAll_LastOneStandingWins()
    {
        var m = new Match(4).SkipCountdown();
        m.Defeat(0).Hold(200);
        m.Defeat(3).Hold(200);
        Assert.Equal((PvpPhase.Fighting, -1), (m.State.Phase, m.State.WinnerTeam));
        m.Defeat(1).Hold(1);
        Assert.Equal((PvpPhase.Finished, 2, 2), (m.State.Phase, m.State.WinnerTeam, m.State.WinnerPlayerIndex));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void EveryoneDefeatedTogether_IsDraw(int players)
    {
        var m = new Match(players).SkipCountdown().Defeat([.. Enumerable.Range(0, players)]).Hold(1);
        Assert.Equal((PvpPhase.Finished, -1, -1, true), (m.State.Phase, m.State.WinnerTeam, m.State.WinnerPlayerIndex, m.State.IsDraw));
    }

    [Fact]
    public void MutualKnockout_IsDraw()
    {
        var m = new Match(2).SkipCountdown();
        m.Fighters[1].S = m.Fighters[0].S + 1f;
        m.Fighters[0].Hp = m.Fighters[1].Hp = 1;
        m.Hold(1, AttackZ, AttackZ).Hold(30);
        Assert.True(m.State.IsDraw);
    }

    [Fact]
    public void TeamMatch_NoFriendlyFire_AndSurvivingTeamWins()
    {
        var m = new Match(4, 0, 0, 1, 1).SkipCountdown();
        Assert.Equal([0, 0, 1, 1], m.Fighters.Select(f => (int)f.Team));

        m.Fighters[1].S = m.Fighters[0].S + 1f;
        m.Hold(1, AttackZ).Hold(40);
        Assert.Equal(Spec.MaxHp, m.Fighters[1].Hp);

        m.Defeat(1, 2).Hold(1);
        Assert.Equal(PvpPhase.Fighting, m.State.Phase);

        // 倒れた味方も一緒に勝ったことになるので、単独の勝者はいない。
        m.Defeat(3).Hold(1);
        Assert.Equal((PvpPhase.Finished, 0, -1), (m.State.Phase, m.State.WinnerTeam, m.State.WinnerPlayerIndex));
    }

    [Fact]
    public void UnevenTeams_LoneWinnerIsRecorded()
    {
        var m = new Match(3, 5, 9, 9).SkipCountdown().Defeat(1, 2).Hold(1);
        Assert.Equal((5, 0), (m.State.WinnerTeam, m.State.WinnerPlayerIndex));
    }

    // ---- 4. 暗転・飛び道具 ----

    [Fact]
    public void Skill_FreezesOnlyOthers()
    {
        var m = new Match(3).SkipCountdown();
        m.Fighters[1].Mp = Spec.MaxMp;
        m.Hold(1, None, Skill4, None);
        Assert.Equal((true, 1), (m.World.IsSkillFreezing, m.World.SkillFreezeOwnerIndex));

        var (s, tick) = (m.Fighters[0].S, m.Fighters[1].MoveTick);
        m.Hold(5, Right, None, Left);
        Assert.Equal(s, m.Fighters[0].S);
        Assert.Equal(tick + 5, m.Fighters[1].MoveTick);
        while (m.World.IsSkillFreezing)
        {
            m.Hold(1);
        }

        Assert.True(m.Hold(5, Right).Fighters[0].S > s);
    }

    [Fact]
    public void Projectile_HitsRival_ButNotAlly()
    {
        var bow = FighterSpec.ForWeapon(WeaponKind.Bow);
        foreach (var allied in (bool[])[false, true])
        {
            // 番号順に並ぶので、0番の矢は先に1番へ届く。
            var m = new Match([bow, Spec, Spec], allied ? [0, 0, 1] : [0, 1, 2]).SkipCountdown();
            (m.Fighters[0].S, m.Fighters[1].S, m.Fighters[2].S) = (5f, 8f, 10f);
            m.Hold(1, AttackX).Hold(60);
            Assert.Equal(allied, m.Fighters[1].Hp == Spec.MaxHp);
            Assert.Equal(!allied, m.Fighters[2].Hp == Spec.MaxHp);
        }
    }

    [Fact]
    public void RandomBattle_IsDeterministic()
    {
        var specs = Enumerable.Range(0, 4).Select(i => FighterSpec.ForWeapon((WeaponKind)(i % 3))).ToArray();
        var (a, b) = (new Match(specs), new Match(specs));
        // HP1000では決着まで長くかかる。
        var scripts = Enumerable.Range(0, 4).Select(i => InputScript.Create(40 + i, 30000)).ToArray();
        for (var tick = 0; tick < 30000 && !a.State.IsFinished; tick++)
        {
            InputButtons[] buttons = [.. scripts.Select(s => s[tick].Buttons)];
            a.Hold(1, buttons);
            b.Hold(1, buttons);
        }

        Assert.True(a.State.IsFinished);
        Assert.Equal(a.Fighters, b.Fighters);
        Assert.Equal(a.Projectiles, b.Projectiles);
        Assert.Equal((a.World, a.State), (b.World, b.State));
    }
}
