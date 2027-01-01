using Godot;

namespace Els.Game.View;

/// <summary>
/// ヒットやスキルで弾ける光の粒。GPUParticles3D を使い回すので、連続ヒットでもノードは増えない。
/// 粒は加算合成で、ポストプロセスのグロー（ブルーム）で滲んで豪華に見える。
/// </summary>
public partial class EffectParticles3D : Node3D
{
    private const int Capacity = 24;

    private readonly GpuParticles3D[] _emitters = new GpuParticles3D[Capacity];
    private int _next;

    public override void _Ready()
    {
        var texture = CreateGlowTexture();
        for (var i = 0; i < Capacity; i++)
        {
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                AlbedoTexture = texture,
                VertexColorUseAsAlbedo = true,

                // グローのしきい値を超える明るさにして、粒を滲ませる。
                AlbedoColor = new Color(2.6f, 2.6f, 2.6f, 1f),
            };
            var fade = new Gradient();
            fade.SetColor(0, Colors.White);
            fade.AddPoint(0.35f, Colors.White);
            fade.SetColor(2, new Color(1f, 1f, 1f, 0f));

            var emitter = new GpuParticles3D
            {
                Name = $"Particles{i}",
                Amount = 32,
                Lifetime = 0.5f,
                OneShot = true,
                Explosiveness = 0.85f,
                LocalCoords = false,
                Emitting = false,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.09f, 0.09f), Material = material },
                ProcessMaterial = new ParticleProcessMaterial
                {
                    Direction = Vector3.Up,
                    Spread = 180f,
                    ColorRamp = new GradientTexture1D { Gradient = fade },
                    EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                    EmissionSphereRadius = 0.05f,
                    LifetimeRandomness = 0.88f,
                    TurbulenceEnabled = true,
                    TurbulenceNoiseStrength = 1.6f,
                    TurbulenceNoiseScale = 2.2f,

                },
            };
            AddChild(emitter);
            _emitters[i] = emitter;
        }
    }

    /// <summary>指定位置から光の粒を弾けさせる。</summary>
    /// <param name="count">粒の数。</param>
    /// <param name="speed">飛ぶ速さ(m/s)。</param>
    /// <param name="size">粒の大きさ(m)。</param>
    /// <param name="life">粒の寿命(秒)。</param>
    /// <param name="rise">上向きの初速の割合。0で全方位、1で真上へ噴き上がる。</param>
    /// <param name="dirS">飛ぶ向き。0で全方位、±1でライン方向へ偏る（攻撃を受けた向きの逆）。</param>
    /// <param name="depthLane">奥行きレーン（<see cref="Els.Sim.FighterState.DepthLane"/>）。</param>
    public void SpawnBurst(
        Stage3D stage, float s, float y, byte depthLane, Color color, int count, float speed, float size, float life,
        float rise = 0.25f, float dirS = 0f)
    {
        var emitter = _emitters[_next];
        _next = (_next + 1) % Capacity;
        emitter.Transform = stage.SampleTransform(s, y, 1, depthLane);
        emitter.Amount = count * 3 / 4;
        emitter.Lifetime = life;
        var process = (ParticleProcessMaterial)emitter.ProcessMaterial;
        process.Color = Colors.White;

        // 白熱して生まれ、技の色になって、透明に溶けて消える。
        var ramp = ((GradientTexture1D)process.ColorRamp).Gradient;
        ramp.SetColor(0, color.Lerp(Colors.White, 0.85f) * 2.2f);
        ramp.SetColor(1, color * 1.8f);
        ramp.SetColor(2, color with { A = 0f });
        if (dirS != 0f)
        {
            // 受けた向きの逆へ、少し上向きに弾ける。
            process.Direction = new Vector3(dirS, 0.35f, 0f).Normalized();
            process.Spread = 55f;
        }
        else
        {
            process.Direction = new Vector3(0f, 1f, 0f);
            process.Spread = Mathf.Lerp(180f, 35f, rise);
        }
        process.InitialVelocityMin = speed * 0.22f;
        process.InitialVelocityMax = speed * 1.65f;
        process.Gravity = new Vector3(0f, -speed * 0.75f, 0f);
        process.DampingMin = speed * 0.35f;
        process.DampingMax = speed * 1.25f;
        process.ScaleMin = size * 1.2f;
        process.ScaleMax = size * 3.5f;
        emitter.Restart();
    }

    public void Clear()
    {
        foreach (var emitter in _emitters)
        {
            emitter.Emitting = false;
        }
    }

    /// <summary>白熱した芯の周りに柔らかい光の滲みを持つ、丸い粒のテクスチャ。</summary>
    private static ImageTexture CreateGlowTexture()
    {
        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var nx = (x - (size / 2f)) / (size / 2f);
                var ny = (y - (size / 2f)) / (size / 2f);
                var distance = Mathf.Sqrt((nx * nx) + (ny * ny));

                // 白熱した小さい芯と、その周りの狭い滲み。
                var core = Mathf.Clamp((0.34f - distance) / 0.1f, 0f, 1f);
                var halo = Mathf.Exp(-distance * distance * 7f) * 0.55f;
                var alpha = Mathf.Clamp(core + halo, 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
