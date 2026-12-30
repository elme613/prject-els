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
                AlbedoColor = new Color(1.3f, 1.3f, 1.3f, 1f),
            };
            var fade = new Gradient();
            fade.SetColor(0, Colors.White);
            fade.SetColor(1, new Color(1f, 1f, 1f, 0f));
            var emitter = new GpuParticles3D
            {
                Name = $"Particles{i}",
                Amount = 32,
                Lifetime = 0.5f,
                OneShot = true,
                Explosiveness = 0.92f,
                LocalCoords = false,
                Emitting = false,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.32f, 1.7f), Material = material },
                ProcessMaterial = new ParticleProcessMaterial
                {
                    Direction = Vector3.Up,
                    Spread = 180f,
                    ColorRamp = new GradientTexture1D { Gradient = fade },

                    // 粒の長辺を飛ぶ向きへそろえて、火花の筋にする。
                    ParticleFlagAlignY = true,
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
    public void SpawnBurst(
        Stage3D stage, float s, float y, Color color, int count, float speed, float size, float life, float rise = 0.25f)
    {
        var emitter = _emitters[_next];
        _next = (_next + 1) % Capacity;
        emitter.Transform = stage.SampleTransform(s, y, 1);
        emitter.Amount = count;
        emitter.Lifetime = life;
        var process = (ParticleProcessMaterial)emitter.ProcessMaterial;
        process.Color = color;
        process.Direction = new Vector3(0f, 1f, 0f);
        process.Spread = Mathf.Lerp(180f, 35f, rise);
        process.InitialVelocityMin = speed * 0.55f;
        process.InitialVelocityMax = speed * 1.5f;
        process.Gravity = new Vector3(0f, -speed * 0.9f, 0f);
        process.DampingMin = speed * 0.5f;
        process.DampingMax = speed * 1.1f;
        process.ScaleMin = size * 0.5f;
        process.ScaleMax = size;
        emitter.Restart();
    }

    public void Clear()
    {
        foreach (var emitter in _emitters)
        {
            emitter.Emitting = false;
        }
    }

    /// <summary>硬い芯と細い筋だけの、火花のテクスチャ。ぼやけた丸にはしない。</summary>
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

                // 芯は小さく硬く、縦の筋は細く長く伸ばす。
                var core = Mathf.Pow(Mathf.Clamp(1f - (distance * 3.2f), 0f, 1f), 1.5f);
                var streak = Mathf.Exp(-Mathf.Abs(nx) * 14f) * Mathf.Clamp(1f - Mathf.Abs(ny), 0f, 1f);
                var alpha = Mathf.Clamp(core + (streak * 0.85f), 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
