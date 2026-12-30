using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>画面下部の戦闘HUD（HP・MP・スキル枠・敵AIの状態）と、スキル発動時の暗幕・カットイン。</summary>
[GlobalClass]
public partial class BattleHud : CanvasLayer
{
    private const float CurtainAlpha = 0.58f;

    /// <summary>炸裂の瞬間に画面を染める光の濃さと、消える速さ。</summary>
    private const float FlashAlpha = 0.34f;
    private const float FlashSharpness = 11f;

    /// <summary>暗転が短くても技名を読めるよう、明けた後にカットインを残す秒数。</summary>
    private const float CutInHoldSeconds = 0.35f;
    private const float CutInHeight = 84f;

    /// <summary>スキル枠に表示するキーと、操作方式の名前。<see cref="SetKeyLabels"/> で切り替わる。</summary>
    private string[] _slotKeys = ["", "", "", ""];
    private string _controlsLabel = "";

    private readonly SkillSlotView?[] _slots = new SkillSlotView?[SkillTable.SlotCount];
    private ColorRect _curtain = null!;
    private ColorRect _flash = null!;
    private Control _cutIn = null!;
    private StyleBoxFlat _cutInStyle = null!;
    private Label _cutInLabel = null!;
    private GaugeBar _hp = null!;
    private GaugeBar _mp = null!;
    private Label _aiLabel = null!;
    private HBoxContainer _slotRow = null!;

    /// <summary>ダンジョンの進行・ボスHP・結果の表示。</summary>
    public DungeonHud Dungeon { get; private set; } = null!;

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
        BuildStatusPanel();
        Dungeon = new DungeonHud { Name = "Dungeon" };
        AddChild(Dungeon);
    }

    /// <summary>プレイヤーのスキル構成に合わせて、スキル枠を作り直す。</summary>
    public void Setup(FighterSpec spec)
    {
        foreach (var child in _slotRow.GetChildren())
        {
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
                MpCost = skill.MpCost,
                CooldownTicks = skill.CooldownTicks,
                Accent = SwingPose.Get(skill.MoveId).Color,
                CustomMinimumSize = new Vector2(112f, 84f),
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
        _controlsLabel = schemeName;
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } slot)
            {
                slot.Key = _slotKeys[i];
            }
        }

        _shownAi = null;
    }

    /// <param name="skillFocus">スキルの見せ場の強さ（0〜1）。暗転中が 1 で、その割合だけ画面を暗くする。</param>
    public void Render(in FighterState player, FighterSpec spec, float skillFocus, bool aiEnabled, float delta)
    {
        _hp.SetValue(player.Hp, spec.MaxHp);
        _mp.SetValue(player.Mp, spec.MaxMp);
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i]?.SetState(player.Mp, player.GetSkillCooldown(i));
        }

        if (_shownAi != aiEnabled)
        {
            _shownAi = aiEnabled;
            _aiLabel.Text = $"敵AI : {(aiEnabled ? "ON（実戦）" : "OFF（練習カカシ）")}   [B] 切替   [F2] デバッグ表示   [F6] 操作切替（{_controlsLabel}）   [ESC] オプション";
            _aiLabel.Modulate = aiEnabled ? new Color("ffb0a0") : new Color("b8e0b8");
        }

        var target = CurtainAlpha * skillFocus;
        _curtain.Color = _curtain.Color with { A = Mathf.Lerp(_curtain.Color.A, target, ViewParts.Damp(target > _curtain.Color.A ? 40f : 12f, delta)) };
        _flash.Color = _flash.Color with { A = Mathf.Lerp(_flash.Color.A, 0f, ViewParts.Damp(FlashSharpness, delta)) };
        _flash.Visible = _flash.Color.A > 0.005f;
        UpdateCutIn(delta);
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
        var panel = new PanelContainer { Name = "Status" };
        panel.AddThemeStyleboxOverride("panel", ViewParts.CreatePanelStyle());
        AddChild(panel);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 14);
        panel.AddChild(columns);

        var gauges = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        gauges.AddThemeConstantOverride("separation", 6);
        columns.AddChild(gauges);
        _hp = new GaugeBar { Name = "Hp", Caption = "HP", FillColor = new Color("35c46a"), CustomMinimumSize = new Vector2(400f, 26f) };
        _mp = new GaugeBar
        {
            Name = "Mp", Caption = "MP", FillColor = new Color("2f86ff"), TickInterval = 100f, CustomMinimumSize = new Vector2(400f, 22f),
        };
        gauges.AddChild(_hp);
        gauges.AddChild(_mp);
        _aiLabel = new Label();
        _aiLabel.AddThemeFontSizeOverride("font_size", 13);
        gauges.AddChild(_aiLabel);

        _slotRow = new HBoxContainer();
        _slotRow.AddThemeConstantOverride("separation", 8);
        columns.AddChild(_slotRow);

        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize, 12);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Begin;
    }
}
