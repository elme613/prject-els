using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 画面右側の着せ替えパネル。F3 で開閉する。選んだ見た目は <see cref="AppearanceChanged"/> ですぐ伝える。
/// </summary>
/// <remarks>戦闘しながら使えるよう、ボタンは一切フォーカスを取らない（矢印キーやSpaceがUIに吸われない）。</remarks>
[GlobalClass]
public partial class CharacterCustomizerHud : CanvasLayer
{
    private const float PanelWidth = 250f;

    /// <summary>画面上端からパネルまでの余白。</summary>
    private const float PanelTop = 12f;
    private const int FontSize = 12;

    private static readonly string[] HatNames = ["ウサ耳", "ネコ耳ニット", "ベレー", "クマ耳", "ポンポンニット", "キノコ", "なし"];
    private static readonly string[] HairNames = ["ツインテール", "ボブ", "三つ編み", "お団子", "ショート"];
    private static readonly string[] OutfitNames = ["ワンピース", "フーディ+短パン", "プリーツミニ", "カーディガン+短パン"];
    private static readonly string[] GloveNames = ["もこもこミトン", "小さめ手袋", "素手"];
    private static readonly string[] FaceNames = ["ジト目", "びっくり丸目", "ぱっちり", "たれ目"];

    private readonly Random _random = new();
    private ChibiAppearance _look = ChibiPresets.Default;
    private VBoxContainer _rows = null!;

    /// <summary>選択中の値の表示を、今の見た目に合わせる処理。</summary>
    private Action? _refresh;

    public event Action<ChibiAppearance>? AppearanceChanged;

    public override void _Ready()
    {
        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", ViewParts.CreatePanelStyle());
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 12);
        panel.GrowHorizontal = Control.GrowDirection.Begin;
        panel.OffsetTop = PanelTop;

        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 5);
        panel.AddChild(_rows);

        AddLabel(_rows, "着せ替え（F3で閉じる）", expand: false);
        AddPresetButtons();
        AddSelector("帽子", HatNames, look => (int)look.Hat, (look, i) => look with { Hat = (HatStyle)i });
        AddSelector("髪型", HairNames, look => (int)look.Hair, (look, i) => look with { Hair = (HairStyle)i });
        AddSelector("服", OutfitNames, look => (int)look.Outfit, (look, i) => look with { Outfit = (OutfitStyle)i });
        AddSelector("手袋", GloveNames, look => (int)look.Glove, (look, i) => look with { Glove = (GloveStyle)i });
        AddSelector("顔", FaceNames, look => (int)look.Face, (look, i) => look with { Face = (FaceStyle)i });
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

    /// <summary>今着ている見た目を、パネルの表示へ反映する。</summary>
    public void Setup(ChibiAppearance appearance)
    {
        _look = appearance;
        _refresh?.Invoke();
    }

    private void Apply(ChibiAppearance look)
    {
        Setup(look);
        AppearanceChanged?.Invoke(look);
    }

    private void AddPresetButtons()
    {
        var row = AddRow();
        for (var i = 0; i < ChibiPresets.All.Length; i++)
        {
            var (name, appearance) = ChibiPresets.All[i];
            var button = AddButton(row, $"{i + 1}", () => Apply(appearance));
            button.TooltipText = name;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }

        AddButton(_rows, "ランダム生成", () => Apply(ChibiAppearance.CreateRandom(_random)));
    }

    /// <summary>「見出し ＜ 名前 ＞」で、前後の候補へ切り替える行。</summary>
    private void AddSelector(string title, string[] names, Func<ChibiAppearance, int> get, Func<ChibiAppearance, int, ChibiAppearance> set)
    {
        var row = AddRow();
        AddTitle(row, title);
        AddButton(row, "<", () => Step(-1));
        var value = AddLabel(row, "", expand: true);
        value.HorizontalAlignment = HorizontalAlignment.Center;
        AddButton(row, ">", () => Step(1));
        _refresh += () => value.Text = names[get(_look)];

        void Step(int direction) => Apply(set(_look, Mathf.PosMod(get(_look) + direction, names.Length)));
    }

    /// <summary>色見本を並べ、押した色へ切り替える行。選択中の色は白枠で示す。</summary>
    private void AddPalette(string title, Color[] colors, Func<ChibiAppearance, Color> get, Func<ChibiAppearance, int, ChibiAppearance> set)
    {
        var row = AddRow();
        row.AddThemeConstantOverride("separation", 3);
        AddTitle(row, title);
        for (var i = 0; i < colors.Length; i++)
        {
            var index = i;
            var style = new StyleBoxFlat { BgColor = colors[i], BorderColor = Colors.White };
            style.SetCornerRadiusAll(4);
            var swatch = AddButton(row, "", () => Apply(set(_look, index)));
            swatch.CustomMinimumSize = new Vector2(15f, 18f);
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
        _rows.AddChild(row);
        return row;
    }

    private static void AddTitle(Control parent, string text) => AddLabel(parent, text, expand: false).CustomMinimumSize = new Vector2(34f, 0f);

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

    private static Button AddButton(Control parent, string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }
}
