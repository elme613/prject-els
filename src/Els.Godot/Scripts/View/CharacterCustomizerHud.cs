using System;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// オプション画面の中に置く、着せ替えの一覧。選んだ見た目は <see cref="AppearanceChanged"/> ですぐ伝える。
/// </summary>
public partial class CharacterCustomizerHud : VBoxContainer
{
    private const int FontSize = 14;

    private static readonly string[] HatNames = ["ウサ耳", "ネコ耳ニット", "ベレー", "クマ耳", "ポンポンニット", "キノコ", "なし", "王冠", "魔女帽", "天使の輪"];
    private static readonly string[] HairNames = ["ツインテール", "ボブ", "三つ編み", "お団子", "ショート"];
    private static readonly string[] OutfitNames = ["ワンピース", "フーディ+短パン", "プリーツミニ", "カーディガン+短パン", "魔法マント"];
    private static readonly string[] GloveNames = ["もこもこミトン", "小さめ手袋", "素手"];
    private static readonly string[] FaceNames = ["ジト目", "びっくり丸目", "ぱっちり", "たれ目"];

    private static readonly string[] WeaponSkinNames = ["ノーマル", "クリスタル", "炎", "黄金"];

    private readonly Random _random = new();
    private UnlockSet _unlocks;
    private ChibiAppearance _look = ChibiPresets.Default;
    private readonly Button[] _weaponButtons = new Button[Enum.GetValues<WeaponKind>().Length];

    /// <summary>選択中の値の表示を、今の見た目に合わせる処理。</summary>
    private Action? _refresh;

    public event Action<ChibiAppearance>? AppearanceChanged;

    /// <summary>武器を選ぶボタンを出すか。</summary>
    public bool ShowsWeapons { get; init; } = true;

    /// <summary>武器のボタンが押された。</summary>
    public event Action<WeaponKind>? WeaponSelected;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 9);
        if (ShowsWeapons)
        {
            AddWeaponButtons();
        }

        OptionsHud.AddButton(this, "ランダム生成", () => Apply(ChibiAppearance.CreateRandom(_random, new MetaProgress { Unlocks = _unlocks })));
        AddSelector("帽子", HatNames, look => (int)look.Hat, (look, i) => look with { Hat = (HatStyle)i });
        AddSelector("髪型", HairNames, look => (int)look.Hair, (look, i) => look with { Hair = (HairStyle)i });
        AddSelector("服", OutfitNames, look => (int)look.Outfit, (look, i) => look with { Outfit = (OutfitStyle)i });
        AddSelector("手袋", GloveNames, look => (int)look.Glove, (look, i) => look with { Glove = (GloveStyle)i });
        AddSelector("顔", FaceNames, look => (int)look.Face, (look, i) => look with { Face = (FaceStyle)i });
        AddSelector("武器スキン", WeaponSkinNames, look => (int)look.WeaponSkin, (look, i) => look with { WeaponSkin = (WeaponSkin)i });
        AddPalette("髪色", ChibiPresets.HairColors, look => look.HairColor, (look, i) => look with { HairColor = ChibiPresets.HairColors[i] });
        AddPalette(
            "服色",
            Array.ConvertAll(ChibiPresets.OutfitColors, pair => pair.Top),
            look => look.TopColor,
            (look, i) => look with { TopColor = ChibiPresets.OutfitColors[i].Top, BottomColor = ChibiPresets.OutfitColors[i].Bottom });
        AddPalette(
            "靴色",
            Array.ConvertAll(ChibiPresets.ShoeColors, pair => pair.Shoe),
            look => look.ShoeColor,
            (look, i) => look with
            {
                ShoeColor = ChibiPresets.ShoeColors[i].Shoe,
                ShoeAccentColor = ChibiPresets.ShoeColors[i].Accent,
                LaceColor = ChibiPresets.ShoeColors[i].Lace,
            });
        AddPalette("肌色", ChibiPresets.SkinColors, look => look.SkinColor, (look, i) => look with { SkinColor = ChibiPresets.SkinColors[i] });
        _refresh?.Invoke();
    }

    /// <summary>今使えるレアパーツ。解放していないものは候補に出さない。</summary>
    public void SetUnlocks(UnlockSet unlocks) => _unlocks = unlocks;

    /// <summary>今着ている見た目を、パネルの表示へ反映する。</summary>
    public void Setup(ChibiAppearance appearance)
    {
        _look = appearance;
        _refresh?.Invoke();
    }

    /// <summary>今持っている武器のボタンを、押し込まれた見た目にする。</summary>
    public void SetWeapon(WeaponKind weapon)
    {
        for (var i = 0; i < _weaponButtons.Length; i++)
        {
            _weaponButtons[i].SetPressedNoSignal(i == (int)weapon);
        }
    }

    private void AddWeaponButtons()
    {
        var row = AddRow();
        AddTitle(row, "職業");
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            var button = OptionsHud.AddButton(row, ViewParts.GetWeaponName(weapon), () => WeaponSelected?.Invoke(weapon));
            button.ToggleMode = true;
            button.TooltipText = $"{(int)weapon + 1} キー";
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            button.AddThemeColorOverride("font_pressed_color", new Color("ffd166"));
            button.AddThemeColorOverride("font_hover_pressed_color", new Color("ffd166"));
            _weaponButtons[(int)weapon] = button;
        }

        SetWeapon(WeaponKind.Greatsword);
    }

    private void Apply(ChibiAppearance look)
    {
        Setup(look);
        AppearanceChanged?.Invoke(look);
    }

    /// <summary>「見出し ＜ 名前 ＞」で、前後の候補へ切り替える行。</summary>
    private void AddSelector(string title, string[] names, Func<ChibiAppearance, int> get, Func<ChibiAppearance, int, ChibiAppearance> set)
    {
        var row = AddRow();
        AddTitle(row, title);
        OptionsHud.AddButton(row, "<", () => Step(-1));
        var value = AddLabel(row, "", expand: true);
        value.HorizontalAlignment = HorizontalAlignment.Center;
        OptionsHud.AddButton(row, ">", () => Step(1));
        _refresh += () => value.Text = names[get(_look)];

        void Step(int direction)
        {
            // まだ解放していないものは飛ばす。
            var index = get(_look);
            ChibiAppearance next;
            do
            {
                index = Mathf.PosMod(index + direction, names.Length);
                next = set(_look, index);
            }
            while (!CosmeticUnlocks.IsAvailable(next, _unlocks) && index != get(_look));
            Apply(next);
        }
    }

    /// <summary>色見本を並べ、押した色へ切り替える行。選択中の色は白枠で示す。</summary>
    private void AddPalette(string title, Color[] colors, Func<ChibiAppearance, Color> get, Func<ChibiAppearance, int, ChibiAppearance> set)
    {
        var row = AddRow();
        row.AddThemeConstantOverride("separation", 4);
        AddTitle(row, title);
        for (var i = 0; i < colors.Length; i++)
        {
            var index = i;
            var style = new StyleBoxFlat { BgColor = colors[i], BorderColor = Colors.White };
            style.SetCornerRadiusAll(4);
            var swatch = OptionsHud.AddButton(row, "", () => Apply(set(_look, index)));
            swatch.CustomMinimumSize = new Vector2(0f, 24f);
            swatch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            foreach (var state in (ReadOnlySpan<string>)["normal", "hover", "pressed"])
            {
                swatch.AddThemeStyleboxOverride(state, style);
            }

            _refresh += () => style.SetBorderWidthAll(get(_look).IsEqualApprox(colors[index]) ? 2 : 0);
        }
    }

    private HBoxContainer AddRow()
    {
        var row = new HBoxContainer();
        AddChild(row);
        return row;
    }

    private static void AddTitle(Control parent, string text) => AddLabel(parent, text, expand: false).CustomMinimumSize = new Vector2(72f, 0f);

    private static Label AddLabel(Control parent, string text, bool expand)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", FontSize);
        if (expand)
        {
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }

        parent.AddChild(label);
        return label;
    }
}
