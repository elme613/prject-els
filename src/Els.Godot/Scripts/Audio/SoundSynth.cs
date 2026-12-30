using System;
using System.Buffers.Binary;

namespace Els.Game.Audio;

/// <summary>
/// 効果音を層の重ね合わせで合成する。Godot に依存せず、同じ手順からは常に同じ波形ができる。
/// 各層は最大振幅を 1 に揃えてから gain を掛けるので、gain がそのまま層どうしの音量比になる。
/// </summary>
internal sealed class SoundSynth
{
    public const int SampleRate = 44100;

    /// <summary>仕上がりの最大振幅。音ごとの音量差は再生側で付ける。</summary>
    private const float Peak = 0.89f;

    private readonly float[] _mix;
    private readonly Random _random;

    public SoundSynth(float seconds, int seed)
    {
        _mix = new float[(int)(seconds * SampleRate)];
        _random = new Random(seed);
    }

    /// <summary>通す高さが <paramref name="fromHz"/> から <paramref name="toHz"/> へ動く帯域ノイズ。風切り音や衝撃の「バシッ」に使う。</summary>
    /// <param name="q">帯域の鋭さ。大きいほど笛のような音程感が出る。</param>
    /// <param name="attack">立ち上がりの秒数。</param>
    /// <param name="decay">立ち上がった後、音量が約 1/3 になるまでの秒数。</param>
    public SoundSynth Noise(float gain, float fromHz, float toHz, float q, float attack, float decay, float start = 0f)
    {
        var layer = new float[_mix.Length - ToSamples(start)];
        var sweep = attack + (decay * 2f);
        float low = 0f, band = 0f;
        for (var i = 0; i < layer.Length; i++)
        {
            // 周波数を動かしても破綻しない状態変数フィルタ（TPT型）のバンドパス出力。
            var t = (float)i / SampleRate;
            var g = MathF.Tan(MathF.PI * Sweep(fromHz, toHz, t / sweep) / SampleRate);
            var damping = 1f / q;
            var input = (_random.NextSingle() * 2f) - 1f;
            var high = (input - low - ((g + damping) * band)) / (1f + (g * (g + damping)));
            var center = (g * high) + band;
            band = (g * high) + center;
            var bottom = (g * center) + low;
            low = (g * center) + bottom;
            layer[i] = center * Envelope(t, attack, decay);
        }

        return Add(layer, gain, start);
    }

    /// <summary>音程が <paramref name="fromHz"/> から <paramref name="toHz"/> へ動く音。</summary>
    /// <param name="sweep">音程が動き切るまでの秒数。</param>
    /// <param name="triangle">0 で正弦波、1 で三角波。</param>
    public SoundSynth Tone(
        float gain, float fromHz, float toHz, float sweep, float attack, float decay, float start = 0f, float triangle = 0f)
    {
        var layer = new float[_mix.Length - ToSamples(start)];
        var phase = 0f;
        for (var i = 0; i < layer.Length; i++)
        {
            var t = (float)i / SampleRate;
            var sine = MathF.Sin(phase * MathF.Tau);
            var wave = sine + (((MathF.Asin(Math.Clamp(sine, -1f, 1f)) * 2f / MathF.PI) - sine) * triangle);
            layer[i] = wave * Envelope(t, attack, decay);
            phase = (phase + (Sweep(fromHz, toHz, t / sweep) / SampleRate)) % 1f;
        }

        return Add(layer, gain, start);
    }

    /// <summary>刃の金属的な響き。整数倍にならない倍音を重ね、高い成分ほど小さく、早く消す。</summary>
    public SoundSynth Metal(float gain, float baseHz, float decay, float start = 0f)
    {
        ReadOnlySpan<float> ratios = [1f, 1.483f, 2.127f, 2.891f];
        for (var i = 0; i < ratios.Length; i++)
        {
            var hz = baseHz * ratios[i];
            Tone(gain / ((i + 1) * (i + 1)), hz, hz * 0.985f, decay, 0.003f, decay / ratios[i], start);
        }

        return this;
    }

    /// <summary>全体を滑らかに歪ませる。音圧を上げ、低音に小さなスピーカーでも聞こえる倍音を足す。</summary>
    public SoundSynth Drive(float amount)
    {
        Normalize(_mix, 1f);
        for (var i = 0; i < _mix.Length; i++)
        {
            _mix[i] = MathF.Tanh(_mix[i] * amount);
        }

        return this;
    }

    /// <summary>
    /// ここまでに重ねた全体の、<paramref name="cutoffHz"/> より上を1オクターブあたり 12dB で滑らかに落とす。
    /// <see cref="Drive"/> で増えた倍音も丸めるため、最後に掛ける。
    /// </summary>
    public SoundSynth LowPass(float cutoffHz)
    {
        // 遮断周波数の付近が盛り上がらない、バターワース特性の状態変数フィルタ（TPT型）。
        var g = MathF.Tan(MathF.PI * cutoffHz / SampleRate);
        var damping = MathF.Sqrt(2f);
        float low = 0f, band = 0f;
        for (var i = 0; i < _mix.Length; i++)
        {
            var high = (_mix[i] - low - ((g + damping) * band)) / (1f + (g * (g + damping)));
            var center = (g * high) + band;
            band = (g * high) + center;
            var bottom = (g * center) + low;
            low = (g * center) + bottom;
            _mix[i] = bottom;
        }

        return this;
    }

    /// <summary>16bit・モノラル・リトルエンディアンのPCMにする。</summary>
    public byte[] ToPcm16()
    {
        // 途中で切れるときの「プツッ」を防ぐため、終わりの 10ms で必ず無音にする。
        var fade = Math.Min(ToSamples(0.01f), _mix.Length);
        for (var i = 0; i < fade; i++)
        {
            _mix[_mix.Length - 1 - i] *= (float)i / fade;
        }

        Normalize(_mix, Peak);
        var pcm = new byte[_mix.Length * sizeof(short)];
        for (var i = 0; i < _mix.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * sizeof(short)), (short)(_mix[i] * short.MaxValue));
        }

        return pcm;
    }

    private SoundSynth Add(float[] layer, float gain, float start)
    {
        Normalize(layer, gain);
        var offset = ToSamples(start);
        for (var i = 0; i < layer.Length; i++)
        {
            _mix[offset + i] += layer[i];
        }

        return this;
    }

    private static void Normalize(float[] samples, float peak)
    {
        var max = 0f;
        foreach (var sample in samples)
        {
            max = MathF.Max(max, MathF.Abs(sample));
        }

        if (max <= 0f)
        {
            return;
        }

        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= peak / max;
        }
    }

    private static int ToSamples(float seconds) => (int)(seconds * SampleRate);

    /// <summary>音程の聞こえ方に合わせ、対数で等速に動かす。</summary>
    private static float Sweep(float from, float to, float t) => from * MathF.Pow(to / from, Math.Clamp(t, 0f, 1f));

    private static float Envelope(float t, float attack, float decay)
    {
        if (t >= attack)
        {
            return MathF.Exp((attack - t) / decay);
        }

        var rise = MathF.Sin(t / attack * MathF.PI * 0.5f);
        return rise * rise;
    }
}
