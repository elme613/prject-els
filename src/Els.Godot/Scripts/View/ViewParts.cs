using System.Collections.Generic;
using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>仮モデルの組み立てと演出計算で、各Viewが共有する小さな部品。</summary>
internal static class ViewParts
{
    /// <summary>プレイヤー番号ごとの目印の色。頭上の名前・HPバー・ロビーで揃える。</summary>
    private static readonly Color[] PlayerColors = [new("5cb8ff"), new("ff8a6a"), new("8fe07a"), new("e0a0ff")];

    public static Color GetPlayerColor(int playerIndex) => PlayerColors[playerIndex % PlayerColors.Length];

    /// <summary>「P1 (名前)」の形の表示名。長い名前は途中で省く。</summary>
    public static string GetPlayerTitle(int playerIndex, string name)
    {
        const int maxLength = 12;
        var runes = name.EnumerateRunes().ToArray();
        return $"P{playerIndex + 1} ({(runes.Length > maxLength ? $"{string.Concat(runes.Take(maxLength))}…" : name)})";
    }

    /// <summary>フレームレートに依存しない指数補間の係数。</summary>
    public static float Damp(float sharpness, float delta) => 1f - Mathf.Exp(-sharpness * delta);

    /// <summary>+s 向きのルートを基準に、左右を向きつつ顔をカメラ側へ見せるヨー角（ラジアン）。</summary>
    public static float GetFacingYaw(int facing, float towardCameraDegrees)
    {
        // カメラは -90° の方向にある。
        var towardCamera = Mathf.DegToRad(towardCameraDegrees);
        return facing < 0 ? towardCamera - Mathf.Pi : -towardCamera;
    }

    /// <summary>ヒットストップ中の微振動。ルート基準で前後(Z)へ揺らす。</summary>
    public static Vector3 GetHitstopShake(in FighterState state, float amplitude) => state.HitstopTimer > 0
        ? Vector3.Forward * (Mathf.Sin(Time.GetTicksMsec() * 0.11f) * amplitude * Mathf.Min(0.6f + (state.HitstopTimer * 0.1f), 1.4f))
        : Vector3.Zero;

    /// <summary>縦の円に沿って振る武器の姿勢。武器のモデルは刃が -Y、柄が +Y。</summary>
    /// <param name="angle">正面を0、真上を90°とする刃の角度（ラジアン）。</param>
    /// <param name="center">振る円の中心（肩）。</param>
    /// <param name="handRadius">肩から手までの距離。</param>
    /// <param name="gripY">モデルの原点から握り位置までの高さ。</param>
    public static Transform3D GetSwungWeapon(
        float angle, float rollDegrees, Vector3 center, float handRadius, float gripY, float scale, out Vector3 hand, out Vector3 blade)
    {
        var plane = new Basis(Vector3.Forward, Mathf.DegToRad(rollDegrees));
        blade = plane * new Vector3(0f, Mathf.Sin(angle), -Mathf.Cos(angle));
        var edge = plane * new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
        hand = center + (blade * handRadius);
        var basis = new Basis(edge, -blade, edge.Cross(-blade));
        return new Transform3D(basis.Scaled(Vector3.One * scale), hand + (blade * (gripY * scale)));
    }

    public static string GetWeaponName(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Bow => "アーチャー",
        WeaponKind.Staff => "メイジ",
        _ => "ナイト",
    };

    /// <summary>職業の持ち味の、1行の説明。</summary>
    public static string DescribeWeapon(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Bow => "弓で離れて戦う遠距離職。空中でも素早く撃て、貫通する矢で敵をまとめて射抜く。",
        WeaponKind.Staff => "杖でMPを溜めて大火力を放つ魔法職。瞬間移動で間合いを自在に操る。",
        _ => "大剣で広い範囲を薙ぎ払う近接職。重い一撃とスーパーアーマーで正面から押し切る。",
    };

    /// <summary>職業の組み合わせで加わる補正のうち、効果のあるものだけを並べる。</summary>
    public static IEnumerable<(string Name, string Value)> DescribeDualClass(DualClassDef def)
    {
        if (def.BonusMaxHp != 0)
        {
            yield return ("最大HP", $"+{def.BonusMaxHp}");
        }

        foreach (var (name, scale) in ((string, float)[])
        [
            ("与ダメージ", def.DamageMultiplier), ("スキルダメージ", def.SkillDamageMultiplier), ("スキルCD", def.CooldownMultiplier),
            ("MP獲得量", def.MpGainMultiplier), ("移動速度", def.MoveSpeedMultiplier), ("被ダメージ", def.DamageTakenMultiplier),
        ])
        {
            if (scale != 1f)
            {
                yield return (name, $"{(scale - 1f) * 100f:+0;-0}%");
            }
        }

        if (def.BonusMpRegen != 0f)
        {
            yield return ("MP自然回復", $"+{def.BonusMpRegen:0.#}/秒");
        }
    }

    /// <summary>強化カードの希少度の色。Common は銀、Rare は青、Epic は金がかった紫。</summary>
    public static Color GetRarityColor(UpgradeRarity rarity) => rarity switch
    {
        UpgradeRarity.Rare => new Color("4aa8ff"),
        UpgradeRarity.Epic => new Color("c77bff"),
        _ => new Color("c3cfdc"),
    };

    /// <summary>HUDのパネルに共通の、半透明の角丸背景。</summary>
    public static StyleBoxFlat CreatePanelStyle() => new()
    {
        BgColor = new Color(0.05f, 0.07f, 0.1f, 0.6f),
        ContentMarginLeft = 12f,
        ContentMarginRight = 12f,
        ContentMarginTop = 8f,
        ContentMarginBottom = 8f,
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomLeft = 6,
        CornerRadiusBottomRight = 6,
    };

    public static StandardMaterial3D CreateMaterial(string color, float metallic = 0f) => new()
    {
        AlbedoColor = new Color(color),
        Roughness = 0.45f,
        Metallic = metallic,
    };

    /// <summary>頂点カラーで色と透明度を付ける、加算合成の発光マテリアル。明るさを1より大きくして、グローのしきい値を超えさせる。</summary>
    public static StandardMaterial3D CreateGlowMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
        AlbedoColor = new Color(1.35f, 1.35f, 1.35f, 1f),
    };

    /// <summary>
    /// 何も塗らず奥行きだけを書く面。半透明の表示は奥行きを残さないので、そのままでは背景と一緒に被写界深度でぼける。
    /// これを同じ位置に重ねて、ゲージや文字にピントを合わせる。
    /// </summary>
    public static StandardMaterial3D CreateFocusMaterial(bool billboard = false) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always,
        AlbedoColor = new Color(0f, 0f, 0f, 0f),
        BillboardMode = billboard ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = -1,
    };

    /// <summary>頭上の文字の大きさに合わせて、<see cref="CreateFocusMaterial"/> の面を敷く。文字を変えるたびに呼び直す。</summary>
    public static void FitFocus(Label3D label)
    {
        const string name = "Focus";
        var size = (label.Font ?? ThemeDB.FallbackFont).GetStringSize(label.Text, fontSize: label.FontSize) * label.PixelSize;
        if (label.GetNodeOrNull<MeshInstance3D>(name) is not { } focus)
        {
            focus = AddMesh(label, name, new QuadMesh(), CreateFocusMaterial(label.Billboard == BaseMaterial3D.BillboardModeEnum.Enabled), Vector3.Zero);
            focus.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        // 下揃えの文字は、原点から上へ伸びる。
        var quad = (QuadMesh)focus.Mesh;
        quad.Size = size;
        quad.CenterOffset = label.VerticalAlignment == VerticalAlignment.Bottom ? new Vector3(0f, size.Y * 0.5f, 0f) : Vector3.Zero;
    }

    public static MeshInstance3D AddMesh(Node3D parent, string name, Mesh mesh, Material material, Vector3 position)
    {
        var instance = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            Position = position,
        };
        parent.AddChild(instance);
        return instance;
    }

    public static MeshInstance3D AddEllipsoid(Node3D parent, string name, Vector3 size, Material material, Vector3 position)
    {
        var instance = AddMesh(parent, name, new SphereMesh { Radius = 0.5f, Height = 1f }, material, position);
        instance.Scale = size;
        return instance;
    }
}
