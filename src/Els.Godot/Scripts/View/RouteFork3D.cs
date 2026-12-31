using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.Game.Flow;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// X-1 / X-2 クリア後のルート選択を、ステージ右端の「地上・1段目足場・2段目足場」から
/// 奥／手前の別 <see cref="Path3D"/> へ実際に曲がって分岐する3Dの別れ道と看板で表現する。
/// 分岐に入った時点で全分岐先（2〜3本）の地面デッキ・すり抜け足場・特殊ノードの目印を最初から生成しておき、
/// ゲート通過時は選んだ分岐をそのまま残してポップインなしで地続き遷移する。
/// </summary>
internal sealed partial class RouteFork3D : Node3D
{
    private const float ForkLeadIn = 1.5f;
    private const float TriggerOffset = 7.2f;
    private const float EndPadding = 2.2f;
    private const float Tier1Y = PlatformGenerator.Tier1Height;
    private const float Tier2Y = PlatformGenerator.Tier2Height;
    private const float PlatformHalfWidth = 1.12f;
    private const float PlatformThickness = 0.16f;
    private const float GroundDeckHalfWidth = 1.38f;
    private const float SanctuaryS = 42f;

    private static readonly Color[] Flags = [new("bdb59b"), new("aeab93"), new("c8bfa2"), new("a3a48c")];
    private static readonly Color[] SanctuaryFlags = [new("c9c6b8"), new("b9bab0"), new("d5cfbd"), new("a9b0a8")];
    private static readonly Color[] Planks = [new("c68d52"), new("b67c45"), new("d3a064"), new("a8703f")];
    private static readonly Color SupportWood = new("785032");
    private static readonly Color SupportStone = new("8a8579");

    private sealed class BranchVisual
    {
        public required int Slot { get; init; }
        public required NodeKind Node { get; init; }
        public required Color Color { get; init; }
        public required Node3D BranchRoot { get; init; }
        public required Node3D SelectionRoot { get; init; }
        public required Node3D SignRoot { get; init; }
        public required StandardMaterial3D AccentMaterial { get; init; }
        public required StandardMaterial3D RibbonMaterial { get; init; }
        public required Label3D TitleLabel { get; init; }
        public required Label3D ArrowLabel { get; init; }
        public required Vector3 BaseSignPos { get; init; }
        public SpecialNodeStage3D.VisualHandle? PrebuiltSpecial { get; init; }
    }

    private readonly List<BranchVisual> _branches = [];
    private Node3D? _visualRoot;
    private CanvasLayer _bannerLayer = null!;
    private PanelContainer _bannerPanel = null!;
    private Label _bannerTitle = null!;
    private Label _bannerSub = null!;

    private float _groundY;
    private int _routeCount;
    private float _time;

    public bool IsActive { get; private set; }
    public float ForkStartS { get; private set; }
    public float TriggerS { get; private set; }

    public override void _Ready()
    {
        BuildBanner();
    }

    /// <summary>
    /// 戦闘範囲の右端を拡張し、地上・1段目・(2段目)に分岐して登れる一時的な <see cref="LineMap"/> と、
    /// 分岐点より左（直線助走区間）だけを描画するための視覚用足場一覧を返す。
    /// </summary>
    public static LineMap BuildRouteMap(
        LineMap activeMap,
        float stageMaxS,
        int routeCount,
        out IReadOnlyList<PlatformDef> visualPlatforms,
        out float forkStartS,
        out float triggerS,
        out float endS)
    {
        var maxExtendedS = stageMaxS + 16f;
        forkStartS = MathF.Max(activeMap.MinS + 4f, activeMap.MaxS - ForkLeadIn);
        triggerS = MathF.Min(activeMap.MaxS + TriggerOffset, maxExtendedS - 2.2f);
        endS = MathF.Min(triggerS + EndPadding, maxExtendedS);

        var keepMaxS = forkStartS - 3.6f;
        var collision = new List<PlatformDef>(activeMap.Platforms.Count + 2);
        var visual = new List<PlatformDef>(activeMap.Platforms.Count + 2);
        foreach (var p in activeMap.Platforms)
        {
            if (p.SEnd <= keepMaxS)
            {
                collision.Add(p);
                visual.Add(p);
            }
        }

        if (routeCount >= 2)
        {
            var tier1Start = MathF.Max(activeMap.MinS + 1.5f, forkStartS - 3.2f);
            collision.Add(new PlatformDef(tier1Start, endS, activeMap.GroundY + Tier1Y));
            if (forkStartS - tier1Start > 0.2f)
            {
                // 分岐点より左の助走部分だけをメインライン上に描き、分岐点より右は曲がる分岐ブリッジに繋ぐ。
                visual.Add(new PlatformDef(tier1Start, forkStartS, activeMap.GroundY + Tier1Y));
            }
        }

        if (routeCount >= 3)
        {
            var tier2Start = MathF.Max(activeMap.MinS + 3.0f, forkStartS - 1.2f);
            collision.Add(new PlatformDef(tier2Start, endS, activeMap.GroundY + Tier2Y));
            if (forkStartS - tier2Start > 0.2f)
            {
                visual.Add(new PlatformDef(tier2Start, forkStartS, activeMap.GroundY + Tier2Y));
            }
        }

        visualPlatforms = visual;
        return new LineMap(activeMap.MinS, endS, activeMap.GroundY, collision);
    }

    /// <summary>プレイヤーの高さから、どのルートスロット（0=地上 / 1=1段目 / 2=2段目）を選んでいるか返す。</summary>
    public static int GetSlotForHeight(float y, float groundY, int routeCount)
    {
        if (routeCount >= 3 && y >= groundY + 3.45f)
        {
            return 2;
        }

        if (routeCount >= 2 && y >= groundY + 1.15f)
        {
            return 1;
        }

        return 0;
    }

    /// <summary>
    /// 上ルート（<paramref name="entryHeight"/> &gt; 0）からゲートを抜けた先を、
    /// 着陸水平デッキ＋なだらかな下り坂で次のステージ地面へシームレスに接続した足場一覧を作る。
    /// </summary>
    public static IReadOnlyList<PlatformDef> BuildEntryRampPlatforms(
        LineMap nextMap, float nextPlayerS, float entryHeight)
    {
        if (entryHeight <= 0.05f)
        {
            return nextMap.Platforms;
        }

        var topY = nextMap.GroundY + entryHeight;
        var deckStart = nextMap.MinS;
        var deckEnd = MathF.Min(nextMap.MaxS - 4.5f, nextPlayerS + 0.8f);
        var rampLen = entryHeight >= 3.5f ? 7.6f : 4.8f;
        var rampEnd = MathF.Min(nextMap.MaxS - 1.4f, deckEnd + rampLen);

        var result = new List<PlatformDef>(nextMap.Platforms.Count + 2);
        if (deckEnd - deckStart >= 0.4f)
        {
            result.Add(new PlatformDef(deckStart, deckEnd, topY));
        }

        if (rampEnd - deckEnd >= 1.2f)
        {
            result.Add(PlatformDef.Slope(deckEnd, rampEnd, topY, nextMap.GroundY));
        }

        // 下り坂と交差してめり込む足場は避け、坂道の先にある足場だけを残す。
        foreach (var p in nextMap.Platforms)
        {
            if (p.SStart >= rampEnd + 0.35f)
            {
                result.Add(p);
            }
        }

        return result;
    }

    /// <summary>上ルート入口の下り坂と干渉しない場合だけ、次ステージの道中分岐区間（<see cref="MidSplitDef"/>）を有効にする。</summary>
    public static MidSplitDef? ResolveEffectiveMidSplit(LineMap nextMap, float nextPlayerS, float entryHeight)
    {
        if (nextMap.MidSplit is not { } split)
        {
            return null;
        }

        if (entryHeight <= 0.05f)
        {
            return split;
        }

        var deckEnd = MathF.Min(nextMap.MaxS - 4.5f, nextPlayerS + 0.8f);
        var rampLen = entryHeight >= 3.5f ? 7.6f : 4.8f;
        var rampEnd = MathF.Min(nextMap.MaxS - 1.4f, deckEnd + rampLen);
        return split.SplitStartS >= rampEnd + 0.35f ? split : null;
    }

    /// <summary>各ルートスロットの奥行きカーブ量（正＝手前へ曲がる、負＝奥へ曲がる）。</summary>
    private static float[] GetBranchLateralOffsets(int routeCount) => routeCount >= 3
        ? [3.2f, -0.25f, -3.6f]
        : routeCount == 2
            ? [2.8f, -3.4f]
            : [0f];

    /// <summary>
    /// ステージ右端に分岐 <see cref="Path3D"/> 群と、全分岐先の地面デッキ・すり抜け足場・特殊ノード目印・看板・ゲートを一括事前生成する。
    /// </summary>
    public void Show(
        Stage3D stage,
        in RunState run,
        LineMap nextMap,
        float nextPlayerS,
        float forkStartS,
        float triggerS,
        float endS)
    {
        Clear();

        _groundY = stage.Map.GroundY;
        _routeCount = Math.Clamp(run.RouteCount, 1, RunRules.MaxRoutes);
        ForkStartS = forkStartS;
        TriggerS = triggerS;
        _time = 0f;
        IsActive = true;

        var aheadSpan = MathF.Max(nextMap.MaxS - nextPlayerS, 14f);
        var aheadEndS = triggerS + aheadSpan + 8f;
        var lateralOffsets = GetBranchLateralOffsets(_routeCount);
        stage.SetRouteBranches(forkStartS, endS, lateralOffsets, extensionLength: aheadSpan + 12f);

        _visualRoot = new Node3D { Name = "RouteForkVisuals" };
        AddChild(_visualRoot);

        var branchOffset = triggerS - nextPlayerS;
        for (var slot = 0; slot < _routeCount; slot++)
        {
            if (run.GetRouteNode(slot) is { } node)
            {
                BuildBranch(stage, slot, node, nextMap, nextPlayerS, branchOffset, forkStartS, triggerS, endS, aheadEndS);
            }
        }

        _bannerTitle.Text = $"STAGE {run.Chapter}-{run.Stage + 1}  ルート選択  →";
        _bannerSub.Text = _routeCount >= 3
            ? "右の別れ道へ進む：地上（手前） / 1段目足場（中央） / 2段目足場（奥）"
            : "右の別れ道へ進む：地上（手前） / 足場（奥）";
        _bannerLayer.Visible = true;
    }

    /// <summary>
    /// ゲート通過時に呼び、選ばなかった分岐と選択UI（看板・ガイドリボン・入口ゲート・バナー）だけを片付ける。
    /// 選んだ分岐の地面デッキ・すり抜け足場・特殊ノード目印は再構築せずそのまま残す。
    /// </summary>
    public void CommitBranch(int chosenSlot, out SpecialNodeStage3D.VisualHandle? prebuiltSpecial)
    {
        prebuiltSpecial = null;
        IsActive = false;

        foreach (var branch in _branches)
        {
            if (branch.Slot == chosenSlot)
            {
                prebuiltSpecial = branch.PrebuiltSpecial;
                if (GodotObject.IsInstanceValid(branch.SelectionRoot))
                {
                    branch.BranchRoot.RemoveChild(branch.SelectionRoot);
                    branch.SelectionRoot.QueueFree();
                }
            }
            else if (GodotObject.IsInstanceValid(branch.BranchRoot))
            {
                _visualRoot?.RemoveChild(branch.BranchRoot);
                branch.BranchRoot.QueueFree();
            }
        }

        _branches.Clear();
        if (_bannerLayer is not null)
        {
            _bannerLayer.Visible = false;
        }
    }

    /// <summary>
    /// プレイヤーの高さに応じてアクティブな分岐 <see cref="Path3D"/> を更新し、選択中ルートの看板とゲートを強調表示する。
    /// </summary>
    public void Render(Stage3D stage, float playerS, float playerY, float delta)
    {
        if (!IsActive)
        {
            return;
        }

        _time += delta;
        var activeSlot = GetSlotForHeight(playerY, _groundY, _routeCount);
        stage.UpdateActiveRouteBranch(activeSlot, delta, instant: playerS <= ForkStartS);

        var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 6.5f));
        var arrowBounce = 0.14f * Mathf.Sin(_time * 8f);

        foreach (var branch in _branches)
        {
            var selected = branch.Slot == activeSlot;
            var targetScale = selected ? 1.09f + (0.04f * pulse) : 0.94f;
            branch.SignRoot.Scale = branch.SignRoot.Scale.Lerp(Vector3.One * targetScale, ViewParts.Damp(14f, delta));
            branch.SignRoot.Position = branch.BaseSignPos + (Vector3.Up * (selected ? 0.08f * pulse : 0f));

            branch.AccentMaterial.EmissionEnergyMultiplier = selected ? 1.45f + (0.65f * pulse) : 0.55f;
            branch.AccentMaterial.AlbedoColor = branch.Color with { A = selected ? 0.95f : 0.55f };
            branch.RibbonMaterial.AlbedoColor = branch.Color with { A = selected ? 0.44f + (0.16f * pulse) : 0.16f };

            branch.TitleLabel.Modulate = selected ? Colors.White : new Color(0.82f, 0.86f, 0.92f, 0.86f);
            branch.ArrowLabel.Modulate = branch.Color.Lightened(selected ? 0.45f : 0.1f) with { A = selected ? 1f : 0.5f };
            branch.ArrowLabel.Position = new Vector3(1.18f + (selected ? arrowBounce : 0f), 0.18f, 0.04f);

            if (branch.PrebuiltSpecial is { } special)
            {
                SpecialNodeStage3D.AnimateHandle(special, _time, delta);
            }
        }

        if (activeSlot < _branches.Count)
        {
            var chosen = _branches[activeSlot];
            var look = NodeLook.Get(chosen.Node);
            var heightHint = activeSlot switch
            {
                0 => "地上・手前ルート",
                1 => _routeCount >= 3 ? "中段・中央ルート" : "上段・奥ルート",
                _ => "最上段・奥ルート",
            };
            var progress = playerS >= ForkStartS - 1.5f ? "そのまま右のゲートへ！" : "右へ走ってゲートをくぐる";
            _bannerSub.Text = $"現在選択中 : {heightHint}【{look.Name}（{look.Effect}）】  —  {progress}";
        }
    }

    public void Clear()
    {
        IsActive = false;
        _branches.Clear();
        if (_visualRoot is not null)
        {
            RemoveChild(_visualRoot);
            _visualRoot.QueueFree();
            _visualRoot = null;
        }

        if (_bannerLayer is not null)
        {
            _bannerLayer.Visible = false;
        }
    }

    private void BuildBranch(
        Stage3D stage,
        int slot,
        NodeKind node,
        LineMap nextMap,
        float nextPlayerS,
        float branchOffset,
        float forkStartS,
        float triggerS,
        float endS,
        float aheadEndS)
    {
        var look = NodeLook.Get(node);
        var y = _groundY + (slot * Tier1Y);

        var branchRoot = new Node3D { Name = $"Branch_{slot}" };
        var aheadRoot = new Node3D { Name = "Ahead" };
        var selectionRoot = new Node3D { Name = "Selection" };
        branchRoot.AddChild(aheadRoot);
        branchRoot.AddChild(selectionRoot);
        _visualRoot!.AddChild(branchRoot);

        var accentMat = new StandardMaterial3D
        {
            AlbedoColor = look.Color with { A = 0.85f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = look.Color,
            EmissionEnergyMultiplier = 1.0f,
            Roughness = 0.25f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };

        var ribbonMat = new StandardMaterial3D
        {
            AlbedoColor = look.Color with { A = 0.28f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };

        var boardMat = new StandardMaterial3D
        {
            AlbedoColor = look.Color.Darkened(0.78f) with { A = 0.94f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.5f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };

        var paintMat = LowPolyShader.CreateMaterial(0.35f);

        // --- AheadRoot（最初から生成され、選んだ側はゲート通過後もそのまま残る実体ステージ） ---
        // 1. 分岐先まで続く地面デッキ（上段ルートでも下に着地できる地面を最初から敷く）
        BuildBranchDeck(aheadRoot, stage, slot, forkStartS, aheadEndS, _groundY, _groundY, paintMat, forceGroundDeck: true);

        // 2. 上段ルートの場合は、分岐入口〜着陸デッキ始端までを空中ブリッジで繋ぐ
        var entryHeight = slot * Tier1Y;
        var nextPlatforms = BuildEntryRampPlatforms(nextMap, nextPlayerS, entryHeight);
        if (slot > 0)
        {
            var bridgeEnd = MathF.Max(triggerS, nextMap.MinS + branchOffset + 0.1f);
            BuildBranchDeck(aheadRoot, stage, slot, forkStartS, bridgeEnd, y, y, paintMat, forceGroundDeck: false);
        }

        // 3. 次のフロアの着陸デッキ・下り坂・すり抜け足場を分岐カーブ上へ事前生成（道中分岐カーブも反映）
        var effectiveMidSplit = ResolveEffectiveMidSplit(nextMap, nextPlayerS, entryHeight);
        foreach (var platform in nextPlatforms)
        {
            var worldStart = platform.SStart + branchOffset;
            var worldEnd = platform.SEnd + branchOffset;
            BuildBranchDeck(
                aheadRoot, stage, slot, worldStart, worldEnd, platform.YStart, platform.YEnd, paintMat,
                forceGroundDeck: false, midSplit: effectiveMidSplit, branchOffset: branchOffset);
        }

        // 4. 特殊ノード（休憩・イベント・ショップ）なら、奥のモニュメント＋3D看板＋出口ゲートも最初から配置
        SpecialNodeStage3D.VisualHandle? prebuiltSpecial = null;
        if (node.IsSpecial())
        {
            var exitS = SpecialNodeStage3D.GetExitS(nextMap);
            prebuiltSpecial = SpecialNodeStage3D.BuildVisuals(
                aheadRoot, node, nextMap, exitS, logicalS => stage.SampleBranchFrame(slot, logicalS + branchOffset));
        }

        // --- SelectionRoot（選択UI専用。ゲート通過後に消去する） ---
        BuildBranchRibbon(selectionRoot, stage, slot, forkStartS, endS, y + 0.045f, ribbonMat);

        var signS = forkStartS + 0.7f;
        var signFrame = stage.SampleBranchFrame(slot, signS);
        var signBasis = new Basis(signFrame.Tangent, Vector3.Up, signFrame.Lateral);
        var signPos = signFrame.Position + (signFrame.Lateral * -1.36f) + (Vector3.Up * (y + 1.12f));

        var signRoot = new Node3D
        {
            Name = $"Sign_{slot}",
            Position = signPos,
            Basis = signBasis,
        };
        selectionRoot.AddChild(signRoot);

        var post = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.11f, 1.15f, 0.11f) },
            MaterialOverride = paintMat,
            Position = new Vector3(0f, -0.58f, -0.05f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        signRoot.AddChild(post);

        var border = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.84f, 1.08f, 0.06f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0f, 0.16f, -0.03f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        signRoot.AddChild(border);

        var board = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.70f, 0.94f, 0.07f) },
            MaterialOverride = boardMat,
            Position = new Vector3(0f, 0.16f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        signRoot.AddChild(board);

        var tagLabel = CreateLabel3D(look.Tag, 32, look.Color.Lightened(0.35f), new Vector3(-0.12f, 0.45f, 0.045f));
        var titleLabel = CreateLabel3D(look.Name, 44, Colors.White, new Vector3(-0.12f, 0.16f, 0.045f));
        var effectLabel = CreateLabel3D(look.Effect, 24, new Color("dfe7f2"), new Vector3(-0.12f, -0.14f, 0.045f));
        var arrowLabel = CreateLabel3D("»", 72, look.Color.Lightened(0.4f), new Vector3(1.18f, 0.18f, 0.045f));
        signRoot.AddChild(tagLabel);
        signRoot.AddChild(titleLabel);
        signRoot.AddChild(effectLabel);
        signRoot.AddChild(arrowLabel);

        BuildPortalGate(selectionRoot, stage, slot, triggerS, y, accentMat, ribbonMat);

        _branches.Add(new BranchVisual
        {
            Slot = slot,
            Node = node,
            Color = look.Color,
            BranchRoot = branchRoot,
            SelectionRoot = selectionRoot,
            SignRoot = signRoot,
            AccentMaterial = accentMat,
            RibbonMaterial = ribbonMat,
            TitleLabel = titleLabel,
            ArrowLabel = arrowLabel,
            BaseSignPos = signPos,
            PrebuiltSpecial = prebuiltSpecial,
        });
    }

    /// <summary>分岐 <see cref="Path3D"/> に沿って曲がりながら伸びる地面デッキ／空中ブリッジ／足場・坂道を構築する。</summary>
    private void BuildBranchDeck(
        Node3D parent,
        Stage3D stage,
        int slot,
        float startS,
        float endS,
        float yStart,
        float yEnd,
        Material material,
        bool forceGroundDeck,
        MidSplitDef? midSplit = null,
        float branchOffset = 0f)
    {
        if (endS - startS < 0.2f)
        {
            return;
        }

        var isGround = forceGroundDeck;
        var stone = isGround || startS >= SanctuaryS;
        var palette = isGround ? (startS >= SanctuaryS ? SanctuaryFlags : Flags) : (stone ? SanctuaryFlags : Planks);
        var halfWidth = isGround ? GroundDeckHalfWidth : PlatformHalfWidth;
        var thickness = isGround ? 0.22f : PlatformThickness;
        var yOffset = isGround ? 0.015f : 0f;

        var rng = new Random(1013 + (slot * 97) + Mathf.RoundToInt(startS * 10f) + Mathf.RoundToInt(yStart * 13f));
        var b = new LowPolyMeshBuilder(2027 + (slot * 53) + Mathf.RoundToInt(startS * 7f)) { ValueJitter = 0.06f };
        var count = Mathf.Max(2, Mathf.RoundToInt((endS - startS) / (stone ? 0.9f : 0.55f)));

        for (var i = 0; i < count; i++)
        {
            var t0 = (float)i / count;
            var t1 = (i + 1f) / count;
            var s0 = Mathf.Lerp(startS, endS, t0) + (i > 0 ? 0.012f : 0f);
            var s1 = Mathf.Lerp(startS, endS, t1) - (i + 1 < count ? 0.012f : 0f);
            var y0 = Mathf.Lerp(yStart, yEnd, t0) + yOffset;
            var y1 = Mathf.Lerp(yStart, yEnd, t1) + yOffset;
            var f0 = ApplyMidSplitOffset(stage.SampleBranchFrame(slot, s0), s0 - branchOffset, y0 - yOffset, midSplit);
            var f1 = ApplyMidSplitOffset(stage.SampleBranchFrame(slot, s1), s1 - branchOffset, y1 - yOffset, midSplit);

            var color = palette[rng.Next(palette.Length)];
            var taper = stone && !isGround ? 0.14f : 0f;

            Vector3[] top =
            [
                f0.Position + (f0.Lateral * halfWidth) + (Vector3.Up * y0),
                f1.Position + (f1.Lateral * halfWidth) + (Vector3.Up * y1),
                f1.Position - (f1.Lateral * halfWidth) + (Vector3.Up * y1),
                f0.Position - (f0.Lateral * halfWidth) + (Vector3.Up * y0),
            ];
            Vector3[] bottom =
            [
                f0.Position + (f0.Lateral * (halfWidth - taper)) + (Vector3.Up * (y0 - thickness)),
                f1.Position + (f1.Lateral * (halfWidth - taper)) + (Vector3.Up * (y1 - thickness)),
                f1.Position - (f1.Lateral * (halfWidth - taper)) + (Vector3.Up * (y1 - thickness)),
                f0.Position - (f0.Lateral * (halfWidth - taper)) + (Vector3.Up * (y0 - thickness)),
            ];
            b.Loft([bottom, top], _ => color, capStart: true, capEnd: true);
        }

        if (!isGround)
        {
            var supportColor = stone ? SupportStone : SupportWood;
            var supportCount = Mathf.Max(2, Mathf.RoundToInt((endS - startS) / 3.4f));
            for (var i = 0; i <= supportCount; i++)
            {
                var t = (float)i / supportCount;
                var s = Mathf.Lerp(startS + 0.45f, endS - 0.45f, t);
                var y = Mathf.Lerp(yStart, yEnd, t);
                var height = y - thickness - _groundY;
                if (height > 0.35f)
                {
                    var f = ApplyMidSplitOffset(stage.SampleBranchFrame(slot, s), s - branchOffset, y, midSplit);
                    var basePos = f.Position - (f.Lateral * (halfWidth - 0.18f));
                    b.Box(basePos + (Vector3.Up * (_groundY + (height * 0.5f))), new Vector3(0.18f, height, 0.18f), supportColor);
                }
            }
        }

        var mesh = new MeshInstance3D
        {
            Name = isGround ? $"BranchGround_{slot}" : $"BranchPlatform_{slot}",
            Mesh = b.Build(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(mesh);
    }

    private LineFrame ApplyMidSplitOffset(LineFrame frame, float logicalS, float y, MidSplitDef? midSplit)
    {
        if (midSplit is not { } split || !split.ContainsS(logicalS))
        {
            return frame;
        }

        var heightWeight = Mathf.SmoothStep(0.05f, 1.65f, y - _groundY);
        var curveWeight = split.GetCurveWeight(logicalS) * heightWeight;
        if (curveWeight <= 0.0005f)
        {
            return frame;
        }

        return frame with { Position = frame.Position + (frame.Lateral * (split.UpperLateralOffset * curveWeight)) };
    }

    private static void BuildBranchRibbon(
        Node3D parent, Stage3D stage, int slot, float startS, float endS, float y, StandardMaterial3D material)
    {
        const int segments = 16;
        const float halfWidth = 0.62f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var lefts = new Vector3[segments + 1];
        var rights = new Vector3[segments + 1];
        for (var i = 0; i <= segments; i++)
        {
            var t = (float)i / segments;
            var s = Mathf.Lerp(startS, endS, t);
            var frame = stage.SampleBranchFrame(slot, s);
            var center = frame.Position + (Vector3.Up * y);
            lefts[i] = center - (frame.Lateral * halfWidth);
            rights[i] = center + (frame.Lateral * halfWidth);
        }

        for (var i = 0; i < segments; i++)
        {
            st.AddVertex(lefts[i]);
            st.AddVertex(rights[i]);
            st.AddVertex(rights[i + 1]);

            st.AddVertex(lefts[i]);
            st.AddVertex(rights[i + 1]);
            st.AddVertex(lefts[i + 1]);
        }

        st.GenerateNormals();
        var mesh = new MeshInstance3D
        {
            Name = $"BranchRibbon_{slot}",
            Mesh = st.Commit(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(mesh);
    }

    private static void BuildPortalGate(
        Node3D parent, Stage3D stage, int slot, float s, float y, StandardMaterial3D pillarMat, StandardMaterial3D curtainMat)
    {
        var frame = stage.SampleBranchFrame(slot, s);
        var gateRoot = new Node3D
        {
            Name = $"RouteGate_{slot}",
            Position = frame.Position + (Vector3.Up * y),
            Basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral),
        };
        parent.AddChild(gateRoot);

        const float gateHeight = 2.05f;
        const float halfDepth = 1.02f;

        foreach (var z in (ReadOnlySpan<float>)[-halfDepth, halfDepth])
        {
            var pillar = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.18f, gateHeight, 0.18f) },
                MaterialOverride = pillarMat,
                Position = new Vector3(0f, gateHeight * 0.5f, z),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            gateRoot.AddChild(pillar);
        }

        var beam = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.18f, (halfDepth * 2f) + 0.24f) },
            MaterialOverride = pillarMat,
            Position = new Vector3(0f, gateHeight, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        gateRoot.AddChild(beam);

        var curtain = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, gateHeight - 0.1f, halfDepth * 1.92f) },
            MaterialOverride = curtainMat,
            Position = new Vector3(0f, gateHeight * 0.5f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        gateRoot.AddChild(curtain);
    }

    private static Label3D CreateLabel3D(string text, int fontSize, Color color, Vector3 pos) => new()
    {
        Text = text,
        FontSize = fontSize,
        OutlineSize = 10,
        OutlineModulate = new Color(0f, 0f, 0f, 0.9f),
        Modulate = color,
        PixelSize = 0.0055f,
        Shaded = false,
        DoubleSided = true,
        Position = pos,
    };

    private void BuildBanner()
    {
        _bannerLayer = new CanvasLayer { Name = "RouteForkBanner", Layer = 12, Visible = false };
        AddChild(_bannerLayer);

        var style = MenuUi.CreateStyle(new Color(0.05f, 0.07f, 0.12f, 0.84f), MenuUi.Gold with { A = 0.85f }, 2, 10);
        style.ContentMarginLeft = 20f;
        style.ContentMarginRight = 20f;
        style.ContentMarginTop = 8f;
        style.ContentMarginBottom = 8f;

        _bannerPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _bannerPanel.AddThemeStyleboxOverride("panel", style);
        _bannerLayer.AddChild(_bannerPanel);
        _bannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _bannerPanel.GrowHorizontal = Control.GrowDirection.Both;
        _bannerPanel.OffsetTop = 52f;

        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 2);
        _bannerPanel.AddChild(rows);

        _bannerTitle = MenuUi.AddLabel(rows, "", 22, MenuUi.Gold, 6);
        _bannerTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _bannerSub = MenuUi.AddLabel(rows, "", 14, Colors.White, 4);
        _bannerSub.HorizontalAlignment = HorizontalAlignment.Center;
    }
}