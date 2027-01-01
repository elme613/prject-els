using System;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 飛び道具の描画。Simの前回・現在状態を補間して、ラインに沿って飛ばす。部品は枠ごとに使い回し、渡された枠が増えたときだけ作り足す。
/// </summary>
public partial class Projectiles3D : Node3D
{
    /// <summary>描画できる枠の上限。4人での <see cref="MatchConfig.ProjectileCapacity"/> と同じ。</summary>
    public const int MaxSlots = 64;

    /// <summary>種類ごとの見た目。並びは <see cref="ProjectileKind"/> と同じ。</summary>
    private Look[] _looks = [];
    private readonly Slot[] _slots = new Slot[MaxSlots];
    private int _slotCount;
    private Mesh _disc = null!;
    private Mesh _streak = null!;
    private readonly StandardMaterial3D _boxMaterial = new()
    {
        AlbedoColor = new Color(1f, 0.15f, 0.1f, 0.4f),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        NoDepthTest = true,
    };

    /// <summary>判定の赤い箱を表示するか（F1）。</summary>
    public bool BoxesVisible { get; set; }

    /// <summary>種類ごとの光の色。着弾の演出にも使う。</summary>
    public static Color GetColor(ProjectileKind kind) => kind switch
    {
        ProjectileKind.Arrow => new Color("9df5c4"),
        ProjectileKind.PowerArrow => new Color("ffd75a"),
        ProjectileKind.RainArrow => new Color("8fd8ff"),
        ProjectileKind.PhoenixArrow => new Color("ff7a24"),
        ProjectileKind.Fireball => new Color("ff9440"),
        ProjectileKind.BigFireball => new Color("ff6a2a"),
        ProjectileKind.MagicMissile => new Color("c49bff"),
        ProjectileKind.MeteorOrb => new Color("ff5a24"),
        ProjectileKind.GeyserWave => new Color("ff8a2a"),
        _ => new Color("c070ff"),
    };

    public override void _Ready()
    {
        var fire = WeaponMeshes.BuildFireball(new Color("ffd65c"), new Color("ff7a2c"));
        _looks = Array.ConvertAll(Enum.GetValues<ProjectileKind>(), kind => kind switch
        {
            ProjectileKind.Arrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("dfe9f2"), new Color("7fd6a2"))) with { Glow = 0.22f, Trail = 1.3f },
            ProjectileKind.PowerArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("ffe27a"), new Color("ff8a6a"))) with { UnitHeight = 0.2f, Glow = 0.4f, Trail = 2.4f },
            ProjectileKind.RainArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("c8f0ff"), new Color("6fb6ff"))) with { Glow = 0.24f, Trail = 1.8f },
            ProjectileKind.PhoenixArrow => CreateLook(kind, WeaponMeshes.BuildPhoenix(), heat: 0.7f) with { UnitHeight = 1f, Glow = 1.5f, Trail = 3f, Flap = 0.22f },
            ProjectileKind.Fireball => CreateLook(kind, fire, heat: 0.7f) with { UnitHeight = 1f, Glow = 2f, Trail = 3.6f, Roll = 9f },
            ProjectileKind.BigFireball => CreateLook(kind, fire, heat: 0.8f) with { UnitHeight = 1f, Glow = 2.1f, Trail = 3.4f, Roll = 12f },
            ProjectileKind.MagicMissile => CreateLook(kind, WeaponMeshes.BuildMissile(), heat: 0.4f) with { UnitHeight = 0.8f, Glow = 1.1f, Trail = 3.4f, Roll = 14f },
            ProjectileKind.MeteorOrb => CreateLook(kind, WeaponMeshes.BuildMeteor(), heat: 0.4f) with { UnitHeight = 1f, Glow = 1.8f, Trail = 3.4f, Roll = 5f },
            _ => CreateLook(kind, WeaponMeshes.BuildFlare(), heat: 0.55f) with { UnitHeight = 1f, Glow = 1.6f, Trail = 2.2f, Roll = 3f },
        });

        _disc = GlowMeshes.CreateDisc();
        _streak = GlowMeshes.CreateStreak();
        EnsureSlots(CombatWorld.MaxProjectiles);
    }

    /// <summary>部品を <paramref name="count"/> 枠分まで作り足す。</summary>
    private void EnsureSlots(int count)
    {
        for (; _slotCount < count; _slotCount++)
        {
            var i = _slotCount;
            var root = new Node3D { Name = $"Projectile{i}", Visible = false };
            AddChild(root);
            var body = ViewParts.AddMesh(root, "Body", _looks[0].Mesh, _looks[0].Material, Vector3.Zero);
            var glow = ViewParts.AddMesh(root, "Glow", _disc, _looks[0].GlowMaterial, Vector3.Zero);
            var trail = ViewParts.AddMesh(root, "Trail", _streak, _looks[0].GlowMaterial, Vector3.Zero);
            var boxMesh = new BoxMesh();
            var box = ViewParts.AddMesh(this, $"Hitbox{i}", boxMesh, _boxMaterial, Vector3.Zero);
            glow.CastShadow = trail.CastShadow = box.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            box.Visible = false;
            _slots[i] = new Slot(root, body, glow, trail, box, boxMesh);
        }
    }

    /// <param name="previous">1ティック前の状態。長さは <paramref name="current"/> と同じ。</param>
    /// <param name="current">今の状態。<see cref="MaxSlots"/> 枠まで描く。</param>
    public void Render(ReadOnlySpan<ProjectileState> previous, ReadOnlySpan<ProjectileState> current, float alpha, Stage3D stage)
    {
        EnsureSlots(Math.Min(current.Length, MaxSlots));
        for (var i = 0; i < _slotCount; i++)
        {
            ref readonly var slot = ref _slots[i];
            if (i >= current.Length)
            {
                // 枠の少ない試合に替わった後、余った部品を隠す。
                slot.Root.Visible = slot.Box.Visible = false;
                continue;
            }

            ref readonly var state = ref current[i];
            slot.Root.Visible = state.Active;
            slot.Box.Visible = state.Active && BoxesVisible;
            if (!state.Active)
            {
                continue;
            }

            // 出た直後のティックは、前の弾の位置から滑って見えないよう補間しない。
            var continues = previous[i].Active && previous[i].IsSameShot(state);
            var s = continues ? Mathf.Lerp(previous[i].S, state.S, alpha) : state.S;
            var y = continues ? Mathf.Lerp(previous[i].Y, state.Y, alpha) : state.Y;
            Place(slot, state, stage.SampleTransform(s, y, 1, state.DepthLane));
            if (slot.Box.Visible)
            {
                slot.BoxMesh.Size = new Vector3(0.74f, state.HalfHeight * 2f, state.HalfWidth * 2f);
                slot.Box.Transform = stage.SampleTransform(state.S, state.Y, 1, state.DepthLane);
            }
        }
    }

    /// <param name="frame">弾の位置で +s を向いた（-Z が +s）姿勢。</param>
    private void Place(in Slot slot, in ProjectileState state, in Transform3D frame)
    {
        var look = _looks[(int)state.Kind];
        if (slot.Body.Mesh != look.Mesh)
        {
            slot.Body.Mesh = look.Mesh;
            slot.Body.MaterialOverride = look.Material;
            slot.Glow.MaterialOverride = slot.Trail.MaterialOverride = look.GlowMaterial;
        }

        // -Z を飛ぶ向きへ、+Y を上側へ保って傾ける。
        var velocity = new Vector3(0f, state.VelY, -state.VelS);
        var back = velocity.LengthSquared() > 1e-4f ? -velocity.Normalized() : new Vector3(0f, 0f, state.Facing);
        var right = Vector3.Right * state.Facing;
        slot.Root.Transform = frame * new Transform3D(new Basis(right, back.Cross(right), back), Vector3.Zero);

        var time = (Time.GetTicksMsec() * 0.001f) + (state.ShotIndex * 0.37f);
        var scale = look.UnitHeight > 0f ? state.HalfHeight / look.UnitHeight : 1f;
        var flap = 1f + (Mathf.Sin(time * 26f) * look.Flap);
        slot.Body.Basis = new Basis(Vector3.Forward, time * look.Roll).ScaledLocal(new Vector3(scale * (2f - flap), scale * flap, scale));

        // 矢は矢筈が原点なので、判定の中心に合わせて後ろへずらす。
        var isArrow = state.Kind <= ProjectileKind.RainArrow;
        slot.Body.Position = isArrow ? Vector3.Back * (0.3f * scale) : Vector3.Zero;

        // 光はどちらも平たいので、横（カメラ側）へ向ける。
        var facing = new Basis(Vector3.Up, Mathf.Pi * 0.5f);
        var pulse = 1f + (Mathf.Sin(time * 31f) * 0.08f);
        slot.Glow.Basis = facing.ScaledLocal(Vector3.One * (look.Glow * scale * pulse));
        var length = look.Trail * scale * 0.5f;
        slot.Trail.Transform = new Transform3D(
            facing.ScaledLocal(new Vector3(length, look.Glow * scale * 0.45f, 1f)), Vector3.Back * (length * 0.7f));
    }

    private static Look CreateLook(ProjectileKind kind, Mesh mesh, float heat = 0f)
    {
        var color = GetColor(kind);
        var material = LowPolyShader.CreateMaterial(dimExempt: true);
        LowPolyShader.SetGlow(material, color, heat, Colors.White, 0f);
        var glow = ViewParts.CreateGlowMaterial();
        glow.AlbedoColor = color with { A = 0.75f };
        return new Look(mesh, material, glow);
    }

    private sealed record Look(Mesh Mesh, ShaderMaterial Material, StandardMaterial3D GlowMaterial)
    {
        /// <summary>メッシュの高さの半分。判定の高さに合わせて拡大する。0 なら拡大しない。</summary>
        public float UnitHeight { get; init; }

        /// <summary>光の半径と、後ろへ引く尾の長さ。</summary>
        public float Glow { get; init; }
        public float Trail { get; init; }

        /// <summary>飛ぶ向きを軸に回る速さ（ラジアン/秒）と、羽ばたきの大きさ。</summary>
        public float Roll { get; init; }
        public float Flap { get; init; }
    }

    private readonly record struct Slot(
        Node3D Root, MeshInstance3D Body, MeshInstance3D Glow, MeshInstance3D Trail, MeshInstance3D Box, BoxMesh BoxMesh);
}
