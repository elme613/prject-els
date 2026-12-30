using Godot;

namespace Els.Game.Character;

/// <summary>最初から用意する6人のキャラと、着せ替えUI・ランダム生成で選べる色。</summary>
public static class ChibiPresets
{
    public static readonly (string Name, ChibiAppearance Appearance)[] All =
    [
        ("ウサ耳ツインテ", new ChibiAppearance
        {
            Hat = HatStyle.BunnyHood,
            Hair = HairStyle.TwinTails,
            Outfit = OutfitStyle.CardiganShorts,
            Glove = GloveStyle.BigMittens,
            Face = FaceStyle.Drowsy,
            SkinColor = new("e6ae90"),
            HairColor = new("f7b933"),
            HatColor = new("72b4c4"),
            HatAccentColor = new("b4dcd8"),
            TopColor = new("3b6464"),
            BottomColor = new("86ace8"),
            ShoeColor = new("f28c2e"),
            ShoeAccentColor = new("64947f"),
            GloveColor = new("47765f"),
        }),
        ("ネコ耳ボブ", new ChibiAppearance
        {
            Hat = HatStyle.CatBeanie,
            Hair = HairStyle.Bob,
            Outfit = OutfitStyle.HoodieShorts,
            Glove = GloveStyle.BigMittens,
            Face = FaceStyle.Drowsy,
            SkinColor = new("d9a288"),
            HairColor = new("4b5b8e"),
            HatColor = new("ee7c88"),
            HatAccentColor = new("f8c0b6"),
            TopColor = new("f5eadc"),
            BottomColor = new("66718f"),
            ShoeColor = new("9c8cd0"),
            ShoeAccentColor = new("cfc6e8"),
            GloveColor = new("746db0"),
        }),
        ("ベレー三つ編み", new ChibiAppearance
        {
            Hat = HatStyle.Beret,
            Hair = HairStyle.TwinBraids,
            Outfit = OutfitStyle.FlareDress,
            Glove = GloveStyle.BareHands,
            Face = FaceStyle.Gentle,
            SkinColor = new("f7d0bc"),
            HairColor = new("f3eadb"),
            HatColor = new("e4b045"),
            HatAccentColor = new("d58a2a"),
            TopColor = new("7bb1dc"),
            BottomColor = new("5f8fc0"),
            ShoeColor = new("4d8bc6"),
            ShoeAccentColor = new("a5735c"),
            GloveColor = new("f3eadb"),
        }),
        ("クマ耳お団子", new ChibiAppearance
        {
            Hat = HatStyle.BearHood,
            Hair = HairStyle.TwinBuns,
            Outfit = OutfitStyle.PleatedSkirt,
            Glove = GloveStyle.CompactGloves,
            Face = FaceStyle.Wide,
            SkinColor = new("f5c4ac"),
            HairColor = new("f58ea6"),
            HatColor = new("6f9f74"),
            HatAccentColor = new("f5e8d6"),
            TopColor = new("c8464e"),
            BottomColor = new("f6d67e"),
            ShoeColor = new("e0524a"),
            ShoeAccentColor = new("eddfca"),
            GloveColor = new("b8454c"),
        }),
        ("ニットお団子", new ChibiAppearance
        {
            Hat = HatStyle.PomBeanie,
            Hair = HairStyle.TwinBuns,
            Outfit = OutfitStyle.HoodieShorts,
            Glove = GloveStyle.CompactGloves,
            Face = FaceStyle.Cute,
            SkinColor = new("a2674e"),
            HairColor = new("a34f2f"),
            HatColor = new("f5e9d3"),
            HatAccentColor = new("e6b072"),
            TopColor = new("4d8766"),
            BottomColor = new("efe3c8"),
            ShoeColor = new("3d75a8"),
            ShoeAccentColor = new("62a39c"),
            GloveColor = new("4f938c"),
        }),
        ("キノコボブ", new ChibiAppearance
        {
            Hat = HatStyle.Mushroom,
            Hair = HairStyle.Bob,
            Outfit = OutfitStyle.FlareDress,
            Glove = GloveStyle.BigMittens,
            Face = FaceStyle.Drowsy,
            SkinColor = new("e3ab90"),
            HairColor = new("66cba6"),
            HatColor = new("9484d2"),
            HatAccentColor = new("f7eedb"),
            TopColor = new("ec8076"),
            BottomColor = new("f4a598"),
            ShoeColor = new("f4d050"),
            ShoeAccentColor = new("6f6db0"),
            GloveColor = new("545092"),
        }),
    ];

    public static ChibiAppearance Default => All[0].Appearance;

    public static readonly Color[] SkinColors =
        [new("fadccb"), new("f7d0bc"), new("f0bda2"), new("e6ae90"), new("d9a288"), new("bf8264"), new("a2674e"), new("7d4b3a")];

    public static readonly Color[] HairColors =
        [new("f7b933"), new("f3eadb"), new("f58ea6"), new("a34f2f"), new("66cba6"), new("4b5b8e"), new("7fb8e0"), new("a98bd6"), new("5a4038"), new("e8683f")];

    /// <summary>服の色。上下をひと組で選ぶ。</summary>
    public static readonly (Color Top, Color Bottom)[] OutfitColors =
    [
        (new("3b6464"), new("86ace8")),
        (new("f5eadc"), new("66718f")),
        (new("7bb1dc"), new("5f8fc0")),
        (new("c8464e"), new("f6d67e")),
        (new("4d8766"), new("efe3c8")),
        (new("ec8076"), new("f4a598")),
        (new("a08bd2"), new("e9dff2")),
        (new("f2c14e"), new("7a5a4a")),
        (new("4a4e69"), new("d98c8c")),
        (new("f4a9b8"), new("fbe9e0")),
    ];

    /// <summary>靴の色。本体と靴底をひと組で選ぶ。</summary>
    public static readonly (Color Shoe, Color Accent)[] ShoeColors =
    [
        (new("f28c2e"), new("64947f")),
        (new("9c8cd0"), new("cfc6e8")),
        (new("4d8bc6"), new("a5735c")),
        (new("e0524a"), new("eddfca")),
        (new("3d75a8"), new("62a39c")),
        (new("f4d050"), new("6f6db0")),
        (new("6bb58a"), new("f3e3c4")),
        (new("ee8aa8"), new("7c6a9c")),
        (new("f4ead8"), new("c98a5e")),
        (new("555a78"), new("d7a857")),
    ];
}
