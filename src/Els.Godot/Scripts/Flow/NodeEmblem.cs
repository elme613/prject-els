using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ルート分岐と特殊ノードの画面で揃える、行き先の種類ごとの名前・説明・色。</summary>
/// <param name="ShortName">マップのノードに添える、短い名前。</param>
/// <param name="Meaning">凡例に添える、ひとことの説明。</param>
/// <param name="Effect">そのノードで起きること。</param>
/// <param name="IsDummy">中身がまだ仮のものか。</param>
internal readonly record struct NodeLook(
    string Name, string ShortName, string Tag, string Meaning, string Description, string Effect, Color Color, bool IsDummy)
{
    public static NodeLook Get(NodeKind node) => node switch
    {
        NodeKind.EliteBoss => new(
            "精鋭戦", "精鋭", "ELITE", "手強い敵、突破で回復", "手強い精鋭ボスと群れが\n待ち構える難所", $"突破時 HP {RunRules.EliteClearHealPercent}% 回復\n強化カードを1枚獲得", new Color("ffb35a"), false),
        NodeKind.LargeBoss => new(
            "大型ボス", "大型ボス", "LARGE BOSS", "チャプターの主", "チャプターの最奥を守る\n古代の巨大騎士", "突破時 強化カードを1枚獲得", new Color("ff5a5f"), false),
        NodeKind.AreaBoss => new(
            "エリアボス", "AREA BOSS", "AREA BOSS", "ワールド最後の敵", "遺跡の最深部で目覚めた\n超大型の巨像", "撃破でワールドクリア", new Color("ff4fa0"), false),
        NodeKind.Rest => new(
            "休憩マップ", "休憩", "REST", "回復・転職・スキル強化", "焚き火を囲んで\nひと息つける夜の野営地", "全回復 / 転職 / スキル強化\n（いずれか1つ）", new Color("6fd58a"), false),
        NodeKind.Event => new(
            "イベントマップ", "イベント", "EVENT", "シャードを獲得", "遺跡の奥で\n何かが待っている", $"遺跡シャード +{RunRules.EventShards}", new Color("b98aff"), true),
        NodeKind.Shop => new(
            "ショップ", "ショップ", "SHOP", "コインで買い物", "フードの商人が\n荷を広げている", "カード / スキル強化 / 回復を購入\n（時間帯で品揃えと価格が変化）", new Color("ffc24a"), false),
        _ => new(
            "戦闘エリア", "戦闘", "BATTLE", "敵の群れを突破", "敵の群れを突破する\n通常戦", "突破時 強化カードを1枚獲得", new Color("ff7a5c"), false),
    };
}

/// <summary>行き先の種類を示す、線と面だけで描いた紋章。</summary>
public partial class NodeEmblem : Control
{
    /// <summary>もとの絵の、縁の光まで含めた半径。</summary>
    private const float BaseRadius = 50f;

    public NodeKind Node { get; init; }

    /// <summary>縁の光まで含めた半径。</summary>
    public float Radius { get; init; } = BaseRadius;

    public override void _Draw()
    {
        var tint = NodeLook.Get(Node).Color;
        var center = Size * 0.5f;
        var scale = Vector2.One * (Radius / BaseRadius);
        DrawSetTransform(center, 0f, scale);
        DrawCircle(Vector2.Zero, BaseRadius, tint with { A = 0.18f });
        DrawCircle(Vector2.Zero, 45f, tint.Darkened(0.62f));
        DrawArc(Vector2.Zero, 45f, 0f, Mathf.Tau, 48, tint, 2.5f, antialiased: true);
        var ink = Colors.White;
        var accent = tint.Lightened(0.35f);
        switch (Node)
        {
            case NodeKind.EliteBoss:
                // 王冠を戴く大剣（精鋭の印）。
                Fill(accent, (-22, -26), (-14, -8), (-4, -22), (4, -22), (14, -8), (22, -26), (18, -2), (-18, -2));
                Fill(ink, (0, -14), (6, -4), (5, 16), (-5, 16), (-6, -4));
                Fill(tint, (-14, 15), (14, 15), (14, 21), (-14, 21));
                Fill(ink, (-4, 21), (4, 21), (4, 31), (-4, 31));
                break;
            case NodeKind.LargeBoss:
                // 角の生えた兜。
                Fill(accent, (-15, -12), (-27, -16), (-33, -32), (-20, -25), (-9, -23));
                Fill(accent, (15, -12), (27, -16), (33, -32), (20, -25), (9, -23));
                Fill(ink, (-17, -14), (-8, -25), (8, -25), (17, -14), (18, 8), (10, 26), (-10, 26), (-18, 8));
                Fill(tint.Darkened(0.7f), (-13, -5), (-3, 0), (-3, 6), (-13, 3));
                Fill(tint.Darkened(0.7f), (13, -5), (3, 0), (3, 6), (13, 3));
                Fill(tint, (-2, 9), (2, 9), (2, 26), (-2, 26));
                break;
            case NodeKind.AreaBoss:
                // 単眼のコアを抱く巨像と、その背の光輪。
                foreach (var ray in (ReadOnlySpan<float>)[-1.2f, -0.6f, 0f, 0.6f, 1.2f])
                {
                    DrawSetTransform(center, ray, scale);
                    Fill(accent, (-5, -25), (0, -41), (5, -25));
                }

                DrawSetTransform(center, 0f, scale);
                Fill(ink, (-12, -24), (12, -24), (22, -12), (26, 10), (16, 28), (-16, 28), (-26, 10), (-22, -12));
                Fill(tint.Darkened(0.72f), (-17, -3), (0, -13), (17, -3), (0, 8));
                DrawCircle(new Vector2(0f, -3f), 6f, tint);
                DrawCircle(new Vector2(0f, -3f), 2.5f, ink);
                Fill(tint, (-11, 14), (11, 14), (8, 19), (-8, 19));
                break;
            case NodeKind.Rest:
                // 焚き火。
                Fill(new Color("ff9a3c"), (0, -30), (10, -12), (17, 2), (12, 15), (-12, 15), (-17, 2), (-9, -10));
                Fill(new Color("ffe28a"), (1, -10), (8, 4), (5, 14), (-6, 14), (-8, 4));
                Fill(ink, (-25, 25), (23, 14), (25, 19), (-23, 30));
                Fill(accent, (25, 25), (-23, 14), (-25, 19), (23, 30));
                break;
            case NodeKind.Event:
                // 「？」の刻まれた石板。
                Fill(accent, (-20, -30), (20, -30), (25, -22), (25, 28), (-25, 28), (-25, -22));
                DrawArc(new Vector2(0f, -10f), 10f, -Mathf.Pi, Mathf.Pi * 0.42f, 20, tint.Darkened(0.65f), 6f, antialiased: true);
                DrawLine(new Vector2(3f, -1f), new Vector2(0f, 9f), tint.Darkened(0.65f), 6f, antialiased: true);
                DrawCircle(new Vector2(0f, 18f), 4f, tint.Darkened(0.65f));
                break;
            case NodeKind.Shop:
                // 口を絞った金袋。
                Fill(accent, (-9, -14), (9, -14), (24, 8), (22, 24), (10, 30), (-10, 30), (-22, 24), (-24, 8));
                Fill(ink, (-14, -29), (-5, -24), (0, -30), (5, -24), (14, -29), (9, -16), (-9, -16));
                DrawCircle(new Vector2(0f, 10f), 11f, tint.Darkened(0.45f));
                DrawArc(new Vector2(0f, 10f), 11f, 0f, Mathf.Tau, 24, ink, 2f, antialiased: true);
                break;
            default:
                // 交差した2本の剣。
                foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
                {
                    DrawSetTransform(center, side * Mathf.Pi * 0.25f, scale);
                    Fill(side < 0f ? accent : ink, (0, -36), (5, -27), (4, 12), (-4, 12), (-5, -27));
                    Fill(tint, (-12, 12), (12, 12), (12, 17), (-12, 17));
                    Fill(ink, (-3, 17), (3, 17), (3, 29), (-3, 29));
                }

                break;
        }

        DrawSetTransform(Vector2.Zero);
    }

    private void Fill(Color color, params ReadOnlySpan<(float X, float Y)> points)
    {
        var polygon = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            polygon[i] = new Vector2(points[i].X, points[i].Y);
        }

        DrawColoredPolygon(polygon, color);
    }
}
