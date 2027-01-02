using System;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// X-1〜X-6 を終えたときに開く、ワールド全体の分岐を見渡して次の行き先を選ぶマップ。
/// 選んだ結果は <see cref="RouteChosen"/> で伝えるだけで、ランの状態は変えない。
/// </summary>
public partial class RouteSelectOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int RouteLayer = 30;

    /// <summary>連打中の誤操作を防ぐため、開いてから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.35f;
    private const float FadeSeconds = 0.2f;

    /// <summary>開いたときに、現在地の左へ空ける幅。直前に通ったノードまで収まる。</summary>
    private const float CurrentLead = 262f;

    /// <summary>これより長く動かしたら、クリックではなく地図を掴んだとみなす。</summary>
    private const float DragThreshold = 6f;
    private const float WheelStep = 150f;
    private const float ScrollSharpness = 11f;

    /// <summary>地図の見えている範囲。</summary>
    private static readonly Vector2 MapSize = new(872f, 552f);
    private static readonly Vector2 SideSize = new(312f, 552f);
    private static readonly Color Bronze = new("a9824c");
    private static readonly Color Parchment = new("f0e2c4");
    private static readonly Color Faded = new("b9a684");

    /// <summary>凡例に並べる順。</summary>
    private static readonly NodeKind[] LegendKinds =
        [NodeKind.Battle, NodeKind.EliteBoss, NodeKind.Rest, NodeKind.Event, NodeKind.Shop, NodeKind.LargeBoss, NodeKind.AreaBoss];

    private PanelContainer _panel = null!;
    private Label _world = null!;
    private Label _title = null!;
    private Label _hp = null!;
    private Label _coins = null!;
    private Label _shards = null!;
    private RouteMapCanvas _map = null!;
    private ScrollContainer _scroll = null!;
    private PanelContainer _detail = null!;
    private RunState _run;
    private float _age;

    /// <summary>地図のスクロール位置と、その行き先。位置は <see cref="_targetX"/> へ滑らかに寄せる。</summary>
    private float _scrollX;
    private float _targetX;
    private int _appliedX;

    /// <summary>開いた直後で、行き先へ一気に合わせるのを待っているか。配置が済むまでは動かせない。</summary>
    private bool _isSnapping;

    /// <summary>左ボタンを押した所と、そのときのスクロール位置。押していなければ null。</summary>
    private (float MouseX, float ScrollX)? _grab;

    /// <summary>掴んで動かしたか。離したときのクリックを無視するため、次に押すまで残す。</summary>
    private bool _isDragging;

    /// <summary>行き先が選ばれた。引数は位置（0〜2）。</summary>
    public event Action<int>? RouteChosen;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = RouteLayer;
        Visible = false;
        var (_, outer) = MenuUi.AddCenteredOverlay(this, 0.62f);
        _panel = new PanelContainer { Name = "Panel", MouseFilter = Control.MouseFilterEnum.Ignore };
        var style = MenuUi.CreateStyle(new Color(0.095f, 0.075f, 0.055f, 0.97f), Bronze, 3, 14, 12f);
        style.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        style.ShadowSize = 20;
        _panel.AddThemeStyleboxOverride("panel", style);
        outer.AddChild(_panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 8);
        _panel.AddChild(rows);

        AddHeader(rows);
        var body = MenuUi.AddRow(rows, 14);
        var main = new VBoxContainer { Name = "Main" };
        main.AddThemeConstantOverride("separation", 6);
        body.AddChild(main);
        _scroll = new ScrollContainer
        {
            Name = "Scroll",
            CustomMinimumSize = MapSize,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        main.AddChild(_scroll);
        StyleScrollBar(_scroll.GetHScrollBar());
        _map = new RouteMapCanvas { Name = "Map" };
        _scroll.AddChild(_map);
        AddNavigation(main);
        _map.NodePressed += slot =>
        {
            if (!_isDragging)
            {
                Choose(slot);
            }
        };
        _map.HoverChanged += ShowDetail;
        var side = new VBoxContainer { Name = "Side", CustomMinimumSize = SideSize };
        side.AddThemeConstantOverride("separation", 10);
        body.AddChild(side);
        _detail = new PanelContainer { Name = "Detail", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        side.AddChild(_detail);
        AddLegend(side);
    }

    /// <summary>現在地を中心に、ワールドのマップを開く。</summary>
    /// <param name="shards">持ち帰り済みの遺跡シャード。このランのイベントで得た分は含まない。</param>
    public void Open(in RunState run, int hp, int maxHp, int shards)
    {
        _run = run;
        _age = 0f;
        Visible = true;
        _world.Text = $"WORLD 1 : {WorldCatalog.Get(run.WorldId).DisplayName} — CHAPTER {run.Chapter} / {RunRules.ChapterCount}";
        _title.Text = $"STAGE {run.Chapter}-{run.Stage + 1}  進路選択";
        _hp.Text = $"HP  {hp} / {maxHp}";
        _hp.AddThemeColorOverride("font_color", hp * 10 <= maxHp * 3 ? MenuUi.Warning : MenuUi.Good);
        _coins.Text = $"コイン  {run.Coins}";
        _shards.Text = run.BonusShards > 0 ? $"シャード  ◆ {shards}（＋このラン {run.BonusShards}）" : $"シャード  ◆ {shards}";
        _map.Build(run);
        _grab = null;
        _isDragging = false;
        ScrollTo(_map.CurrentColumnX - CurrentLead);
        _isSnapping = true;
        UpdateScroll(0f);
        ShowDetail();
        Animate();
    }

    public void Close() => Visible = false;

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            Animate();
            UpdateScroll((float)delta);
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || IsBlocked?.Invoke() == true)
        {
            _grab = null;
            return;
        }

        if (@event is InputEventMouse mouse)
        {
            HandleMouse(mouse);
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        var slot = key.PhysicalKeycode switch
        {
            Key.Key1 or Key.Kp1 => 0,
            Key.Key2 or Key.Kp2 => 1,
            Key.Key3 or Key.Kp3 => 2,
            _ => -1,
        };
        if (slot >= 0)
        {
            GetViewport().SetInputAsHandled();
            Choose(slot);
        }
    }

    // --- 地図のスクロール ---
    /// <summary>ホイールと左ドラッグで地図を動かす。ノードのクリックを妨げないよう、左ボタンの入力は消費しない。</summary>
    private void HandleMouse(InputEventMouse mouse)
    {
        var area = _scroll.GetGlobalRect();
        switch (mouse)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _grab = null;
                if (button.Pressed)
                {
                    _isDragging = false;
                    area.Size -= new Vector2(0f, _scroll.GetHScrollBar().Size.Y);
                    if (area.HasPoint(button.Position))
                    {
                        _grab = (button.Position.X, _scrollX);
                    }
                }

                break;

            case InputEventMouseButton { Pressed: true } wheel when area.HasPoint(wheel.Position):
                var direction = wheel.ButtonIndex switch
                {
                    MouseButton.WheelUp or MouseButton.WheelLeft => -1f,
                    MouseButton.WheelDown or MouseButton.WheelRight => 1f,
                    _ => 0f,
                };
                if (direction != 0f)
                {
                    ScrollTo(_targetX + (direction * WheelStep * (wheel.Factor > 0f ? wheel.Factor : 1f)));
                    GetViewport().SetInputAsHandled();
                }

                break;

            case InputEventMouseMotion motion when _grab is { } grab:
                if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
                {
                    _grab = null;
                    break;
                }

                var moved = motion.Position.X - grab.MouseX;
                if (_isDragging || Mathf.Abs(moved) >= DragThreshold)
                {
                    _isDragging = true;
                    ScrollTo(grab.ScrollX - moved);
                    _scrollX = _targetX;
                }

                break;
        }
    }

    private void ScrollTo(float x)
    {
        _targetX = Mathf.Clamp(x, 0f, _map.CustomMinimumSize.X - MapSize.X);
        _isSnapping = false;
    }

    private void UpdateScroll(float delta)
    {
        if (_isSnapping)
        {
            _scrollX = _targetX;
        }
        else if (_scroll.ScrollHorizontal != _appliedX)
        {
            // スクロールバーを直接動かされたら、そこから続ける。
            _scrollX = _targetX = _scroll.ScrollHorizontal;
        }

        _scrollX = Mathf.Abs(_targetX - _scrollX) < 0.5f ? _targetX : Mathf.Lerp(_scrollX, _targetX, 1f - Mathf.Exp(-ScrollSharpness * delta));
        var x = Mathf.RoundToInt(_scrollX);
        _scroll.ScrollHorizontal = x;
        _appliedX = _scroll.ScrollHorizontal;
        _isSnapping &= _appliedX != x;
    }

    private static void StyleScrollBar(ScrollBar bar)
    {
        bar.CustomMinimumSize = new Vector2(0f, 8f);
        bar.AddThemeStyleboxOverride("scroll", MenuUi.CreateStyle(new Color("1f1810"), Bronze with { A = 0.3f }, 1, 4, 3f));
        foreach (var (name, color) in (ReadOnlySpan<(string, Color)>)[("grabber", Bronze), ("grabber_highlight", Bronze.Lightened(0.25f)), ("grabber_pressed", MenuUi.Gold)])
        {
            bar.AddThemeStyleboxOverride(name, MenuUi.CreateStyle(color, color, 0, 4, 3f));
        }
    }

    /// <summary>地図の下の、決まった場所へ一気に移るボタン。</summary>
    private void AddNavigation(Control parent)
    {
        var row = MenuUi.AddRow(parent, 8);
        AddNavigationButton(row, "◀ 1-1", Bronze, () => ScrollTo(0f));
        AddNavigationButton(row, "現在地へ", MenuUi.Sky.Darkened(0.25f), () => ScrollTo(_map.CurrentColumnX - CurrentLead));
        AddNavigationButton(row, "エリアボス ▶", MenuUi.Warning.Darkened(0.25f), () => ScrollTo(_map.AreaBossX - (MapSize.X * 0.5f)));
        var hint = MenuUi.AddLabel(row, "ドラッグ / ホイールで全ルートを見渡せます", 14, Faded);
        hint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        hint.HorizontalAlignment = HorizontalAlignment.Right;
    }

    private static void AddNavigationButton(Control parent, string text, Color accent, Action pressed)
    {
        var button = MenuUi.AddButton(parent, text, 14, new Vector2(112f, 28f), accent, pressed);
        foreach (var name in (ReadOnlySpan<string>)["normal", "hover", "pressed", "disabled"])
        {
            // 枠はこのボタン専用なので、直接詰めてよい。
            var style = button.GetThemeStylebox(name);
            style.ContentMarginTop = style.ContentMarginBottom = 2f;
        }
    }

    private void Choose(int slot)
    {
        if (Visible && _age >= InputDelay && _run.GetRouteNode(slot) is not null && IsBlocked?.Invoke() != true)
        {
            RouteChosen?.Invoke(slot);
        }
    }

    private void Animate() => _panel.Modulate = Colors.White with { A = Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f)) };

    private void AddHeader(Control parent)
    {
        var head = MenuUi.AddRow(parent, 16);
        var titles = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titles.AddThemeConstantOverride("separation", 0);
        head.AddChild(titles);
        _world = MenuUi.AddLabel(titles, "", 15, Faded);
        _title = MenuUi.AddLabel(titles, "", 28, MenuUi.Gold);
        _hp = AddChip(head);
        _coins = AddChip(head);
        _coins.AddThemeColorOverride("font_color", CoinIcon.TextColor);
        _shards = AddChip(head);
        _shards.AddThemeColorOverride("font_color", new Color("9fe8ff"));
    }

    private static Label AddChip(Control parent)
    {
        var chip = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        chip.AddThemeStyleboxOverride("panel", CreateBox(8f));
        parent.AddChild(chip);
        return MenuUi.AddLabel(chip, "", 18);
    }

    private static StyleBoxFlat CreateBox(float margin) =>
        MenuUi.CreateStyle(new Color("1f1810"), Bronze with { A = 0.55f }, 1, 8, margin);

    // --- 右側のパネル ---
    /// <summary>マウスの乗ったノードか、なければ選べる先頭のノードを、右上に詳しく出す。</summary>
    private void ShowDetail()
    {
        MenuUi.Clear(_detail);
        if ((_map.Hovered ?? _map.FirstSelectable) is not { } node)
        {
            return;
        }

        var look = NodeLook.Get(node.Kind);
        var style = MenuUi.CreateStyle(look.Color.Darkened(0.84f), look.Color with { A = 0.8f }, 2, 10, 14f);
        _detail.AddThemeStyleboxOverride("panel", style);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 7);
        _detail.AddChild(rows);

        var head = MenuUi.AddRow(rows, 12);
        head.AddChild(new NodeEmblem { Node = node.Kind, Radius = 30f, CustomMinimumSize = new Vector2(60f, 60f), MouseFilter = Control.MouseFilterEnum.Ignore });
        var names = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        names.AddThemeConstantOverride("separation", 0);
        head.AddChild(names);
        var floor = node.Column + 1;
        var place = RunRules.GetFloorLabel(floor);
        MenuUi.AddLabel(names, floor == RunRules.FloorCount ? place : $"STAGE {place}", 15, MenuUi.Gold);
        MenuUi.AddLabel(names, look.Tag, 14, look.Color);
        MenuUi.AddLabel(names, look.Name, 23);
        if (look.IsDummy)
        {
            MenuUi.AddLabel(rows, "【準備中・ダミー】", 14, MenuUi.Warning);
        }

        MenuUi.AddLabel(rows, look.Description, 15, Parchment);
        rows.AddChild(new HSeparator());
        MenuUi.AddLabel(rows, look.IsDummy ? "仮効果" : "効果", 13, Faded);
        MenuUi.AddParagraph(rows, look.Effect, 16, look.Color.Lightened(0.4f));

        var guide = MenuUi.AddLabel(rows, node.State switch
        {
            RouteNodeState.Selectable => $"クリック / [ {node.Slot + 1} ] キーで決定",
            RouteNodeState.Cleared => "踏破済み",
            RouteNodeState.Skipped => floor > _run.Floor ? "今の道からは進めません" : "選ばなかった道",
            _ => "この先の行き先（まだ選べません）",
        }, 15, node.State == RouteNodeState.Selectable ? MenuUi.Gold : Faded);
        guide.HorizontalAlignment = HorizontalAlignment.Center;
        guide.VerticalAlignment = VerticalAlignment.Bottom;
        guide.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private static void AddLegend(Control parent)
    {
        var panel = new PanelContainer { Name = "Legend" };
        panel.AddThemeStyleboxOverride("panel", CreateBox(10f));
        parent.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 3);
        panel.AddChild(rows);
        MenuUi.AddLabel(rows, "凡例", 15, MenuUi.Gold).HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var kind in LegendKinds)
        {
            var look = NodeLook.Get(kind);
            var row = MenuUi.AddRow(rows, 8);
            row.AddChild(new NodeEmblem { Node = kind, Radius = 13f, CustomMinimumSize = new Vector2(26f, 26f), MouseFilter = Control.MouseFilterEnum.Ignore });
            MenuUi.AddLabel(row, look.ShortName, 14, Parchment).CustomMinimumSize = new Vector2(88f, 0f);
            MenuUi.AddLabel(row, look.Meaning, 13, Faded);
        }
    }
}
