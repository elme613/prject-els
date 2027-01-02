using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ショップの操作バーとメニューで揃える、時間帯ごとの名前・説明・色。</summary>
/// <param name="Label">操作バーに出す、営業の様子。</param>
/// <param name="Title">メニューの見出し。</param>
internal readonly record struct ShopLook(string Label, string Title, string Guide, Color Color)
{
    public static ShopLook Get(ShopTimeOfDay time) => time switch
    {
        ShopTimeOfDay.Evening => new(
            "夕方のセール", $"夕暮れセール  全品 {100 - ShopCatalog.GetPricePercent(time)}% OFF", "日が沈むまでの大安売り。すべての商品が割引価格です", new Color("ff9a4a")),
        ShopTimeOfDay.Night => new(
            "夜の闇市", "真夜中の闇市", "値は張るが、Rare / Epic のカード・一括スキル強化・強化済みのスキルが並ぶ", new Color("a98bff")),
        _ => new("昼の営業中", "旅商人の店", "カード・スキル強化・回復を、通常価格で取り揃えています", new Color("ffc24a")),
    };
}
