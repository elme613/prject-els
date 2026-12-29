namespace Els.Sim;

/// <summary>
/// ライン上の水平な足場。<paramref name="IsOneWay"/> が false の足場は「↓で降りられない足場」を表す
/// （Phase 1 では側面・下面の衝突は扱わず、どちらの種類も下からは通過できる）。
/// </summary>
public readonly record struct PlatformDef(float SStart, float SEnd, float Y, bool IsOneWay = true)
{
    public bool ContainsS(float s) => s >= SStart && s <= SEnd;
}
