using System;
using Godot;

namespace Els.Game.Audio;

/// <summary>
/// 全効果音の波形と基準音量。既定では起動時に合成し、
/// <c>res://Audio/{SoundId}.wav</c>（または <c>.ogg</c>、<c>.mp3</c>）を置けば、その音だけファイルに差し替わる。
/// </summary>
internal sealed class SoundBank
{
    private const string OverrideDirectory = "res://Audio/";

    private readonly AudioStream[] _streams;

    /// <summary>差し替えたファイルごとの録音レベルの補正。合成音は揃っているので 0。</summary>
    private readonly float[] _trimDb;

    public SoundBank()
    {
        var ids = Enum.GetValues<SoundId>();
        _streams = new AudioStream[ids.Length];
        _trimDb = new float[ids.Length];
        foreach (var id in ids)
        {
            var stream = LoadOverride(id);
            if (stream is AudioStreamMP3 mp3)
            {
                mp3.Loop = false;
                _trimDb[(int)id] = GetMp3TrimDb(id);
            }

            _streams[(int)id] = stream ?? Synthesize(id);
        }
    }

    public AudioStream this[SoundId id] => _streams[(int)id];

    /// <summary>音どうしのバランス。よく鳴る素振りと着地は控えめにし、ヒットを主役にする。</summary>
    public float GetVolumeDb(SoundId id) => _trimDb[(int)id] + GetMixVolumeDb(id);

    private static float GetMixVolumeDb(SoundId id) => id switch
    {
        SoundId.HitHeavy or SoundId.SkillBurst => 0f,
        SoundId.SkillFreeze => -2f,
        SoundId.SkillCharge => -6f,
        SoundId.BossTelegraph => -9f,
        SoundId.SuperArmorHit => -1f,
        SoundId.HitMedium => -2f,
        SoundId.Explosion => -3f,
        SoundId.BowShot or SoundId.MagicCast => -9f,
        SoundId.HitLight => -4f,
        SoundId.SwingDive => -7f,
        SoundId.SwingHeavy => -8f,
        SoundId.SwingLight => -11f,
        SoundId.Land => -11f,
        _ => -14f,
    };

    /// <summary>
    /// 同梱のMP3は録音レベルがばらばらなので、聞こえる大きさを揃える。
    /// 単独で鳴らしてもリミッターで潰れないよう、<see cref="GetMixVolumeDb"/> を足したピークが -1dB を超えない範囲に収める。
    /// </summary>
    private static float GetMp3TrimDb(SoundId id) => id switch
    {
        SoundId.SwingLight => -1.5f,
        SoundId.BowShot => 6f,
        SoundId.Wakeup => 4f,
        SoundId.MagicCast => -2f,
        SoundId.SkillFreeze => 0f,
        SoundId.HitLight => 0f,
        SoundId.Explosion => 1.5f,
        SoundId.HitMedium => 0f,
        SoundId.SwingHeavy => 1f,
        SoundId.HitHeavy => -1.5f,
        SoundId.SkillBurst => 0f,
        _ => 0f,
    };

    private static AudioStream? LoadOverride(SoundId id)
    {
        foreach (var extension in (ReadOnlySpan<string>)[".wav", ".ogg", ".mp3"])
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
