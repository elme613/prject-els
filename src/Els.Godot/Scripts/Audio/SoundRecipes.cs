using System;

namespace Els.Game.Audio;

/// <summary>効果音ごとの合成手順。音色の調整はここだけで行う。</summary>
internal static class SoundRecipes
{
    public static byte[] Render(SoundId id) => Create(id).ToPcm16();

    private static SoundSynth Create(SoundId id) => id switch
    {
        // --- 剣の素振り ---
        // シュッ: 高めの風が素早く下がる。
        SoundId.SwingLight => new SoundSynth(0.2f, 11)
            .Noise(1f, 5200f, 1300f, 1.6f, 0.035f, 0.03f)
            .Noise(0.35f, 9000f, 4200f, 0.8f, 0.025f, 0.02f),

        // ブンッ: 太い刃が空気を押す低い風を足す。
        SoundId.SwingHeavy => new SoundSynth(0.32f, 12)
            .Noise(1f, 2900f, 420f, 1.7f, 0.06f, 0.05f)
            .Noise(0.7f, 700f, 170f, 1.4f, 0.07f, 0.055f)
            .Noise(0.25f, 7000f, 2400f, 0.8f, 0.045f, 0.03f),

        // ズバッ: 鋭い出だしと刃鳴りの後に、突っ込む風が尾を引く。
        SoundId.SwingDive => new SoundSynth(0.45f, 13)
            .Noise(0.8f, 8000f, 2600f, 0.9f, 0.006f, 0.035f)
            .Noise(1f, 4200f, 480f, 1.8f, 0.04f, 0.1f)
            .Noise(0.5f, 800f, 200f, 1.4f, 0.05f, 0.1f)
            .Metal(0.12f, 2350f, 0.09f),

        // --- ヒット ---
        // パシッ
        SoundId.HitLight => new SoundSynth(0.2f, 21)
            .Tone(0.8f, 260f, 90f, 0.05f, 0.001f, 0.035f)
            .Noise(1f, 5200f, 1900f, 0.8f, 0.0008f, 0.014f)
            .Metal(0.1f, 2900f, 0.04f)
            .Drive(1.6f),

        // ズバァン: 当たった直後に斬り裂く「ズバァ」を重ねる。
        SoundId.HitMedium => new SoundSynth(0.34f, 22)
            .Tone(1f, 220f, 55f, 0.07f, 0.001f, 0.06f)
            .Noise(1f, 4600f, 1300f, 0.8f, 0.0008f, 0.02f)
            .Noise(0.5f, 6200f, 1600f, 1.1f, 0.018f, 0.05f, start: 0.012f)
            .Metal(0.13f, 2500f, 0.07f)
            .Drive(1.9f),

        // ドゴォン: 深い低音と、崩れるような低いうなりを長めに残す。
        SoundId.HitHeavy => new SoundSynth(0.55f, 23)
            .Tone(1f, 220f, 42f, 0.1f, 0.001f, 0.12f)
            .Noise(0.95f, 3600f, 700f, 0.7f, 0.0008f, 0.028f)
            .Noise(0.6f, 900f, 130f, 0.9f, 0.01f, 0.1f)
            .Noise(0.3f, 5600f, 1500f, 1.1f, 0.02f, 0.06f, start: 0.015f)
            .Metal(0.1f, 1900f, 0.09f)
            .Drive(2.4f),

        // --- 着地・復帰 ---
        // トンッ
        SoundId.Land => new SoundSynth(0.13f, 41)
            .Tone(1f, 170f, 85f, 0.04f, 0.002f, 0.024f)
            .Noise(0.35f, 1500f, 500f, 0.8f, 0.001f, 0.012f),

        // シュワッ
        SoundId.Wakeup => new SoundSynth(0.34f, 43)
            .Noise(1f, 1500f, 5200f, 1.3f, 0.09f, 0.055f)
            .Tone(0.22f, 420f, 840f, 0.18f, 0.06f, 0.06f),

        // --- スキル ---
        // キュイィン…: 時間が止まる鋭い響きに、吸い込まれるような風と低いうなりを重ねる。
        SoundId.SkillFreeze => new SoundSynth(0.75f, 51)
            .Metal(0.5f, 1480f, 0.24f)
            .Tone(0.5f, 520f, 1560f, 0.2f, 0.05f, 0.14f)
            .Noise(0.6f, 900f, 6800f, 1.5f, 0.16f, 0.07f)
            .Tone(0.7f, 130f, 48f, 0.3f, 0.004f, 0.2f),

        // ギュイィィィ…: 力を引き絞る約1秒の上昇音。低いうなりですぐに立ち上がり、次の一撃を振り始める瞬間（鳴り始めから約0.93秒）に
        // 最も高まってから、炸裂音へすっと譲る。長さはグランドクロスの溜め（1段目の終わりから2段目まで59F）に合わせる。
        SoundId.SkillCharge => new SoundSynth(1.1f, 54)
            .Tone(0.35f, 95f, 190f, 0.9f, 0.06f, 0.6f)
            .Tone(0.8f, 140f, 990f, 0.94f, 0.9f, 0.05f)
            .Tone(0.35f, 280f, 1980f, 0.94f, 0.92f, 0.045f)
            .Noise(0.7f, 600f, 6800f, 1.6f, 0.93f, 0.04f)
            .Drive(1.5f),

        // ズドォォン: 重い爆発の後に、斬り裂く風と地響きを長く残す。
        SoundId.SkillBurst => new SoundSynth(0.95f, 52)
            .Tone(1f, 170f, 32f, 0.2f, 0.001f, 0.24f)
            .Noise(1f, 5200f, 500f, 0.7f, 0.001f, 0.06f)
            .Noise(0.8f, 1100f, 90f, 0.8f, 0.012f, 0.22f)
            .Noise(0.35f, 7600f, 1700f, 1.1f, 0.03f, 0.11f, start: 0.02f)
            .Metal(0.12f, 1650f, 0.16f)
            .Drive(2.6f),

        // ガキィン
        SoundId.SuperArmorHit => new SoundSynth(0.42f, 53)
            .Metal(1f, 1180f, 0.13f)
            .Metal(0.5f, 2630f, 0.06f)
            .Tone(0.6f, 240f, 110f, 0.04f, 0.001f, 0.05f)
            .Noise(0.6f, 6400f, 2600f, 0.9f, 0.0008f, 0.012f)
            .Drive(1.7f),

        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };
}
