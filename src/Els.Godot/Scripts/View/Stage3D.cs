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
/// 物理ルート選択中の分岐 <see cref="Path3D"/> 群に加え、戦闘ステージ道中で足場ルートと地上ルートが
/// 別々の <see cref="Path3D"/> に分岐して最後に合流する区間（<see cref="MidSplitDef"/>）も扱う。
/// </summary>
[Tool]
[GlobalClass]
public partial class Stage3D : Node3D
{
    private const float TangentSampleDistance = 0.05f;

    /// <summary>プロシージャル生成カーブの目標全長(m)。既定S字と同等に揃え、全レイアウト範囲(1〜59m)を確実に収める。</summary>
    private const float TargetCurveLength = 60.2f;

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
    private Node3D? _routeBranchesRoot;
    private readonly List<Path3D> _routeBranchPaths = [];
    private float[] _branchWeights = [];
    private float _routeForkStartS;
    private float _sOffset;
    private int _lockedBranchSlot = -1;

    // 道中分岐＆合流用の上ルート Path3D
    private Path3D? _midSplitUpperPath;
    private MidSplitDef? _midSplit;
    private float _midSplitCameraWeight;
    private int _routeBackBranchSlot = -1;

    private LineMap _baseMap = new(0f, 1f, 0f);
    private int _scenerySeed = StageScenery.DefaultSeed;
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

    /// <summary>指定した分岐 <see cref="Path3D"/> 上の基準座標系を返す。終端を超えた分も接線方向に真っ直ぐ延長する。</summary>
    public LineFrame SampleBranchFrame(int branchIndex, float worldS)
    {
        if (branchIndex < 0 || branchIndex >= _routeBranchPaths.Count || worldS <= _routeForkStartS)
        {
            return SampleMainExtendedFrame(worldS);
        }

        var path = _routeBranchPaths[branchIndex];
        var curve = path.Curve;
        var bakedLen = curve.GetBakedLength();
        var rawLocalS = worldS - _routeForkStartS;
        var localS = Mathf.Clamp(rawLocalS, 0f, bakedLen);
        var from = curve.SampleBaked(Mathf.Max(localS - TangentSampleDistance, 0f), cubic: true);
        var to = curve.SampleBaked(Mathf.Min(localS + TangentSampleDistance, bakedLen), cubic: true);

        var toStage = path.Transform;
        var tangent = (toStage.Basis * (to - from)).Slide(Vector3.Up).Normalized();
        if (tangent.LengthSquared() < 0.0001f)
        {
            return SampleMainExtendedFrame(worldS);
        }

        var pos = toStage * curve.SampleBaked(localS, cubic: true);
        if (rawLocalS > bakedLen)
        {
            pos += tangent * (rawLocalS - bakedLen);
        }

        return new LineFrame(pos, tangent, tangent.Cross(Vector3.Up));
    }

    /// <summary>道中分岐の上ルート <see cref="Path3D"/> 上の基準座標系を返す。</summary>
    public LineFrame SampleMidSplitUpperFrame(float s)
    {
        if (_midSplit is not { } split || _midSplitUpperPath?.Curve is not { } curve || !split.ContainsS(s))
        {
            return SampleBaseFrame(s);
        }

        var span = split.SplitEndS - split.SplitStartS;
        if (span <= 0.001f)
        {
            return SampleBaseFrame(s);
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
            return SampleBaseFrame(s);
        }

        return new LineFrame(toStage * curve.SampleBaked(localS, cubic: true), tangent, tangent.Cross(Vector3.Up));
    }

    /// <summary>
    /// 現在の基準座標系を返す（カメラ追従用）。
    /// ルート選択分岐中または道中分岐区間では、プレイヤーの選択ルートに合わせて滑らかに追従する。
    /// </summary>
    public LineFrame SampleFrame(float s)
    {
        var baseFrame = SampleBaseFrame(s);
        if (_midSplit is { } split && _midSplitUpperPath is not null && _midSplitCameraWeight > 0.0005f && split.ContainsS(s))
        {
            var upper = SampleMidSplitUpperFrame(s);
            return BlendFrame(baseFrame, upper, _midSplitCameraWeight);
        }

        return baseFrame;
    }

    /// <summary>
    /// 位置 (<paramref name="s"/>, <paramref name="y"/>) に対する基準座標系を返す。
    /// 道中分岐区間では、地上はメインライン、足場上は奥へカーブする上ルート <see cref="Path3D"/> に沿って配置される。
    /// </summary>
    public LineFrame SampleFrame(float s, float y)
    {
        var baseFrame = SampleBaseFrame(s);
        if (_midSplit is { } split && _midSplitUpperPath is not null && split.ContainsS(s))
        {
            var heightWeight = Mathf.SmoothStep(0.25f, 1.85f, y - Map.GroundY);
            if (heightWeight > 0.0005f)
            {
                var upper = SampleMidSplitUpperFrame(s);
                return BlendFrame(baseFrame, upper, heightWeight);
            }
        }

        return baseFrame;
    }

    /// <summary>足場・坂道メッシュ配置用の基準座標系。道中分岐区間内の上ルート足場・坂道を上ルートカーブへ沿わせる。</summary>
    public LineFrame SamplePlatformFrame(float s, float y, bool useActiveBranch)
    {
        var baseFrame = useActiveBranch ? SampleBaseFrame(s) : SampleMainExtendedFrame(s);
        if (_midSplit is { } split && _midSplitUpperPath is not null && split.ContainsS(s))
        {
            var heightWeight = Mathf.SmoothStep(0.05f, 1.65f, y - Map.GroundY);
            if (heightWeight > 0.0005f)
            {
                var upper = SampleMidSplitUpperFrame(s);
                return BlendFrame(baseFrame, upper, heightWeight);
            }
        }

        return baseFrame;
    }

    /// <summary>ラインの両端より外側も含めて現在の基準座標系を返す。</summary>
    public LineFrame SampleExtendedFrame(float s) => SampleFrame(s);

    /// <summary>
    /// 背景の地面・石畳を置く基準座標系。分岐を選んで地続きで進んでいるときは、その分岐カーブに沿わせる。
    /// </summary>
    public LineFrame SampleSceneryGroundFrame(float s) => _lockedBranchSlot >= 0
        ? SampleBranchFrame(_lockedBranchSlot, s + _sOffset)
        : SampleMainExtendedFrame(s);

    /// <summary>道中分岐（上ルート）で、奥へ離れたルートの分だけ飾りを横へずらす量(m)。</summary>
    public float ScenerySplitOffset(float s) =>
        _midSplit is { } split && split.ContainsS(s) ? split.UpperLateralOffset * split.GetCurveWeight(s) : 0f;

    /// <summary>
    /// 飾り（木・遺跡・瓦礫・草花など）を置く基準座標系。道中分岐では上ルートより奥、
    /// ルート選択中は一番奥の分岐より奥、分岐を選んだ後はその分岐の奥側になるよう横へずらす。
    /// 道中分岐での奥側への追加ずらしは <see cref="ScenerySplitOffset"/> を足して行う。
    /// </summary>
    public LineFrame SampleSceneryPropFrame(float s)
    {
        if (_lockedBranchSlot >= 0)
        {
            return SampleBranchFrame(_lockedBranchSlot, s + _sOffset);
        }

        if (_routeBranchPaths.Count > 0 && _routeBackBranchSlot >= 0 && _routeBackBranchSlot < _routeBranchPaths.Count)
        {
            return SampleBranchFrame(_routeBackBranchSlot, s);
        }

        return SampleMainExtendedFrame(s);
    }

    /// <summary>
    /// 論理座標をこのノード基準の3D姿勢に変換する。Godotの慣例どおり -Z が前（facingの向き）、+Y が上。
    /// facing=+1 のとき +X がカメラ側になる。
    /// </summary>
    public Transform3D SampleTransform(float s, float y, int facing)
    {
        var frame = SampleFrame(s, y);
        var forward = facing < 0 ? -frame.Tangent : frame.Tangent;
        var basis = new Basis(forward.Cross(Vector3.Up), Vector3.Up, -forward);
        return new Transform3D(basis, frame.Position + (Vector3.Up * y));
    }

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
            var baseFrame = SampleBaseFrame(s);
            var offset = split.UpperLateralOffset * split.GetCurveWeight(s);
            pts[i] = baseFrame.Position + (baseFrame.Lateral * offset);
        }

        var startTangent = SampleBaseFrame(split.SplitStartS).Tangent;
        var endTangent = SampleBaseFrame(split.SplitEndS).Tangent;
        var curve = BuildSplitCurve(pts, startTangent, endTangent);
        _midSplitUpperPath = new Path3D
        {
            Name = "MidSplitUpperPath",
            Curve = curve,
        };
        AddChild(_midSplitUpperPath);
    }

    /// <summary>プレイヤーの現在位置と高さに応じて、カメラの道中分岐（地上／上ルート）追従重みを滑らかに更新する。</summary>
    public void UpdateMidSplitFocus(float playerS, float playerY, float delta, bool instant = false)
    {
        if (_midSplit is not { } split || _midSplitUpperPath is null)
        {
            _midSplitCameraWeight = 0f;
            return;
        }

        var inSplitZone = playerS >= split.SplitStartS - 2.2f && playerS <= split.SplitEndS + 2.2f;
        var target = inSplitZone && playerY >= Map.GroundY + 1.15f ? 1f : 0f;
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
    /// 分岐点 <paramref name="forkStartS"/> から奥／手前へカーブして広がる分岐 <see cref="Path3D"/> 群を生成する。
    /// </summary>
    public void SetRouteBranches(
        float forkStartS, float endS, ReadOnlySpan<float> lateralOffsets, float extensionLength = 36f)
    {
        ClearRouteBranches();
        if (lateralOffsets.IsEmpty)
        {
            return;
        }

        _routeForkStartS = forkStartS;
        _routeBackBranchSlot = 0;
        for (var b = 1; b < lateralOffsets.Length; b++)
        {
            if (lateralOffsets[b] < lateralOffsets[_routeBackBranchSlot])
            {
                _routeBackBranchSlot = b;
            }
        }

        _routeBranchesRoot = new Node3D { Name = "RouteBranches" };
        AddChild(_routeBranchesRoot);

        var curveSpan = Mathf.Max(endS - forkStartS, 4f);
        var totalSpan = curveSpan + Mathf.Max(extensionLength, 28f);
        var startFrame = SampleMainExtendedFrame(forkStartS);

        for (var b = 0; b < lateralOffsets.Length; b++)
        {
            var targetLateral = lateralOffsets[b];
            const int sampleCount = 12;
            var pts = new Vector3[sampleCount];
            for (var i = 0; i < sampleCount; i++)
            {
                var dist = totalSpan * ((float)i / (sampleCount - 1));
                var s = forkStartS + dist;
                var mainFrame = SampleMainExtendedFrame(s);
                // forkStartS〜endS の間で奥／手前へ滑らかにカーブし、その先はその奥行きを保って地続きに伸びる。
                var t = Mathf.Clamp(dist / curveSpan, 0f, 1f);
                var ease = t * t * (3f - (2f * t));
                pts[i] = mainFrame.Position + (mainFrame.Lateral * (targetLateral * ease));
            }

            var curve = BuildBranchCurve(pts, startFrame.Tangent);
            var branchPath = new Path3D
            {
                Name = $"RouteBranchPath_{b}",
                Curve = curve,
            };
            _routeBranchesRoot.AddChild(branchPath);
            _routeBranchPaths.Add(branchPath);
        }

        _branchWeights = new float[lateralOffsets.Length];
        _branchWeights[0] = 1f;

        // 分岐ルート選択中は、奥の飾り（岩・遺跡・木）を一番奥の分岐より外側へ逃がす。
        RebuildScenery();
    }

    /// <summary>選択中の分岐スロットへ重みを遷移させる。分岐点の手前では即座に切り替え、通過後は滑らかに補間する。</summary>
    public void UpdateActiveRouteBranch(int targetSlot, float delta, bool instant = false)
    {
        if (_branchWeights.Length == 0)
        {
            return;
        }

        var clamped = Math.Clamp(targetSlot, 0, _branchWeights.Length - 1);
        var blend = instant ? 1f : ViewParts.Damp(10f, delta);
        var sum = 0f;
        for (var i = 0; i < _branchWeights.Length; i++)
        {
            var target = i == clamped ? 1f : 0f;
            _branchWeights[i] = Mathf.Lerp(_branchWeights[i], target, blend);
            sum += _branchWeights[i];
        }

        if (sum > 0.0001f)
        {
            for (var i = 0; i < _branchWeights.Length; i++)
            {
                _branchWeights[i] /= sum;
            }
        }
    }

    /// <summary>
    /// 選んだ分岐カーブの先の位置にそのまま次のフロアを地続き接続する。
    /// ワールド座標を変えずに論理座標の基準だけを繋ぎ、道中分岐があればロック中分岐パスを基準に上ルート <see cref="Path3D"/> も構築する。
    /// </summary>
    public void ContinueAlongRouteBranch(
        int branchSlot,
        float anchorVisualS,
        float nextLogicalS,
        IReadOnlyList<PlatformDef> nextPlatforms,
        bool rebuildPlatformVisuals = true,
        MidSplitDef? midSplit = null)
    {
        _lockedBranchSlot = Math.Clamp(branchSlot, 0, Math.Max(_routeBranchPaths.Count - 1, 0));
        _sOffset = anchorVisualS - nextLogicalS;
        Map = _baseMap.WithPlatforms(nextPlatforms, midSplit);
        SetMidSplit(midSplit);
        RebuildScenery();
        if (rebuildPlatformVisuals)
        {
            RebuildPlatforms(nextPlatforms, useActiveFrame: true);
        }
        else if (_platformsRoot is not null)
        {
            RemoveChild(_platformsRoot);
            _platformsRoot.QueueFree();
            _platformsRoot = null;
        }
    }

    /// <summary>ルート選択用の分岐 <see cref="Path3D"/> 群と地続きオフセットを破棄してメインラインへ戻す。</summary>
    /// <param name="clearMidSplit">道中分岐（上ルート）も破棄するか。フロアの地形を作り直した直後は false で残す。</param>
    public void ClearRouteBranches(bool clearMidSplit = true)
    {
        if (clearMidSplit)
        {
            ClearMidSplit();
        }

        _routeBranchPaths.Clear();
        _branchWeights = [];
        _routeForkStartS = 0f;
        _routeBackBranchSlot = -1;
        _sOffset = 0f;
        _lockedBranchSlot = -1;
        if (_routeBranchesRoot is not null)
        {
            RemoveChild(_routeBranchesRoot);
            _routeBranchesRoot.QueueFree();
            _routeBranchesRoot = null;
        }
    }

    /// <summary>
    /// シードとフロア番号から Path3D カーブ・背景シード・道中分岐・すり抜け足場を一括でプロシージャル再構築する。
    /// </summary>
    public void ApplyProceduralStage(uint runSeed, int floor, IReadOnlyList<PlatformDef> platforms, MidSplitDef? midSplit = null)
    {
        ClearRouteBranches();
        EnsurePath();
        var stageSeed = Mix(runSeed ^ Mix(0x53544147u + ((uint)floor * 0x9E3779B9u)));
        var scenerySeed = (int)(stageSeed & 0x7FFFFFFFu);
        if (scenerySeed == StageScenery.DefaultSeed)
        {
            scenerySeed++;
        }

        _path!.Curve = CreateProceduralCurve(stageSeed, floor);
        _scenerySeed = scenerySeed;
        _isProceduralStage = true;

        Length = _path.Curve.GetBakedLength();
        _baseMap = new LineMap(
            EdgeMargin,
            Length - EdgeMargin,
            0f,
            _oneWayPlatforms.Select(p => new PlatformDef(p.X, p.Y, p.Z)));
        Map = _baseMap.WithPlatforms(platforms, midSplit);
        SetMidSplit(midSplit);

        RebuildScenery();
        RebuildPlatforms(platforms);
    }

    /// <summary>カーブ・背景シード・足場をすべて既定のステージ（練習場・対戦用）へ戻す。</summary>
    public void ResetToDefaultStage()
    {
        ClearRouteBranches();
        if (!_isProceduralStage)
        {
            ResetPlatforms();
            return;
        }

        EnsurePath();
        _path!.Curve = CreateDefaultCurve();
        _scenerySeed = StageScenery.DefaultSeed;
        _isProceduralStage = false;
        Rebuild();
    }

    /// <summary>すり抜け足場の当たり判定と3Dメッシュを差し替える。</summary>
    public void SetPlatforms(
        IReadOnlyList<PlatformDef> collisionPlatforms,
        IReadOnlyList<PlatformDef>? visualPlatforms = null,
        MidSplitDef? midSplit = null)
    {
        Map = _baseMap.WithPlatforms(collisionPlatforms, midSplit);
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

    private LineFrame SampleBaseFrame(float s)
    {
        var worldS = s + _sOffset;
        if (_lockedBranchSlot >= 0)
        {
            return SampleBranchFrame(_lockedBranchSlot, worldS);
        }

        if (_routeBranchPaths.Count == 0 || worldS <= _routeForkStartS)
        {
            return SampleMainExtendedFrame(worldS);
        }

        var pos = Vector3.Zero;
        var tan = Vector3.Zero;
        var weightSum = 0f;
        for (var i = 0; i < _routeBranchPaths.Count; i++)
        {
            var w = _branchWeights[i];
            if (w <= 0.0005f)
            {
                continue;
            }

            var f = SampleBranchFrame(i, worldS);
            pos += f.Position * w;
            tan += f.Tangent * w;
            weightSum += w;
        }

        if (weightSum <= 0.0005f)
        {
            return SampleMainExtendedFrame(worldS);
        }

        pos /= weightSum;
        tan = tan.Slide(Vector3.Up).Normalized();
        if (tan.LengthSquared() < 0.0001f)
        {
            return SampleMainExtendedFrame(worldS);
        }

        return new LineFrame(pos, tan, tan.Cross(Vector3.Up));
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

    private static Curve3D BuildBranchCurve(ReadOnlySpan<Vector3> points, Vector3 startTangent)
    {
        var curve = new Curve3D { BakeInterval = 0.1f };
        var count = points.Length;
        for (var i = 0; i < count; i++)
        {
            Vector3 tangent;
            if (i == 0)
            {
                var stepLen = points[1].DistanceTo(points[0]) * 0.33f;
                tangent = startTangent * stepLen;
            }
            else if (i == count - 1)
            {
                tangent = (points[count - 1] - points[count - 2]) * 0.33f;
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
    /// シードとフロア番号から、カメラ距離(12m)に対して十分緩やかなカーブを生成し、全長を <see cref="TargetCurveLength"/> に正規化する。
    /// </summary>
    private static Curve3D CreateProceduralCurve(uint stageSeed, int floor)
    {
        var rng = stageSeed;
        var sign = (NextUInt(ref rng) & 1u) == 0u ? 1f : -1f;
        var shape = (int)((NextUInt(ref rng) + (uint)floor) % 5u);

        const float quarter = 14.25f;
        float[] z = shape switch
        {
            0 => MakeS(ref rng, sign),
            1 => MakeArch(ref rng, sign),
            2 => MakeWave(ref rng, sign),
            3 => MakeLateBend(ref rng, sign),
            _ => MakeEarlyBend(ref rng, sign),
        };

        var points = new Vector3[5];
        for (var i = 0; i < 5; i++)
        {
            points[i] = new Vector3((i - 2) * quarter, 0f, z[i]);
        }

        var raw = BuildSmoothCurve(points, scale: 1f);
        var rawLength = raw.GetBakedLength();
        var scale = rawLength > 1f ? TargetCurveLength / rawLength : 1f;
        return BuildSmoothCurve(points, scale);
    }

    private static float[] MakeS(ref uint rng, float sign)
    {
        var a = Range(ref rng, 2.6f, 4.5f) * sign;
        var mid = Range(ref rng, -0.6f, 0.6f);
        return [0f, -a, mid, a, 0f];
    }

    private static float[] MakeArch(ref uint rng, float sign)
    {
        var a = Range(ref rng, 3.0f, 5.2f) * sign;
        var shoulder = a * Range(ref rng, 0.62f, 0.78f);
        return [0f, shoulder, a, shoulder, 0f];
    }

    private static float[] MakeWave(ref uint rng, float sign)
    {
        var a = Range(ref rng, 1.8f, 3.1f) * sign;
        var b = Range(ref rng, 1.6f, 2.9f) * sign;
        return [a * 0.4f, -a, b * 0.75f, -b, a * 0.35f];
    }

    private static float[] MakeLateBend(ref uint rng, float sign)
    {
        var a = Range(ref rng, 2.8f, 4.8f) * sign;
        var w = Range(ref rng, -0.5f, 0.5f);
        return [0f, w, w * 0.5f, a * 0.72f, a];
    }

    private static float[] MakeEarlyBend(ref uint rng, float sign)
    {
        var a = Range(ref rng, 2.8f, 4.8f) * sign;
        var w = Range(ref rng, -0.5f, 0.5f);
        return [a, a * 0.72f, w * 0.5f, w, 0f];
    }

    private static Curve3D BuildSmoothCurve(ReadOnlySpan<Vector3> points, float scale)
    {
        var curve = new Curve3D { BakeInterval = 0.1f };
        var count = points.Length;
        for (var i = 0; i < count; i++)
        {
            var prev = points[Math.Max(i - 1, 0)];
            var next = points[Math.Min(i + 1, count - 1)];
            var tangent = i == 0
                ? (points[1] - points[0]) * 0.33f
                : i == count - 1
                    ? (points[count - 1] - points[count - 2]) * 0.33f
                    : (next - prev) * (1f / 6f);

            var p = points[i] * scale;
            var h = tangent * scale;
            curve.AddPoint(p, i == 0 ? Vector3.Zero : -h, i == count - 1 ? Vector3.Zero : h);
        }

        return curve;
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
        new StageScenery(this, _generated, _scenerySeed).Build();
    }

    private void RebuildPlatforms(IReadOnlyList<PlatformDef> platforms, bool useActiveFrame = false)
    {
        if (_platformsRoot is not null)
        {
            RemoveChild(_platformsRoot);
            _platformsRoot.QueueFree();
        }

        _platformsRoot = new Node3D { Name = "Platforms" };
        AddChild(_platformsRoot, forceReadableName: false, InternalMode.Back);
        new StageScenery(this, _platformsRoot, _scenerySeed).BuildPlatforms(platforms, useActiveFrame);
    }
}