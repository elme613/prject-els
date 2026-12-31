namespace Els.Sim;

/// <summary>
/// ライン上の足場または坂道。<paramref name="EndY"/> を省略すると水平足場になり、
/// <paramref name="Y"/> と異なる値を指定すると <paramref name="SStart"/> から <paramref name="SEnd"/> へ滑らかに傾斜する坂道になる。
/// <paramref name="IsOneWay"/> が false の足場は「↓で降りられない足場」を表す。
/// </summary>
public readonly record struct PlatformDef(float SStart, float SEnd, float Y, bool IsOneWay = true, float? EndY = null)
{
    public float YStart => Y;

    public float YEnd => EndY ?? Y;

    public bool IsSlope => MathF.Abs(YEnd - Y) > 0.001f;

    public float MinY => MathF.Min(YStart, YEnd);

    public float MaxY => MathF.Max(YStart, YEnd);

    public bool ContainsS(float s) => s >= SStart && s <= SEnd;

    /// <summary>位置 <paramref name="s"/> における足場上面の高さ。</summary>
    public float GetYAt(float s)
    {
        if (!IsSlope)
        {
            return Y;
        }

        var t = Math.Clamp((s - SStart) / (SEnd - SStart), 0f, 1f);
        return Y + ((YEnd - Y) * t);
    }

    /// <summary>坂道（スロープ）を作成する。</summary>
    public static PlatformDef Slope(float sStart, float sEnd, float yStart, float yEnd, bool isOneWay = true) =>
        new(sStart, sEnd, yStart, isOneWay, yEnd);
}