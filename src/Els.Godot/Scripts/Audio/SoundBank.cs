using System;
using Godot;

namespace Els.Game.Audio;

/// <summary>
/// 全効果音の波形と基準音量。既定では起動時に合成し、
/// <c>res://Audio/{SoundId}.wav</c>（または <c>.ogg</c>）を置けば、その音だけファイルに差し替わる。
/// </summary>
internal sealed class SoundBank
{
    private const string OverrideDirectory = "res://Audio/";

    private readonly AudioStream[] _streams;

    public SoundBank()
    {
        var ids = Enum.GetValues<SoundId>();
        _streams = new AudioStream[ids.Length];
        foreach (var id in ids)
        {
            _streams[(int)id] = LoadOverride(id) ?? Synthesize(id);
        }
    }

    public AudioStream this[SoundId id] => _streams[(int)id];

    /// <summary>音どうしのバランス。よく鳴る素振りと着地は控えめにし、ヒットを主役にする。</summary>
    public static float GetVolumeDb(SoundId id) => id switch
    {
        SoundId.HitHeavy => 0f,
        SoundId.HitMedium => -2f,
        SoundId.HitLight => -4f,
        SoundId.SwingDive => -7f,
        SoundId.SwingHeavy => -8f,
        SoundId.SwingLight => -11f,
        SoundId.Land => -11f,
        _ => -14f,
    };

    private static AudioStream? LoadOverride(SoundId id)
    {
        foreach (var extension in (ReadOnlySpan<string>)[".wav", ".ogg"])
        {
            var path = $"{OverrideDirectory}{id}{extension}";
            if (ResourceLoader.Exists(path))
            {
                return ResourceLoader.Load<AudioStream>(path);
            }
        }

        return null;
    }

    private static AudioStreamWav Synthesize(SoundId id) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits,
        MixRate = SoundSynth.SampleRate,
        Stereo = false,
        Data = SoundRecipes.Render(id),
    };
}
