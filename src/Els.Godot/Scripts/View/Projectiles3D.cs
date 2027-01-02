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

    /// <summary>矢は矢筈が原点なので、判定の中心に合わせて後ろへずらす量。</summary>
    private const float ArrowBack = 0.3f;

    /// <summary>柱が噴き上がるティック数と、縮んで消えるティック数。</summary>
    private const float PillarRiseTicks = 5f;
    private const float PillarSinkTicks = 6f;

    /// <summary>種類ごとの見た目。並びは <see cref="ProjectileKind"/> と同じ。</summary>
    private Look[] _looks = [];
    private readonly Slot[] _slots = new Slot[MaxSlots];
    private readonly Shown[] _shown = new Shown[MaxSlots];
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
        ProjectileKind.SwordShot => new Color("8fd0ff"),
        ProjectileKind.GiantSword => new Color("ff9a3a"),
        ProjectileKind.CrescentWave => new Color("ffdc7a"),
        ProjectileKind.HomingSlash => new Color("7dffd0"),
        ProjectileKind.SwordPillar => new Color("9fb4ff"),
        ProjectileKind.ShockwaveBurst => new Color("ffb84a"),
        ProjectileKind.FlamePillar => new Color("ff6a24"),
        ProjectileKind.StarShot => new Color("ffe680"),
        ProjectileKind.LanceArrow => new Color("ffd06a"),
        ProjectileKind.ThunderArrow => new Color("7ab4ff"),
        ProjectileKind.FallingSword => new Color("ffd98a"),
        ProjectileKind.MeteorArrow => new Color("ff7a3a"),
        ProjectileKind.HellPhoenix => new Color("b84aff"),
        ProjectileKind.FlareBlade => new Color("ff7a3a"),
        _ => new Color("c070ff"),
    };

    public override void _Ready()
    {
        var fire = WeaponMeshes.BuildFireball(new Color("ffd65c"), new Color("ff7a2c"));
        _looks = Array.ConvertAll(Enum.GetValues<ProjectileKind>(), kind => kind switch
        {
            ProjectileKind.Arrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("dfe9f2"), new Color("7fd6a2"))) with { Back = ArrowBack, Glow = 0.22f, Trail = 1.3f },
            ProjectileKind.PowerArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("ffe27a"), new Color("ff8a6a"))) with { Back = ArrowBack, UnitHeight = 0.2f, Glow = 0.4f, Trail = 2.4f },
            ProjectileKind.RainArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("c8f0ff"), new Color("6fb6ff"))) with { Back = ArrowBack, Glow = 0.24f, Trail = 1.8f },
            ProjectileKind.PhoenixArrow => CreateLook(kind, WeaponMeshes.BuildPhoenix(), heat: 0.7f) with { UnitHeight = 1f, Glow = 1.5f, Trail = 3f, Flap = 0.22f },
            ProjectileKind.Fireball => CreateLook(kind, fire, heat: 0.7f) with { UnitHeight = 1f, Glow = 2f, Trail = 3.6f, Roll = 9f },
            ProjectileKind.BigFireball => CreateLook(kind, fire, heat: 0.8f) with { UnitHeight = 1f, Glow = 2.1f, Trail = 3.4f, Roll = 12f },
            ProjectileKind.MagicMissile => CreateLook(kind, WeaponMeshes.BuildMissile(), heat: 0.4f) with { UnitHeight = 0.8f, Glow = 1.1f, Trail = 3.4f, Roll = 14f },
            ProjectileKind.MeteorOrb => CreateLook(kind, WeaponMeshes.BuildMeteor(), heat: 0.4f) with { UnitHeight = 1f, Glow = 1.8f, Trail = 3.4f, Roll = 5f },

            // --- 転職で進化したスキル ---
            ProjectileKind.GeyserWave => CreateLook(kind, SkillMeshes.BuildPillar(new Color("fff0b0"), new Color("ff9a3a"), 97), heat: 0.25f, glowAlpha: 0.4f) with { UnitHeight = 1f, Glow = 1.25f, Roll = 7f, Flap = 0.06f, Stands = true },
            ProjectileKind.SwordShot => CreateLook(kind, SkillMeshes.BuildLightSword(new Color("d6ecff"), new Color("ffffff"), new Color("ffd27a"))) with { FitsLength = true, UnitHeight = 0.8f, Glow = 0.3f, Trail = 2.6f },
            ProjectileKind.GiantSword => CreateLook(kind, SkillMeshes.BuildLightSword(new Color("ffd9a0"), new Color("fffbe6"), new Color("ff9a3a")), glowAlpha: 0.3f) with { FitsLength = true, UnitHeight = 0.95f, Glow = 0.6f, Trail = 2.2f, LingerSeconds = 0.32f },
            ProjectileKind.CrescentWave => CreateLook(kind, SkillMeshes.BuildCrescent(new Color("ffd070"), new Color("fffce8")), heat: 0.15f, glowAlpha: 0.3f) with { UnitHeight = 1f, Glow = 1.15f, Trail = 2f },
            ProjectileKind.HomingSlash => CreateLook(kind, SkillMeshes.BuildCrescent(new Color("6af0c0"), new Color("f0fff8")), heat: 0.2f) with { UnitHeight = 0.75f, Glow = 0.9f, Trail = 3f, Spin = -17f },
            ProjectileKind.SwordPillar => CreateLook(kind, SkillMeshes.BuildSwordPillar(new Color("a8bcff"), new Color("f4f7ff")), heat: 0.15f, glowAlpha: 0.35f) with { UnitHeight = 1f, Glow = 1.15f, Stands = true },

            // 衝撃波は、出た瞬間に Shockwaves3D が描く。
            ProjectileKind.ShockwaveBurst => CreateLook(kind, null),
            ProjectileKind.FlamePillar => CreateLook(kind, SkillMeshes.BuildPillar(new Color("ffe27a"), new Color("ff6a24"), 98), heat: 0.35f, glowAlpha: 0.4f) with { UnitHeight = 1f, Glow = 1.3f, Roll = 9f, Flap = 0.14f, Stands = true },
            ProjectileKind.StarShot => CreateLook(kind, SkillMeshes.BuildStar(new Color("fff6c0"), new Color("ffd24a")), heat: 0.1f) with { UnitHeight = 1f, Glow = 1.5f, Trail = 4.6f, Spin = -8f },
            ProjectileKind.LanceArrow => CreateLook(kind, SkillMeshes.BuildLance(new Color("ffe2a0"), new Color("ffb43a")), heat: 0.1f) with { FitsLength = true, UnitHeight = 0.85f, Glow = 0.5f, Trail = 2.8f, Roll = 12f },
            ProjectileKind.ThunderArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("e6f4ff"), new Color("7ab4ff")), heat: 0.3f) with { Back = ArrowBack, UnitHeight = 0.18f, Glow = 0.5f, Trail = 3f, Flap = 0.3f },
            ProjectileKind.FallingSword => CreateLook(kind, SkillMeshes.BuildLightSword(new Color("ffe9b8"), new Color("ffffff"), new Color("ffb84a"))) with { FitsLength = true, UnitHeight = 0.85f, Glow = 0.34f, Trail = 2f, LingerSeconds = 0.3f },
            ProjectileKind.MeteorArrow => CreateLook(kind, WeaponMeshes.BuildArrow(new Color("ffd27a"), new Color("ff6a2a")), heat: 0.45f, glowAlpha: 0.32f) with { Back = ArrowBack, UnitHeight = 0.2f, Glow = 0.42f, Trail = 2.6f },
            ProjectileKind.HellPhoenix => CreateLook(kind, WeaponMeshes.BuildPhoenix(), heat: 0.85f, glowAlpha: 0.4f) with { UnitHeight = 1f, Glow = 1.6f, Trail = 3.4f, Flap = 0.24f },
            ProjectileKind.FlareBlade => CreateLook(kind, SkillMeshes.BuildLightSword(new Color("ffb04a"), new Color("fff2c0"), new Color("ff5a24")), heat: 0.3f) with { FitsLength = true, UnitHeight = 0.9f, Glow = 0.5f, Trail = 2.2f },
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
            var body = ViewParts.AddMesh(root, "Body", _looks[0].Mesh!, _looks[0].Material, Vector3.Zero);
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
                _shown[i] = default;
                continue;
            }

            ref readonly var state = ref current[i];
            ref var shown = ref _shown[i];
            if (!shown.Shot.IsSameShot(state))
            {
                shown = new Shown { StartLife = state.LifeTicks };
            }

            var lingering = !state.Active && IsLingering(ref shown, state, stage);
            slot.Root.Visible = (state.Active || lingering) && _looks[(int)state.Kind].Mesh is not null;
            slot.Box.Visible = state.Active && BoxesVisible;
            if (state.Active)
            {
                shown.Shot = state;
            }
            else if (!lingering)
            {
                continue;
            }

            // 出た直後のティックは、前の弾の位置から滑って見えないよう補間しない。
            var continues = state.Active && previous[i].Active && previous[i].IsSameShot(state);
            var s = continues ? Mathf.Lerp(previous[i].S, state.S, alpha) : state.S;
            var y = continues ? Mathf.Lerp(previous[i].Y, state.Y, alpha) : state.Y;
            Place(slot, state, stage.SampleTransform(s, y, 1, state.DepthLane), shown.StartLife - state.LifeTicks + alpha, lingering);
            if (slot.Box.Visible)
            {
                slot.BoxMesh.Size = new Vector3(0.74f, state.HalfHeight * 2f, state.HalfWidth * 2f);
                slot.Box.Transform = stage.SampleTransform(state.S, state.Y, 1, state.DepthLane);
            }
        }
    }

    /// <summary>床に刺さって止まった剣を、消えた後も少しの間だけ残すか。敵に当たって消えた弾は残さない。</summary>
    private bool IsLingering(ref Shown shown, in ProjectileState state, Stage3D stage)
    {
        var linger = _looks[(int)state.Kind].LingerSeconds;
        if (linger <= 0f || !shown.Shot.Active)
        {
            return false;
        }

        var now = Time.GetTicksMsec();
        if (shown.LingerUntil == 0)
        {
            var landed = state.Y - state.HalfHeight <= stage.Map.GetFloorBelow(state.S, state.Y, state.DepthLane) + 0.1f;
            shown.LingerUntil = landed ? now + (ulong)(linger * 1000f) : 1;
        }

        return now < shown.LingerUntil;
    }

    /// <param name="frame">弾の位置で +s を向いた（-Z が +s）姿勢。</param>
    /// <param name="age">出てからのティック数。</param>
    /// <param name="lingering">床に刺さって止まった後か。尾を引かせない。</param>
    private void Place(in Slot slot, in ProjectileState state, in Transform3D frame, float age, bool lingering)
    {
        var look = _looks[(int)state.Kind];
        if (look.Mesh is null)
        {
            return;
        }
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
        var size = look.FitsLength ? Mathf.Max(state.HalfWidth, state.HalfHeight) : state.HalfHeight;
        var scale = look.UnitHeight > 0f ? size / look.UnitHeight : 1f;
        var flap = 1f + (Mathf.Sin(time * 26f) * look.Flap);

        // 光はどちらも平たいので、横（カメラ側）へ向ける。
        var facing = new Basis(Vector3.Up, Mathf.Pi * 0.5f);
        var pulse = 1f + (Mathf.Sin(time * 31f) * 0.08f);
        slot.Trail.Visible = !look.Stands && !lingering;
        if (look.Stands)
        {
            // 柱は判定の下端から噴き上がり、消える前に縮む。
            var growth = Mathf.Min(1f - Mathf.Pow(1f - Mathf.Clamp(age / PillarRiseTicks, 0f, 1f), 3f), Mathf.Clamp((state.LifeTicks + 1f) / PillarSinkTicks, 0f, 1f));
            var center = Vector3.Down * (state.HalfHeight * (1f - growth));
            slot.Body.Transform = new Transform3D(
                new Basis(Vector3.Up, time * look.Roll).Scaled(new Vector3(scale * (2f - flap), Mathf.Max(scale * growth * flap, 0.01f), scale)), center);
            slot.Glow.Transform = new Transform3D(
                facing.ScaledLocal(new Vector3(state.HalfWidth * 1.7f * pulse, Mathf.Max(look.Glow * scale * growth, 0.01f), 1f)), center);
            return;
        }

        slot.Body.Transform = new Transform3D(
            (new Basis(Vector3.Forward, time * look.Roll) * new Basis(Vector3.Right, time * look.Spin * state.Facing)).ScaledLocal(new Vector3(scale * (2f - flap), scale * flap, scale)),
            Vector3.Back * (look.Back * scale));
        slot.Glow.Position = Vector3.Zero;
        slot.Glow.Basis = facing.ScaledLocal(Vector3.One * (look.Glow * scale * pulse));
        var length = look.Trail * scale * 0.5f;
        slot.Trail.Transform = new Transform3D(
            facing.ScaledLocal(new Vector3(length, look.Glow * scale * 0.45f, 1f)), Vector3.Back * (length * 0.7f));
    }

    /// <param name="mesh">本体。null なら、この弾は何も描かない。</param>
    /// <param name="glowAlpha">まとう光の濃さ。大きな弾は光の面も広いので、薄くして本体の形を見せる。</param>
    private static Look CreateLook(ProjectileKind kind, Mesh? mesh, float heat = 0f, float glowAlpha = 0.75f)
    {
        var color = GetColor(kind);
        var material = LowPolyShader.CreateMaterial(dimExempt: true);
        LowPolyShader.SetGlow(material, color, heat, Colors.White, 0f);
        var glow = ViewParts.CreateGlowMaterial();
        glow.AlbedoColor = color with { A = glowAlpha };
        return new Look(mesh, material, glow);
    }

    private sealed record Look(Mesh? Mesh, ShaderMaterial Material, StandardMaterial3D GlowMaterial)
    {
        /// <summary>メッシュの高さの半分。判定の高さに合わせて拡大する。0 なら拡大しない。</summary>
        public float UnitHeight { get; init; }

        /// <summary>高さの代わりに、判定の長い辺に合わせて拡大するか。剣や槍のような細長い弾に使う。</summary>
        public bool FitsLength { get; init; }

        /// <summary>その場に立つ柱か。飛ぶ弾と違い、地面から噴き上がって縮む。</summary>
        public bool Stands { get; init; }

        /// <summary>本体を後ろへずらす量。</summary>
        public float Back { get; init; }

        /// <summary>床に刺さって消えた後も残す秒数。</summary>
        public float LingerSeconds { get; init; }

        /// <summary>光の半径と、後ろへ引く尾の長さ。</summary>
        public float Glow { get; init; }
        public float Trail { get; init; }

        /// <summary>飛ぶ向きを軸に回る速さ（ラジアン/秒）と、羽ばたきの大きさ。</summary>
        public float Roll { get; init; }
        public float Flap { get; init; }

        /// <summary>車輪のように縦へ回る速さ（ラジアン/秒）。</summary>
        public float Spin { get; init; }
    }

    /// <summary>枠ごとの、今見せている弾。</summary>
    private struct Shown
    {
        public ProjectileState Shot;

        /// <summary>出たときの残り寿命。ここからの差で、出てからのティック数が分かる。</summary>
        public int StartLife;

        /// <summary>床に刺さった弾を隠す時刻（ミリ秒）。0 ならまだ消えていない。</summary>
        public ulong LingerUntil;
    }

    private readonly record struct Slot(
        Node3D Root, MeshInstance3D Body, MeshInstance3D Glow, MeshInstance3D Trail, MeshInstance3D Box, BoxMesh BoxMesh);
}
