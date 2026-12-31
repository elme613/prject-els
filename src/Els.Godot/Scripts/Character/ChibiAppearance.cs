using System;
using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.Character;

public enum HatStyle
{
    BunnyHood,
    CatBeanie,
    Beret,
    BearHood,
    PomBeanie,
    Mushroom,
    None,
    Crown,
    Witch,
    Halo,
}

public enum HairStyle
{
    TwinTails,
    Bob,
    TwinBraids,
    TwinBuns,
    Short,
}

public enum OutfitStyle
{
    FlareDress,
    HoodieShorts,
    PleatedSkirt,
    CardiganShorts,
    MageCloak,
}

public enum GloveStyle
{
    BigMittens,
    CompactGloves,
    BareHands,
}

public enum FaceStyle
{
    Drowsy,
    Wide,
    Cute,
    Gentle,
}

/// <summary>武器の見た目。どの武器種にも同じ配色で反映する。値は保存と通信に使うので、並びを変えない。</summary>
public enum WeaponSkin : byte
{
    Default,
    Crystal,
    Flame,
    Gold,
}

/// <summary>表情。戦闘の状態に合わせて <see cref="ChibiRig3D"/> が切り替える。</summary>
public enum FaceExpression
{
    Normal,
    Blink,
    Action,
    Hurt,
}

/// <summary>着せ替えの設定一式。<c>with</c> で一部だけ変えた設定を作り、<see cref="ChibiRig3D.ApplyAppearance"/> へ渡す。</summary>
public sealed record ChibiAppearance
{
    public HatStyle Hat { get; init; }
    public HairStyle Hair { get; init; }
    public OutfitStyle Outfit { get; init; }
    public GloveStyle Glove { get; init; }
    public FaceStyle Face { get; init; }
    public WeaponSkin WeaponSkin { get; init; }

    public Color SkinColor { get; init; }
    public Color HairColor { get; init; }
    public Color HatColor { get; init; }
    public Color HatAccentColor { get; init; }
    public Color TopColor { get; init; }
    public Color BottomColor { get; init; }
    public Color ShoeColor { get; init; }

    /// <summary>靴底と、足首のくしゅくしゅソックスの色。</summary>
    public Color ShoeAccentColor { get; init; }

    /// <summary>靴紐・靴底のライン・ベルトに使う差し色。</summary>
    public Color LaceColor { get; init; }

    public Color GloveColor { get; init; }

    /// <summary>
    /// ランダムな見た目を作る。1つの基準色相から補色・類似色を割り振り、部位ごとに彩度と明度の範囲を絞ることで、
    /// どの組み合わせでも色がまとまるようにする。
    /// </summary>
    /// <param name="meta">レアパーツの解放状況。null なら、最初から使えるパーツだけで作る。</param>
    public static ChibiAppearance CreateRandom(Random rng, MetaProgress? meta = null)
    {
        var unlocks = meta?.Unlocks ?? default;
        var baseHue = rng.NextSingle();

        // 帽子・服・靴に割り振る色相のずれ。補色寄り・三色配色・類似色のどれか。
        ReadOnlySpan<Vector3> schemes =
        [
            new(0f, 0.5f, 0.08f), new(0f, 0.42f, 0.58f), new(0f, 0.33f, 0.67f), new(0f, 0.07f, 0.52f), new(0f, 0.55f, 0.92f),
        ];
        var scheme = schemes[rng.Next(schemes.Length)];
        var direction = rng.Next(2) == 0 ? 1f : -1f;

        var hat = Tone(baseHue + scheme.X, 0.34f, 0.56f, 0.72f, 0.92f);
        var cream = Tone(0.11f, 0.08f, 0.18f, 0.93f, 0.98f);
        var top = rng.Next(5) == 0 ? cream : Tone(baseHue + (direction * scheme.Y), 0.34f, 0.56f, 0.62f, 0.9f);
        var shoe = Tone(baseHue + (direction * scheme.Z), 0.5f, 0.72f, 0.8f, 0.95f);

        // ボトムスは、デニム・生成り・服の濃淡違いのどれか。柄がうるさくならないよう彩度を抑える。
        var bottom = rng.Next(3) switch
        {
            0 => Tone(0.6f, 0.3f, 0.48f, 0.55f, 0.88f),
            1 => Tone(0.12f, 0.14f, 0.34f, 0.88f, 0.96f),
            _ => Tone(baseHue + (direction * scheme.Y) + 0.03f, 0.22f, 0.4f, 0.8f, 0.94f),
        };

        // 髪は帽子と色相が近いと一体に見えるため、離れた色が出るまで選び直す。
        var palettes = ChibiPresets.HairColors;
        var hair = palettes[rng.Next(palettes.Length)];
        for (var attempt = 0; attempt < 8 && IsTooClose(hair, hat); attempt++)
        {
            hair = palettes[rng.Next(palettes.Length)];
        }

        return new ChibiAppearance
        {
            Hat = PickUnlocked<HatStyle>(CosmeticUnlocks.Find),
            Hair = Pick<HairStyle>(),
            Outfit = PickUnlocked<OutfitStyle>(CosmeticUnlocks.Find),
            Glove = Pick<GloveStyle>(),
            Face = Pick<FaceStyle>(),
            WeaponSkin = PickUnlocked<WeaponSkin>(CosmeticUnlocks.Find),
            SkinColor = ChibiPresets.SkinColors[rng.Next(ChibiPresets.SkinColors.Length)],
            HairColor = hair,
            HatColor = hat,
            HatAccentColor = rng.Next(2) == 0 ? cream : Tone(hat.H + 0.03f, 0.16f, 0.26f, 0.92f, 0.98f),
            TopColor = top,
            BottomColor = bottom,
            ShoeColor = shoe,
            ShoeAccentColor = rng.Next(3) == 0 ? cream : Tone(shoe.H + 0.4f, 0.2f, 0.42f, 0.55f, 0.85f),
            LaceColor = Tone(shoe.H + (rng.Next(2) == 0 ? 0.08f : -0.08f), 0.62f, 0.8f, 0.86f, 0.96f),
            GloveColor = Tone(rng.Next(2) == 0 ? hat.H : shoe.H + 0.45f, 0.35f, 0.55f, 0.45f, 0.7f),
        };

        T Pick<T>()
            where T : struct, Enum => PickUnlocked<T>(_ => null);

        T PickUnlocked<T>(Func<T, UnlockId?> find)
            where T : struct, Enum
        {
            var values = Enum.GetValues<T>().Where(value => find(value) is not { } id || unlocks.Contains(id)).ToArray();
            return values[rng.Next(values.Length)];
        }

        Color Tone(float hue, float minS, float maxS, float minV, float maxV)
        {
            hue = Mathf.PosMod(hue + ((rng.NextSingle() - 0.5f) * 0.03f), 1f);

            // 黄緑〜緑と紫〜赤紫は、同じ彩度でも蛍光色のように浮くので抑える。
            var vivid = hue is (> 0.2f and < 0.46f) or (> 0.72f and < 0.93f);
            return Color.FromHsv(
                hue, Mathf.Lerp(minS, maxS, rng.NextSingle()) * (vivid ? 0.7f : 1f), Mathf.Lerp(minV, maxV, rng.NextSingle()) * (vivid ? 0.93f : 1f));
        }
    }

    /// <summary>帽子と髪の見分けが付かないほど近い色か。</summary>
    private static bool IsTooClose(Color a, Color b)
    {
        var difference = new Vector3(a.R - b.R, a.G - b.G, a.B - b.B);
        return difference.Length() < 0.36f;
    }
}
