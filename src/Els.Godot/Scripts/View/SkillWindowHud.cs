using System;
using System.Linq;
using Els.Game.Data;
using Els.Sim;
using Godot;
using Godot.Collections;

namespace Els.Game.View;

/// <summary>
/// Tab で開閉するスキル配置ウインドウ。アイコンをドラッグして枠へ落とすと入れ替わる
/// （枠を選んでからスキルをクリックでも同じ）。武器ごとに配置を覚え、変更はその場で保存・反映される
/// （試合中は次の試合から）。アイコンにカーソルを合わせると名前・説明・CDが見れる。
/// ラン中は <see cref="SetRun"/> で渡されたランの配置を映し、習得済みのスキルだけを入れ替えられる。保存済みの配置は変えない。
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

    /// <summary>スキル一覧の行と、その上に出す職業の名前。転職していれば職業ごとに1行、していなければ <see cref="SkillTable.SlotCount"/> 件ずつ並べる。</summary>
    private readonly HBoxContainer[] _skillRows = new HBoxContainer[SkillTable.MaxPoolCount / SkillTable.SlotCount];
    private readonly Label[] _rowTitles = new Label[SkillTable.MaxPoolCount / SkillTable.SlotCount];

    /// <summary>今の並べ方での、最初の職業のスキルの数。転職していなければ 0。</summary>
    private int _shownPrimaryCount = -1;

    private SkillLoadouts _loadouts = null!;
    private KeyBindings _bindings = null!;
    private WeaponKind _weapon;
    private int _selectedSlot;
    private Label _hint = null!;
    private Button _reset = null!;

    /// <summary>進行中のランのスキルと、プレイヤーの性能。ランの外では null。</summary>
    private (RunSkillSlots Slots, ushort Unlocked, FighterSpec Spec)? _run;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>ラン中に、枠へ入れるスキルが選ばれた。引数は枠と、スキル一覧での番号。</summary>
    public event Action<int, int>? RunSkillChosen;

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

        // 一覧の行数や幅が変わっても、中身に合う大きさで中央に置き続ける。
        var center = new CenterContainer { Name = "Center" };
        overlay.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 8);
        panel.AddChild(rows);

        OptionsHud.AddLabel(rows, "スキル配置", 24).HorizontalAlignment = HorizontalAlignment.Center;
        _hint = OptionsHud.AddLabel(rows, string.Empty, 13);
        _hint.Modulate = HintColor;
        _hint.HorizontalAlignment = HorizontalAlignment.Center;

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
        for (var row = 0; row < _skillRows.Length; row++)
        {
            _rowTitles[row] = OptionsHud.AddLabel(rows, string.Empty, 14);
            _rowTitles[row].HorizontalAlignment = HorizontalAlignment.Center;
            _skillRows[row] = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            _skillRows[row].AddThemeConstantOverride("separation", 12);
            rows.AddChild(_skillRows[row]);
        }

        for (var skillIndex = 0; skillIndex < SkillTable.MaxPoolCount; skillIndex++)
        {
            var captured = skillIndex;
            var column = new VBoxContainer();
            column.AddThemeConstantOverride("separation", 3);
            var icon = new SkillIconView { Name = $"Skill{skillIndex + 1}", CustomMinimumSize = new Vector2(IconSize, IconSize) };
            icon.Clicked += () => Equip(_selectedSlot, captured);
            icon.Dropped += data => DropOnSkill(captured, data);
            column.AddChild(icon);
            _skillIcons[skillIndex] = icon;
            _skillLabels[skillIndex] = AddCaption(column);
            _skillColumns[skillIndex] = column;
        }

        ArrangeSkills(primaryCount: 0);

        rows.AddChild(new HSeparator());
        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 8);
        rows.AddChild(footer);
        _reset = OptionsHud.AddButton(footer, "初期配置に戻す", () => _loadouts.Reset(_weapon));
        _reset.CustomMinimumSize = new Vector2(180f, 36f);
        OptionsHud.AddButton(footer, "閉じる (Tab / ESC)", () => SetOpen(false)).CustomMinimumSize = new Vector2(200f, 36f);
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

    /// <summary>進行中のランのスキルを映す。習得や配置の変更のたびに呼ぶ。</summary>
    /// <param name="spec">カードと転職を反映した、プレイヤーの性能。</param>
    public void SetRun(in RunState run, FighterSpec spec)
    {
        _run = (run.SkillSlots, run.UnlockedSkillsMask, spec);
        _weapon = spec.Weapon;
        Refresh();
    }

    /// <summary>ランの外の、保存済みの配置を変える表示に戻す。</summary>
    public void ClearRun()
    {
        _run = null;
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

            // ラン中は、出撃した武器のスキルだけを入れ替えられる。
            _weaponButtons[i].Visible = _run is null || selected;
        }

        _reset.Visible = _run is null;
        _hint.Text = _run is null
            ? "アイコンをドラッグして枠へ落とすと入れ替わります。カーソルを合わせると詳細が見れます。"
            : "ラン中は習得済みのスキルだけを入れ替えられます。鍵の付いたスキルは、突破報酬やショップで習得できます。";
        var table = _run?.Spec.Skills ?? SkillTable.ForWeapon(_weapon);
        var moves = _run?.Spec.Moves ?? MoveTable.Default;
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            var icon = _slotIcons[slot];
            var skillIndex = GetEquipped(slot);
            if (skillIndex == RunSkillSlots.Empty)
            {
                icon.Icon = null;
                icon.FallbackText = "空き";
                icon.Accent = HintColor;
                icon.TooltipText = "空き枠\nスキルを習得すると、先頭の空き枠へ自動で入ります。";
                icon.DragData = null;
            }
            else
            {
                ShowSkill(icon, table.Pool[skillIndex], moves);
                icon.DragData = new Dictionary { ["kind"] = "slot", ["index"] = slot };
            }

            icon.Selected = slot == _selectedSlot;
            _slotLabels[slot].Text = $"[{_bindings.GetLabel($"skill_{slot + 1}")}] スキル{slot + 1}";
            _slotLabels[slot].Modulate = slot == _selectedSlot ? HighlightColor : Colors.White;
        }

        ShowSkillRows(table);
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
            var locked = _run is { } run && (run.Unlocked & (1 << skillIndex)) == 0;
            ShowSkill(icon, skill, moves);
            icon.Locked = locked;
            icon.Selected = GetEquipped(_selectedSlot) == skillIndex;
            icon.DragData = new Dictionary { ["kind"] = "skill", ["index"] = skillIndex };
            var equippedSlot = FindSlot(skillIndex);
            _skillLabels[skillIndex].Text = locked ? "未習得" : equippedSlot >= 0
                ? $"{SkillIcons.Category(skill)}・枠{equippedSlot + 1}"
                : SkillIcons.Category(skill);
            _skillLabels[skillIndex].Modulate = equippedSlot >= 0 ? HighlightColor : HintColor;
        }
    }

    /// <summary>スキル一覧の行を、職業の数に合わせて並べ、使わない行を隠す。</summary>
    private void ShowSkillRows(SkillTable table)
    {
        var subClassStart = table.Pool.TakeWhile(skill => !skill.IsSubClass).Count();
        var hasSubClass = subClassStart < table.Pool.Count;
        ArrangeSkills(hasSubClass ? subClassStart : 0);
        for (var row = 0; row < _skillRows.Length; row++)
        {
            _skillRows[row].Visible = row < (hasSubClass ? 2 : Mathf.CeilToInt((float)table.Pool.Count / SkillTable.SlotCount));
            _rowTitles[row].Visible = hasSubClass && row < 2;
        }

        if (hasSubClass && SkillTable.FindWeapon(table.Pool[subClassStart].MoveId) is { } secondary)
        {
            _rowTitles[0].Text = $"職業1 : {ViewParts.GetWeaponName(_weapon)}";
            _rowTitles[1].Text = $"職業2 : {ViewParts.GetWeaponName(secondary)}";
        }
    }

    /// <summary>スキルのアイコンを、番号の順に行へ入れ直す。</summary>
    /// <param name="primaryCount">最初の職業のスキルの数。0 なら職業で分けず、<see cref="SkillTable.SlotCount"/> 件ずつ並べる。</param>
    private void ArrangeSkills(int primaryCount)
    {
        if (_shownPrimaryCount == primaryCount)
        {
            return;
        }

        _shownPrimaryCount = primaryCount;
        for (var skillIndex = 0; skillIndex < _skillColumns.Length; skillIndex++)
        {
            var column = _skillColumns[skillIndex];
            column.GetParent()?.RemoveChild(column);
            _skillRows[primaryCount == 0 ? skillIndex / SkillTable.SlotCount : skillIndex < primaryCount ? 0 : 1].AddChild(column);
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
        var skillIndex = data["kind"].AsString() == "slot" ? GetEquipped(data["index"].AsInt32()) : data["index"].AsInt32();
        _selectedSlot = slot;
        Equip(slot, skillIndex);
        Refresh();
    }

    /// <summary>スキル一覧のアイコンへ落とされたら、そのスキルと入れ替える。</summary>
    private void DropOnSkill(int skillIndex, Dictionary data)
    {
        var slot = data["kind"].AsString() == "slot" ? data["index"].AsInt32() : FindSlot(data["index"].AsInt32());
        if (slot < 0)
        {
            slot = _selectedSlot;
        }

        _selectedSlot = slot;
        Equip(slot, skillIndex);
        Refresh();
    }

    /// <summary>枠に入っているスキルの、一覧での番号。空き枠なら <see cref="RunSkillSlots.Empty"/>。</summary>
    private int GetEquipped(int slot) => _run is { } run ? run.Slots[slot] : _loadouts.Get(_weapon)[slot];

    /// <summary>そのスキルが入っている枠。どの枠にもなければ -1。</summary>
    private int FindSlot(int skillIndex)
    {
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            if (GetEquipped(slot) == skillIndex)
            {
                return slot;
            }
        }

        return -1;
    }

    /// <summary>枠にスキルを入れる。ラン中はランへ伝えるだけで、保存済みの配置は変えない。</summary>
    private void Equip(int slot, int skillIndex)
    {
        if (_run is null)
        {
            _loadouts.Set(_weapon, _loadouts.Get(_weapon).WithSlot(slot, skillIndex));
        }
        else
        {
            RunSkillChosen?.Invoke(slot, skillIndex);
        }
    }

    private static void ShowSkill(SkillIconView icon, SkillDef skill, MoveTable moves)
    {
        icon.Icon = SkillIcons.GetIcon(skill.MoveId);
        icon.FallbackText = moves[skill.MoveId].Name;
        icon.Accent = SkillIcons.FrameColor(skill);
        icon.TooltipText = SkillIcons.Tooltip(skill, moves);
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
