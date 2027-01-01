using Godot;

namespace Els.Game.View;

/// <summary>真下の床に落ちる丸影。空中での位置を読み取りやすくする。</summary>
public partial class DropShadow3D : MeshInstance3D
{
    private readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoTexture = new GradientTexture2D
        {
            Gradient = new Gradient
            {
                Offsets = [0f, 0.55f, 1f],
                Colors = [Colors.White, new Color(1f, 1f, 1f, 0.8f), new Color(1f, 1f, 1f, 0f)],
            },
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Width = 64,
            Height = 64,
        },
    };

    /// <summary>影の直径。</summary>
    public float Size { get; init; } = 0.95f;

    public override void _Ready()
    {
        Mesh = new PlaneMesh { Size = Vector2.One * Size };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
    }

    /// <summary>親が論理座標 (s, y) の同じ奥行きレーンに置かれている前提で、そのレーンの床の高さと傾きへ合わせる。</summary>
    public void Update(Stage3D stage, float s, float y, byte depthLane)
    {
        // 補間中のわずかな沈み込みで1段下の床を拾わないよう、少し余裕を持たせる。
        var floorY = stage.Map.GetFloorBelow(s, y + 0.02f, depthLane);
        var height = Mathf.Max(y - floorY, 0f);
        Position = Vector3.Up * (floorY - y + 0.02f);

        // 親は -Z が s の増える向き。坂では、影を斜面に寝かせる。
        Rotation = Vector3.Right * Mathf.Atan(stage.GetSurfaceSlope(s, floorY));
        Scale = Vector3.One * Mathf.Clamp(1f - (height * 0.08f), 0.5f, 1f);
        _material.AlbedoColor = new Color(0f, 0f, 0f, Mathf.Clamp(0.75f - (height * 0.07f), 0.3f, 0.75f));
    }
}
