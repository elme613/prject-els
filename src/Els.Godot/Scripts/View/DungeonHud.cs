using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ダンジョン進行のHUD。画面上部のエリア・タイム・ボスHPバーと、GO表示・ボス登場の帯・結果画面を出す。
/// </summary>
public partial class DungeonHud : Control
{
    /// <summary>精鋭ボスの名前。練習場とダンジョンのボスも同じ。</summary>
    internal const string EliteBossName = "FOREST GOLEM KNIGHT";
    internal const string LargeBossName = "ANCIENT TITAN KNIGHT";
    internal const string AreaBossName = "ANCIENT RUINS COLOSSUS";

    /// <summary>決着の瞬間を見せるため、結果画面を出すまで待つティック数。</summary>
    internal const int ResultDelayTicks = 75;

    /// <summary>ボスバーの、削れた分が遅れて縮み始めるまでの速さ。</summary>
    private const float TrailSharpness = 2.6f;

    private static readonly Color Gold = new("ffd85a");
    private static readonly Color Outline = new(0f, 0f, 0f, 0.85f);

    private Label _progress = null!;
    private BossBar _bossBar = null!;
    private Label _go = null!;
    private Control _warning = null!;
    private Label _warningTitle = null!;
    private Label _warningName = null!;
    private Control _result = null!;
    private Label _resultTitle = null!;
    private Label _resultRankCaption = null!;
    private Label _resultRank = null!;
    private Label _resultStats = null!;
    private Label _resultPrompt = null!;

    /// <summary>結果画面の案内。null なら、ソロ用のやり直しのキーを出す。</summary>
    public string? ResultPrompt { get; set; }

    /// <summary>ラン中のステージの通し番号。null ならダンジョンのエリアを出す。ランの結果は別の画面が出すので、ここでは出さない。</summary>
    public int? RunFloor { get; set; }

    /// <summary>準備エリアなど、進行のない場所の名前。null でなければ、ステージとタイムの代わりに出す。</summary>
    public string? PlaceName { get; set; }

    private (int Area, int Tenths) _shownProgress = (-1, -1);
    private DungeonPhase? _shownResult;
    private float _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _progress = AddLabel(this, "Progress", 20, Colors.White, 0);
        HudStyle.ApplyText(_progress, 20, HudStyle.Ivory);
        Place(_progress, LayoutPreset.TopWide, 6f, 34f);
        _progress.Draw += () => HudStyle.DrawDivider(_progress, new Vector2(_progress.Size.X * 0.5f, _progress.Size.Y + 5f), 150f, HudStyle.Champagne, 3.5f);
        _bossBar = new BossBar { Name = "BossBar", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        AddChild(_bossBar);
        _bossBar.SetAnchorsPreset(LayoutPreset.CenterTop);

        // 横1280でも、左上のステータスに重ならない幅。
        (_bossBar.OffsetLeft, _bossBar.OffsetRight, _bossBar.OffsetTop, _bossBar.OffsetBottom) = (-268f, 268f, 48f, 96f);

        _go = AddLabel(this, "Go", 64, Gold, 16);
        _go.Text = "GO!! →";
        _go.SetAnchorsPreset(LayoutPreset.CenterRight);
        (_go.OffsetLeft, _go.OffsetRight, _go.OffsetTop, _go.OffsetBottom) = (-300f, -24f, -110f, -20f);
        BuildWarning();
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
            _bossBar.SetState(boss.Hp * fill, bossSpec.MaxHp, dungeon.IsBossEnraged, boss.IsSuperArmor, boss.IsCoreExposed && !boss.IsDefeated, _time, 1f - Mathf.Exp(-TrailSharpness * delta));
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
        RenderResult(dungeon);
    }

    /// <summary>ボスHPバーと登場の帯に出す、ボスの名前と格を決める。</summary>
    /// <param name="tierLabel">「大型ボス」など、登場の帯に添える格。null なら添えない。</param>
    public void SetBossInfo(string name, string? tierLabel = null)
    {
        _bossBar.BossName = name;
        _warningTitle.Text = tierLabel is null ? "WARNING!!" : $"WARNING!!  {tierLabel}";
        _warningName.Text = $"— {name} —";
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
        var progress = PlaceName is not null ? (int.MinValue, 0) : (RunFloor is { } floor ? -floor : dungeon.Area, dungeon.ElapsedTicks * 10 / FighterSim.TicksPerSecond);
        if (progress == _shownProgress)
        {
            return;
        }

        _shownProgress = progress;
        _progress.Text = PlaceName ?? $"{GetStageName(dungeon)}     {FormatTime(dungeon.ElapsedTicks)}";
    }

    private string GetStageName(in DungeonState dungeon) => RunFloor switch
    {
        >= RunRules.FloorCount => RunRules.GetFloorLabel(RunRules.FloorCount),
        { } floor => $"STAGE {RunRules.GetFloorLabel(floor)}",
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
        _warningTitle = AddLabel(panel, "Title", 58, new Color("ffd23c"), 14);
        Place(_warningTitle, LayoutPreset.TopWide, 8f, 82f);
        _warningName = AddLabel(panel, "Name", 30, Colors.White, 10);
        Place(_warningName, LayoutPreset.TopWide, 84f, 130f);
        SetBossInfo(EliteBossName);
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

    /// <summary>ボスの名前・HPゲージ・怒りとスーパーアーマーとコア露出の表示。</summary>
    private sealed partial class BossBar : Control
    {
        private const float GaugeTop = 28f;
        private const int TagFontSize = 11;
        private static readonly Color CoreCyan = new("22c8f0");
        private static readonly Color CoreGold = new("ffc02e");
        private readonly SlantedGauge _gauge = new() { Top = GaugeTop };
        private float _ratio;
        private float _trail;
        private int _hp;
        private float _max = 1f;
        private bool _enraged;
        private bool _superArmor;
        private bool _coreExposed;
        private float _time;

        public string BossName { get; set; } = EliteBossName;

        public override void _Ready()
        {
            AddChild(_gauge);

            // 怒り始める半分の位置に、印を付ける。
            _gauge.SetTick(0.5f);
        }

        public void SetState(float hp, float max, bool enraged, bool superArmor, bool coreExposed, float time, float trailBlend)
        {
            _ratio = Mathf.Clamp(hp / max, 0f, 1f);
            _trail = Mathf.Max(Mathf.Lerp(_trail, _ratio, trailBlend), _ratio);
            _hp = Mathf.CeilToInt(hp);
            _max = max;
            _enraged = enraged;
            _superArmor = superArmor;
            _coreExposed = coreExposed;
            _time = time;
            ShowGauge();
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = GetThemeDefaultFont();
            var pulse = GetPulse();
            var left = SlantedGauge.GetSlant(Size.Y - GaugeTop);
            HudStyle.DrawText(this, font, new Vector2(left, 20f), BossName, 18, _enraged ? HudStyle.Coral : HudStyle.Ivory);
            HudStyle.DrawText(this, font, new Vector2(0f, 20f), $"{_hp} / {_max:0}", 14, Colors.White, HorizontalAlignment.Right, Size.X);
            var tagX = left + font.GetStringSize(BossName, HorizontalAlignment.Left, -1f, 18).X + 12f;
            foreach (var (shown, label, color) in GetTags(pulse))
            {
                if (!shown)
                {
                    continue;
                }

                var width = font.GetStringSize(label, HorizontalAlignment.Left, -1f, TagFontSize).X + 18f;
                DrawStyleBox(HudStyle.CreatePill(color), new Rect2(tagX, 5f, width, 18f));
                HudStyle.DrawText(this, font, new Vector2(tagX + 9f, 18f), label, TagFontSize, Colors.White.Lerp(color, 0.5f * pulse));
                tagX += width + 5f;
            }
        }

        private float GetPulse() => 0.5f + (0.5f * Mathf.Sin(_time * 10f));

        private void ShowGauge()
        {
            var pulse = GetPulse();
            _gauge.SetRatio(_ratio, _trail);
            _gauge.SetFill(
                _enraged ? new Color("e0281c").Lerp(new Color("ff5a24"), pulse) : new Color("c42a44"),
                _enraged ? new Color("ff7a3a").Lerp(new Color("ffb060"), pulse) : new Color("ff8a72"));
            var alert = _coreExposed ? CoreCyan.Lerp(CoreGold, pulse) : new Color("ff6a3c");
            var alerting = _coreExposed || _superArmor;
            _gauge.SetBorder(alerting ? alert : HudStyle.Champagne, alerting ? 2f : 1.2f);
            _gauge.SetGlow(alert with { A = alerting ? 0.45f + (0.25f * pulse) : 0f });
        }

        private IEnumerable<(bool Shown, string Label, Color Color)> GetTags(float pulse) =>
        [
            (_coreExposed, "CORE EXPOSED!", CoreCyan.Lerp(CoreGold, pulse)),
            (_enraged, "ENRAGED", new Color("ff5a48")),
            (_superArmor, "SUPER ARMOR", new Color("ffa05a")),
        ];
    }
}
