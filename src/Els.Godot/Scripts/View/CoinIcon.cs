using Godot;

namespace Els.Game.View;

/// <summary>ラン限定コインの、金色の硬貨のマーク。描画領域の中央に、収まる大きさで描く。</summary>
public partial class CoinIcon : Control
{
    /// <summary>コインの枚数を出す文字の色。</summary>
    internal static readonly Color TextColor = new("ffe08a");

    private static readonly Color Rim = new("a8660f");
    private static readonly Color Edge = new("ffe9a0");
    private static readonly Color Face = new("f5b92e");

    /// <param name="diameter">硬貨の直径。</param>
    public static CoinIcon Create(float diameter) => new()
    {
        Name = "Coin", CustomMinimumSize = new Vector2(diameter, diameter), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
    };

    public override void _Draw()
    {
        var center = Size * 0.5f;
        var radius = Mathf.Min(Size.X, Size.Y) * 0.5f;
        DrawCircle(center, radius, Rim, filled: true, antialiased: true);
        DrawCircle(center, radius * 0.88f, Edge, filled: true, antialiased: true);
        DrawCircle(center, radius * 0.72f, Face, filled: true, antialiased: true);
        HudStyle.FillDiamond(this, center, new Vector2(radius * 0.26f, radius * 0.44f), Rim);
    }
}
