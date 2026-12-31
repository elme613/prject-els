using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ダンジョン進行のHUD。画面上部のエリア・タイム・ボスHPバーと、GO表示・ボス登場の帯・結果画面を出す。
/// </summary>
public partial class DungeonHud : Control
{
    private const string BossName = "FOREST GOLEM KNIGHT";

    /// <summary>決着の瞬間を見せるため、結果画面を出すまで待つティック数。</summary>
    internal const int ResultDelayTicks = 75;

    /// <summary>ボスバーの、削れた分が遅れて縮み始めるまでの速さ。</summary>
    private const float TrailSharpness = 2.6f;

    private static readonly Color Gold = new("ffd85a");
    private static readonly Color Outline = new(0f, 0f, 0f, 0.85f);

    private Label _progress = null!;
    private BossBar _bossBar = null!;
    private Label _go = null!;
    private Control _wipeout = null!;
    private float _wipeoutTime = float.MaxValue;
    private Control _warning = null!;
    private Control _result = null!;
    private Label _resultTitle = null!;
    private Label _resultRankCaption = null!;
    private Label _resultRank = null!;
    private Label _resultStats = null!;
    private Label _resultPrompt = null!;
    /// <summary>結果画面の案内。null なら、ソロ用のやり直しのキーを出す。</summary>
    public string? ResultPrompt { get; set; }

    /// <summary>ラン中のフロア番号。null ならダンジョンのエリアを出す。ランの結果は別の画面が出すので、ここでは出さない。</summary>
    public int? RunFloor { get; set; }

    private (int Area, int Tenths) _shownProgress = (-1, -1);
    private DungeonPhase? _shownResult;
    private float _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _progress = AddLabel(this, "Progress", 24, Colors.White, 8);
        Place(_progress, LayoutPreset.TopWide, 10f, 44f);
        _bossBar = new BossBar { Name = "BossBar", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        AddChild(_bossBar);
        _bossBar.SetAnchorsPreset(LayoutPreset.CenterTop);

        // 横1280でも、左上のステータスに重ならない幅。
        (_bossBar.OffsetLeft, _bossBar.OffsetRight, _bossBar.OffsetTop, _bossBar.OffsetBottom) = (-268f, 268f, 48f, 108f);

        _go = AddLabel(this, "Go", 64, Gold, 16);
        _go.Text = "GO!! →";
        _go.SetAnchorsPreset(LayoutPreset.CenterRight);
        (_go.OffsetLeft, _go.OffsetRight, _go.OffsetTop, _go.OffsetBottom) = (-300f, -24f, -110f, -20f);
        BuildWarning();
        BuildWipeout();
        BuildResult();
    }

    public void Render(in DungeonState dungeon, in FighterState boss, FighterSpec bossSpec, float delta)
    {
        _time += delta;
        RenderProgress(dungeon);

        var fighting = dungeon.Phase is DungeonPhase.BossIntro or DungeonPhase.BossFight || (dungeon.IsFinished && dungeon.Area == 3);
        _bossBar.Visible = fighting && !(dungeon.IsFinished && dungeon.PhaseTicks > ResultDelayTicks);
        if (_bossBar.Visible)
        {
            // 登場演出の間に、空のバーを満たしていく。
            var fill = dungeon.Phase == DungeonPhase.BossIntro ? Mathf.SmoothStep(0.25f, 1f, (float)dungeon.PhaseTicks / DungeonRules.BossIntroTicks) : 1f;
            _bossBar.SetState(boss.Hp * fill, bossSpec.MaxHp, dungeon.IsBossEnraged, boss.IsSuperArmor, _time, 1f - Mathf.Exp(-TrailSharpness * delta));
        }

        _go.Visible = dungeon.Phase is DungeonPhase.GoToWave2 or DungeonPhase.GoToBoss;
        if (_go.Visible)
        {
            var blink = 0.5f + (0.5f * Mathf.Sin(_time * 9f));
            _go.Modulate = Colors.White with { A = 0.25f + (0.75f * blink) };
            _go.PivotOffset = _go.Size * 0.5f;
            _go.Scale = Vector2.One * (1f + (0.06f * blink));
        }

        RenderWarning(dungeon);
        RenderWipeout(delta);
        RenderResult(dungeon);
    }

    internal static Color GetRankColor(DungeonRank rank) => rank switch
    {
        DungeonRank.S => new Color("ffe15a"),
        DungeonRank.A => new Color("ff8a6a"),
        DungeonRank.B => new Color("7fc8ff"),
        _ => new Color("b9d3a8"),
    };

    /// <summary>ティック数を「00:42.3」の形にする。</summary>
    internal static string FormatTime(int ticks)
    {
        var tenths = ticks * 10 / FighterSim.TicksPerSecond;
        return $"{tenths / 600:00}:{tenths / 10 % 60:00}.{tenths % 10}";
    }

    private void RenderProgress(in DungeonState dungeon)
    {
        var progress = (RunFloor is { } floor ? -floor : dungeon.Area, dungeon.ElapsedTicks * 10 / FighterSim.TicksPerSecond);
        if (progress == _shownProgress)
        {
            return;
        }

        _shownProgress = progress;
        _progress.Text = $"{GetStageName(dungeon)}     {FormatTime(dungeon.ElapsedTicks)}";
    }

    private string GetStageName(in DungeonState dungeon) => RunFloor switch
    {
        RunRules.BossFloor => $"FLOOR {RunFloor}/{RunRules.FloorCount}  BOSS",
        RunRules.EliteFloor => $"FLOOR {RunFloor}/{RunRules.FloorCount}  精鋭",
        not null => $"FLOOR {RunFloor}/{RunRules.FloorCount}",
        null when dungeon.Area == 3 => "BOSS",
        null => $"AREA {dungeon.Area}/3",
    };

    private void RenderWarning(in DungeonState dungeon)
    {
        _warning.Visible = dungeon.Phase == DungeonPhase.BossIntro;
        if (!_warning.Visible)
        {
            return;
        }

        // 一気に開き、点滅しながら残って、最後に薄れる。
        var t = (float)dungeon.PhaseTicks / DungeonRules.BossIntroTicks;
        _warning.PivotOffset = _warning.Size * 0.5f;
        _warning.Scale = new Vector2(1f, 1f - Mathf.Exp(-t * 18f));
        var pulse = 0.8f + (0.2f * Mathf.Sin(_time * 16f));
        _warning.Modulate = new Color(pulse, pulse, pulse, Mathf.Clamp((1f - t) / 0.15f, 0f, 1f));
    }

    private void RenderResult(in DungeonState dungeon)
    {
        var ended = dungeon.IsFinished && dungeon.PhaseTicks > ResultDelayTicks;
        _progress.Visible = !ended;
        _result.Visible = ended && RunFloor is null;
        if (!_result.Visible)
        {
            _shownResult = null;
            return;
        }

        if (_shownResult != dungeon.Phase)
        {
            _shownResult = dungeon.Phase;
            ShowResult(dungeon);
        }

        var age = (dungeon.PhaseTicks - ResultDelayTicks) / (float)FighterSim.TicksPerSecond;
        _result.Modulate = Colors.White with { A = Mathf.Clamp(age / 0.3f, 0f, 1f) };

        // ランクは少し遅れて、上から判を押すように現れる。
        var stamp = Mathf.Clamp((age - 0.45f) / 0.22f, 0f, 1f);
        _resultRank.PivotOffset = _resultRank.Size * 0.5f;
        _resultRank.Scale = Vector2.One * Mathf.Lerp(2.6f, 1f, stamp * stamp);
        _resultRank.Modulate = Colors.White with { A = stamp };
        _resultPrompt.Modulate = Colors.White with { A = 0.55f + (0.45f * Mathf.Sin(_time * 4f)) };
    }

    private void ShowResult(in DungeonState dungeon)
    {
        var clear = dungeon.Phase == DungeonPhase.StageClear;
        _resultTitle.Text = clear ? "STAGE CLEAR!!" : "DEFEATED...";
        _resultTitle.AddThemeColorOverride("font_color", clear ? Gold : new Color("e0646a"));
        _resultRankCaption.Visible = _resultRank.Visible = clear;
        _resultRank.Text = dungeon.Rank.ToString();
        _resultRank.AddThemeColorOverride("font_color", GetRankColor(dungeon.Rank));
        _resultStats.Text = clear
            ? $"クリアタイム　{FormatTime(dungeon.ElapsedTicks)}\n最大コンボ　{dungeon.MaxCombo} HIT\n被ダメージ　{dungeon.DamageTaken}"
            : $"到達　{(dungeon.Area == 3 ? "BOSS" : $"AREA {dungeon.Area}/3")}　　撃破数　{dungeon.TotalEnemiesDefeated}";
        _resultPrompt.Text = ResultPrompt ?? (clear ? "Rキーで再挑戦" : "Rキーでリトライ");
    }

    /// <summary>フロアを一掃したときの WIPEOUT 表示を出す。</summary>
    public void ShowWipeout() => _wipeoutTime = 0f;

    private void BuildWipeout()
    {
        // ゼンゼロ風に、斜めの黒帯へ黄色い太字を大きく出す。
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.02f, 0.02f, 0.03f, 0.88f),
            BorderColor = new Color("ffd23c"), BorderWidthTop = 6, BorderWidthBottom = 6,
        };
        var panel = new Panel { Name = "Wipeout", Visible = false, MouseFilter = MouseFilterEnum.Ignore, Rotation = -0.045f };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        panel.SetAnchorsPreset(LayoutPreset.HcenterWide);
        (panel.OffsetLeft, panel.OffsetRight, panel.OffsetTop, panel.OffsetBottom) = (0f, 0f, -95f, 55f);
        _wipeout = panel;
        Place(AddLabel(panel, "Title", 104, new Color("ffd23c"), 18, "WIPEOUT"), LayoutPreset.TopWide, 0f, 130f);
        Place(AddLabel(panel, "Sub", 26, Colors.White, 8, "— NEXT FLOOR UNLOCKED —"), LayoutPreset.TopWide, 118f, 150f);
    }

    private void RenderWipeout(float delta)
    {
        const float duration = 1.25f;
        _wipeoutTime += delta;
        _wipeout.Visible = _wipeoutTime < duration;
        if (!_wipeout.Visible)
        {
            return;
        }

        var t = _wipeoutTime;
        _wipeout.PivotOffset = _wipeout.Size * 0.5f;

        // 左から勢いよく入り、少し止まって、右へ抜けながら薄れる。
        var enter = Mathf.Clamp(t / 0.18f, 0f, 1f);
        var exit = Mathf.Clamp((t - 0.95f) / 0.3f, 0f, 1f);
        var slide = Mathf.Lerp(-1400f, 0f, 1f - Mathf.Pow(1f - enter, 3f)) + (exit * exit * 1400f);
        _wipeout.Position = new Vector2(slide, _wipeout.Position.Y);
        var pop = 1f + (0.12f * Mathf.Exp(-t * 9f) * Mathf.Sin(t * 22f));
        _wipeout.Scale = new Vector2(pop, pop);
        _wipeout.Modulate = Colors.White with { A = 1f - exit };
    }

    private void BuildWarning()
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.42f, 0.02f, 0.03f, 0.86f), BorderColor = new Color("ffb02e"), BorderWidthTop = 5, BorderWidthBottom = 5,
        };
        var panel = new Panel { Name = "Warning", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        panel.SetAnchorsPreset(LayoutPreset.HcenterWide);
        (panel.OffsetLeft, panel.OffsetRight, panel.OffsetTop, panel.OffsetBottom) = (0f, 0f, -120f, 20f);
        _warning = panel;
        Place(AddLabel(panel, "Title", 58, new Color("ffd23c"), 14, "WARNING!!"), LayoutPreset.TopWide, 8f, 82f);
        Place(AddLabel(panel, "Name", 30, Colors.White, 10, $"— {BossName} —"), LayoutPreset.TopWide, 84f, 130f);
    }

    private void BuildResult()
    {
        var shade = new ColorRect { Name = "Result", Color = new Color(0.02f, 0.03f, 0.06f, 0.72f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _result = shade;

        var rows = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 6);
        shade.AddChild(rows);
        rows.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _resultTitle = AddLabel(rows, "Title", 76, Gold, 18);
        _resultRankCaption = AddLabel(rows, "RankCaption", 22, new Color("dfe6f0"), 6, "RANK");
        _resultRank = AddLabel(rows, "Rank", 150, Gold, 26);
        _resultRank.AddThemeConstantOverride("line_spacing", 0);
        _resultStats = AddLabel(rows, "Stats", 28, Colors.White, 8);
        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 14f), MouseFilter = MouseFilterEnum.Ignore });
        _resultPrompt = AddLabel(rows, "Prompt", 26, new Color("ffe9a8"), 8);
    }

    private static void Place(Control control, LayoutPreset preset, float top, float bottom)
    {
        control.SetAnchorsPreset(preset);
        (control.OffsetLeft, control.OffsetRight, control.OffsetTop, control.OffsetBottom) = (0f, 0f, top, bottom);
    }

    private static Label AddLabel(Node parent, string name, int fontSize, Color color, int outline, string text = "")
    {
        var label = new Label
        {
            Name = name,
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeConstantOverride("outline_size", outline);
        label.AddThemeColorOverride("font_outline_color", Outline);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    /// <summary>ボスの名前・HPゲージ・怒りとスーパーアーマーの表示。</summary>
    private sealed partial class BossBar : Control
    {
        private const float GaugeTop = 28f;
        private static readonly Color Back = new(0.05f, 0.04f, 0.06f, 0.92f);
        private float _ratio;
        private float _trail;
        private int _hp;
        private float _max = 1f;
        private bool _enraged;
        private bool _superArmor;
        private float _time;

        public void SetState(float hp, float max, bool enraged, bool superArmor, float time, float trailBlend)
        {
            _ratio = Mathf.Clamp(hp / max, 0f, 1f);
            _trail = Mathf.Max(Mathf.Lerp(_trail, _ratio, trailBlend), _ratio);
            _hp = Mathf.CeilToInt(hp);
            _max = max;
            _enraged = enraged;
            _superArmor = superArmor;
            _time = time;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = GetThemeDefaultFont();
            var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 10f));
            Text(font, new Vector2(2f, 21f), BossName, HorizontalAlignment.Left, 20, _enraged ? new Color("ff9a7a") : Colors.White);
            Text(font, new Vector2(2f, 21f), $"{_hp} / {_max:0}", HorizontalAlignment.Right, 15, Colors.White);
            var tagX = font.GetStringSize(BossName, HorizontalAlignment.Left, -1f, 20).X + 16f;
            foreach (var (shown, label, color) in GetTags())
            {
                if (!shown)
                {
                    continue;
                }

                var width = font.GetStringSize(label, HorizontalAlignment.Left, -1f, 13).X + 14f;
                DrawRect(new Rect2(tagX, 5f, width, 19f), color with { A = 0.6f + (0.4f * pulse) });
                DrawString(font, new Vector2(tagX + 7f, 19f), label, HorizontalAlignment.Left, -1f, 13);
                tagX += width + 6f;
            }

            var gauge = new Rect2(0f, GaugeTop, Size.X, Size.Y - GaugeTop);
            DrawRect(gauge, Back);
            var inner = gauge.Grow(-4f);
            DrawRect(inner with { Size = new Vector2(inner.Size.X * _trail, inner.Size.Y) }, new Color("ffe9b0"));
            var fill = inner with { Size = new Vector2(inner.Size.X * _ratio, inner.Size.Y) };
            DrawRect(fill, _enraged ? new Color("ff3a1e").Lerp(new Color("ff7a2a"), pulse) : new Color("d3262f"));
            DrawRect(fill with { Size = new Vector2(fill.Size.X, fill.Size.Y * 0.4f) }, new Color(1f, 1f, 1f, 0.22f));

            // 怒り始める半分の位置に、印を付ける。
            var half = inner.Position.X + (inner.Size.X * 0.5f);
            DrawLine(new Vector2(half, inner.Position.Y), new Vector2(half, inner.End.Y), new Color(0f, 0f, 0f, 0.6f), 3f);
            DrawRect(gauge, _superArmor ? new Color("ff4a30") : new Color("c9a25a"), filled: false, width: _superArmor ? 4f : 2f);
        }

        private IEnumerable<(bool Shown, string Label, Color Color)> GetTags() =>
        [
            (_enraged, "ENRAGED", new Color("c4201a")),
            (_superArmor, "SUPER ARMOR", new Color("d9641e")),
        ];

        private void Text(Font font, Vector2 position, string text, HorizontalAlignment alignment, int size, Color color)
        {
            var width = Size.X - 4f;
            DrawStringOutline(font, position, text, alignment, width, size, 6, Outline);
            DrawString(font, position, text, alignment, width, size, color);
        }
    }
}
