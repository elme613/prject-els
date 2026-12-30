using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Audio;

/// <summary>
/// BGMを流し、Simの出来事を効果音にする。Simへは一切書き戻さないので、鳴っても鳴らなくても対戦の結果は変わらない。
/// </summary>
[GlobalClass]
public partial class BattleAudio : Node
{
    private const int VoiceCount = 12;
    private const float PitchJitter = 0.06f;

    /// <summary>同じティックに同じ音が重なったとき（2体同時ヒットなど）、2つ目以降を下げる量。</summary>
    private const float StackedVolumeDb = -6f;

    /// <summary>判定が出る何ティック前に素振り音を鳴らすか。音の盛り上がりを刃が届く瞬間に合わせる。</summary>
    private const int SwingLeadTicks = 3;

    /// <summary>ヒットストップがこれ以上の技を、中・重の音にする。</summary>
    private const int MediumHitstopTicks = 5;
    private const int HeavyHitstopTicks = 7;

    private const string BgmPath = "res://Audio/stage_bgm.mp3";

    private static readonly StringName BusName = "SE";
    private static readonly StringName BgmBusName = "BGM";

    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[VoiceCount];
    private readonly RandomNumberGenerator _random = new();
    private SoundBank _bank = null!;
    private int _nextVoice;
    private uint _playedThisTick;
    private int _bus;
    private int _bgmBus;
    private AudioStreamPlayer? _bgm;
    private bool _muted;

    /// <summary>効果音全体の音量。</summary>
    [Export] public float MasterVolumeDb { get; set; } = -6f;

    /// <summary>BGMの音量。</summary>
    [Export] public float BgmVolumeDb { get; set; } = -12f;

    /// <summary>効果音とBGMをまとめて消す。</summary>
    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            AudioServer.SetBusMute(_bus, value);
            AudioServer.SetBusMute(_bgmBus, value);
        }
    }

    public override void _Ready()
    {
        _bus = PrepareBus();
        _bank = new SoundBank();
        for (var i = 0; i < VoiceCount; i++)
        {
            _voices[i] = new AudioStreamPlayer { Name = $"Voice{i}", Bus = BusName };
            AddChild(_voices[i]);
        }

        StartBgm();
    }

    /// <summary>鳴っている音を止めてから終わる。再生中のまま終了すると、リソースの解放漏れが報告される。</summary>
    public override void _ExitTree()
    {
        _bgm?.Stop();
        foreach (var voice in _voices)
        {
            voice.Stop();
        }

        // 再生の解放は音声スレッドで行われるので、少しだけ待つ。
        OS.DelayMsec(100);
    }

    /// <summary>1ティック分の通知を始める。全ファイターの <see cref="OnFighterTick"/> より前に呼ぶ。</summary>
    public void BeginTick() => _playedThisTick = 0;

    /// <summary>ファイター1体に、このティックで起きた出来事を鳴らす。</summary>
    public void OnFighterTick(in FighterState previous, in FighterState current, FighterEvents events, FighterSpec spec)
    {
        PlayMovement(events);
        PlaySwing(previous, current, events, spec);
        if ((events & FighterEvents.SuperArmorAbsorbed) != 0)
        {
            Play(SoundId.SuperArmorHit);
        }

        if ((events & FighterEvents.HitReceived) != 0)
        {
            // 蓄積でダウンしたときは、軽い技でも決め手として重い音にする。
            var heavy = current.HitstopTimer >= HeavyHitstopTicks || (events & FighterEvents.KnockedDown) != 0;
            Play(heavy ? SoundId.HitHeavy
                : current.HitstopTimer >= MediumHitstopTicks ? SoundId.HitMedium
                : SoundId.HitLight);
        }
    }

    /// <summary>着地と起き上がりだけを鳴らす。ジャンプ・ダッシュ・急降下（その着地を含む）は無音。</summary>
    private void PlayMovement(FighterEvents events)
    {
        if ((events & FighterEvents.Landed) != 0 && (events & FighterEvents.FastFallLanded) == 0)
        {
            Play(SoundId.Land);
        }

        if ((events & FighterEvents.WakeupStarted) != 0)
        {
            Play(SoundId.Wakeup);
        }
    }

    private void PlaySwing(in FighterState previous, in FighterState current, FighterEvents events, FighterSpec spec)
    {
        if (current.ActiveMove == MoveId.None)
        {
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        if (move.SkillFreezeTicks > 0)
        {
            if ((events & FighterEvents.SkillActivated) != 0)
            {
                Play(SoundId.SkillFreeze);
            }

            if (MoveCue.Reached(previous, current, MoveCue.GetBurstTick(move)))
            {
                Play(SoundId.SkillBurst);
            }

            // 1段だけの技は、振りの音を炸裂音に任せる。
            if (move.SecondHitbox is null)
            {
                return;
            }
        }

        if (MoveCue.Reached(previous, current, Mathf.Max(move.Hitbox.StartTick - SwingLeadTicks, 1)))
        {
            Play(move.DiveStartTick > 0 ? SoundId.SwingDive
                : move.Hitbox.HitstopTicks >= MediumHitstopTicks ? SoundId.SwingHeavy
                : SoundId.SwingLight);
        }
    }

    private void Play(SoundId id)
    {
        var bit = 1u << (int)id;
        var stacked = (_playedThisTick & bit) != 0;
        _playedThisTick |= bit;

        var voice = TakeVoice();
        voice.Stream = _bank[id];
        voice.VolumeDb = _bank.GetVolumeDb(id) + (stacked ? StackedVolumeDb : 0f);
        voice.PitchScale = _random.RandfRange(1f - PitchJitter, 1f + PitchJitter);
        voice.Play();
    }

    /// <summary>空いている再生枠を順に使う。すべて鳴っていれば、最も前に鳴らし始めた枠を譲ってもらう。</summary>
    private AudioStreamPlayer TakeVoice()
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            var index = (_nextVoice + i) % VoiceCount;
            if (!_voices[index].Playing)
            {
                _nextVoice = (index + 1) % VoiceCount;
                return _voices[index];
            }
        }

        var oldest = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % VoiceCount;
        return oldest;
    }

    private void StartBgm()
    {
        _bgmBus = AudioServer.GetBusIndex(BgmBusName);
        if (_bgmBus < 0)
        {
            _bgmBus = AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(_bgmBus, BgmBusName);
        }

        AudioServer.SetBusMute(_bgmBus, _muted);

        if (!ResourceLoader.Exists(BgmPath))
        {
            return;
        }

        var stream = ResourceLoader.Load<AudioStreamMP3>(BgmPath);
        stream.Loop = true;
        _bgm = new AudioStreamPlayer { Name = "BgmPlayer", Stream = stream, Bus = BgmBusName, VolumeDb = BgmVolumeDb };
        AddChild(_bgm);
        _bgm.Play();
    }

    /// <summary>効果音専用のバスを用意する。同時に多く鳴っても割れないよう、最後にリミッターを通す。</summary>
    private int PrepareBus()
    {
        var bus = AudioServer.GetBusIndex(BusName);
        if (bus < 0)
        {
            bus = AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(bus, BusName);
            AudioServer.AddBusEffect(bus, new AudioEffectHardLimiter { CeilingDb = -1f });
        }

        AudioServer.SetBusVolumeDb(bus, MasterVolumeDb);
        AudioServer.SetBusMute(bus, _muted);
        return bus;
    }
}
