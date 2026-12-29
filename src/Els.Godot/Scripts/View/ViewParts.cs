using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>仮モデルの組み立てと演出計算で、各Viewが共有する小さな部品。</summary>
internal static class ViewParts
{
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

    public static StandardMaterial3D CreateMaterial(string color, float metallic = 0f) => new()
    {
        AlbedoColor = new Color(color),
        Roughness = 0.45f,
        Metallic = metallic,
    };

    /// <summary>頂点カラーで色と透明度を付ける、加算合成の発光マテリアル。</summary>
    public static StandardMaterial3D CreateGlowMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
    };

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
