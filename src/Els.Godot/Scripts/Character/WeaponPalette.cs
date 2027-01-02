using System;
using Godot;

namespace Els.Game.Character;

/// <summary>武器スキンの配色と飾り。大剣・弓・杖で共有する。</summary>
/// <param name="Body">刃や弓・杖の本体の、根元の色。</param>
/// <param name="Tip">本体の先端の色。根元から段階的に変える。</param>
/// <param name="Edge">刃先の色。</param>
/// <param name="Trim">鍔・帯・星などの金具の色。</param>
/// <param name="Gem">宝石・水晶玉の色。</param>
/// <param name="Grip">握りの色。</param>
/// <param name="Wing">羽・弦など、軽い飾りの色。</param>
/// <param name="BodyGlows">本体が自分で光るか。</param>
internal sealed record WeaponPalette(Color Body, Color Tip, Color Edge, Color Trim, Color Gem, Color Grip, Color Wing, bool BodyGlows)
{
    private static readonly WeaponPalette Crystal = new(
        new("4aa9ee"), new("b5f1ff"), new("d8f8ff"), new("e4f1fb"), new("7ff0ff"), new("3b5b9a"), new("dff7ff"), BodyGlows: true);

    private static readonly WeaponPalette Flame = new(
        new("b3202a"), new("ffb52e"), new("ffd25a"), new("54303a"), new("ff8a1f"), new("3a2430"), new("ff7a2e"), BodyGlows: true);

    private static readonly WeaponPalette Gold = new(
        new("f0a92c"), new("ffd75e"), new("ffeda6"), new("fff3cf"), new("e3204e"), new("8e1f3a"), new("fff6dc"), BodyGlows: false);

    /// <summary>スキンの配色。元の見た目のままなら null。</summary>
    public static WeaponPalette? For(WeaponSkin skin) => skin switch
    {
        WeaponSkin.Crystal => Crystal,
        WeaponSkin.Flame => Flame,
        WeaponSkin.Gold => Gold,
        _ => null,
    };

    /// <param name="t">根元で 0、先端で 1。</param>
    public Color GetBody(float t) => Body.Lerp(Tip, Mathf.Clamp(t, 0f, 1f));

    /// <summary>
    /// スキンごとの飾りを1本生やす。クリスタルは角ばった結晶、炎は揺らめく火の舌になる。黄金は宝石で飾るので何も足さない。
    /// </summary>
    /// <param name="direction">伸びる向き。</param>
    /// <param name="t">色を決める、本体での位置（0〜1）。</param>
    public void AddSpike(LowPolyMeshBuilder b, Vector3 root, Vector3 direction, float length, float radius, float t)
    {
        if (this == Gold)
        {
            return;
        }

        var up = direction.Normalized();
        var side = up.Cross(Mathf.Abs(up.X) > 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        var placed = b.Transform;
        b.Transform = placed * new Transform3D(new Basis(side, up, side.Cross(up)), root);
        b.Glowing = true;

        // 結晶は、面の角を立てたままにする。
        var (detail, crease) = (b.Detail, b.Crease);
        (b.Detail, b.Crease) = this == Crystal ? (1, 0f) : (detail, crease);
        ReadOnlySpan<Ring> rings = this == Crystal
            ? [new(-radius, radius * 0.6f, radius * 0.6f), new(length * 0.3f, radius, radius), new(length * 0.68f, radius * 0.85f, radius * 0.85f, Color: Edge), new(length, 0.001f, 0.001f)]
            : [new(-radius, radius * 0.7f, radius * 0.7f), new(length * 0.3f, radius, radius), new(length * 0.62f, radius * 0.5f, radius * 0.5f, radius * 0.5f, Color: Edge), new(length, 0.001f, 0.001f, radius * -0.3f)];
        b.Loft(5, GetBody(t), rings);
        b.Glowing = false;
        (b.Detail, b.Crease) = (detail, crease);
        b.Transform = placed;
    }
}
