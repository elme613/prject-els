namespace Els.Sim;

/// <summary>地面の折れ線の頂点。隣り合う頂点の間は直線でつなぐ。</summary>
public readonly record struct GroundPoint(float S, float Y)
{
    /// <summary>折れ線の、位置 <paramref name="s"/> における高さ。範囲外は端の高さ、頂点がなければ <paramref name="fallbackY"/>。</summary>
    public static float Sample(ReadOnlySpan<GroundPoint> points, float s, float fallbackY)
    {
        if (points.IsEmpty)
        {
            return fallbackY;
        }

        if (s <= points[0].S)
        {
            return points[0].Y;
        }

        for (var i = 1; i < points.Length; i++)
        {
            var b = points[i];
            if (s < b.S)
            {
                var a = points[i - 1];
                return a.Y + ((b.Y - a.Y) * ((s - a.S) / (b.S - a.S)));
            }
        }

        return points[^1].Y;
    }
}
