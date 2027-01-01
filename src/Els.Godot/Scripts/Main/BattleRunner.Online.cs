using System;
using Els.Game.Character;
using Els.Game.Net;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>オンラインの試合の進行。通信とロールバックの結果を、ソロと同じ描画・演出へ流す。</summary>
public partial class BattleRunner
{
    /// <summary>1ティックでこれより遠くへ動いたら瞬間移動とみなす距離(m)。最速の移動は約0.2m。</summary>
    private const float TeleportDistance = 1f;

    private NetSessionManager _net = null!;
    private MultiplayerLobbyHud _lobby = null!;

    /// <summary>進行中の試合。ソロの間は null。</summary>
    private RollbackSession? _session;
    private MatchPlayer[] _matchPlayers = [];
    private PvpState _pvp = new();
    private bool _isWaitingForRemote;

    /// <summary>試合中に抜けた人の知らせ。ロビーに戻ったときに出す。</summary>
    private string? _departureNotice;

    /// <summary>着せ替え画面で設定した自分の見た目。オンラインでも使い、試合の後に着直す。</summary>
    private ChibiAppearance _soloAppearance = ChibiPresets.Default;

    private void AddOnline()
    {
        _net = new NetSessionManager { Name = "Net", LoadoutProvider = weapon => _skillLoadouts.Get(weapon) };
        AddChild(_net);
        _net.StateChanged += OnNetStateChanged;
        _net.MatchStarted += BeginMatch;
        _net.ReturnedToLobby += OnReturnedToLobby;
        _net.PeerDisconnectedInMatch += OnPeerDisconnected;
        _net.DesyncOccurred += _ => _lobby.ShowToast("警告 : 他のプレイヤーと同期がずれました");
    }

    /// <summary>オプションより後に足し、ESC をロビーが先に受け取れるようにする。</summary>
    private void AddLobby()
    {
        _lobby = new MultiplayerLobbyHud { Name = "LobbyHud", IsBlocked = () => _options.Visible || _skillWindow.Visible };
        AddChild(_lobby);
        _lobby.Setup(_net, () => _soloAppearance);
        _lobby.OpenChanged += _ => UpdatePause();
    }

    /// <summary>オフラインでウインドウを開いている間だけ止める。オンラインで止めると、全員を待たせるか接続が切れる。</summary>
    private void UpdatePause() => GetTree().Paused = _net.State == NetSessionState.Offline && IsMenuOpen;

    /// <summary>自分の見た目を変え、ロビーにいれば他のプレイヤーにも伝える。試合中は、終わってから反映する。</summary>
    private void SetAppearance(ChibiAppearance appearance)
    {
        _soloAppearance = appearance;
        if (_session is null)
        {
            Fighter.ApplyAppearance(appearance);
        }

        _lobby.RefreshProfile();
        SavePlayer();
    }

    // --- 接続の移り変わり ---
    private void OnNetStateChanged()
    {
        UpdatePause();
        if (_net.State == NetSessionState.Offline && _session is not null)
        {
            EndMatch();
        }
    }

    private void OnReturnedToLobby()
    {
        EndMatch();
        _lobby.SetOpen(true);
        if (_departureNotice is not null)
        {
            _lobby.ShowNotice(_departureNotice);
        }
    }

    /// <summary>誰かが抜けると入力が揃わず続けられないので、ホストが全員をロビーへ戻す。クライアントはその合図を待つ。</summary>
    private void OnPeerDisconnected(int playerIndex)
    {
        if (_net.State != NetSessionState.InMatch)
        {
            return;
        }

        if (playerIndex < _matchPlayers.Length)
        {
            _departureNotice = $"{ViewParts.GetPlayerTitle(playerIndex, _matchPlayers[playerIndex].Name)} が切断したため、ロビーに戻りました";
        }

        _net.ReturnToLobby();
    }

    // --- 試合 ---
    private void BeginMatch(StartMatchMessage message)
    {
        // 直前のランの起伏や足場が混ざると全員の地形が食い違うので、必ず既定のステージから作る。
        ResetStage();

        // 対戦は、ダンジョンの最初のエリアの範囲で行う。
        var map = message.Mode == MatchMode.Pvp ? Stage.Map.WithBounds(DungeonRules.Area1MinS, DungeonRules.Area1MaxS) : Stage.Map;
        _session = new RollbackSession(new MatchConfig
        {
            Mode = message.Mode,
            Map = map,
            PlayerSpecs = Array.ConvertAll(message.Players, player => _spec with
            {
                Weapon = player.Weapon,
                Skills = player.Loadout.ApplyTo(SkillTable.ForWeapon(player.Weapon)),
            }),
            LocalPlayerIndex = _net.LocalPlayerIndex,
            InputDelay = message.InputDelay,
            SpawnS = SpawnS,
        });
        _matchPlayers = message.Players;
        _departureNotice = null;
        _isWaitingForRemote = false;

        SetUpBattle(_session.Simulation.Specs, message.Players.Length, _net.LocalPlayerIndex, _session.CurrentProjectiles.Length);
        LoadFrame(_session);
        _training = false;
        BattleHud.ShowTraining(false);
        for (var i = 0; i < message.Players.Length; i++)
        {
            var player = message.Players[i];
            var view = GetFighterView(i);
            view.Visible = true;
            view.ApplyAppearance(player.Appearance);
            view.SetWeapon(player.Weapon);
            view.SetNameTag(ViewParts.GetPlayerTitle(i, player.Name), ViewParts.GetPlayerColor(i), row: i);
        }

        HideExtraFighters();
        BattleHud.InMatch = true;
        BattleHud.Setup(_specs[_localPlayer]);
        BattleHud.Dungeon.ResultPrompt = "[F4] メニュー";
        BattleHud.Match.Begin(Array.ConvertAll(message.Players, player => player.Name), _localPlayer);
        ResetViews();
        _lobby.Session = _session;
        _lobby.SetOpen(false);
    }

    /// <summary>試合を片付け、ソロのダンジョンを最初から始める。</summary>
    private void EndMatch()
    {
        _session = null;
        _lobby.Session = null;
        _pvp = new PvpState();
        Fighter.ApplyAppearance(_soloAppearance);
        Fighter.SetWeapon(_spec.Weapon);
        Fighter.SetNameTag(null, Colors.White);
        BattleHud.InMatch = false;
        BattleHud.Setup(_spec);
        BattleHud.Dungeon.ResultPrompt = null;
        BattleHud.Match.Clear();
        StartTraining();
        HideExtraFighters();
    }

    private FighterView3D GetFighterView(int index)
    {
        while (_fighters.Count <= index)
        {
            var view = new FighterView3D { Name = $"Fighter{_fighters.Count + 1}" };
            Stage.AddChild(view);
            view.BoxesVisible = Fighter.BoxesVisible;
            _fighters.Add(view);
        }

        return _fighters[index];
    }

    /// <summary>今の戦闘にいないプレイヤーの表示を隠す。</summary>
    private void HideExtraFighters()
    {
        for (var i = _playerCount; i < _fighters.Count; i++)
        {
            _fighters[i].Visible = false;
        }
    }

    private void StepMatch(RollbackSession session)
    {
        _net.PollInGame(session);
        if (_session != session)
        {
            // 届いた知らせで試合が終わった。
            return;
        }

        session.SetLocalInput(IsMenuOpen ? InputFrame.Empty : ReadInput());
        _net.SendLocalInputs(session);

        // 補間も演出も、最後に画面へ出した状態を起点にする。やり直しで位置が直っても滑らかにつながり、その間の出来事も拾える。
        HoldFrame();
        _isWaitingForRemote = !session.AdvanceFrame(_events);
        if (_isWaitingForRemote)
        {
            return;
        }

        var prevPhase = _dungeon.Phase;
        LoadFrame(session);
        RecoverMissedEvents();
        PlayEvents();
        if (_hasEnemies && prevPhase != DungeonPhase.StageClear && _dungeon.Phase == DungeonPhase.StageClear)
        {
            _skillTypography.ShowWipeout();
            Audio.PlayWipeout();
        }
        UpdateBgm();
    }

    /// <summary>試合の今の状態を、描画用に写し取る。</summary>
    private void LoadFrame(RollbackSession session)
    {
        session.CurrentFighters.CopyTo(_current);
        session.CurrentProjectiles.CopyTo(_projectiles);
        _world = session.World;
        _dungeon = session.Dungeon;
        _pvp = session.Pvp;
    }

    /// <summary>
    /// 相手の入力は遅れて届くので、技の出始めや当たりは、出来事の伝わらない「やり直したフレーム」で起きやすい。
    /// 最後に画面へ出した状態との違いから補い、相手のスキルや攻撃も音と演出が出るようにする。
    /// </summary>
    private void RecoverMissedEvents()
    {
        for (var i = 0; i < _current.Length; i++)
        {
            ref readonly var previous = ref _previous[i];
            ref readonly var current = ref _current[i];
            ref var events = ref _events[i];
            if (current.ActiveMove != MoveId.None && current.AttackInstanceId > previous.AttackInstanceId)
            {
                events |= FighterEvents.AttackStarted;
                if (_specs[i].Skills.Find(current.ActiveMove) is not null)
                {
                    events |= FighterEvents.SkillActivated;
                }
            }

            if (current.ActiveMove == MoveId.StaffSkillTeleport
                && new Vector2(current.S - previous.S, current.Y - previous.Y).Length() > TeleportDistance)
            {
                events |= FighterEvents.Teleported;
            }

            if (current.Hp < previous.Hp && (events & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed)) == 0)
            {
                events |= current.IsReacting ? FighterEvents.HitReceived : FighterEvents.SuperArmorAbsorbed;
            }
        }
    }

    private void RenderMatchHud(float delta)
    {
        BattleHud.Match.RenderPlayers(_current.AsSpan(0, _playerCount), _specs);
        BattleHud.Match.RenderWaiting(_isWaitingForRemote, delta);
        if (!_hasEnemies)
        {
            BattleHud.Match.RenderPvp(_pvp, _localPlayer);
        }
    }
}
