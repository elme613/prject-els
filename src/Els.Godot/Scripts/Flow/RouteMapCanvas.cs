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

/// <summary>1-1 からエリアボスまでの全ステージを、左から右へ進むノードと点線の道で描いた横長の地図。</summary>
internal sealed partial class RouteMapCanvas : Control
{
    private const float NodeRadius = 43f;
    private const float LargeBossRadius = 58f;
    private const float AreaBossRadius = 66f;
    private const float RowGap = 156f;

    /// <summary>道の端と、ノードの縁との隙間。</summary>
    private const float PathMargin = 7f;
    private const int PathSegments = 32;

    private const int ColumnCount = RunRules.FloorCount;
    private const float FirstColumnX = 96f;
    private const float LastColumnMargin = 104f;
    private const float ColumnGap = 152f;

    /// <summary>チャプターの境目に足す余白。</summary>
    private const float ChapterGap = 42f;
    private const float MapHeight = 552f;

    /// <summary>真ん中の行の高さ。上の見出しの分だけ下げてある。</summary>
    private const float MiddleRowY = (MapHeight * 0.5f) + 24f;

    /// <summary>表示範囲の外でも描いておく幅。スクロールした直後に端が欠けないようにする。</summary>
    private const float DrawMargin = 220f;

    private static readonly Color Ground = new("2b2117");
    private static readonly Color Ink = new("c9a876");
    private static readonly Color Bronze = new("a9824c");
    private static readonly Color Trail = new("ffc94d");

    private static readonly Vector2 MapSize = new(GetColumnX(ColumnCount - 1) + LastColumnMargin, MapHeight);

    private static readonly Rect2 CardRect = new(-9f, -13f, 18f, 26f);
    private static readonly StyleBoxFlat CardBack = MenuUi.CreateStyle(new Color("2a1c10"), Bronze, 1, 3);
    private static readonly StyleBoxFlat CardFront = MenuUi.CreateStyle(new Color("46331b"), MenuUi.Gold.Darkened(0.12f), 2, 3);
    private static readonly StyleBoxFlat CardPassed = MenuUi.CreateStyle(new Color("6d4d1c"), Trail, 2, 3);

    private readonly List<RouteMapNode>[] _columns = new List<RouteMapNode>[ColumnCount];
    private readonly Vector2[] _path = new Vector2[PathSegments + 1];
    private uint _seed;
    private int _currentColumn;
    private float _time;

    public RouteMapCanvas()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        CustomMinimumSize = MapSize;
        Size = MapSize;
        for (var i = 0; i < ColumnCount; i++)
        {
            _columns[i] = [];
        }
    }

    /// <summary>選べるノードが押された。引数は行き先の位置。</summary>
    public event Action<int>? NodePressed;

    /// <summary>詳しく見ているノードが変わった。</summary>
    public event Action? HoverChanged;

    /// <summary>マウスが乗っているノード。なければ null。</summary>
    public RouteMapNode? Hovered { get; private set; }

    /// <summary>選べるノードのうち、先頭のもの。</summary>
    public RouteMapNode? FirstSelectable { get; private set; }

    /// <summary>現在地の列のX座標。</summary>
    public float CurrentColumnX => GetColumnX(_currentColumn);

    /// <summary>エリアボスの列のX座標。</summary>
    public float AreaBossX => GetColumnX(ColumnCount - 1);

    /// <summary>ランの今の状態から、地図を作り直す。</summary>
    public void Build(in RunState run)
    {
        MenuUi.Clear(this);
        Hovered = null;
        FirstSelectable = null;
        _time = 0f;
        foreach (var column in _columns)
        {
            column.Clear();
        }

        _seed = run.Seed;
        _currentColumn = run.Floor - 1;
        Span<NodeKind> kinds = stackalloc NodeKind[WorldMapGraph.MaxLanes];
        for (var column = 0; column < ColumnCount; column++)
        {
            var floor = column + 1;
            var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
            var count = WorldMapGraph.GetStageNodes(run.Seed, chapter, stage, isAreaBoss, kinds);
            for (var lane = 0; lane < count; lane++)
            {
                var isCurrent = floor == run.Floor && lane == run.NodeLane;
                var slot = floor == run.Floor + 1 ? FindRouteSlot(run, lane) : -1;
                var state = slot >= 0 ? RouteNodeState.Selectable
                    : floor > run.Floor + 1 ? RouteNodeState.Future
                    : isCurrent || (floor < run.Floor && lane == run.GetVisitedLane(floor)) ? RouteNodeState.Cleared
                    : RouteNodeState.Skipped;

                // デバッグジャンプでは地図と違う種類のノードにいることがあるので、今いる所は実際の種類を出す。
                AddNode(column, lane, count, isCurrent ? run.Node : kinds[lane], state, isCurrent, slot);
            }

            var title = MenuUi.AddLabel(this, isAreaBoss ? "最終決戦" : RunRules.GetFloorLabel(floor), 17, floor == run.Floor + 1 ? MenuUi.Gold : Ink);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Size = new Vector2(120f, 24f);
            title.Position = new Vector2(GetColumnX(column) - 60f, 35f);
        }

        QueueRedraw();
    }

    /// <summary>指定したレーンへ進む行き先の位置。今のノードから枝が伸びていなければ -1。</summary>
    private static int FindRouteSlot(in RunState run, int lane)
    {
        for (var slot = 0; slot < run.RouteCount; slot++)
        {
            if (run.GetRouteLane(slot) == lane)
            {
                return slot;
            }
        }

        return -1;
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
        // 横に長いので、見えている範囲だけを描く。
        var left = -Position.X - DrawMargin;
        var right = -Position.X + (GetParentControl()?.Size.X ?? Size.X) + DrawMargin;
        DrawGround(left, right);

        // 強調する道が手前に来るよう、控えめな道から順に描く。
        for (var pass = 0; pass < 3; pass++)
        {
            for (var column = 0; column < ColumnCount - 1; column++)
            {
                if (GetColumnX(column + 1) < left || GetColumnX(column) > right)
                {
                    continue;
                }

                var (chapter, stage, _) = RunRules.FromFloor(column + 1);
                foreach (var from in _columns[column])
                {
                    var mask = WorldMapGraph.GetOutgoingMask(_seed, chapter, stage, from.Lane);
                    foreach (var to in _columns[column + 1])
                    {
                        if ((mask & (1 << to.Lane)) != 0)
                        {
                            DrawPath(from, to, pass);
                        }
                    }
                }
            }
        }

        for (var chapter = 1; chapter <= RunRules.ChapterCount; chapter++)
        {
            var x = GetChapterEndX(chapter);
            if (x >= left && x <= right)
            {
                DrawCardIcon(new Vector2(x, MiddleRowY), chapter * RunRules.StagesPerChapter <= _currentColumn);
            }
        }
    }

    private void DrawPath(RouteMapNode from, RouteMapNode to, int pass)
    {
        if (from.State == RouteNodeState.Cleared && to.State == RouteNodeState.Cleared)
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

        if (from.IsCurrent && to.State == RouteNodeState.Selectable)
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

        var isLinked = Hovered is not null && (from == Hovered || to == Hovered) && from.State != RouteNodeState.Skipped && to.State == RouteNodeState.Future;
        if (pass != (isLinked ? 2 : 0))
        {
            return;
        }

        TracePath(from, to);
        if (isLinked && from.State == RouteNodeState.Selectable)
        {
            // 選ぼうとしているノードの、さらに次に行ける所。
            DrawPolyline(_path, MenuUi.Gold with { A = 0.2f }, 12f, antialiased: true);
            DrawDashes(MenuUi.Gold.Lightened(0.35f), 4.5f, 10f, 8f, _time * 32f);
            return;
        }

        // 通らなかった道や届かない道は消え入りそうに、これから通れる道は控えめに見せる。
        var isDead = from.State == RouteNodeState.Skipped || to.State != RouteNodeState.Future;
        DrawDashes(Ink with { A = isDead ? 0.16f : isLinked ? 0.9f : 0.4f }, isLinked ? 3.2f : 2.2f, 8f, 9f, 0f);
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

    /// <summary>チャプター突破で強化カードを選ぶことを示す、重なった2枚のカード。</summary>
    private void DrawCardIcon(Vector2 center, bool isPassed)
    {
        var gold = isPassed ? Trail : MenuUi.Gold.Darkened(0.12f);
        DrawCircle(center, 24f, Ground);
        DrawArc(center, 24f, 0f, Mathf.Tau, 48, gold with { A = 0.45f }, 1.5f, antialiased: true);
        DrawSetTransform(center + new Vector2(-4f, 0f), -0.24f);
        DrawStyleBox(CardBack, CardRect);
        DrawSetTransform(center + new Vector2(4f, 0f), 0.12f);
        DrawStyleBox(isPassed ? CardPassed : CardFront, CardRect);
        DrawColoredPolygon([new(0f, -7f), new(4.5f, 0f), new(0f, 7f), new(-4.5f, 0f)], gold);
        DrawSetTransform(Vector2.Zero);
    }

    /// <summary>古い探検地図の地。等高線・チャプターの区切り・方位を薄く描く。</summary>
    private void DrawGround(float left, float right)
    {
        var area = new Rect2(Vector2.Zero, Size);
        DrawRect(area, Ground);

        // 等高線の山を、上・下・中ほどへ不揃いに散らす。
        const float HillGap = 310f;
        for (var i = 0; i * HillGap < Size.X + HillGap; i++)
        {
            var hill = new Vector2((i * HillGap) + 130f + (50f * Mathf.Sin(i * 2.3f)), Size.Y * (i % 3 == 0 ? 0.9f : i % 3 == 1 ? 0.06f : 0.72f));
            if (hill.X < left || hill.X > right)
            {
                continue;
            }

            var radius = 145f + (25f * Mathf.Sin(i * 1.7f));
            for (var ring = 1; ring <= 4; ring++)
            {
                DrawContour(hill, radius * ring / 4f, ring + (i * 1.9f));
            }
        }

        for (var i = 0; i < ColumnCount; i++)
        {
            var x = GetColumnX(i);
            if (x >= left && x <= right)
            {
                DrawDashedLine(new Vector2(x, 64f), new Vector2(x, Size.Y - 18f), Ink with { A = 0.08f }, 1.5f, 5f);
            }
        }

        for (var chapter = 1; chapter <= RunRules.ChapterCount + 1; chapter++)
        {
            DrawChapterHeader(chapter);
        }

        // 左上の方位記号。
        var compass = new Vector2(40f, 92f);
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

    /// <summary>チャプターの始まりの縦線と、上端の帯。最後の次はエリアボス。</summary>
    private void DrawChapterHeader(int chapter)
    {
        var isFinal = chapter > RunRules.ChapterCount;
        var color = isFinal ? MenuUi.Warning : (_currentColumn / RunRules.StagesPerChapter) + 1 == chapter ? MenuUi.Gold : Ink;
        var start = chapter == 1 ? 14f : GetChapterEndX(chapter - 1);
        var end = isFinal ? Size.X - 14f : GetChapterEndX(chapter);
        if (chapter > 1)
        {
            DrawLine(new Vector2(start, 12f), new Vector2(start, Size.Y - 12f), Ink with { A = 0.3f }, 1.5f);
        }

        // 右端を燕尾に切った帯と、チャプターの終わりまで続く細い線。
        DrawLine(new Vector2(start, 23f), new Vector2(end - 8f, 23f), color with { A = 0.3f }, 1.2f);
        DrawColoredPolygon([new(start, 13f), new(start + 92f, 13f), new(start + 84f, 23f), new(start + 92f, 33f), new(start, 33f)], color.Darkened(0.62f));
        DrawRect(new Rect2(start, 13f, 4f, 20f), color);
        var font = GetThemeDefaultFont();
        DrawString(font, new Vector2(start + 6f, 23f + ((font.GetAscent(15) - font.GetDescent(15)) * 0.5f)), isFinal ? "FINAL" : $"CH.{chapter}", HorizontalAlignment.Center, 78f, 15, color.Lightened(0.25f));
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

    private static float GetColumnX(int column) =>
        FirstColumnX + (column * ColumnGap) + (column / RunRules.StagesPerChapter * ChapterGap);

    /// <summary>チャプターの最後の列と次の列の間の、道の真ん中のX座標。</summary>
    private static float GetChapterEndX(int chapter)
    {
        var next = chapter * RunRules.StagesPerChapter;
        var nextRadius = next == ColumnCount - 1 ? AreaBossRadius : NodeRadius;
        return (GetColumnX(next - 1) + LargeBossRadius + GetColumnX(next) - nextRadius) * 0.5f;
    }

    private void AddNode(int column, int row, int rowCount, NodeKind kind, RouteNodeState state, bool isCurrent = false, int slot = -1)
    {
        var radius = kind switch
        {
            NodeKind.LargeBoss => LargeBossRadius,
            NodeKind.AreaBoss => AreaBossRadius,
            _ => NodeRadius,
        };
        var center = new Vector2(GetColumnX(column), MiddleRowY + ((row - ((rowCount - 1) * 0.5f)) * RowGap));
        var node = new RouteMapNode(kind, state, row, slot, column, center, radius, isCurrent, GetAppearDelay(column)) { Name = $"Node{column + 1}_{row + 1}" };
        node.Pressed += () => NodePressed?.Invoke(slot);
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

    /// <summary>現在地から近い列ほど先に現れる。遠い列も待たせすぎないよう頭打ちにする。</summary>
    private float GetAppearDelay(int column) => Mathf.Min(Mathf.Abs(column - _currentColumn) * 0.05f, 0.25f);

    private void SetHovered(RouteMapNode? node)
    {
        Hovered = node;
        HoverChanged?.Invoke();
    }
}

/// <summary>地図の上の1つのノード。円形の紋章に、進み具合を示す輪・印・キー番号を重ねる。</summary>
internal sealed partial class RouteMapNode : Button
{
    /// <summary>現れ終えて、動きのないノードの処理を止めるまでの秒数。</summary>
    private const float SettleSeconds = 1f;

    private readonly float _delay;
    private float _age;

    public RouteMapNode(NodeKind kind, RouteNodeState state, int lane, int slot, int column, Vector2 center, float radius, bool isCurrent, float delay)
    {
        var look = NodeLook.Get(kind);
        (Kind, State, Lane, Slot, Center, Radius, Tint) = (kind, state, lane, slot, center, radius, look.Color);
        (Column, IsCurrent, _delay) = (column, isCurrent, delay);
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

    /// <summary>地図の列（0 が 1-1）。</summary>
    public int Column { get; }

    public bool IsCurrent { get; }

    /// <summary>同じ列の中での位置。</summary>
    public int Lane { get; }

    /// <summary>行き先の位置（0〜2）。選べないノードなら -1。</summary>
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
            if (_age > SettleSeconds && State != RouteNodeState.Selectable && !IsCurrent)
            {
                Scale = Vector2.One;
                SetProcess(false);
            }
        }
    }

    /// <summary>現在地に近い列から順に浮かび上がらせ、選べるノードは脈打たせる。</summary>
    private void Animate(float delta)
    {
        var shown = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((_age - _delay) / 0.2f, 0f, 1f));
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

        if (IsCurrent)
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
