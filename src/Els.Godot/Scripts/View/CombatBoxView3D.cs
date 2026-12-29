using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>F1 で表示する判定。Simが当たりの計算に使う <see cref="CombatBox"/> をそのまま描く。</summary>
public partial class CombatBoxView3D : Node3D
{
    private readonly BoxMesh _hurtMesh = new();
    private readonly BoxMesh _hitMesh = new();
    private MeshInstance3D _hurt = null!;
    private MeshInstance3D _hit = null!;

    public override void _Ready()
    {
        _hurt = AddBox("Hurtbox", _hurtMesh, new Color(0.2f, 1f, 0.4f, 0.35f));
        _hit = AddBox("Hitbox", _hitMesh, new Color(1f, 0.15f, 0.1f, 0.4f));
    }

    /// <summary>親が <paramref name="state"/> の位置に +s 向き（-Z が +s）で置かれている前提。</summary>
    public void Update(in FighterState state, FighterSpec spec)
    {
        if (!Visible)
        {
            return;
        }

        Place(_hurt, _hurtMesh, CombatBox.GetHurtbox(state, spec), state, 0.7f);
        _hit.Visible = CombatBox.TryGetHitbox(state, spec, out var hitbox);
        if (_hit.Visible)
        {
            Place(_hit, _hitMesh, hitbox, state, 0.74f);
        }
    }

    private static void Place(MeshInstance3D node, BoxMesh mesh, in CombatBox box, in FighterState state, float depth)
    {
        mesh.Size = new Vector3(depth, box.Height, box.Width);
        node.Position = new Vector3(0f, box.CenterY - state.Y, state.S - box.CenterS);
    }

    private MeshInstance3D AddBox(string name, BoxMesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
        };
        var instance = ViewParts.AddMesh(this, name, mesh, material, Vector3.Zero);
        instance.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return instance;
    }
}
