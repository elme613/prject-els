using System;
using System.Collections.Generic;
using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>ライン上の1点における3Dの基準座標系。</summary>
/// <param name="Position">y=0 のときの3D位置。</param>
/// <param name="Tangent">s が増える向き（画面右）。</param>
/// <param name="Lateral">ラインに垂直で水平な、カメラ側の向き（画面手前）。</param>
public readonly record struct LineFrame(Vector3 Position, Vector3 Tangent, Vector3 Lateral);

/// <summary>
/// 論理ライン(s, y)と3D空間の対応付け。<see cref="Path3D"/> の弧長をそのまま s として使い、
/// 同じ足場定義から <see cref="LineMap"/> と見た目のメッシュの両方を作る。
/// 戦闘ステージ道中で足場ルートと地上ルートが別々の <see cref="Path3D"/> に分岐して
/// 最後に合流する区間（<see cref="MidSplitDef"/>）も扱う。
/// </summary>
[Tool]
[GlobalClass]
public partial class Stage3D : Node3D
{
    private const float TangentSampleDistance = 0.05f;
    private const float SlopeSampleDistance = 0.2f;

    /// <summary>プロシージャル生成カーブの目標全長(m)。既定S字と同等に揃え、全レイアウト範囲(1〜59m)を確実に収める。</summary>
    private const float TargetCurveLength = 60.2f;

    private const int CurveShapeCount = (int)CurveShape.CenterBend + 1;
    private const int ArchetypeCount = (int)SceneryArchetype.OpenRidge + 1;

    /// <summary>プロシージャルステージの、ラインの曲がり方。</summary>
    private enum CurveShape
    {
        /// <summary>一直線の神殿回廊。</summary>
        Straight,

        /// <summary>大きく回り込むワイドカーブ。</summary>
        WideArc,

        /// <summary>強めのS字。</summary>
        StrongS,

        /// <summary>後半・前半だけの急カーブ。</summary>
        LateBend,
        EarlyBend,
        GentleS,
        GentleArc,
        Wave,

        /// <summary>中央で大きく折れる曲がり角。</summary>
        CenterBend,
    }

    private Path3D? _path;
    private Vector3[] _oneWayPlatforms =
    [
        // 左: 2段の階段
        new(8f, 14f, 2.3f),
        new(12f, 18f, 4.6f),
        // 中央: 飛び石
        new(24f, 27f, 2.3f),
        new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f),
        // 右: 重なった2段
        new(44f, 54f, 2.3f),
        new(46f, 52f, 4.6f),
    ];

    private Node3D? _generated;
    private Node3D? _platformsRoot;

    // 道中分岐＆合流用の上ルート Path3D
    private Path3D? _midSplitUpperPath;
    private MidSplitDef? _midSplit;
    private float _midSplitCameraWeight;

    private LineMap _baseMap = new(0f, 1f, 0f);
    private int _scenerySeed = StageScenery.DefaultSeed;
    private SceneryArchetype? _archetype;
    private bool _isProceduralStage;
    private bool _rebuildQueued;

    /// <summary>ラインの形。Curve が空なら既定のS字カーブを自動生成する。</summary>
    [Export]
    public Path3D? Path
    {
        get => _path;
        set
        {
            _path = value;
            QueueRebuild();
        }
    }

    /// <summary>すり抜け足場。1要素 = (開始s, 終了s, 高さy)。</summary>
    [Export]
    public Vector3[] OneWayPlatforms
    {
        get => _oneWayPlatforms;
        set
        {
            _oneWayPlatforms = value;
            QueueRebuild();
        }
    }

    /// <summary>移動できる範囲を、地面の両端からどれだけ内側にするか。</summary>
    [Export] public float EdgeMargin { get; set; } = 1f;

    [Export] public float LaneHalfWidth { get; set; } = 1.6f;

    public LineMap Map { get; private set; } = new(0f, 1f, 0f);

    public float Length { get; private set; }

    public MidSplitDef? ActiveMidSplit => _midSplit;

    /// <summary>今のステージの色と光。太陽・空・霧は、ステージを替えた側がこれに合わせる。</summary>
    internal StageTheme Theme { get; private set; } = StageTheme.Morning;

    /// <summary>今のステージが、休憩マップかショップの、道の続かない平らな広場か。</summary>
    internal bool IsRestCamp { get; private set; }

    public override void _Ready()
    {
        Rebuild();
        if (Engine.IsEditorHint() && _path is not null)
        {
            _path.CurveChanged += QueueRebuild;
        }
    }

    /// <summary>メインの <see cref="Path3D"/> 上の基準座標系を返す（分岐の影響を受けない）。</summary>
    public LineFrame SampleMainFrame(float s)
    {
        var curve = _path!.Curve;
        s = Mathf.Clamp(s, 0f, Length);
        var from = curve.SampleBaked(Mathf.Max(s - TangentSampleDistance, 0f), cubic: true);
        var to = curve.SampleBaked(Mathf.Min(s + TangentSampleDistance, Length), cubic: true);

        var toStage = _path.Transform;
        var tangent = (toStage.Basis * (to - from)).Slide(Vector3.Up).Normalized();
        return new LineFrame(toStage * curve.SampleBaked(s, cubic: true), tangent, tangent.Cross(Vector3.Up));
    }

    /// <summary>メインラインの両端より外側も、端の向きのまままっすぐ延ばして求める。背景の配置に使う。</summary>
    public LineFrame SampleMainExtendedFrame(float s)
    {
        var frame = SampleMainFrame(s);
        return frame with { Position = frame.Position + (frame.Tangent * (s - Mathf.Clamp(s, 0f, Length))) };
    }

    /// <summary>道中分岐の上ルート <see cref="Path3D"/> 上の基準座標系を返す。</summary>
    public LineFrame SampleMidSplitUpperFrame(float s)
    {
        if (_midSplit is not { } split || _midSplitUpperPath?.Curve is not { } curve || !split.ContainsS(s))
        {
            return SampleMainExtendedFrame(s);
        }

        var span = split.SplitEndS - split.SplitStartS;
        if (span <= 0.001f)
        {
            return SampleMainExtendedFrame(s);
        }

        var bakedLen = curve.GetBakedLength();
        var t = Mathf.Clamp((s - split.SplitStartS) / span, 0f, 1f);
        var localS = t * bakedLen;
        var from = curve.SampleBaked(Mathf.Max(localS - TangentSampleDistance, 0f), cubic: true);
        var to = curve.SampleBaked(Mathf.Min(localS + TangentSampleDistance, bakedLen), cubic: true);

        var toStage = _midSplitUpperPath.Transform;
        var tangent = (toStage.Basis * (to - from)).Slide(Vector3.Up).Normalized();
        if (tangent.LengthSquared() < 0.0001f)
        {
            return SampleMainExtendedFrame(s);
        }

        return new LineFrame(toStage * curve.SampleBaked(localS, cubic: true), tangent, tangent.Cross(Vector3.Up));
    }

    /// <summary>
    /// 現在の基準座標系を返す（カメラ追従用）。
    /// 道中分岐区間では、プレイヤーのいるルートに合わせて滑らかに追従する。
    /// </summary>
    public LineFrame SampleFrame(float s)
    {
        var baseFrame = SampleMainExtendedFrame(s);
        if (_midSplit is { } split && _midSplitUpperPath is not null && _midSplitCameraWeight > 0.0005f && split.ContainsS(s))
        {
            var upper = SampleMidSplitUpperFrame(s);
            return BlendFrame(baseFrame, upper, _midSplitCameraWeight);
        }

        return baseFrame;
    }

    /// <summary>
    /// 奥行きレーン（<see cref="FighterState.DepthLane"/>）に対する基準座標系を返す。
    /// 0 なら高さによらず常に手前のメインライン、それ以外は道中分岐区間で奥へカーブする上ルート <see cref="Path3D"/> に沿う。
    /// </summary>
    public LineFrame SampleFrame(float s, byte depthLane) =>
        depthLane == 0 ? SampleMainExtendedFrame(s) : SampleMidSplitUpperFrame(s);

    /// <summary>足場・坂道メッシュ配置用の基準座標系。道中分岐区間の足場・坂道はすべて上ルートのものなので、その上を歩くキャラと同じカーブへ沿わせる。</summary>
    public LineFrame SamplePlatformFrame(float s) => SampleMidSplitUpperFrame(s);

    /// <summary>道中分岐（上ルート）で、奥へ離れたルートの分だけ飾りを横へずらす量(m)。</summary>
    public float ScenerySplitOffset(float s) =>
        _midSplit is { } split && split.ContainsS(s) ? split.UpperLateralOffset * split.GetCurveWeight(s) : 0f;

    /// <summary>
    /// 論理座標をこのノード基準の3D姿勢に変換する。Godotの慣例どおり -Z が前（facingの向き）、+Y が上。
    /// facing=+1 のとき +X がカメラ側になる。
    /// </summary>
    /// <param name="depthLane">奥行きレーン（<see cref="FighterState.DepthLane"/>）。</param>
    public Transform3D SampleTransform(float s, float y, int facing, byte depthLane = 0)
    {
        var frame = SampleFrame(s, depthLane);
        var forward = facing < 0 ? -frame.Tangent : frame.Tangent;
        var basis = new Basis(forward.Cross(Vector3.Up), Vector3.Up, -forward);
        return new Transform3D(basis, frame.Position + (Vector3.Up * y));
    }

    /// <summary>位置 <paramref name="s"/> の前後 <paramref name="reach"/>(m) でならした、地面の勾配（高さ / 距離）。</summary>
    public float GetGroundSlope(float s, float reach = SlopeSampleDistance) => (Map.GetGroundY(s + reach) - Map.GetGroundY(s - reach)) / (2f * reach);

    /// <summary>
    /// (<paramref name="floorS"/>, <paramref name="floorY"/>) にある床（地面・足場・坂道）を、そのまま <paramref name="s"/> までたどった高さ。
    /// 床の上でなければ <paramref name="floorY"/> のまま。
    /// </summary>
    public float GetSurfaceY(float floorS, float floorY, float s)
    {
        const float tolerance = 0.05f;
        if (Mathf.Abs(Map.GetGroundY(floorS) - floorY) <= tolerance)
        {
            return Map.GetGroundY(s);
        }

        foreach (var platform in Map.Platforms)
        {
            if (platform.ContainsS(floorS) && Mathf.Abs(platform.GetYAt(floorS) - floorY) <= tolerance)
            {
                return platform.GetYAt(s);
            }
        }

        return floorY;
    }

    /// <summary>(<paramref name="s"/>, <paramref name="floorY"/>) にある床の勾配（高さ / 距離）。床の上でなければ 0。</summary>
    public float GetSurfaceSlope(float s, float floorY) =>
        (GetSurfaceY(s, floorY, s + SlopeSampleDistance) - GetSurfaceY(s, floorY, s - SlopeSampleDistance)) / (2f * SlopeSampleDistance);

    /// <summary>現在のステージの道中分岐区間に対して、奥へカーブして最後に合流する独立した上ルート <see cref="Path3D"/> を生成する。</summary>
    public void SetMidSplit(MidSplitDef? midSplit)
    {
        ClearMidSplit();
        if (midSplit is not { } split || split.SplitEndS - split.SplitStartS < 2f)
        {
            return;
        }

        _midSplit = split;
        const int sampleCount = 15;
        var pts = new Vector3[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var t = (float)i / (sampleCount - 1);
            var s = Mathf.Lerp(split.SplitStartS, split.SplitEndS, t);
            var baseFrame = SampleMainExtendedFrame(s);
            var offset = split.UpperLateralOffset * split.GetCurveWeight(s);
            pts[i] = baseFrame.Position + (baseFrame.Lateral * offset);
        }

        var startTangent = SampleMainExtendedFrame(split.SplitStartS).Tangent;
        var endTangent = SampleMainExtendedFrame(split.SplitEndS).Tangent;
        var curve = BuildSplitCurve(pts, startTangent, endTangent);
        _midSplitUpperPath = new Path3D
        {
            Name = "MidSplitUpperPath",
            Curve = curve,
        };
        AddChild(_midSplitUpperPath);
    }

    /// <summary>プレイヤーの現在位置と奥行きレーンに応じて、カメラの道中分岐（地上／上ルート）追従重みを滑らかに更新する。</summary>
    public void UpdateMidSplitFocus(float playerS, byte playerDepthLane, float delta, bool instant = false)
    {
        if (_midSplit is not { } split || _midSplitUpperPath is null)
        {
            _midSplitCameraWeight = 0f;
            return;
        }

        var target = playerDepthLane != 0 && split.ContainsS(playerS) ? 1f : 0f;
        _midSplitCameraWeight = instant
            ? target
            : Mathf.Lerp(_midSplitCameraWeight, target, ViewParts.Damp(7f, delta));
    }

    /// <summary>道中分岐用の上ルート <see cref="Path3D"/> を破棄する。</summary>
    public void ClearMidSplit()
    {
        _midSplit = null;
        _midSplitCameraWeight = 0f;
        if (_midSplitUpperPath is not null)
        {
            RemoveChild(_midSplitUpperPath);
            _midSplitUpperPath.QueueFree();
            _midSplitUpperPath = null;
        }
    }

    /// <summary>
    /// シードとフロア番号から Path3D カーブ・背景・地面の起伏・道中分岐・すり抜け足場を一括でプロシージャル再構築する。
    /// </summary>
    /// <param name="groundProfile">地面の起伏。省略すると平地。</param>
    /// <param name="activeRange">戦闘で移動できる範囲(s)。カーブの見せ場をここへ合わせる。省略するとライン全体。</param>
    public void ApplyProceduralStage(
        uint runSeed, int floor, IReadOnlyList<PlatformDef> platforms, MidSplitDef? midSplit = null,
        IReadOnlyList<GroundPoint>? groundProfile = null, int chapter = 1, NodeKind node = NodeKind.Battle, (float Min, float Max)? activeRange = null)
    {
        EnsurePath();
        var stageSeed = Mix(runSeed ^ Mix(0x53544147u + ((uint)floor * 0x9E3779B9u)));
        var scenerySeed = (int)(stageSeed & 0x7FFFFFFFu);
        if (scenerySeed == StageScenery.DefaultSeed)
        {
            scenerySeed++;
        }

        // ボスの広場は、予告の範囲と祭壇を見渡せるよう曲がりを抑える。
        IsRestCamp = node is NodeKind.Rest or NodeKind.Shop;
        var shape = IsRestCamp ? CurveShape.GentleArc : (CurveShape)PickVaried(runSeed, 0x43555256u, floor, CurveShapeCount);
        var bend = node is NodeKind.LargeBoss or NodeKind.AreaBoss ? 0.6f : 1f;
        _path!.Curve = CreateProceduralCurve(stageSeed, shape, bend, activeRange ?? (0f, TargetCurveLength));
        _archetype = (SceneryArchetype)PickVaried(runSeed, 0x5343454Eu, floor, ArchetypeCount);
        Theme = StageTheme.Get(chapter, node);
        _scenerySeed = scenerySeed;
        _isProceduralStage = true;

        Length = _path.Curve.GetBakedLength();
        _baseMap = new LineMap(
            EdgeMargin,
            Length - EdgeMargin,
            0f,
            _oneWayPlatforms.Select(p => new PlatformDef(p.X, p.Y, p.Z)));
        Map = _baseMap.WithPlatforms(platforms, midSplit, groundProfile);
        SetMidSplit(midSplit);

        RebuildScenery();
        RebuildPlatforms(platforms);
    }

    /// <summary>カーブ・背景・色・起伏・足場をすべて既定のステージ（練習場・対戦用）へ戻す。</summary>
    public void ResetToDefaultStage()
    {
        ClearMidSplit();
        if (!_isProceduralStage)
        {
            ResetPlatforms();
            return;
        }

        EnsurePath();
        _path!.Curve = CreateDefaultCurve();
        _scenerySeed = StageScenery.DefaultSeed;
        _archetype = null;
        Theme = StageTheme.Morning;
        IsRestCamp = false;
        _isProceduralStage = false;
        Rebuild();
    }

    /// <summary>すり抜け足場の当たり判定と3Dメッシュを差し替える。地面の起伏はそのまま残す。</summary>
    public void SetPlatforms(
        IReadOnlyList<PlatformDef> collisionPlatforms,
        IReadOnlyList<PlatformDef>? visualPlatforms = null,
        MidSplitDef? midSplit = null)
    {
        Map = _baseMap.WithPlatforms(collisionPlatforms, midSplit, Map.GroundProfile);
        SetMidSplit(midSplit);
        RebuildPlatforms(visualPlatforms ?? collisionPlatforms);
    }

    /// <summary>すり抜け足場を初期定義（<see cref="OneWayPlatforms"/>）へ戻す。</summary>
    public void ResetPlatforms()
    {
        ClearMidSplit();
        if (ReferenceEquals(Map, _baseMap))
        {
            return;
        }

        Map = _baseMap;
        RebuildPlatforms(_baseMap.Platforms);
    }

    private static LineFrame BlendFrame(in LineFrame a, in LineFrame b, float weight)
    {
        var pos = a.Position.Lerp(b.Position, weight);
        var tan = a.Tangent.Lerp(b.Tangent, weight).Slide(Vector3.Up).Normalized();
        if (tan.LengthSquared() < 0.0001f)
        {
            tan = a.Tangent;
        }

        return new LineFrame(pos, tan, tan.Cross(Vector3.Up));
    }

    private static Curve3D BuildSplitCurve(ReadOnlySpan<Vector3> points, Vector3 startTangent, Vector3 endTangent)
    {
        var curve = new Curve3D { BakeInterval = 0.1f };
        var count = points.Length;
        for (var i = 0; i < count; i++)
        {
            Vector3 tangent;
            if (i == 0)
            {
                tangent = startTangent * (points[1].DistanceTo(points[0]) * 0.33f);
            }
            else if (i == count - 1)
            {
                tangent = endTangent * (points[count - 1].DistanceTo(points[count - 2]) * 0.33f);
            }
            else
            {
                tangent = (points[i + 1] - points[i - 1]) * (1f / 6f);
            }

            curve.AddPoint(points[i], i == 0 ? Vector3.Zero : -tangent, i == count - 1 ? Vector3.Zero : tangent);
        }

        return curve;
    }

    private static Curve3D CreateDefaultCurve()
    {
        // 全長約60m・振幅4mのS字。最小曲率半径は約20mで、カメラ距離(約12m)より十分大きい。
        const float quarter = 14.25f;
        const float amplitude = 4f;
        const float handle = quarter / 3f;
        var slope = new Vector3(handle, 0f, amplitude * Mathf.Pi / (2f * quarter) * handle);
        var descend = slope with { Z = -slope.Z };
        var flat = new Vector3(handle, 0f, 0f);

        var curve = new Curve3D { BakeInterval = 0.1f };
        curve.AddPoint(new Vector3(-2f * quarter, 0f, 0f), -descend, descend);
        curve.AddPoint(new Vector3(-quarter, 0f, -amplitude), -flat, flat);
        curve.AddPoint(Vector3.Zero, -slope, slope);
        curve.AddPoint(new Vector3(quarter, 0f, amplitude), -flat, flat);
        curve.AddPoint(new Vector3(2f * quarter, 0f, 0f), -descend, descend);
        return curve;
    }

    /// <summary>
    /// カメラ距離(12m)より十分大きい半径(18m以上)で曲がる、全長 <see cref="TargetCurveLength"/> のカーブを作る。
    /// 曲がり方は <paramref name="range"/> の中で見せ、その外はまっすぐへ戻す。範囲の中央が、既定のステージと同じ向きになる。
    /// </summary>
    /// <param name="bend">曲がりの強さの倍率。</param>
    private static Curve3D CreateProceduralCurve(uint stageSeed, CurveShape shape, float bend, (float Min, float Max) range)
    {
        const int pointCount = 31;
        const int substeps = 16;
        const float fade = 5f;
        const float span = TargetCurveLength / (pointCount - 1);
        const float step = span / substeps;

        var rng = stageSeed;
        var sign = (NextUInt(ref rng) & 1u) == 0u ? 1f : -1f;
        var strength = Range(ref rng, 0.88f, 1f) * bend * sign;

        // 曲率を積み上げて向きを、向きを積み上げて位置を求めるので、全長は必ず目標どおりになる。
        var headings = new float[((pointCount - 1) * substeps) + 1];
        for (var i = 1; i < headings.Length; i++)
        {
            var s = (i - 0.5f) * step;
            var outside = Mathf.Max(Mathf.Max(range.Min - s, s - range.Max), 0f);
            var t = Mathf.Clamp((s - range.Min) / (range.Max - range.Min), 0f, 1f);
            headings[i] = headings[i - 1] + (GetCurvature(shape, t) * strength * Mathf.SmoothStep(1f, 0f, Mathf.Min(outside / fade, 1f)) * step);
        }

        var middle = headings[Mathf.Clamp(Mathf.RoundToInt((range.Min + range.Max) * 0.5f / step), 0, headings.Length - 1)];
        var curve = new Curve3D { BakeInterval = 0.1f };
        var position = new Vector3(-TargetCurveLength * 0.5f, 0f, 0f);
        for (var i = 0; i < headings.Length; i++)
        {
            var heading = headings[i] - middle;
            if (i > 0)
            {
                position += GetDirection((headings[i - 1] + headings[i]) * 0.5f - middle) * step;
            }

            if (i % substeps == 0)
            {
                var handle = GetDirection(heading) * (span / 3f);
                curve.AddPoint(position, i == 0 ? Vector3.Zero : -handle, i == headings.Length - 1 ? Vector3.Zero : handle);
            }
        }

        return curve;

        static Vector3 GetDirection(float heading) => new(Mathf.Cos(heading), 0f, Mathf.Sin(heading));
    }

    /// <summary>範囲の中の進み具合 <paramref name="t"/>（0〜1）での曲率(1/m)。</summary>
    private static float GetCurvature(CurveShape shape, float t) => shape switch
    {
        CurveShape.Straight => 0f,
        CurveShape.WideArc => 1f / 21f,
        CurveShape.StrongS => Mathf.Sin(t * Mathf.Tau) / 18f,
        CurveShape.LateBend => Mathf.SmoothStep(0.45f, 0.7f, t) / 18f,
        CurveShape.EarlyBend => (1f - Mathf.SmoothStep(0.3f, 0.55f, t)) / 18f,
        CurveShape.GentleS => Mathf.Sin(t * Mathf.Tau) / 32f,
        CurveShape.GentleArc => 1f / 44f,
        CurveShape.Wave => Mathf.Sin(t * Mathf.Tau * 1.5f) / 22f,
        _ => Mathf.Pow(Mathf.Sin(t * Mathf.Pi), 2f) / 18f,
    };

    /// <summary>
    /// 1フロア目から順に抽選し、直前の2フロアと違う番号を選ぶ。特殊ノードを1つ挟んでも、続けて同じものにならない。
    /// </summary>
    private static int PickVaried(uint runSeed, uint salt, int floor, int count)
    {
        var (last, beforeLast) = (-1, -1);
        for (var i = 1; i <= Math.Max(floor, 1); i++)
        {
            var rng = Mix(runSeed ^ Mix(salt + ((uint)i * 0x9E3779B9u)));
            int pick;
            do
            {
                pick = (int)(NextUInt(ref rng) % (uint)count);
            }
            while (pick == last || pick == beforeLast);

            (last, beforeLast) = (pick, last);
        }

        return last;
    }

    private static uint Mix(uint x)
    {
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return x;
    }

    private static uint NextUInt(ref uint state)
    {
        state = Mix(state + 0x9E3779B9u);
        return state;
    }

    private static float Range(ref uint state, float min, float max)
    {
        var t = (NextUInt(ref state) & 0x00FFFFFFu) / (float)0x01000000u;
        return min + ((max - min) * t);
    }

    private void EnsurePath()
    {
        if (_path is null)
        {
            _path = new Path3D { Name = "Path3D" };
            AddChild(_path);
        }
    }

    private void QueueRebuild()
    {
        if (!IsNodeReady() || _rebuildQueued)
        {
            return;
        }

        _rebuildQueued = true;
        Callable.From(Rebuild).CallDeferred();
    }

    private void Rebuild()
    {
        _rebuildQueued = false;
        EnsurePath();

        if (_path!.Curve is null || _path.Curve.PointCount < 2)
        {
            _path.Curve = CreateDefaultCurve();
        }

        Length = _path.Curve.GetBakedLength();
        _baseMap = new LineMap(
            EdgeMargin,
            Length - EdgeMargin,
            0f,
            _oneWayPlatforms.Select(p => new PlatformDef(p.X, p.Y, p.Z)));
        Map = _baseMap;

        RebuildScenery();
        RebuildPlatforms(_baseMap.Platforms);
    }

    private void RebuildScenery()
    {
        if (_generated is not null)
        {
            RemoveChild(_generated);
            _generated.QueueFree();
        }

        _generated = new Node3D { Name = "Generated" };
        AddChild(_generated, forceReadableName: false, InternalMode.Back);
        new StageScenery(this, _generated, _scenerySeed, _archetype).Build();
    }

    private void RebuildPlatforms(IReadOnlyList<PlatformDef> platforms)
    {
        if (_platformsRoot is not null)
        {
            RemoveChild(_platformsRoot);
            _platformsRoot.QueueFree();
        }

        _platformsRoot = new Node3D { Name = "Platforms" };
        AddChild(_platformsRoot, forceReadableName: false, InternalMode.Back);
        new StageScenery(this, _platformsRoot, _scenerySeed, _archetype).BuildPlatforms(platforms);
    }
}