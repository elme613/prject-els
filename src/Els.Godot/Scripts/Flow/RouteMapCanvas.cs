using System;
using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>マップのノードの、今の進み具合から見た扱い。</summary>
internal enum RouteNodeState
{
    /// <summary>通り終えた。</summary>
    Cleared,

    /// <summary>次の行き先として選べる。</summary>
    Selectable,

    /// <summary>まだ先にある。</summary>
    Future,

    /// <summary>選ばずに通り過ぎた。</summary>
    Skipped,
}

/// <summary>チャプター1つ分の分岐を、左から右へ進むノードと点線の道で描いた地図。</summary>
internal sealed partial class RouteMapCanvas : Control
{
    private const float NodeRadius = 43f;
    private const float LargeBossRadius = 58f;
    private const float AreaBossRadius = 66f;
    private const float RowGap = 156f;

    /// <summary>道の端と、ノードの縁との隙間。</summary>
    private const float PathMargin = 7f;
    private const int PathSegments = 32;

    private static readonly Color Ground = new("2b2117");
    private static readonly Color Ink = new("c9a876");
    private static readonly Color Trail = new("ffc94d");

    private readonly List<RouteMapNode>[] _columns = [[], [], [], [], []];
    private readonly Vector2[] _path = new Vector2[PathSegments + 1];
    private int _columnCount;

    /// <summary>X-2 のどこを通ったか分からないか。このときは、X-2 の全ノードから次の道を引く。</summary>
    private bool _isOriginUnknown;
    private float _time;

    public RouteMapCanvas()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
    }

    /// <summary>選べるノードが押された。引数は行き先の位置。</summary>
    public event Action<int>? NodePressed;

    /// <summary>詳しく見ているノードが変わった。</summary>
    public event Action? HoverChanged;

    /// <summary>マウスが乗っているノード。なければ null。</summary>
    public RouteMapNode? Hovered { get; private set; }

    /// <summary>選べるノードのうち、先頭のもの。</summary>
    public RouteMapNode? FirstSelectable { get; private set; }

    /// <summary>ランの今の状態から、地図を作り直す。</summary>
    /// <param name="chosenStage2Slot">X-2 で選んだ位置。デバッグジャンプなどで分からなければ null。</param>
    public void Build(in RunState run, int? chosenStage2Slot)
    {
        MenuUi.Clear(this);
        Hovered = null;
        FirstSelectable = null;
        _time = 0f;
        foreach (var column in _columns)
        {
            column.Clear();
        }

        var selectingStage2 = run.Stage == 1;
        _isOriginUnknown = !selectingStage2 && chosenStage2Slot is null;
        _columnCount = run.Chapter >= RunRules.ChapterCount ? 5 : 4;
        AddNode(0, 0, 1, NodeKind.Battle, RouteNodeState.Cleared, isCurrent: selectingStage2);

        Span<NodeKind> routes = stackalloc NodeKind[RunRules.MaxRoutes];
        for (var column = 1; column <= 2; column++)
        {
            var count = RunSim.PreviewRoutes(run.Seed, run.Chapter, column, routes);
            for (var slot = 0; slot < count; slot++)
            {
                var isChosen = column == 1 && slot == chosenStage2Slot;
                var state = column == run.Stage ? RouteNodeState.Selectable
                    : column > run.Stage ? RouteNodeState.Future
                    : isChosen ? RouteNodeState.Cleared
                    : RouteNodeState.Skipped;
                AddNode(column, slot, count, routes[slot], state, isCurrent: !selectingStage2 && isChosen);
            }
        }

        AddNode(3, 0, 1, NodeKind.LargeBoss, RouteNodeState.Future);
        if (_columnCount > 4)
        {
            AddNode(4, 0, 1, NodeKind.AreaBoss, RouteNodeState.Future);
        }

        for (var i = 0; i < _columnCount; i++)
        {
            var title = MenuUi.AddLabel(this, i == 4 ? "最終決戦" : $"{run.Chapter}-{i + 1}", 18, i == run.Stage ? MenuUi.Gold : Ink);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Size = new Vector2(120f, 26f);
            title.Position = new Vector2(GetColumnX(i) - 60f, 12f);
        }

        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (IsVisibleInTree())
        {
            _time += (float)delta;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        DrawGround();

        // 強調する道が手前に来るよう、控えめな道から順に描く。
        for (var pass = 0; pass < 3; pass++)
        {
            for (var column = 0; column < _columnCount - 1; column++)
            {
                foreach (var from in _columns[column])
                {
                    foreach (var to in _columns[column + 1])
                    {
                        DrawPath(from, to, pass);
                    }
                }
            }
        }
    }

    private void DrawPath(RouteMapNode from, RouteMapNode to, int pass)
    {
        if (to.State == RouteNodeState.Cleared)
        {
            if (pass == 1)
            {
                TracePath(from, to);
                DrawPolyline(_path, Trail with { A = 0.13f + (0.05f * Mathf.Sin(_time * 2.4f)) }, 18f, antialiased: true);
                DrawPolyline(_path, Trail with { A = 0.3f }, 10f, antialiased: true);
                DrawPolyline(_path, Trail, 5f, antialiased: true);
                DrawPolyline(_path, new Color("fff3c8"), 1.6f, antialiased: true);
            }

            return;
        }

        if (to.State == RouteNodeState.Selectable && (from.State == RouteNodeState.Cleared || _isOriginUnknown))
        {
            var isHovered = to == Hovered;
            if (pass == (isHovered ? 2 : 1))
            {
                TracePath(from, to);
                var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 4.2f));
                if (isHovered)
                {
                    DrawPolyline(_path, to.Tint with { A = 0.3f }, 15f, antialiased: true);
                }

                var color = isHovered ? to.Tint.Lightened(0.55f) : MenuUi.Gold with { A = 0.62f + (0.33f * pulse) };
                DrawDashes(color, isHovered ? 6f : 4f, 13f, 9f, _time * (isHovered ? 46f : 24f));
            }

            return;
        }

        if (pass != 0 || from.State == RouteNodeState.Skipped)
        {
            return;
        }

        // 通らなかった道は消え入りそうに、これから通れる道は控えめに見せる。
        TracePath(from, to);
        var follows = Hovered is not null && (from == Hovered || to == Hovered) && to.State == RouteNodeState.Future;
        var alpha = to.State == RouteNodeState.Skipped ? 0.16f : follows ? 0.85f : 0.4f;
        DrawDashes(Ink with { A = alpha }, follows ? 3f : 2.2f, 8f, 9f, 0f);
    }

    /// <summary>2つのノードの縁から縁までを結ぶ、なだらかな曲線を <see cref="_path"/> に書き込む。</summary>
    private void TracePath(RouteMapNode from, RouteMapNode to)
    {
        var bend = new Vector2((to.Center.X - from.Center.X) * 0.42f, 0f);
        var direction = (to.Center + ((from.Center - to.Center) * 0.3f) - from.Center).Normalized();
        var start = from.Center + (new Vector2(direction.X, direction.Y * 0.6f).Normalized() * (from.Radius + PathMargin));
        var end = to.Center - (new Vector2(direction.X, direction.Y * 0.6f).Normalized() * (to.Radius + PathMargin));
        for (var i = 0; i <= PathSegments; i++)
        {
            _path[i] = start.BezierInterpolate(start + (bend * 0.7f), end - (bend * 0.7f), end, i / (float)PathSegments);
        }
    }

    /// <summary><see cref="_path"/> に沿って破線を引く。</summary>
    /// <param name="flow">破線を進行方向へずらす長さ。</param>
    private void DrawDashes(Color color, float width, float dash, float gap, float flow)
    {
        var period = dash + gap;
        var position = Mathf.PosMod(-flow, period);
        for (var i = 0; i < PathSegments; i++)
        {
            var (a, b) = (_path[i], _path[i + 1]);
            var length = a.DistanceTo(b);
            var at = 0f;
            while (at < length)
            {
                var isDash = position < dash;
                var step = Mathf.Min((isDash ? dash : period) - position, length - at);
                if (isDash)
                {
                    DrawLine(a.Lerp(b, at / length), a.Lerp(b, (at + step) / length), color, width, antialiased: true);
                }

                // 端数で止まらないよう、わずかに進める。
                at += Mathf.Max(step, 0.01f);
                position = Mathf.PosMod(position + Mathf.Max(step, 0.01f), period);
            }
        }
    }

    /// <summary>古い探検地図の地。等高線・方位・遺跡の印を薄く描く。</summary>
    private void DrawGround()
    {
        var area = new Rect2(Vector2.Zero, Size);
        DrawRect(area, Ground);
        foreach (var (x, y, radius) in (ReadOnlySpan<(float, float, float)>)[(0.16f, 0.9f, 150f), (0.55f, 0.04f, 130f), (0.93f, 0.82f, 170f)])
        {
            for (var ring = 1; ring <= 4; ring++)
            {
                DrawContour(new Vector2(Size.X * x, Size.Y * y), radius * ring / 4f, ring + (x * 9f));
            }
        }

        for (var i = 0; i < _columnCount; i++)
        {
            var x = GetColumnX(i);
            DrawDashedLine(new Vector2(x, 44f), new Vector2(x, Size.Y - 18f), Ink with { A = 0.08f }, 1.5f, 5f);
        }

        // 左上の方位記号。
        var compass = new Vector2(38f, 84f);
        var faint = Ink with { A = 0.38f };
        DrawArc(compass, 17f, 0f, Mathf.Tau, 32, faint, 1.2f, antialiased: true);
        for (var i = 0; i < 4; i++)
        {
            var tip = Vector2.Up.Rotated(i * Mathf.Pi * 0.5f);
            var side = tip.Orthogonal() * 4f;
            DrawColoredPolygon([compass + (tip * 24f), compass + side, compass - side], i == 0 ? Ink with { A = 0.7f } : faint);
        }

        // 地図の縁の二重線。
        DrawRect(area.Grow(-5f), Ink with { A = 0.45f }, filled: false, width: 1.5f);
        DrawRect(area.Grow(-10f), Ink with { A = 0.18f }, filled: false, width: 1f);
    }

    private void DrawContour(Vector2 center, float radius, float seed)
    {
        Span<Vector2> points = stackalloc Vector2[49];
        for (var i = 0; i < points.Length; i++)
        {
            var angle = Mathf.Tau * i / (points.Length - 1);
            var wobble = 1f + (0.07f * Mathf.Sin((angle * 3f) + seed)) + (0.04f * Mathf.Sin((angle * 5f) - seed));
            points[i] = center + (Vector2.FromAngle(angle) * radius * wobble * new Vector2(1.35f, 0.8f));
        }

        DrawPolyline(points, Ink with { A = 0.1f }, 1.4f, antialiased: true);
    }

    private float GetColumnX(int column)
    {
        var (first, last) = _columnCount > 4 ? (72f, 96f) : (92f, 104f);
        return Mathf.Lerp(first, Size.X - last, column / (float)(_columnCount - 1));
    }

    private void AddNode(int column, int row, int rowCount, NodeKind kind, RouteNodeState state, bool isCurrent = false)
    {
        var radius = kind switch
        {
            NodeKind.LargeBoss => LargeBossRadius,
            NodeKind.AreaBoss => AreaBossRadius,
            _ => NodeRadius,
        };
        var center = new Vector2(GetColumnX(column), (Size.Y * 0.5f) + 8f + ((row - ((rowCount - 1) * 0.5f)) * RowGap));
        var node = new RouteMapNode(kind, state, row, column, center, radius, isCurrent) { Name = $"Node{column + 1}_{row + 1}" };
        node.Pressed += () => NodePressed?.Invoke(row);
        node.MouseEntered += () => SetHovered(node);
        node.MouseExited += () =>
        {
            if (Hovered == node)
            {
                SetHovered(null);
            }
        };
        if (state == RouteNodeState.Selectable)
        {
            FirstSelectable ??= node;
        }

        _columns[column].Add(node);
        AddChild(node);
    }

    private void SetHovered(RouteMapNode? node)
    {
        Hovered = node;
        HoverChanged?.Invoke();
    }
}

/// <summary>地図の上の1つのノード。円形の紋章に、進み具合を示す輪・印・キー番号を重ねる。</summary>
internal sealed partial class RouteMapNode : Button
{
    private readonly bool _isCurrent;
    private readonly int _column;
    private float _age;

    public RouteMapNode(NodeKind kind, RouteNodeState state, int slot, int column, Vector2 center, float radius, bool isCurrent)
    {
        var look = NodeLook.Get(kind);
        (Kind, State, Slot, Center, Radius, Tint) = (kind, state, slot, center, radius, look.Color);
        (_isCurrent, _column) = (isCurrent, column);
        Flat = true;
        FocusMode = FocusModeEnum.None;
        Size = Vector2.One * radius * 2f;
        Position = center - (Size * 0.5f);
        PivotOffset = Size * 0.5f;
        MouseDefaultCursorShape = state == RouteNodeState.Selectable ? CursorShape.PointingHand : CursorShape.Arrow;
        foreach (var style in (ReadOnlySpan<string>)["normal", "hover", "pressed", "focus", "disabled"])
        {
            AddThemeStyleboxOverride(style, new StyleBoxEmpty());
        }

        // 輪と印を紋章の手前に描けるよう、紋章は自分の奥に置く。
        var emblem = new NodeEmblem { Node = kind, Radius = radius, ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore, Size = Size };
        emblem.SelfModulate = state switch
        {
            RouteNodeState.Future => new Color(0.72f, 0.7f, 0.68f),
            RouteNodeState.Cleared => new Color(0.8f, 0.78f, 0.72f),
            _ => Colors.White,
        };
        AddChild(emblem);
        var isSelectable = state == RouteNodeState.Selectable;
        var label = MenuUi.AddLabel(this, look.ShortName, isSelectable || kind.IsBoss() ? 17 : 15, isSelectable ? Colors.White : new Color("e0cfae"), 6);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Size = new Vector2(140f, 24f);
        label.Position = new Vector2(radius - 70f, (radius * 2f) + 5f);
    }

    public NodeKind Kind { get; }

    public RouteNodeState State { get; }

    /// <summary>同じ列の中での位置。選べるノードなら、行き先の位置と同じ。</summary>
    public int Slot { get; }

    /// <summary>地図の上での中心。</summary>
    public Vector2 Center { get; }

    public float Radius { get; }

    public Color Tint { get; }

    /// <summary>四角い枠の隅では反応しないよう、円の中だけを当たりにする。</summary>
    public override bool _HasPoint(Vector2 point) => point.DistanceTo(Size * 0.5f) <= Radius;

    public override void _Ready() => Animate(0f);

    public override void _Process(double delta)
    {
        if (IsVisibleInTree())
        {
            _age += (float)delta;
            Animate((float)delta);
        }
    }

    /// <summary>左の列から順に浮かび上がらせ、選べるノードは脈打たせる。</summary>
    private void Animate(float delta)
    {
        var shown = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((_age - (_column * 0.05f)) / 0.2f, 0f, 1f));
        var target = State != RouteNodeState.Selectable ? 1f : IsHovered() ? 1.17f : 1f + (0.025f * Mathf.Sin(_age * 4.2f));
        Scale = Vector2.One * (delta <= 0f ? 0.85f : Mathf.Lerp(Scale.X, target, 1f - Mathf.Exp(-16f * delta)));
        Modulate = State == RouteNodeState.Skipped ? new Color(0.55f, 0.55f, 0.6f, 0.38f * shown) : Colors.White with { A = shown };
        QueueRedraw();
    }

    public override void _Draw()
    {
        var center = Size * 0.5f;
        if (State == RouteNodeState.Selectable)
        {
            var pulse = 0.5f + (0.5f * Mathf.Sin(_age * 4.2f));
            var glow = IsHovered() ? 1f : 0.45f + (0.4f * pulse);
            DrawArc(center, Radius + 9f, 0f, Mathf.Tau, 64, Tint with { A = 0.2f * glow }, 13f, antialiased: true);
            DrawArc(center, Radius + 3f, 0f, Mathf.Tau, 64, Tint.Lightened(0.45f) with { A = glow }, 3.5f, antialiased: true);

            // 外へ広がって消える輪。
            var wave = Mathf.PosMod(_age * 0.7f, 1f);
            DrawArc(center, Radius + 4f + (wave * 16f), 0f, Mathf.Tau, 64, Tint.Lightened(0.3f) with { A = 0.5f * (1f - wave) }, 2f, antialiased: true);
            DrawKeyBadge(center + new Vector2(-Radius * 0.76f, -Radius * 0.76f));
        }
        else if (State == RouteNodeState.Cleared)
        {
            DrawArc(center, Radius + 1f, 0f, Mathf.Tau, 64, MenuUi.Gold, 3.5f, antialiased: true);
            DrawCheck(center + new Vector2(Radius * 0.72f, Radius * 0.72f));
        }

        if (_isCurrent)
        {
            DrawCurrentMarker(new Vector2(center.X, center.Y - Radius - 8f + (2.5f * Mathf.Sin(_age * 3f))));
        }
    }

    private void DrawKeyBadge(Vector2 at)
    {
        var box = new Rect2(at - new Vector2(13f, 13f), new Vector2(26f, 26f));
        DrawStyleBox(MenuUi.CreateStyle(new Color("1b150e"), MenuUi.Gold, 2, 6), box);
        DrawCenteredText($"{Slot + 1}", at, 17, MenuUi.Gold);
    }

    private void DrawCheck(Vector2 at)
    {
        DrawCircle(at, 13f, new Color("1b150e"));
        DrawCircle(at, 11f, new Color("4fa35a"));
        DrawPolyline([at + new Vector2(-5.5f, 0f), at + new Vector2(-1.5f, 4.5f), at + new Vector2(6f, -4.5f)], Colors.White, 3f, antialiased: true);
    }

    /// <summary>ノードの真上を指す、「現在地」の札。</summary>
    private void DrawCurrentMarker(Vector2 tip)
    {
        var box = new Rect2(tip + new Vector2(-32f, -31f), new Vector2(64f, 23f));
        DrawStyleBox(MenuUi.CreateStyle(MenuUi.Sky, Colors.White, 1, 6), box);
        DrawColoredPolygon([tip, tip + new Vector2(-7f, -9f), tip + new Vector2(7f, -9f)], MenuUi.Sky);
        DrawCenteredText("現在地", box.GetCenter(), 14, new Color("10233a"));
    }

    private void DrawCenteredText(string text, Vector2 center, int size, Color color)
    {
        var font = GetThemeDefaultFont();
        var baseline = center.Y + ((font.GetAscent(size) - font.GetDescent(size)) * 0.5f);
        DrawString(font, new Vector2(center.X - 40f, baseline), text, HorizontalAlignment.Center, 80f, size, color);
    }
}
