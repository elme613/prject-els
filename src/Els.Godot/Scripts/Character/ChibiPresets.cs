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
            LaceColor = new("e8502c"),
            GloveColor = new("47765f"),
        }),
        ("ネコ耳ボブ", new ChibiAppearance
        {
            Hat = HatStyle.CatBeanie,
            Hair = HairStyle.Bob,
            Outfit = OutfitStyle.HoodieShorts,
            Glove = GloveStyle.CompactGloves,
            Face = FaceStyle.Drowsy,
            SkinColor = new("d9a288"),
            HairColor = new("4b5b8e"),
            HatColor = new("ee7c88"),
            HatAccentColor = new("f8c0b6"),
            TopColor = new("eed7bf"),
            BottomColor = new("66718f"),
            ShoeColor = new("eee4d2"),
            ShoeAccentColor = new("9a90c6"),
            LaceColor = new("7d6bb8"),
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
            TopColor = new("78a5c8"),
            BottomColor = new("5d88ab"),
            ShoeColor = new("6299c6"),
            ShoeAccentColor = new("a5735c"),
            LaceColor = new("3f79b4"),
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
            ShoeColor = new("d95f56"),
            ShoeAccentColor = new("eddfca"),
            LaceColor = new("eeb03a"),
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
            TopColor = new("5f8f72"),
            BottomColor = new("efe3c8"),
            ShoeColor = new("4a7ca6"),
            ShoeAccentColor = new("62a39c"),
            LaceColor = new("ee9a34"),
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
            LaceColor = new("ee7663"),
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
        (new("eed7bf"), new("66718f")),
        (new("78a5c8"), new("5d88ab")),
        (new("c8464e"), new("f6d67e")),
        (new("5f8f72"), new("efe3c8")),
        (new("ec8076"), new("f4a598")),
        (new("a08bd2"), new("e9dff2")),
        (new("f2c14e"), new("7a5a4a")),
        (new("4a4e69"), new("d98c8c")),
        (new("f4a9b8"), new("fbe9e0")),
    ];

    /// <summary>靴の色。本体・靴底・靴紐をひと組で選ぶ。</summary>
    public static readonly (Color Shoe, Color Accent, Color Lace)[] ShoeColors =
    [
        (new("f28c2e"), new("64947f"), new("e8502c")),
        (new("9c8cd0"), new("cfc6e8"), new("6f5cae")),
        (new("6299c6"), new("a5735c"), new("3f79b4")),
        (new("d95f56"), new("eddfca"), new("eeb03a")),
        (new("4a7ca6"), new("62a39c"), new("ee9a34")),
        (new("f4d050"), new("6f6db0"), new("ee7663")),
        (new("6bb58a"), new("f3e3c4"), new("f2b84a")),
        (new("ee8aa8"), new("7c6a9c"), new("f6d04e")),
        (new("eee4d2"), new("9a90c6"), new("7d6bb8")),
        (new("555a78"), new("d7a857"), new("f08a3c")),
    ];
}
