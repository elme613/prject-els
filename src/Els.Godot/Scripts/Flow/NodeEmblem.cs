using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ルート分岐と特殊ノードの画面で揃える、行き先の種類ごとの名前・説明・色。</summary>
/// <param name="Effect">そのノードで起きること。</param>
/// <param name="IsDummy">中身がまだ仮のものか。</param>
internal readonly record struct NodeLook(string Name, string Tag, string Description, string Effect, Color Color, bool IsDummy)
{
    public static NodeLook Get(NodeKind node) => node switch
    {
        NodeKind.EliteBoss => new(
            "精鋭戦", "ELITE", "手強い精鋭ボスと群れが\n待ち構える難所", $"突破時 HP {RunRules.EliteClearHealPercent}% 回復", new Color("ffb35a"), false),
        NodeKind.Rest => new(
            "休憩マップ", "REST", "焚き火を囲んで\nひと息つける野営地", $"HP {RunRules.RestHealPercent}% 回復", new Color("6fd58a"), true),
        NodeKind.Event => new(
            "イベントマップ", "EVENT", "遺跡の奥で\n何かが待っている", $"遺跡シャード +{RunRules.EventShards}", new Color("b98aff"), true),
        NodeKind.Shop => new(
            "ショップ", "SHOP", "旅の商人が\n荷を広げている", "品揃え準備中", new Color("ffc24a"), true),
        _ => new(
            "戦闘エリア", "BATTLE", "敵の群れを突破する\n通常戦", "撃破数に応じてシャードを稼ぐ", new Color("ff7a5c"), false),
    };
}

/// <summary>行き先の種類を示す、線と面だけで描いた紋章。</summary>
public partial class NodeEmblem : Control
{
    public NodeKind Node { get; init; }

    public override void _Draw()
    {
        var tint = NodeLook.Get(Node).Color;
        var center = Size * 0.5f;
        DrawCircle(center, 50f, tint with { A = 0.18f });
        DrawCircle(center, 45f, tint.Darkened(0.62f));
        DrawArc(center, 45f, 0f, Mathf.Tau, 48, tint, 2.5f, antialiased: true);
        DrawSetTransform(center);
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
                    DrawSetTransform(center, side * Mathf.Pi * 0.25f);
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
