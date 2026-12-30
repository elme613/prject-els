using System;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>オンラインの試合だけで使うHUD。全員のHPの小さなバー・対戦の合図と勝敗・相手待ちの案内を出す。</summary>
public partial class MatchHud : Control
{
    private const float BarHeight = 18f;

    /// <summary>対戦の合図で、1つの数字を見せるティック数。</summary>
    private const int CountTicks = PvpRules.CountdownTicks / 3;

    /// <summary>戦闘が始まってから「FIGHT!」を残すティック数。</summary>
    private const int FightTicks = 45;

    /// <summary>決着の瞬間を見せるため、勝敗を出すまで待つティック数。</summary>
    private const int ResultDelayTicks = 45;

    /// <summary>入力待ちがこの秒数続いたら案内を出す。一瞬の遅れでは点滅させない。</summary>
    private const float WaitingNoticeSeconds = 0.25f;

    private static readonly Color Gold = new("ffd85a");

    private readonly GaugeBar[] _bars = new GaugeBar[DungeonRules.MaxPlayers];
    private VBoxContainer _barRows = null!;
    private string[] _names = [];
    private Label _banner = null!;
    private Label _subtitle = null!;
    private Label _waiting = null!;
    private float _waitingSeconds;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _banner = AddCenteredLabel("Banner", 92, 22, -150f, -20f);
        _subtitle = AddCenteredLabel("Subtitle", 26, 8, -16f, 28f);
        _waiting = AddCenteredLabel("Waiting", 24, 8, 90f, 130f);
        _waiting.Text = "他のプレイヤーの入力を待っています…";
        Clear();
    }

    /// <summary>全員のHPバーを作る。戦闘HUDの左上の列に入れる。</summary>
    public Control CreatePlayerBars(float width)
    {
        _barRows = new VBoxContainer { Name = "PlayerBars", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _barRows.AddThemeConstantOverride("separation", 3);
        for (var i = 0; i < _bars.Length; i++)
        {
            _bars[i] = new GaugeBar
            {
                Name = $"Player{i + 1}",
                FillColor = ViewParts.GetPlayerColor(i).Darkened(0.25f),
                CustomMinimumSize = new Vector2(width, BarHeight),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _barRows.AddChild(_bars[i]);
        }

        return _barRows;
    }

    /// <summary>試合の参加者に合わせて表示を始める。</summary>
    /// <param name="names">各プレイヤーの名前。並びがプレイヤー番号になる。</param>
    public void Begin(string[] names, int localPlayer)
    {
        Clear();
        _names = names;
        _barRows.Visible = true;
        for (var i = 0; i < _bars.Length; i++)
        {
            _bars[i].Visible = i < names.Length;
            if (i < names.Length)
            {
                _bars[i].Caption = $"{(i == localPlayer ? "▶ " : "")}{ViewParts.GetPlayerTitle(i, names[i])}";
            }
        }
    }

    /// <summary>試合の表示をすべて消す。</summary>
    public void Clear()
    {
        _barRows.Visible = false;
        _banner.Visible = _subtitle.Visible = _waiting.Visible = false;
        _waitingSeconds = 0f;
    }

    public void RenderPlayers(ReadOnlySpan<FighterState> players, ReadOnlySpan<FighterSpec> specs)
    {
        for (var i = 0; i < players.Length; i++)
        {
            _bars[i].SetValue(players[i].Hp, specs[i].MaxHp);
            _bars[i].Modulate = players[i].IsDefeated ? new Color(1f, 1f, 1f, 0.45f) : Colors.White;
        }
    }

    /// <param name="waiting">相手の入力が届かず、試合が止まっているか。</param>
    public void RenderWaiting(bool waiting, float delta)
    {
        _waitingSeconds = waiting ? _waitingSeconds + delta : 0f;
        _waiting.Visible = _waitingSeconds >= WaitingNoticeSeconds;
    }

    /// <summary>対戦の合図と勝敗を出す。</summary>
    public void RenderPvp(in PvpState pvp, int localPlayer)
    {
        _banner.Visible = _subtitle.Visible = false;
        switch (pvp.Phase)
        {
            case PvpPhase.Countdown:
                var remaining = pvp.CountdownRemainingTicks;
                ShowBanner($"{Math.Max((remaining + CountTicks - 1) / CountTicks, 1)}", Colors.White, (CountTicks - (remaining % CountTicks)) % CountTicks);
                break;
            case PvpPhase.Fighting when pvp.PhaseTicks < FightTicks:
                ShowBanner("FIGHT!", Gold, pvp.PhaseTicks);
                break;
            case PvpPhase.Finished when pvp.PhaseTicks >= ResultDelayTicks:
                ShowResult(pvp, localPlayer);
                break;
        }
    }

    private void ShowResult(in PvpState pvp, int localPlayer)
    {
        var age = pvp.PhaseTicks - ResultDelayTicks;
        var winner = pvp.WinnerPlayerIndex;
        if (pvp.IsDraw)
        {
            ShowBanner("DRAW", Colors.White, age);
        }
        else if (winner >= 0)
        {
            ShowBanner($"WINNER: P{winner + 1}", ViewParts.GetPlayerColor(winner), age);
        }
        else
        {
            ShowBanner($"WINNER: TEAM {pvp.WinnerTeam + 1}", Gold, age);
        }

        _subtitle.Visible = true;
        var name = winner >= 0 ? $"{_names[winner]}{(winner == localPlayer ? "（あなた）" : "")} の勝ち　　" : "";
        _subtitle.Text = $"{name}[F4] メニュー";
    }

    /// <param name="age">出てからのティック数。大きく現れて、すぐ落ち着く。</param>
    private void ShowBanner(string text, Color color, int age)
    {
        _banner.Visible = true;
        _banner.Text = text;
        _banner.Modulate = color;
        _banner.PivotOffset = _banner.Size * 0.5f;
        _banner.Scale = Vector2.One * (1f + (0.6f * Mathf.Exp(-age * 0.25f)));
    }

    private Label AddCenteredLabel(string name, int fontSize, int outline, float top, float bottom)
    {
        var label = new Label
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeConstantOverride("outline_size", outline);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        AddChild(label);
        label.SetAnchorsPreset(LayoutPreset.HcenterWide);
        (label.OffsetLeft, label.OffsetRight, label.OffsetTop, label.OffsetBottom) = (0f, 0f, top, bottom);
        return label;
    }
}
