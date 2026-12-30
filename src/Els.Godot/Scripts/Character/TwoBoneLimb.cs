using Godot;

namespace Els.Game.Character;

/// <summary>
/// 腕・脚に使う2関節の手足。付け根と目標から余弦定理で肘・膝の角度を直接求め、上下2本の骨を曲げる。
/// 各骨は -Y へ伸び、蝶番の軸(X)を共有するので、どれだけ曲げてもねじれない。
/// </summary>
internal sealed class TwoBoneLimb
{
    /// <summary>これより短くは折りたたまない距離（骨の長さの合計に対する割合）。</summary>
    private const float MinReach = 0.3f;

    private readonly Node3D _root;
    private readonly Node3D _joint;
    private readonly float _upperLength;
    private readonly float _lowerLength;
    private readonly float _hingeSign;

    /// <param name="parent">付け根の親。<see cref="Reach"/> の座標はこのノードが基準になる。</param>
    /// <param name="bendsForward">関節が正面(-Z)へ出るか。膝は true、肘は false。</param>
    public TwoBoneLimb(
        Node3D parent, string name, string jointName, Vector3 position, float upperLength, float lowerLength, bool bendsForward, Material material)
    {
        _upperLength = upperLength;
        _lowerLength = lowerLength;
        _hingeSign = bendsForward ? 1f : -1f;
        _root = new Node3D { Name = name, Position = position };
        parent.AddChild(_root);
        Upper = AddMesh(_root, "Upper", material);
        _joint = new Node3D { Name = jointName, Position = Vector3.Down * upperLength };
        _root.AddChild(_joint);
        Joint = AddMesh(_joint, "Cap", material);
        Lower = AddMesh(_joint, "Lower", material);
    }

    public MeshInstance3D Upper { get; }

    /// <summary>肘・膝の隙間を埋める丸い関節。</summary>
    public MeshInstance3D Joint { get; }

    public MeshInstance3D Lower { get; }

    public Vector3 RootPosition => _root.Position;

    /// <summary>上の骨が向いている方向（親の座標）。</summary>
    public Vector3 UpperDirection => -_root.Basis.Y;

    /// <summary>先端を目標へ伸ばす。届かなければ伸ばしきって止まり、骨の長さは変えない。</summary>
    /// <param name="pole">関節を突き出す方向。</param>
    /// <returns>実際に届いた先端の位置と、下の骨の向き（親の座標）。</returns>
    public Transform3D Reach(Vector3 target, Vector3 pole)
    {
        var offset = target - _root.Position;
        var length = offset.Length();
        var direction = length > 1e-4f ? offset / length : Vector3.Down;
        var total = _upperLength + _lowerLength;
        var distance = Mathf.Clamp(length, total * MinReach, total * 0.9995f);

        var bend = pole - (direction * pole.Dot(direction));
        if (bend.LengthSquared() < 1e-6f)
        {
            // 目標が突き出す方向と重なったら、今の蝶番の向きを保つ。
            bend = _root.Basis.Z * -_hingeSign;
            bend -= direction * bend.Dot(direction);
        }

        bend = bend.Normalized();
        var cos = ((_upperLength * _upperLength) + (distance * distance) - (_lowerLength * _lowerLength)) / (2f * _upperLength * distance);
        var angle = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f));
        var upper = (direction * Mathf.Cos(angle)) + (bend * Mathf.Sin(angle));
        var end = _root.Position + (direction * distance);
        var lower = (end - _root.Position - (upper * _upperLength)).Normalized();

        var hinge = direction.Cross(bend) * _hingeSign;
        var upperBasis = CreateBoneBasis(hinge, upper);
        var lowerBasis = CreateBoneBasis(hinge, lower);
        _root.Basis = upperBasis;
        _joint.Basis = upperBasis.Transposed() * lowerBasis;
        return new Transform3D(lowerBasis, end);
    }

    private static Basis CreateBoneBasis(Vector3 hinge, Vector3 direction) => new Basis(hinge, -direction, hinge.Cross(-direction)).Orthonormalized();

    private static MeshInstance3D AddMesh(Node3D parent, string name, Material material)
    {
        var instance = new MeshInstance3D { Name = name, MaterialOverride = material };
        parent.AddChild(instance);
        return instance;
    }
}
