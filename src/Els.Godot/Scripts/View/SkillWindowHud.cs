using System;
using Els.Game.Data;
using Els.Sim;
using Godot;
using Godot.Collections;

namespace Els.Game.View;

/// <summary>
/// Tab で開閉するスキル配置ウインドウ。アイコンをドラッグして枠へ落とすと入れ替わる
/// （枠を選んでからスキルをクリックでも同じ）。武器ごとに配置を覚え、変更はその場で保存・反映される
/// （試合中は次の試合から）。アイコンにカーソルを合わせると名前・説明・CDが見れる。
/// </summary>
/// <remarks>一時停止中も操作できるよう常に動く。ボタンとアイコンはフォーカスを取らない。</remarks>
[GlobalClass]
public partial class SkillWindowHud : CanvasLayer
{
    /// <summary>オプションウインドウより手前に出す。</summary>
    private const int FrontLayer = 51;

    private const float PanelWidth = 560f;
    private const float IconSize = 96f;

    private static readonly StringName ToggleAction = "toggle_skills";
    private static readonly StringName CloseAction = "toggle_options";
    private static readonly Color HeadingColor = new("8fd0ff");
    private static readonly Color HighlightColor = new("ffd166");
    private static readonly Color HintColor = new("b8c4d4");

    private readonly Button[] _weaponButtons = new Button[Enum.GetValues<WeaponKind>().Length];
    private readonly SkillIconView[] _slotIcons = new SkillIconView[SkillTable.SlotCount];
    private readonly Label[] _slotLabels = new Label[SkillTable.SlotCount];
    private readonly SkillIconView[] _skillIcons = new SkillIconView[SkillTable.MaxPoolCount];
    private readonly Label[] _skillLabels = new Label[SkillTable.MaxPoolCount];
    private readonly VBoxContainer[] _skillColumns = new VBoxContainer[SkillTable.MaxPoolCount];

    private SkillLoadouts _loadouts = null!;
    private KeyBindings _bindings = null!;
    private WeaponKind _weapon;
    private int _selectedSlot;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>オプションウインドウなど、手前の画面が開いていてキーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = FrontLayer;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        var overlay = new ColorRect { Name = "Overlay", Color = new Color(0.01f, 0.02f, 0.05f, 0.6f) };
        AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", OptionsHud.CreateWindowStyle());
        overlay.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        panel.AddChild(rows);

        OptionsHud.AddLabel(rows, "スキル配置", 24).HorizontalAlignment = HorizontalAlignment.Center;
        var hint = OptionsHud.AddLabel(
            rows, "アイコンをドラッグして枠へ落とすと入れ替わります。カーソルを合わせると詳細が見れます。", 13);
        hint.Modulate = HintColor;
        hint.HorizontalAlignment = HorizontalAlignment.Center;

        var weapons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        weapons.AddThemeConstantOverride("separation", 8);
        rows.AddChild(weapons);
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            var button = OptionsHud.AddButton(weapons, ViewParts.GetWeaponName(weapon), () =>
            {
                _weapon = weapon;
                Refresh();
            });
            button.ToggleMode = true;
            button.CustomMinimumSize = new Vector2(120f, 34f);
            _weaponButtons[(int)weapon] = button;
        }

        OptionsHud.AddLabel(rows, "スキルスロット", 17).Modulate = HeadingColor;
        var slots = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        slots.AddThemeConstantOverride("separation", 12);
        rows.AddChild(slots);
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            var captured = slot;
            var column = new VBoxContainer();
            column.AddThemeConstantOverride("separation", 3);
            slots.AddChild(column);
            var icon = new SkillIconView { Name = $"Slot{slot + 1}", CustomMinimumSize = new Vector2(IconSize, IconSize) };
            icon.Clicked += () =>
            {
                _selectedSlot = captured;
                Refresh();
            };
            icon.Dropped += data => DropOnSlot(captured, data);
            column.AddChild(icon);
            _slotIcons[slot] = icon;
            _slotLabels[slot] = AddCaption(column);
        }

        OptionsHud.AddLabel(rows, "セットするスキル（黄色枠＝暗転スキル、オレンジ枠＝通常スキル）", 17).Modulate = HeadingColor;
        for (var row = 0; row < SkillTable.MaxPoolCount / SkillTable.SlotCount; row++)
        {
            var skills = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            skills.AddThemeConstantOverride("separation", 12);
            rows.AddChild(skills);
            for (var columnIndex = 0; columnIndex < SkillTable.SlotCount; columnIndex++)
            {
                var skillIndex = (row * SkillTable.SlotCount) + columnIndex;
                var captured = skillIndex;
                var column = new VBoxContainer();
                column.AddThemeConstantOverride("separation", 3);
                skills.AddChild(column);
                var icon = new SkillIconView { Name = $"Skill{skillIndex + 1}", CustomMinimumSize = new Vector2(IconSize, IconSize) };
                icon.Clicked += () =>
                    _loadouts.Set(_weapon, _loadouts.Get(_weapon).WithSlot(_selectedSlot, captured));
                icon.Dropped += data => DropOnSkill(captured, data);
                column.AddChild(icon);
                _skillIcons[skillIndex] = icon;
                _skillLabels[skillIndex] = AddCaption(column);
                _skillColumns[skillIndex] = column;
            }
        }

        rows.AddChild(new HSeparator());
        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 8);
        rows.AddChild(footer);
        OptionsHud.AddButton(footer, "初期配置に戻す", () => _loadouts.Reset(_weapon)).CustomMinimumSize = new Vector2(180f, 36f);
        OptionsHud.AddButton(footer, "閉じる (Tab / ESC)", () => SetOpen(false)).CustomMinimumSize = new Vector2(200f, 36f);

        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
    }

    /// <summary>配置とキー割り当てを画面へ反映する。</summary>
    public void Setup(SkillLoadouts loadouts, KeyBindings bindings)
    {
        _loadouts = loadouts;
        _bindings = bindings;
        _loadouts.Changed += _ => Refresh();
        _bindings.Changed += Refresh;
        Refresh();
    }

    /// <summary>今持っている武器の配置を最初に出す。</summary>
    public void SetCurrentWeapon(WeaponKind weapon)
    {
        _weapon = weapon;
        Refresh();
    }

    /// <summary>表示を今の配置・キー割り当てに合わせる。</summary>
    public void Refresh()
    {
        if (_loadouts is null || _slotIcons[0] is null)
        {
            return;
        }

        for (var i = 0; i < _weaponButtons.Length; i++)
        {
            var selected = i == (int)_weapon;
            _weaponButtons[i].SetPressedNoSignal(selected);
            _weaponButtons[i].Text = $"{(selected ? "●" : "○")} {ViewParts.GetWeaponName((WeaponKind)i)}";
        }

        var loadout = _loadouts.Get(_weapon);
        var table = SkillTable.ForWeapon(_weapon);
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            var skill = table.Pool[loadout[slot]];
            var icon = _slotIcons[slot];
            icon.Icon = SkillIcons.GetIcon(skill.MoveId);
            icon.FallbackText = MoveTable.Default[skill.MoveId].Name;
            icon.Accent = SkillIcons.FrameColor(skill);
            icon.Selected = slot == _selectedSlot;
            icon.TooltipText = SkillIcons.Tooltip(skill);
            icon.DragData = new Dictionary { ["kind"] = "slot", ["index"] = slot };
            _slotLabels[slot].Text = $"[{_bindings.GetLabel($"skill_{slot + 1}")}] スキル{slot + 1}";
            _slotLabels[slot].Modulate = slot == _selectedSlot ? HighlightColor : Colors.White;
        }

        for (var skillIndex = 0; skillIndex < SkillTable.MaxPoolCount; skillIndex++)
        {
            var exists = skillIndex < table.Pool.Count;
            _skillColumns[skillIndex].Visible = exists;
            if (!exists)
            {
                continue;
            }

            var skill = table.Pool[skillIndex];
            var icon = _skillIcons[skillIndex];
            icon.Icon = SkillIcons.GetIcon(skill.MoveId);
            icon.FallbackText = MoveTable.Default[skill.MoveId].Name;
            icon.Accent = SkillIcons.FrameColor(skill);
            icon.Selected = loadout[_selectedSlot] == skillIndex;
            icon.TooltipText = SkillIcons.Tooltip(skill);
            icon.DragData = new Dictionary { ["kind"] = "skill", ["index"] = skillIndex };
            var equippedSlot = System.Array.IndexOf([loadout[0], loadout[1], loadout[2], loadout[3]], skillIndex);
            _skillLabels[skillIndex].Text = equippedSlot >= 0
                ? $"{SkillIcons.Category(skill)}・枠{equippedSlot + 1}"
                : SkillIcons.Category(skill);
            _skillLabels[skillIndex].Modulate = equippedSlot >= 0 ? HighlightColor : HintColor;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || IsBlocked?.Invoke() == true)
        {
            return;
        }

        if (key.IsActionPressed(ToggleAction))
        {
            SetOpen(!Visible);
        }
        else if (Visible && key.IsActionPressed(CloseAction))
        {
            SetOpen(false);
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>枠へ落とされたアイコンと入れ替える。運ばれてきたのが枠でもスキルでも同じ。</summary>
    private void DropOnSlot(int slot, Dictionary data)
    {
        var loadout = _loadouts.Get(_weapon);
        var skillIndex = data["kind"].AsString() == "slot" ? loadout[data["index"].AsInt32()] : data["index"].AsInt32();
        _selectedSlot = slot;
        _loadouts.Set(_weapon, loadout.WithSlot(slot, skillIndex));
        Refresh();
    }

    /// <summary>スキル一覧のアイコンへ落とされたら、そのスキルと入れ替える。</summary>
    private void DropOnSkill(int skillIndex, Dictionary data)
    {
        var loadout = _loadouts.Get(_weapon);
        var slot = data["kind"].AsString() == "slot"
            ? data["index"].AsInt32()
            : System.Array.IndexOf([loadout[0], loadout[1], loadout[2], loadout[3]], data["index"].AsInt32());
        if (slot < 0)
        {
            slot = _selectedSlot;
        }

        _selectedSlot = slot;
        _loadouts.Set(_weapon, loadout.WithSlot(slot, skillIndex));
        Refresh();
    }

    private static Label AddCaption(Control parent)
    {
        var label = OptionsHud.AddLabel(parent, string.Empty, 13);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }

    private void SetOpen(bool open)
    {
        if (Visible == open)
        {
            return;
        }

        Visible = open;
        if (open)
        {
            Refresh();
        }

        OpenChanged?.Invoke(open);
    }
}
