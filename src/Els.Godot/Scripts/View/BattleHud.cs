using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>画面左上の戦闘HUD（HP・MP・スキル枠・敵AIの状態）と、スキル発動時の暗幕・カットイン。</summary>
[GlobalClass]
public partial class BattleHud : CanvasLayer
{
    private const float CurtainAlpha = 0f; // 暗転は背景だけを暗くする3Dの幕で行う。

    /// <summary>炸裂の瞬間に画面を染める光の濃さと、消える速さ。</summary>
    private const float FlashAlpha = 0.34f;
    private const float FlashSharpness = 11f;

    /// <summary>暗転が短くても技名を読めるよう、明けた後にカットインを残す秒数。</summary>
    private const float CutInHoldSeconds = 0.35f;
    private const float CutInHeight = 84f;

    /// <summary>左上のHUDの、画面端からの余白・ゲージの幅・スキル枠の間隔。ボスHPバー（画面中央から左右320px）の左に収める。</summary>
    private const float StatusMargin = 10f;
    private const float GaugeWidth = 282f;
    private const int SlotGap = 6;

    /// <summary>スキル枠1つの大きさ。4つと間隔で、ちょうどゲージの幅になる。</summary>
    private static readonly Vector2 SlotSize = new((GaugeWidth - (SlotGap * (SkillTable.SlotCount - 1))) / SkillTable.SlotCount, 66f);

    /// <summary>スキル枠に表示するキーと、操作方式の名前。<see cref="SetKeyLabels"/> で切り替わる。</summary>
    private string[] _slotKeys = ["", "", "", ""];

    private readonly SkillSlotView?[] _slots = new SkillSlotView?[SkillTable.SlotCount];
    private ColorRect _curtain = null!;
    private ColorRect _flash = null!;
    private Control _cutIn = null!;
    private StyleBoxFlat _cutInStyle = null!;
    private Label _cutInLabel = null!;
    private GaugeBar _hp = null!;
    private GaugeBar _mp = null!;
    private GaugeBar _motivation = null!;
    private Label _aiLabel = null!;
    private Label _helpLabel = null!;
    private Label _meditationBadge = null!;
    private Label _mpGainBadge = null!;
    private Label _seriousBadge = null!;
    private Label _trainingBadge = null!;
    private Label _weaponLabel = null!;
    private HBoxContainer _slotRow = null!;
    private VBoxContainer _build = null!;

    /// <summary>ダンジョンの進行・ボスHP・結果の表示。</summary>
    public DungeonHud Dungeon { get; private set; } = null!;

    /// <summary>オンラインの試合だけで使う、全員のHP・対戦の合図と勝敗の表示。</summary>
    public MatchHud Match { get; private set; } = null!;

    /// <summary>ラン中か。武器は出撃したときのまま変えられない。変えたら <see cref="Setup"/> を呼び直す。</summary>
    public bool InRun { get; set; }

    /// <summary>オンラインの試合中か。変えたら <see cref="Setup"/> を呼び直す。</summary>
    public bool InMatch { get; set; }

    private float _cutInRemaining;
    private float _cutInAge;
    private bool? _shownAi;

    public override void _Ready()
    {
        _curtain = new ColorRect { Name = "Curtain", Color = new Color(0.02f, 0.01f, 0.07f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _flash = new ColorRect { Name = "Flash", Color = Colors.Transparent, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_flash);
        _flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        BuildCutIn();
        Match = new MatchHud { Name = "Match" };
        BuildStatusPanel();
        Dungeon = new DungeonHud { Name = "Dungeon" };
        AddChild(Dungeon);
        AddChild(Match);
    }

    /// <summary>プレイヤーの武器とスキル構成に合わせて、スキル枠と案内を作り直す。</summary>
    public void Setup(FighterSpec spec)
    {
        // 試合中は武器も敵AIも変えられないので、切り替えの案内を出さない。
        _weaponLabel.Text = $"武器 : {ViewParts.GetWeaponName(spec.Weapon)}{(InMatch || InRun ? "" : "   [1]大剣  [2]弓  [3]杖")}";
        _aiLabel.Visible = !InMatch;
        foreach (var child in _slotRow.GetChildren())
        {
            // 解放はフレームの終わりなので、新しい枠と並んで見えないよう先に外す。
            _slotRow.RemoveChild(child);
            child.QueueFree();
        }

        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = null;
            if (spec.Skills[i] is not { } skill)
            {
                continue;
            }

            var slot = new SkillSlotView
            {
                Name = $"Skill{i + 1}",
                Key = _slotKeys[i],
                SkillName = spec.Moves[skill.MoveId].Name,
                Icon = SkillIcons.GetIcon(skill.MoveId),
                TooltipText = SkillIcons.Tooltip(skill),
                MpCost = skill.MpCost,
                CooldownTicks = skill.CooldownTicks,
                Accent = SwingPose.Get(skill.MoveId).Color,
                FrameColor = SkillIcons.FrameColor(skill),
                CustomMinimumSize = SlotSize,
            };
            _slotRow.AddChild(slot);
            _slots[i] = slot;
        }
    }

    /// <summary>キー割り当てに合わせて、スキル枠のキー表示と案内ラベルを切り替える。</summary>
    /// <param name="slotKeys">スキル1〜4のキーの表示名。</param>
    public void SetKeyLabels(string[] slotKeys, string schemeName)
    {
        _slotKeys = slotKeys;
        _helpLabel.Text = $"[ESC] オプション   [Tab] スキル配置   [Ctrl] 本気モード   [F6] {schemeName}";
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } slot)
            {
                slot.Key = _slotKeys[i];
            }
        }
    }

    /// <param name="skillFocus">スキルの見せ場の強さ（0〜1）。暗転中が 1 で、その割合だけ画面を暗くする。</param>
    public void Render(in FighterState player, FighterSpec spec, float skillFocus, bool aiEnabled, float delta)
    {
        _hp.SetValue(player.Hp, spec.MaxHp);
        _mp.SetValue(player.Mp, spec.MaxMp);
        _motivation.Caption = $"やる気 {new string('●', player.MotivationStacks)}{new string('○', FighterState.MaxMotivationStacks - player.MotivationStacks)}";
        _motivation.SetValue(player.MotivationGauge, FighterState.MotivationGaugeMax);
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i]?.SetState(player.Mp, player.GetSkillCooldown(i));
        }

        _seriousBadge.Visible = player.SeriousModeTimer > 0;
        if (_seriousBadge.Visible)
        {
            var seconds = Mathf.CeilToInt((float)player.SeriousModeTimer / FighterSim.TicksPerSecond);
            _seriousBadge.Text = player.SeriousTransformTimer > 0 ? "本気モード 変身中…" : $"本気モード 与ダメ×{FighterState.SeriousDamageScale:0.00}  {seconds}秒";
        }

        _meditationBadge.Visible = player.IsMeditating;
        _mpGainBadge.Visible = player.MpGainBuffTimer > 0;
        if (_mpGainBadge.Visible)
        {
            var seconds = Mathf.CeilToInt((float)player.MpGainBuffTimer / FighterSim.TicksPerSecond);
            _mpGainBadge.Text = $"MP回収 ×{FighterState.MpGainBuffScale:0}  {seconds}秒";
        }

        ShowEnemyAi(aiEnabled);
        var target = CurtainAlpha * skillFocus;
        _curtain.Color = _curtain.Color with { A = Mathf.Lerp(_curtain.Color.A, target, ViewParts.Damp(target > _curtain.Color.A ? 40f : 12f, delta)) };
        _flash.Color = _flash.Color with { A = Mathf.Lerp(_flash.Color.A, 0f, ViewParts.Damp(FlashSharpness, delta)) };
        _flash.Visible = _flash.Color.A > 0.005f;
        UpdateCutIn(delta);
    }

    /// <summary>このランで取った強化カードの一覧を出す。1枚もなければ何も出さない。</summary>
    public void ShowBuild(in UpgradeStackCounts cards)
    {
        foreach (var child in _build.GetChildren())
        {
            _build.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var card in UpgradeCatalog.All)
        {
            var count = cards[card.Id];
            if (count == 0)
            {
                continue;
            }

            var color = ViewParts.GetRarityColor(card.Rarity);
            var style = new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.12f, 0.78f), BorderColor = color, BorderWidthLeft = 4, ContentMarginLeft = 10f, ContentMarginRight = 10f,
                ContentMarginTop = 1f, ContentMarginBottom = 1f,
            };
            style.SetCornerRadiusAll(4);
            var label = new Label
            {
                Text = count > 1 ? $"{card.DisplayName} ×{count}" : card.DisplayName,
                Modulate = Colors.White,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                TooltipText = card.Description,
            };
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AddThemeColorOverride("font_color", color.Lightened(0.35f));
            label.AddThemeStyleboxOverride("normal", style);
            _build.AddChild(label);
        }
    }

    /// <summary>トレーニングモードの表示を切り替える。</summary>
    public void ShowTraining(bool training) => _trainingBadge.Visible = training;

    /// <summary>敵AIの状態の表示を切り替える。一時停止中のオプション画面からも呼ばれる。</summary>
    public void ShowEnemyAi(bool enabled)
    {
        if (_shownAi == enabled)
        {
            return;
        }

        _shownAi = enabled;
        _aiLabel.Text = $"敵AI : {(enabled ? "ON（実戦）" : "OFF（練習カカシ）")}   [B] 切替";
        _aiLabel.Modulate = enabled ? new Color("ffb0a0") : new Color("b8e0b8");
    }

    /// <summary>スキルが炸裂した瞬間、画面を技の色で一瞬だけ染める。</summary>
    public void Flash(Color color) => _flash.Color = color.Lerp(Colors.White, 0.55f) with { A = FlashAlpha };

    public void ShowCutIn(SkillDef skill)
    {
        _cutInLabel.Text = $"{skill.DisplayName}!!";
        _cutInStyle.BgColor = SwingPose.Get(skill.MoveId).Color.Darkened(0.45f) with { A = 0.88f };
        _cutInRemaining = CutInHoldSeconds;
        _cutInAge = 0f;
    }

    /// <summary>暗転中のカットインを消さずに保つ。</summary>
    public void HoldCutIn() => _cutInRemaining = Mathf.Max(_cutInRemaining, CutInHoldSeconds);

    public void Clear()
    {
        _cutInRemaining = 0f;
        _cutIn.Visible = false;
        _curtain.Color = _curtain.Color with { A = 0f };
        _flash.Color = Colors.Transparent;
    }

    private void UpdateCutIn(float delta)
    {
        _cutInRemaining = Mathf.Max(_cutInRemaining - delta, 0f);
        _cutIn.Visible = _cutInRemaining > 0f;
        if (!_cutIn.Visible)
        {
            return;
        }

        // 帯は一気に開き、文字は横から滑り込む。最後は薄れて消える。
        _cutInAge += delta;
        var open = 1f - Mathf.Exp(-_cutInAge * 28f);
        _cutIn.PivotOffset = _cutIn.Size * 0.5f;
        _cutIn.Scale = new Vector2(1f, open);
        _cutInLabel.Position = new Vector2((1f - open) * -420f, 0f);
        _cutIn.Modulate = Colors.White with { A = Mathf.Clamp(_cutInRemaining / 0.2f, 0f, 1f) };
    }

    private void BuildCutIn()
    {
        _cutInStyle = new StyleBoxFlat { BorderColor = new Color(1f, 1f, 1f, 0.85f), BorderWidthTop = 3, BorderWidthBottom = 3 };
        var panel = new Panel { Name = "CutIn", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", _cutInStyle);
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        panel.OffsetTop = 118f;
        panel.OffsetBottom = 118f + CutInHeight;
        _cutIn = panel;

        _cutInLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _cutInLabel.AddThemeFontSizeOverride("font_size", 56);
        _cutInLabel.AddThemeConstantOverride("outline_size", 14);
        _cutInLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        panel.AddChild(_cutInLabel);
        _cutInLabel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private void BuildStatusPanel()
    {
        var status = new VBoxContainer { Name = "Status", Position = new Vector2(StatusMargin, StatusMargin), MouseFilter = Control.MouseFilterEnum.Ignore };
        status.AddThemeConstantOverride("separation", 5);
        AddChild(status);

        var style = ViewParts.CreatePanelStyle();
        style.SetContentMarginAll(8f);
        var panel = new PanelContainer { Name = "Panel", MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        status.AddChild(panel);
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 5);
        panel.AddChild(rows);

        _hp = new GaugeBar { Name = "Hp", Caption = "HP", FillColor = new Color("35c46a"), CustomMinimumSize = new Vector2(GaugeWidth, 24f) };
        _mp = new GaugeBar
        {
            Name = "Mp", Caption = "MP", FillColor = new Color("2f86ff"), TickInterval = 100f, CustomMinimumSize = new Vector2(GaugeWidth, 20f),
        };
        _motivation = new GaugeBar
        {
            Name = "Motivation", Caption = "やる気 ○○○", FillColor = new Color("ff8a2a"),
            CustomMinimumSize = new Vector2(GaugeWidth, 18f),
        };
        rows.AddChild(_hp);
        rows.AddChild(_mp);
        rows.AddChild(_motivation);

        _slotRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, SlotSize.Y), MouseFilter = Control.MouseFilterEnum.Ignore };
        _slotRow.AddThemeConstantOverride("separation", SlotGap);
        rows.AddChild(_slotRow);

        var notes = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        notes.AddThemeConstantOverride("separation", -2);
        rows.AddChild(notes);
        _weaponLabel = AddNote(notes, new Color("ffe9a8"));
        _aiLabel = AddNote(notes, Colors.White);
        _helpLabel = AddNote(notes, new Color("c8d2e0"));

        status.AddChild(Match.CreatePlayerBars(GaugeWidth));

        // 出入りしても上のパネルが動かないよう、状態のバッジはパネルの下に並べる。
        var badges = new HBoxContainer { Name = "Badges", MouseFilter = Control.MouseFilterEnum.Ignore };
        badges.AddThemeConstantOverride("separation", SlotGap);
        status.AddChild(badges);
        _meditationBadge = AddBadge(badges, "集中モード", new Color("1c7fa6"));
        _mpGainBadge = AddBadge(badges, string.Empty, new Color("2b52c8"));
        _seriousBadge = AddBadge(badges, string.Empty, new Color("c83a1c"));
        _trainingBadge = AddBadge(badges, "トレーニングモード（Rキーで出撃）", new Color("1c7fa6"));
        _trainingBadge.Visible = false;
        _build = new VBoxContainer { Name = "Build", MouseFilter = Control.MouseFilterEnum.Ignore };
        _build.AddThemeConstantOverride("separation", 3);
        status.AddChild(_build);
    }

    private static Label AddNote(Control parent, Color color)
    {
        var label = new Label { Modulate = color };
        label.AddThemeFontSizeOverride("font_size", 11);
        parent.AddChild(label);
        return label;
    }

    private static Label AddBadge(Control parent, string text, Color color)
    {
        var style = new StyleBoxFlat { BgColor = color with { A = 0.9f }, BorderColor = color.Lightened(0.5f), ContentMarginLeft = 8f, ContentMarginRight = 8f };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        var label = new Label { Text = text, Visible = false };
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeStyleboxOverride("normal", style);
        parent.AddChild(label);
        return label;
    }
}
