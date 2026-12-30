using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>画面下部の戦闘HUD（HP・MP・スキル枠・敵AIの状態）と、スキル発動時の暗幕・カットイン。</summary>
[GlobalClass]
public partial class BattleHud : CanvasLayer
{
    private const float CurtainAlpha = 0.58f;

    /// <summary>暗転が短くても技名を読めるよう、明けた後にカットインを残す秒数。</summary>
    private const float CutInHoldSeconds = 0.35f;
    private const float CutInHeight = 84f;

    private static readonly string[] SlotKeys = ["A", "S", "D", "F"];

    private readonly SkillSlotView?[] _slots = new SkillSlotView?[SkillTable.SlotCount];
    private ColorRect _curtain = null!;
    private Control _cutIn = null!;
    private StyleBoxFlat _cutInStyle = null!;
    private Label _cutInLabel = null!;
    private GaugeBar _hp = null!;
    private GaugeBar _mp = null!;
    private Label _aiLabel = null!;
    private HBoxContainer _slotRow = null!;

    private float _cutInRemaining;
    private float _cutInAge;
    private bool? _shownAi;

    public override void _Ready()
    {
        _curtain = new ColorRect { Name = "Curtain", Color = new Color(0.02f, 0.01f, 0.07f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        BuildCutIn();
        BuildStatusPanel();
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
                Name = $"Skill{SlotKeys[i]}",
                Key = SlotKeys[i],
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

    public void Render(in FighterState player, FighterSpec spec, in WorldState world, bool aiEnabled, float delta)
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
            _aiLabel.Text = $"敵AI : {(aiEnabled ? "ON（実戦）" : "OFF（練習カカシ）")}   [B] 切替   [F2] デバッグ・操作説明";
            _aiLabel.Modulate = aiEnabled ? new Color("ffb0a0") : new Color("b8e0b8");
        }

        var target = world.IsSkillFreezing ? CurtainAlpha : 0f;
        _curtain.Color = _curtain.Color with { A = Mathf.Lerp(_curtain.Color.A, target, ViewParts.Damp(world.IsSkillFreezing ? 40f : 12f, delta)) };
        UpdateCutIn(delta);
    }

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
