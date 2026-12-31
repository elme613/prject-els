namespace Els.Sim;

/// <summary>取得済みカードの枚数。1種類4ビットずつ詰めた値型なので、代入だけで巻き戻せて、そのままキャッシュの鍵にもなる。</summary>
public readonly record struct UpgradeStackCounts(ulong Packed)
{
    private const int BitsPerCard = 4;
    private const int MaxCount = (1 << BitsPerCard) - 1;

    /// <summary>そのカードの取得枚数。</summary>
    public int this[UpgradeId id] => (int)(Packed >> Shift(id)) & MaxCount;

    /// <summary>全カードの合計枚数。</summary>
    public int Total
    {
        get
        {
            var total = 0;
            for (var rest = Packed; rest != 0; rest >>= BitsPerCard)
            {
                total += (int)(rest & MaxCount);
            }

            return total;
        }
    }

    /// <summary>1枚加えたもの。<see cref="UpgradeCardDef.MaxStacks"/> に達していれば変わらない。</summary>
    public UpgradeStackCounts Add(UpgradeId id) =>
        this[id] >= UpgradeCatalog.Get(id).MaxStacks ? this : new UpgradeStackCounts(Packed + (1UL << Shift(id)));

    private static int Shift(UpgradeId id) => (int)id * BitsPerCard;
}
