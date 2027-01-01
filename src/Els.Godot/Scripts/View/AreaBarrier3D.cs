using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>エリアロックを示す、半透明に光る結晶の壁。ロック中だけ床から生え、解除されると砕けるように消える。</summary>
public partial class AreaBarrier3D : Node3D
{
    private const float FadeSharpness = 7f;
    private const float Height = 3.1f;

    /// <summary>体が結晶にめり込まないよう、移動範囲の端より外側へ離す距離。</summary>
    private const float Clearance = 0.62f;

    private static readonly Color Tint = new("59e6f2");

    private readonly StandardMaterial3D _crystal = new()
    {
        AlbedoColor = Tint with { A = 0.5f },
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        EmissionEnabled = true,
        Emission = new Color("2fb9d8"),
        EmissionEnergyMultiplier = 0.7f,
        Roughness = 0.15f,
        RimEnabled = true,
        Rim = 0.8f,
    };

    private readonly StandardMaterial3D _light = ViewParts.CreateGlowMaterial();
    private float _strength;
    private float _time;

    /// <summary>移動範囲の端の位置(s)。</summary>
    public float S { get; init; }

    /// <summary>範囲の外側の向き。右の壁なら +1、左の壁なら -1。</summary>
    public int Outward { get; init; } = 1;

    public override void _Ready()
    {
        var b = new LowPolyMeshBuilder(Mathf.RoundToInt(S * 10f)) { ValueJitter = 0f, HueJitter = 0f };
        for (var i = 0; i < 9; i++)
        {
            // 手前から奥へ、高さの違う結晶を隙間なく並べる。手前ほど低くして、奥の様子を見せる。
            var z = 1.45f - (i * 0.56f);
            var height = Height * (0.52f + (0.48f * Mathf.Min(i / 3f, 1f))) * (i % 2 == 0 ? 1f : 0.74f);
            b.At(new Vector3(i % 2 * 0.14f, -0.08f, z), new Vector3((i % 3 * 7f) - 7f, i * 23f, (i % 2 * 9f) - 4f));
            SceneryMeshes.AddCrystal(b, height, 0.27f + (i % 3 * 0.03f), Tint);
        }

        var wall = ViewParts.AddMesh(this, "Crystals", b.Build(), _crystal, Vector3.Zero);
        var beam = ViewParts.AddMesh(this, "Beam", GlowMeshes.CreateBeam(), _light, new Vector3(0f, 0f, 0.4f));
        beam.Scale = new Vector3(0.9f, Height * 1.5f, 1f);
        var ring = ViewParts.AddMesh(this, "Ring", GlowMeshes.CreateRing(0.55f), _light, new Vector3(0f, 0.05f, 0.2f));
        ring.Scale = new Vector3(0.8f, 1f, 1.5f);
        wall.CastShadow = beam.CastShadow = ring.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        Visible = false;
    }

    /// <param name="locked">この位置の壁が今閉じているか。</param>
    public void Render(Stage3D stage, bool locked, float delta)
    {
        _strength = Mathf.Lerp(_strength, locked ? 1f : 0f, ViewParts.Damp(FadeSharpness, delta));
        Visible = _strength > 0.01f;
        if (!Visible)
        {
            return;
        }

        _time += delta;
        var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 2.6f));
        _crystal.AlbedoColor = Tint with { A = (0.42f + (0.12f * pulse)) * _strength };
        _crystal.EmissionEnergyMultiplier = 0.5f + (0.4f * pulse) + ((1f - _strength) * 1.5f);
        _light.AlbedoColor = Tint with { A = (0.3f + (0.2f * pulse)) * _strength };

        // 生えるときは床から伸び、消えるときは高さを残したまま薄れる。
        var frame = stage.SampleFrame(S);
        var grown = locked ? _strength : 1f;
        Transform = new Transform3D(
            new Basis(frame.Tangent, Vector3.Up, frame.Lateral).ScaledLocal(new Vector3(1f, grown, 1f)),
            frame.Position + (frame.Tangent * (Outward * Clearance)) + (Vector3.Up * stage.Map.GetGroundY(S + (Outward * Clearance))));
    }
}
