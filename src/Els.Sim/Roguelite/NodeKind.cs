namespace Els.Sim;

/// <summary>ステージ1つの種類。</summary>
public enum NodeKind : byte
{
    /// <summary>通常の雑魚戦。</summary>
    Battle,

    /// <summary>X-3 の中型精鋭ボス。</summary>
    EliteBoss,

    /// <summary>X-4 の大型ボス。</summary>
    LargeBoss,

    /// <summary>8-4 の後に待つ、ステージギミック主軸の超大型ボス。</summary>
    AreaBoss,

    /// <summary>休憩。HPを回復する（仮）。</summary>
    Rest,

    /// <summary>イベント。シャードを得る（仮）。</summary>
    Event,

    /// <summary>ショップ。まだ何も起きない（仮）。</summary>
    Shop,
}

public static class NodeKindExtensions
{
    public static bool IsBoss(this NodeKind node) => node is NodeKind.EliteBoss or NodeKind.LargeBoss or NodeKind.AreaBoss;

    /// <summary>戦闘のない特殊ノードか。</summary>
    public static bool IsSpecial(this NodeKind node) => node is NodeKind.Rest or NodeKind.Event or NodeKind.Shop;
}
