using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ボスの攻撃が届く床を、溜めの間だけ赤く示す警告エリア。溜めが進むほど内側から外へ満ち、満ちきった瞬間に判定が出る。
/// 範囲は <see cref="HitboxDef"/> と踏み込みの距離から求め、カーブしたラインに沿って描く。
/// </summary>
public partial class BossTelegraph3D : MeshInstance3D
{
    private const float HalfDepth = 1.3f;
    private const float LiftY = 0.05f;
    private const float BorderWidth = 0.09f;
    private const float SegmentLength = 0.3f;
    private const float ChevronSpacing = 1.1f;
    private const float ChevronLength = 0.42f;

    /// <summary>判定が終わるか技が中断されてから、消えるまでの秒数。</summary>
    private const float FadeSeconds = 0.12f;

    private static readonly Color Danger = new("ff1608");
    private static readonly Color Edge = new("ff5a3c");

    private readonly ImmediateMesh _mesh = new();
    private Stage3D _stage = null!;
    private int _attackId = -1;
    private float _anchorS;

    /// <summary>ボスが立つ床の高さと、それを測った位置。</summary>
    private float _floorY;
    private float _floorS;
    private byte _depthLane;
    private int _facing = 1;
    private float _alpha;

    /// <summary>1段目の範囲と、続けて奥へ走る2段目の範囲。2段目のない技では null。</summary>
    private Zone _first;
    private Zone? _second;

    public override void _Ready()
    {
        // ボスは突進や跳躍で動くので、親に付いていかせず床に固定する。
        TopLevel = true;
        Mesh = _mesh;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
        };
        CastShadow = ShadowCastingSetting.Off;
        Visible = false;
    }

    public void Clear()
    {
        _attackId = -1;
        _alpha = 0f;
        Visible = false;
    }

    /// <param name="s">補間後のボスの位置。</param>
    /// <param name="moveTime">補間後の技の経過ティック。</param>
    public void Render(Stage3D stage, in FighterState state, FighterSpec spec, float s, float y, float moveTime, float delta)
    {
        _stage = stage;
        _depthLane = state.DepthLane;
        var move = state.ActiveMove == MoveId.None ? null : spec.Moves[state.ActiveMove];
        if (move is not null && state.MoveTick <= (move.SecondHitbox ?? move.Hitbox).EndTick)
        {
            Aim(state, move, s, y, moveTime);
            _alpha = Mathf.Min(moveTime / 4f, 1f);
        }
        else
        {
            _alpha = Mathf.Max(_alpha - (delta / FadeSeconds), 0f);
        }

        Visible = _alpha > 0f;
        if (Visible)
        {
            GlobalTransform = stage.GlobalTransform;
            Draw();
        }
    }

    /// <summary>範囲を決める。踏み込みや跳躍で動き始めたら、その直前の位置に固定する。</summary>
    private void Aim(in FighterState state, MoveDef move, float s, float y, float moveTime)
    {
        var isNew = _attackId != state.AttackInstanceId;
        _attackId = state.AttackInstanceId;
        var moveStart = move.StepStartTick > 0 ? move.StepStartTick : move.Hitbox.StartTick;
        if (isNew || state.MoveTick < moveStart)
        {
            _anchorS = s;
            _facing = state.Facing;
        }

        if (isNew || (state.Grounded && state.MoveTick < move.Hitbox.StartTick))
        {
            _floorS = s;
            _floorY = _stage.Map.GetFloorBelow(s, y + 0.02f, _depthLane);
        }

        var box = move.Hitbox;
        var stepTicks = move.StepSpeed > 0f ? Mathf.Max(Mathf.Min(move.StepEndTick, box.EndTick) - move.StepStartTick + 1, 0) : 0;
        var far = box.OffsetS + (box.Width * 0.5f) + (move.StepSpeed * stepTicks / FighterSim.TicksPerSecond);
        _first = new Zone(box.OffsetS - (box.Width * 0.5f), far, Mathf.Clamp(moveTime / box.StartTick, 0f, 1f), box.OffsetS > 0f, moveTime <= box.EndTick);

        // 2段目は1段目の先から始め、少し遅れて満ちるようにして、順に来ることを示す。
        _second = move.SecondHitbox is not { } next ? null : new Zone(
            Mathf.Max(next.OffsetS - (next.Width * 0.5f), far), next.OffsetS + (next.Width * 0.5f), Mathf.Clamp(moveTime / next.StartTick, 0f, 1f), true, true);
    }

    private void Draw()
    {
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        if (_first.Visible || _second is null)
        {
            DrawZone(_first);
        }

        if (_second is { } second)
        {
            DrawZone(second);
        }

        _mesh.SurfaceEnd();
    }

    private void DrawZone(in Zone zone)
    {
        var (near, far, progress, directional, _) = zone;

        // 判定が近づくほど、速く強く点滅させる。
        var charged = progress >= 1f;
        var blink = charged ? 1f : 0.5f + (0.5f * Mathf.Sin(Mathf.Tau * ((2f * progress) + (5f * progress * progress * progress))));
        var fill = Danger with { A = _alpha * (charged ? 0.62f : 0.3f + (0.22f * blink * progress)) };
        var border = Edge with { A = _alpha * (0.6f + (0.4f * blink)) };

        var origin = Mathf.Clamp(0f, near, far);
        var from = Mathf.Lerp(origin, near, progress);
        var to = Mathf.Lerp(origin, far, progress);

        AddBand(near, far, -HalfDepth, HalfDepth, Danger with { A = _alpha * (0.16f + (0.1f * blink)) });
        AddBand(from, to, -HalfDepth, HalfDepth, fill);
        if (directional)
        {
            for (var d = origin + 0.5f; d + ChevronLength < far; d += ChevronSpacing)
            {
                AddChevron(d, border with { A = border.A * (d <= to ? 0.8f : 0.3f) });
            }
        }

        // 満ちていく先端と、範囲の外枠。
        if (!charged)
        {
            AddBand(to - BorderWidth, to, -HalfDepth, HalfDepth, border);
            if (!directional)
            {
                AddBand(from, from + BorderWidth, -HalfDepth, HalfDepth, border);
            }
        }

        AddBand(near, far, -HalfDepth, -HalfDepth + BorderWidth, border);
        AddBand(near, far, HalfDepth - BorderWidth, HalfDepth, border);
        AddBand(near, near + BorderWidth, -HalfDepth, HalfDepth, border);
        AddBand(far - BorderWidth, far, -HalfDepth, HalfDepth, border);
    }

    /// <summary>前方 <paramref name="from"/>〜<paramref name="to"/>(m) の帯を、ラインの曲がりに沿って分割して敷く。</summary>
    private void AddBand(float from, float to, float back, float front, Color color)
    {
        var count = Mathf.Max(Mathf.CeilToInt((to - from) / SegmentLength), 1);
        var a = Sample(from);
        for (var i = 1; i <= count; i++)
        {
            var b = Sample(Mathf.Lerp(from, to, (float)i / count));
            AddQuad(GetPoint(a, back), GetPoint(a, front), GetPoint(b, front), GetPoint(b, back), color);
            a = b;
        }
    }

    /// <summary>進む向きを示す「＞」形の矢印。</summary>
    private void AddChevron(float distance, Color color)
    {
        const float width = 0.6f;
        const float thickness = 0.2f;
        var tail = Sample(distance);
        var tailInner = Sample(distance + thickness);
        var tip = Sample(distance + ChevronLength - thickness);
        var tipOuter = Sample(distance + ChevronLength);
        for (var side = -1; side <= 1; side += 2)
        {
            AddQuad(GetPoint(tail, side * width), GetPoint(tailInner, side * width), GetPoint(tipOuter, 0f), GetPoint(tip, 0f), color);
        }
    }

    /// <summary>前方 <paramref name="distance"/>(m) の、ボスが立つ床の上の基準座標系。坂では床の傾きに沿う。</summary>
    private LineFrame Sample(float distance)
    {
        var s = _anchorS + (_facing * distance);
        var frame = _stage.SampleFrame(s, _depthLane);
        return frame with { Position = frame.Position + (Vector3.Up * _stage.GetSurfaceY(_floorS, _floorY, s)) };
    }

    private static Vector3 GetPoint(in LineFrame frame, float lateral) => frame.Position + (frame.Lateral * lateral) + (Vector3.Up * LiftY);

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        _mesh.SurfaceSetColor(color);
        _mesh.SurfaceAddVertex(a);
        _mesh.SurfaceAddVertex(b);
        _mesh.SurfaceAddVertex(c);
        _mesh.SurfaceAddVertex(a);
        _mesh.SurfaceAddVertex(c);
        _mesh.SurfaceAddVertex(d);
    }

    /// <summary>警告する範囲1つ。</summary>
    /// <param name="Near">足元から見た手前の端(m)。</param>
    /// <param name="Progress">判定が出るまでの進み具合（0〜1）。</param>
    /// <param name="Directional">前方へ向かう攻撃で、進む向きの矢印を描くか。</param>
    /// <param name="Visible">まだ当たるか。過ぎた範囲は先に消す。</param>
    private readonly record struct Zone(float Near, float Far, float Progress, bool Directional, bool Visible);
}
