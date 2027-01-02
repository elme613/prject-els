namespace Els.Sim;

/// <summary>ステージ1つの種類。</summary>
public enum NodeKind : byte
{
    /// <summary>通常の雑魚戦。</summary>
    Battle,

    /// <summary>X-2〜X-7 の分岐に現れる中型精鋭ボス。</summary>
    EliteBoss,

    /// <summary>X-8 の大型ボス。</summary>
    LargeBoss,

    /// <summary>3-8 の後に待つ、ステージギミック主軸の超大型ボス。</summary>
    AreaBoss,

    /// <summary>休憩。回復・転職・スキル強化から1つを選べる。</summary>
    Rest,

    /// <summary>イベント。シャードを得る（仮）。</summary>
    Event,

    /// <summary>ショップ。コインを払って、カード・スキル強化・回復を買える。品揃えは <see cref="ShopCatalog"/>。</summary>
    Shop,
}

public static class NodeKindExtensions
{
    public static bool IsBoss(this NodeKind node) => node is NodeKind.EliteBoss or NodeKind.LargeBoss or NodeKind.AreaBoss;

    /// <summary>戦闘のない特殊ノードか。</summary>
    public static bool IsSpecial(this NodeKind node) => node is NodeKind.Rest or NodeKind.Event or NodeKind.Shop;
}
