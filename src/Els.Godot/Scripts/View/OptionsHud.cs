using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.Game.Data;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ESC で開閉するオプションウインドウ（音量・キー設定、画面・グラフィック、着せ替え、練習・デバッグ）。開閉は <see cref="OpenChanged"/> で伝え、ゲームの一時停止は受け取った側が行う（オンライン中は止めない）。
/// </summary>
/// <remarks>一時停止中も操作できるよう常に動く。ボタンもスライダーもフォーカスを取らず、キー入力は割り当ての変更にだけ使う。</remarks>
[GlobalClass]
public partial class OptionsHud : CanvasLayer
{
    /// <summary>他のどのHUDよりも手前に出す。</summary>
    private const int FrontLayer = 50;

    /// <summary>右寄せにして、画面中央のキャラクターを隠さない幅にする。着せ替えた姿をその場で確かめられる。</summary>
    private const float PanelWidth = 580f;
    private const float PanelMargin = 12f;
    private const float PageHeight = 500f;
    private const float KeyTitleWidth = 98f;
    private const float KeyLabelWidth = 88f;

    /// <summary>背景の幕の濃さ。着せ替え中は、キャラクターの色が分かるよう薄くする。</summary>
    private const float OverlayAlpha = 0.6f;
    private const float CustomizerOverlayAlpha = 0.12f;
    private const int FontSize = 15;

    /// <summary>下に並べるボタンの大きさ。3つ並んでもパネルの幅に収める。</summary>
    private static readonly Vector2 FooterButtonSize = new(168f, 36f);

    /// <summary>着せ替えのタブの番号。</summary>
    private const int CustomizerTab = 2;
    private const string IdleHint = "「変更」を押してから、割り当てたいキーを押してください。";

    private static readonly StringName ToggleAction = "toggle_options";
    private static readonly StringName MuteAction = "toggle_mute";
    private static readonly Color HeadingColor = new("8fd0ff");
    private static readonly Color HighlightColor = new("ffd166");
    private static readonly Color HintColor = new("b8c4d4");

    private readonly Dictionary<StringName, (Label Key, Button Change)> _keyRows = [];
    private KeyBindings _bindings = null!;
    private HSlider _bgmSlider = null!;
    private HSlider _seSlider = null!;
    private Button _muteButton = null!;
    private OptionButton _displayMode = null!;
    private OptionButton _resolution = null!;
    private OptionButton _graphicsQuality = null!;
    private CheckButton _vsync = null!;
    private CharacterCustomizerHud _customizer = null!;
    private CheckButton _zeroCooldowns = null!;
    private CheckButton _infiniteHpMp = null!;
    private CheckButton _enemyAi = null!;
    private CheckButton _training = null!;
    private CheckButton _unlockAll = null!;
    private Control _trainingSection = null!;
    private Control _jumpSection = null!;
    private HFlowContainer _jumpButtons = null!;
    private HBoxContainer _footer = null!;
    private Label _keyHeading = null!;
    private CheckButton _arrowScheme = null!;
    private Label _hint = null!;

    /// <summary>新しいキーの入力を待っている操作。待っていなければ null。</summary>
    private StringName? _waitingAction;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>BGMの音量（0〜1）が操作された。</summary>
    public event Action<float>? BgmVolumeChanged;

    /// <summary>効果音の音量（0〜1）が操作された。</summary>
    public event Action<float>? SeVolumeChanged;

    public event Action? MuteToggled;

    /// <summary>表示モードが選ばれた。</summary>
    public event Action<DisplayMode>? DisplayModeChanged;

    /// <summary>ウインドウ表示の解像度が選ばれた。</summary>
    public event Action<Vector2I>? ResolutionChanged;

    /// <summary>グラフィック品質が選ばれた。</summary>
    public event Action<GraphicsQuality>? GraphicsQualityChanged;

    /// <summary>垂直同期のスイッチが操作された。</summary>
    public event Action<bool>? VSyncChanged;

    /// <summary>スキルの再使用待ちをなくすスイッチが操作された。</summary>
    public event Action<bool>? ZeroCooldownsChanged;

    /// <summary>HP・MP無限のスイッチが操作された。</summary>
    public event Action<bool>? InfiniteHpMpChanged;

    /// <summary>敵AIのスイッチが操作された。</summary>
    public event Action<bool>? EnemyAiChanged;

    /// <summary>トレーニングモードのスイッチが操作された。</summary>
    public event Action<bool>? TrainingChanged;

    /// <summary>レア着せ替えの一時解放のスイッチが操作された。</summary>
    public event Action<bool>? UnlockAllChanged;

    /// <summary>着せ替えが操作された。</summary>
    public event Action<ChibiAppearance>? AppearanceChanged;

    /// <summary>武器のボタンが押された。</summary>
    public event Action<WeaponKind>? WeaponSelected;

    /// <summary>スキル配置ウインドウなど、手前の画面が開いていてキーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = FrontLayer;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        // 背景の幕は、奥のHUDへマウス操作が抜けるのも防ぐ。
        var overlay = new ColorRect { Name = "Overlay", Color = new Color(0.01f, 0.02f, 0.05f, OverlayAlpha) };
        AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", CreateWindowStyle());
        overlay.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        panel.AddChild(rows);

        AddLabel(rows, "オプション", 24).HorizontalAlignment = HorizontalAlignment.Center;
        var tabs = new TabContainer { Name = "Tabs" };
        tabs.AddThemeFontSizeOverride("font_size", 16);
        tabs.AddThemeStyleboxOverride("panel", new StyleBoxEmpty { ContentMarginTop = 12f });
        tabs.GetTabBar().FocusMode = Control.FocusModeEnum.None;
        rows.AddChild(tabs);

        var settings = AddPage(tabs, "音量・キー設定");
        BuildAudioSection(settings);
        settings.AddChild(new HSeparator());
        BuildKeySection(settings);

        BuildDisplaySection(AddPage(tabs, "画面・グラフィック"));

        var customizerPage = AddPage(tabs, "着せ替え");
        _customizer = new CharacterCustomizerHud { Name = "Customizer" };
        customizerPage.AddChild(_customizer);
        _customizer.AppearanceChanged += look => AppearanceChanged?.Invoke(look);
        _customizer.WeaponSelected += weapon => WeaponSelected?.Invoke(weapon);

        BuildPracticeSection(AddPage(tabs, "練習・デバッグ"));
        tabs.TabChanged += tab =>
        {
            StopWaiting(IdleHint);
            overlay.Color = overlay.Color with { A = tab == CustomizerTab ? CustomizerOverlayAlpha : OverlayAlpha };
        };
        rows.AddChild(new HSeparator());

        _footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _footer.AddThemeConstantOverride("separation", 12);
        rows.AddChild(_footer);
        AddButton(_footer, "閉じる (ESC)", () => SetOpen(false)).CustomMinimumSize = FooterButtonSize;

        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterRight, Control.LayoutPresetMode.Minsize, (int)PanelMargin);
        panel.GrowHorizontal = Control.GrowDirection.Begin;
        panel.GrowVertical = Control.GrowDirection.Both;
    }

    /// <summary>「閉じる」の横に、ウインドウを閉じてから行う操作を足す。</summary>
    /// <returns>足したボタン。場面によって隠すときに使う。</returns>
    public Button AddFooterAction(string text, Action pressed)
    {
        var button = AddButton(_footer, text, () =>
        {
            SetOpen(false);
            pressed();
        });
        button.CustomMinimumSize = FooterButtonSize;
        return button;
    }

    /// <summary>「ラン・ステージジャンプ」に、ウインドウを閉じてから行う操作を足す。</summary>
    public void AddRunJump(string text, Action pressed) => AddButton(_jumpButtons, text, () =>
    {
        SetOpen(false);
        pressed();
    }).CustomMinimumSize = new Vector2(120f, 34f);

    /// <summary>ステージジャンプの表示を切り替える。ラン中だけ出す。</summary>
    public void ShowRunJumps(bool visible) => _jumpSection.Visible = visible;

    /// <summary>戦闘のない画面で、トレーニングモードの切り替えを隠す。</summary>
    public void HideTraining() => _trainingSection.Visible = false;

    /// <summary>今使えるレアパーツと、一時解放のスイッチの状態を反映する。</summary>
    public void SetUnlocks(UnlockSet unlocks, bool unlockAll)
    {
        _customizer.SetUnlocks(unlocks);
        ShowSwitch(_unlockAll, unlockAll);
    }

    /// <summary>キー設定と、今の音量（0〜1）・ミュートの状態を画面へ反映する。</summary>
    public void Setup(KeyBindings bindings, float bgmVolume, float seVolume, bool muted)
    {
        _bindings = bindings;
        _bindings.Changed += RefreshKeys;
        _bgmSlider.Value = bgmVolume * 100f;
        _seSlider.Value = seVolume * 100f;
        SetMuted(muted);
        RefreshKeys();
    }

    /// <summary>今の画面・グラフィックの設定を、表示へ反映する。</summary>
    public void SetDisplay(GameOptions options)
    {
        _displayMode.Selected = (int)options.DisplayMode;
        _resolution.Selected = Array.IndexOf(GameOptions.Resolutions, new Vector2I(options.ResolutionWidth, options.ResolutionHeight));
        _graphicsQuality.Selected = (int)options.GraphicsQuality;
        ShowSwitch(_vsync, options.VSync);
        ShowResolutionUsable(options.DisplayMode);
    }

    /// <summary>キーなど、このウインドウの外で切り替わったミュートの状態を合わせる。</summary>
    public void SetMuted(bool muted)
    {
        _muteButton.SetPressedNoSignal(muted);
        _muteButton.Text = $"ミュート (M) : {(muted ? "ON" : "OFF")}";
    }

    /// <summary>今着ている見た目を、着せ替えの表示へ反映する。</summary>
    public void SetAppearance(ChibiAppearance appearance) => _customizer.Setup(appearance);

    /// <summary>今持っている武器を、着せ替えの表示へ反映する。</summary>
    public void SetWeapon(WeaponKind weapon) => _customizer.SetWeapon(weapon);

    /// <summary>キーなど、このウインドウの外でも切り替わるスイッチの状態を合わせる。</summary>
    public void SetSwitches(bool zeroCooldowns, bool infiniteHpMp, bool enemyAi, bool training)
    {
        ShowSwitch(_zeroCooldowns, zeroCooldowns);
        ShowSwitch(_infiniteHpMp, infiniteHpMp);
        ShowSwitch(_enemyAi, enemyAi);
        ShowSwitch(_training, training);
    }

    /// <summary>GUIや他の処理より先に受け取り、キー入力待ちの間はどのキーも割り当てにだけ使う。</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || IsBlocked?.Invoke() == true)
        {
            return;
        }

        if (_waitingAction is { } action)
        {
            CaptureKey(action, key);
        }
        else if (key.IsActionPressed(ToggleAction))
        {
            SetOpen(!Visible);
        }
        else if (Visible && key.IsActionPressed(MuteAction))
        {
            // 閉じている間の M は、ゲーム側が受け付ける。
            MuteToggled?.Invoke();
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    public void SetOpen(bool open)
    {
        if (Visible == open)
        {
            return;
        }

        StopWaiting(IdleHint);
        Visible = open;
        OpenChanged?.Invoke(open);
    }

    private void CaptureKey(StringName action, InputEventKey key)
    {
        if (key.IsActionPressed(ToggleAction))
        {
            StopWaiting("キーの変更をキャンセルしました。");
            return;
        }

        // 物理キーの分からない入力（IMEなど）は無視して、待ち続ける。
        var pressed = key.PhysicalKeycode;
        if (pressed == Key.None)
        {
            return;
        }

        if (_bindings.TryRebind(action, pressed))
        {
            StopWaiting(IdleHint);
        }
        else
        {
            _hint.Text = $"[{KeyBindings.GetKeyLabel(pressed)}] は別の機能で使用中です。他のキーを押してください（ESC でキャンセル）。";
        }
    }

    private void StartWaiting(StringName action)
    {
        _waitingAction = action;
        _hint.Text = "新しいキーを押してください（ESC でキャンセル）。";
        _hint.Modulate = HighlightColor;
        RefreshKeys();
    }

    private void StopWaiting(string hint)
    {
        _waitingAction = null;
        _hint.Text = hint;
        _hint.Modulate = HintColor;
        RefreshKeys();
    }

    private void RefreshKeys()
    {
        _keyHeading.Text = $"操作設定（{_bindings.SchemeName}）";
        ShowSwitch(_arrowScheme, !_bindings.WasdScheme);
        foreach (var (action, row) in _keyRows)
        {
            var waiting = action == _waitingAction;
            row.Key.Text = waiting ? "入力待ち…" : _bindings.GetLabel(action);
            row.Key.Modulate = waiting ? HighlightColor : Colors.White;
            row.Change.Disabled = waiting;
        }
    }

    private void BuildAudioSection(Control parent)
    {
        AddLabel(parent, "オーディオ設定", 17).Modulate = HeadingColor;
        _bgmSlider = AddVolumeRow(parent, "BGM 音量", volume => BgmVolumeChanged?.Invoke(volume));
        _seSlider = AddVolumeRow(parent, "SE 音量", volume => SeVolumeChanged?.Invoke(volume));
        _muteButton = AddButton(parent, string.Empty, () => MuteToggled?.Invoke());
        _muteButton.ToggleMode = true;
        _muteButton.CustomMinimumSize = new Vector2(180f, 0f);
        _muteButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _muteButton.AddThemeColorOverride("font_pressed_color", HighlightColor);
        _muteButton.AddThemeColorOverride("font_hover_pressed_color", HighlightColor);
    }

    private void BuildDisplaySection(Control parent)
    {
        AddLabel(parent, "画面設定", 17).Modulate = HeadingColor;

        // 選択肢は DisplayMode・GraphicsQuality の番号の順に並べる。
        _displayMode = AddChoice(parent, "表示モード", "ボーダーレスは、他のアプリへすぐ切り替えられる", ["ボーダーレスフルスクリーン", "ウィンドウ", "フルスクリーン"], index =>
        {
            ShowResolutionUsable((DisplayMode)index);
            DisplayModeChanged?.Invoke((DisplayMode)index);
        });
        _resolution = AddChoice(
            parent,
            "解像度",
            "表示モードが「ウィンドウ」のときに選べる",
            Array.ConvertAll(GameOptions.Resolutions, size => $"{size.X} × {size.Y}"),
            index => ResolutionChanged?.Invoke(GameOptions.Resolutions[index]));
        _vsync = AddSwitch(parent, "垂直同期", "ON : 画面のちらつきを防ぐ　　OFF : 操作の遅れを減らす", on => VSyncChanged?.Invoke(on));
        parent.AddChild(new HSeparator());
        AddLabel(parent, "グラフィック設定", 17).Modulate = HeadingColor;
        _graphicsQuality = AddChoice(
            parent, "グラフィック品質", "描画の解像度・輪郭の滑らかさ・影の細かさ", ["低", "中", "高"], index => GraphicsQualityChanged?.Invoke((GraphicsQuality)index));
        AddLabel(parent, "変更はすぐに反映され、次回の起動時も残ります。\n画面に収まらない解像度は、収まる大きさに縮めて表示します。", 13).Modulate = HintColor;
    }

    /// <summary>全画面では画面の大きさで描くので、解像度を選べなくする。</summary>
    private void ShowResolutionUsable(DisplayMode mode) => _resolution.Disabled = mode != DisplayMode.Windowed;

    private void BuildKeySection(Control parent)
    {
        _keyHeading = AddLabel(parent, "操作設定", 17);
        _keyHeading.Modulate = HeadingColor;
        _arrowScheme = AddSwitch(
            parent, "十字キー方式（移動: 十字キー / 攻撃: Z・X）", "OFF : WASD 方式（移動: WASD / 攻撃: J・K）　変更したキーは方式ごとに残る", on =>
            {
                StopWaiting(IdleHint);
                _bindings.SetScheme(wasdScheme: !on);
            });
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 6);
        parent.AddChild(grid);
        foreach (var (action, title) in KeyBindings.Actions)
        {
            var row = new HBoxContainer { Name = action.ToString(), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddChild(row);
            AddLabel(row, title, FontSize).CustomMinimumSize = new Vector2(KeyTitleWidth, 0f);
            var key = AddLabel(row, string.Empty, FontSize);
            key.CustomMinimumSize = new Vector2(KeyLabelWidth, 0f);
            key.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            key.HorizontalAlignment = HorizontalAlignment.Center;
            _keyRows[action] = (key, AddButton(row, "変更", () => StartWaiting(action)));
        }

        var footer = new HBoxContainer();
        parent.AddChild(footer);
        _hint = AddLabel(footer, IdleHint, 13);
        _hint.Modulate = HintColor;
        _hint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        AddButton(footer, "初期設定に戻す", () =>
        {
            _bindings.ResetToDefaults();
            StopWaiting("初期設定に戻しました。");
        });
    }

    private void BuildPracticeSection(Control parent)
    {
        var training = new VBoxContainer();
        training.AddThemeConstantOverride("separation", 8);
        parent.AddChild(training);
        _trainingSection = training;
        AddLabel(training, "トレーニングモード", 17).Modulate = HeadingColor;
        _training = AddSwitch(training, "トレーニングモード ON / OFF", "ON : 敵が動かず倒しても復活する練習場（R キーで出撃）", on => TrainingChanged?.Invoke(on));
        training.AddChild(new HSeparator());
        var jumps = new VBoxContainer { Visible = false };
        jumps.AddThemeConstantOverride("separation", 8);
        parent.AddChild(jumps);
        _jumpSection = jumps;
        AddLabel(jumps, "ラン・ステージジャンプ（デバッグ）", 17).Modulate = HeadingColor;
        _jumpButtons = new HFlowContainer();
        _jumpButtons.AddThemeConstantOverride("h_separation", 8);
        _jumpButtons.AddThemeConstantOverride("v_separation", 8);
        jumps.AddChild(_jumpButtons);
        AddLabel(jumps, "取得カードと戦績はそのままに、選んだステージの最初へ移る。", 13).Modulate = HintColor;
        jumps.AddChild(new HSeparator());
        AddLabel(parent, "敵AI", 17).Modulate = HeadingColor;
        _enemyAi = AddSwitch(parent, "敵AI ON / OFF", "ON : 実戦　　OFF : 動かない練習カカシ（B キーでも切替）", on => EnemyAiChanged?.Invoke(on));
        parent.AddChild(new HSeparator());
        AddLabel(parent, "デバッグ機能", 17).Modulate = HeadingColor;
        _zeroCooldowns = AddSwitch(parent, "CD 0秒", "スキルの再使用待ちをなくす", on => ZeroCooldownsChanged?.Invoke(on));
        _infiniteHpMp = AddSwitch(parent, "HP / MP 無限", "HPとMPを常に最大に保つ（F5 キーでも切替）", on => InfiniteHpMpChanged?.Invoke(on));
        _unlockAll = AddSwitch(parent, "全レア着せ替え一時解放", "未解放の帽子・服・武器スキンも試せる（ゲームを終了すると戻る）", on => UnlockAllChanged?.Invoke(on));
        AddLabel(parent, "スイッチの設定は、ランをやり直しても残ります。\nF12 キー : 画面右上のデバッグ表示を切替", 13).Modulate = HintColor;
    }

    /// <summary>はみ出したら縦にスクロールする、タブ1枚分の入れ物を作る。</summary>
    private static VBoxContainer AddPage(TabContainer tabs, string title)
    {
        var scroll = new ScrollContainer
        {
            Name = $"Page{tabs.GetTabCount()}",
            CustomMinimumSize = new Vector2(0f, PageHeight),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        tabs.AddChild(scroll);
        tabs.SetTabTitle(tabs.GetTabCount() - 1, title);
        var page = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(page);
        return page;
    }

    /// <summary>名前と説明を左に置いた行。右側の操作は呼び出し側が足す。</summary>
    private static HBoxContainer AddDescribedRow(Control parent, string title, string description)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        texts.AddThemeConstantOverride("separation", 0);
        row.AddChild(texts);
        AddLabel(texts, title, 16);
        AddLabel(texts, description, 13).Modulate = HintColor;
        return row;
    }

    /// <summary>名前と説明を左に、選択肢のボタンを右に置いた行。</summary>
    private static OptionButton AddChoice(Control parent, string title, string description, string[] items, Action<int> selected)
    {
        var row = AddDescribedRow(parent, title, description);
        var button = new OptionButton
        {
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(216f, 32f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.AddThemeStyleboxOverride("normal", CreateButtonStyle(0.16f));
        button.AddThemeStyleboxOverride("hover", CreateButtonStyle(0.3f));
        button.AddThemeStyleboxOverride("pressed", CreateButtonStyle(0.42f));
        button.AddThemeStyleboxOverride("disabled", CreateButtonStyle(0.06f));
        button.GetPopup().AddThemeFontSizeOverride("font_size", FontSize);
        foreach (var item in items)
        {
            button.AddItem(item);
        }

        button.ItemSelected += index => selected((int)index);
        row.AddChild(button);
        return button;
    }

    /// <summary>名前と説明を左に、ON・OFFのスイッチを右に置いた行。</summary>
    private static CheckButton AddSwitch(Control parent, string title, string description, Action<bool> toggled)
    {
        var row = AddDescribedRow(parent, title, description);
        var button = new CheckButton
        {
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(112f, 0f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.AddThemeColorOverride("font_pressed_color", HighlightColor);
        button.AddThemeColorOverride("font_hover_pressed_color", HighlightColor);
        button.AddThemeStyleboxOverride("normal", CreateButtonStyle(0.16f));
        button.AddThemeStyleboxOverride("hover", CreateButtonStyle(0.3f));
        button.AddThemeStyleboxOverride("pressed", CreateButtonStyle(0.42f));
        button.AddThemeStyleboxOverride("hover_pressed", CreateButtonStyle(0.5f));
        button.Toggled += on =>
        {
            ShowSwitch(button, on);
            toggled(on);
        };
        row.AddChild(button);
        ShowSwitch(button, false);
        return button;
    }

    private static void ShowSwitch(CheckButton button, bool on)
    {
        button.SetPressedNoSignal(on);
        button.Text = on ? "ON" : "OFF";
    }

    /// <summary>「見出し スライダー 現在%」の行。</summary>
    private static HSlider AddVolumeRow(Control parent, string title, Action<float> changed)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);
        AddLabel(row, title, FontSize).CustomMinimumSize = new Vector2(80f, 0f);
        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 100,
            Step = 1,
            Value = 100,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        row.AddChild(slider);
        var percent = AddLabel(row, "100%", FontSize);
        percent.CustomMinimumSize = new Vector2(52f, 0f);
        percent.HorizontalAlignment = HorizontalAlignment.Right;
        slider.ValueChanged += value =>
        {
            percent.Text = $"{value:0}%";
            changed((float)value / 100f);
        };
        return slider;
    }

    internal static Label AddLabel(Control parent, string text, int fontSize)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        parent.AddChild(label);
        return label;
    }

    internal static Button AddButton(Control parent, string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", FontSize);

        // 既定のボタンは濃いパネルに溶け込むので、明るい地と枠で押せる場所を示す。
        button.AddThemeStyleboxOverride("normal", CreateButtonStyle(0.16f));
        button.AddThemeStyleboxOverride("hover", CreateButtonStyle(0.3f));
        button.AddThemeStyleboxOverride("pressed", CreateButtonStyle(0.42f));
        button.AddThemeStyleboxOverride("disabled", CreateButtonStyle(0.06f));
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    internal static StyleBoxFlat CreateButtonStyle(float strength)
    {
        var accent = new Color(0.45f, 0.62f, 0.85f);
        var style = new StyleBoxFlat
        {
            BgColor = accent with { A = strength },
            BorderColor = accent with { A = 0.3f + strength },
            ContentMarginLeft = 12f,
            ContentMarginRight = 12f,
            ContentMarginTop = 3f,
            ContentMarginBottom = 3f,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        return style;
    }

    /// <summary>奥の画面と混ざらないよう、HUDのパネルより濃くして枠を付ける。</summary>
    internal static StyleBoxFlat CreateWindowStyle()
    {
        var style = ViewParts.CreatePanelStyle();
        style.BgColor = new Color(0.06f, 0.08f, 0.13f, 0.96f);
        style.BorderColor = new Color(0.45f, 0.62f, 0.85f, 0.8f);
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(10);
        style.SetContentMarginAll(16f);
        return style;
    }
}
