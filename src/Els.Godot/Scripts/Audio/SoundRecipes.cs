using System;

namespace Els.Game.Audio;

/// <summary>
/// 効果音ごとの合成手順。音色の調整はここだけで行う。
/// 連打しても耳に刺さらないよう、芯は 100〜1000Hz に置き、3kHz より上は出だしのキレに要る分だけにして最後に <see cref="SoundSynth.LowPass"/> で丸める。
/// </summary>
internal static class SoundRecipes
{
    public static byte[] Render(SoundId id) => Create(id).ToPcm16();

    private static SoundSynth Create(SoundId id) => id switch
    {
        // --- 剣の素振り ---
        // シュッ: 柔らかい風が素早く下がる。
        SoundId.SwingLight => new SoundSynth(0.2f, 11)
            .Noise(1f, 2600f, 750f, 0.9f, 0.035f, 0.03f)
            .Noise(0.4f, 900f, 350f, 0.9f, 0.04f, 0.03f)
            .LowPass(4200f),

        // ブンッ: 太い刃が空気を押す低い風を足す。
        SoundId.SwingHeavy => new SoundSynth(0.32f, 12)
            .Noise(1f, 1700f, 320f, 1f, 0.06f, 0.05f)
            .Noise(0.8f, 600f, 150f, 1.1f, 0.07f, 0.055f)
            .LowPass(3600f),

        // ズバッ: 短い出だしの後に、突っ込む風が尾を引く。
        SoundId.SwingDive => new SoundSynth(0.45f, 13)
            .Noise(0.5f, 3400f, 1300f, 0.8f, 0.006f, 0.035f)
            .Noise(1f, 2200f, 360f, 1f, 0.04f, 0.1f)
            .Noise(0.7f, 700f, 180f, 1.1f, 0.05f, 0.1f)
            .LowPass(4000f),

        // --- ヒット ---
        // パシッ
        SoundId.HitLight => new SoundSynth(0.2f, 21)
            .Tone(1f, 270f, 95f, 0.05f, 0.001f, 0.04f)
            .Noise(0.9f, 3200f, 1000f, 0.7f, 0.001f, 0.016f)
            .Noise(0.35f, 700f, 320f, 0.8f, 0.002f, 0.03f)
            .Drive(1.4f)
            .LowPass(6500f),

        // ズバァン: 当たった直後に斬り裂く「ズバァ」を重ねる。
        SoundId.HitMedium => new SoundSynth(0.34f, 22)
            .Tone(1f, 230f, 62f, 0.07f, 0.001f, 0.065f)
            .Noise(0.95f, 3000f, 800f, 0.7f, 0.001f, 0.022f)
            .Noise(0.5f, 2800f, 800f, 0.8f, 0.018f, 0.05f, start: 0.012f)
            .Drive(1.6f)
            .LowPass(6000f),

        // ドゴォン: 深い低音と、崩れるような低いうなりを長めに残す。
        SoundId.HitHeavy => new SoundSynth(0.55f, 23)
            .Tone(1f, 220f, 45f, 0.1f, 0.001f, 0.12f)
            .Noise(0.9f, 2300f, 500f, 0.7f, 0.001f, 0.03f)
            .Noise(0.7f, 900f, 130f, 0.8f, 0.01f, 0.1f)
            .Noise(0.25f, 2600f, 800f, 0.8f, 0.02f, 0.06f, start: 0.015f)
            .Drive(1.9f)
            .LowPass(5500f),

        // --- 着地・復帰 ---
        // トンッ
        SoundId.Land => new SoundSynth(0.13f, 41)
            .Tone(1f, 170f, 85f, 0.04f, 0.002f, 0.024f)
            .Noise(0.35f, 1500f, 500f, 0.8f, 0.001f, 0.012f),

        // シュワッ
        SoundId.Wakeup => new SoundSynth(0.34f, 43)
            .Noise(1f, 700f, 2200f, 0.9f, 0.09f, 0.055f)
            .Tone(0.22f, 330f, 660f, 0.18f, 0.06f, 0.06f)
            .LowPass(3800f),

        // --- スキル ---
        // フォォン…: 時間が止まる澄んだ響きに、吸い込まれるような風と低いうなりを重ねる。
        SoundId.SkillFreeze => new SoundSynth(0.75f, 51)
            .Metal(0.2f, 740f, 0.22f)
            .Tone(0.45f, 330f, 880f, 0.2f, 0.05f, 0.14f)
            .Noise(0.5f, 600f, 2600f, 1f, 0.16f, 0.07f)
            .Tone(1f, 140f, 55f, 0.3f, 0.004f, 0.2f)
            .LowPass(4000f),

        // ギュイィィィ…: 力を引き絞る約1秒の上昇音。低いうなりですぐに立ち上がり、次の一撃を振り始める瞬間（鳴り始めから約0.93秒）に
        // 最も高まってから、炸裂音へすっと譲る。長さはグランドクロスの溜め（1段目の終わりから2段目まで59F）に合わせる。
        SoundId.SkillCharge => new SoundSynth(1.1f, 54)
            .Tone(0.5f, 95f, 190f, 0.9f, 0.06f, 0.6f)
            .Tone(0.8f, 120f, 660f, 0.94f, 0.9f, 0.05f)
            .Tone(0.2f, 240f, 1320f, 0.94f, 0.92f, 0.045f)
            .Noise(0.6f, 450f, 2600f, 1f, 0.93f, 0.04f)
            .Drive(1.3f)
            .LowPass(3800f),

        // ズドォォン: 重い爆発の後に、斬り裂く風と地響きを長く残す。
        SoundId.SkillBurst => new SoundSynth(0.95f, 52)
            .Tone(1f, 180f, 38f, 0.2f, 0.001f, 0.24f)
            .Noise(0.95f, 2800f, 400f, 0.7f, 0.001f, 0.06f)
            .Noise(0.9f, 1100f, 100f, 0.8f, 0.012f, 0.22f)
            .Noise(0.3f, 3000f, 900f, 0.8f, 0.03f, 0.11f, start: 0.02f)
            .Drive(2f)
            .LowPass(5500f),

        // ドゴッ: 分厚い鎧に受け止められた、鈍く重い打撃。金属の響きは足さず、低い胴鳴りと詰まったノイズだけで作る。
        SoundId.SuperArmorHit => new SoundSynth(0.34f, 53)
            .Tone(1f, 190f, 58f, 0.06f, 0.001f, 0.08f)
            .Noise(0.7f, 800f, 200f, 0.8f, 0.002f, 0.045f)
            .Noise(0.55f, 1700f, 500f, 0.7f, 0.001f, 0.016f)
            .Drive(1.5f)
            .LowPass(3000f),

        // ポコォン: 短い2連の上がる響きで、溜めの始まりを知らせる。
        SoundId.BossTelegraph => new SoundSynth(0.42f, 55)
            .Tone(0.6f, 587f, 600f, 0.06f, 0.006f, 0.05f)
            .Tone(0.8f, 880f, 905f, 0.1f, 0.006f, 0.1f, start: 0.08f)
            .Metal(0.12f, 1175f, 0.08f, start: 0.08f)
            .Tone(0.6f, 160f, 90f, 0.15f, 0.004f, 0.1f)
            .LowPass(4000f),

        // --- 弓と杖 ---
        // ビュンッ: 弦の短い震えの後に、矢が風を切る。
        SoundId.BowShot => new SoundSynth(0.26f, 61)
            .Tone(0.9f, 340f, 150f, 0.05f, 0.001f, 0.035f)
            .Noise(1f, 3000f, 900f, 0.9f, 0.012f, 0.05f)
            .LowPass(4500f),

        // ボシュッ: 炎が膨らむ低い風に、かすかなきらめきを重ねる。
        SoundId.MagicCast => new SoundSynth(0.36f, 62)
            .Noise(1f, 500f, 1700f, 0.9f, 0.03f, 0.07f)
            .Tone(0.6f, 220f, 520f, 0.12f, 0.01f, 0.06f)
            .Tone(0.12f, 880f, 1320f, 0.1f, 0.015f, 0.08f, start: 0.02f)
            .LowPass(4000f),

        // ドォン
        SoundId.Explosion => new SoundSynth(0.6f, 63)
            .Tone(1f, 160f, 42f, 0.14f, 0.001f, 0.14f)
            .Noise(1f, 2200f, 240f, 0.7f, 0.002f, 0.08f)
            .Noise(0.7f, 800f, 100f, 0.8f, 0.012f, 0.14f)
            .Drive(1.8f)
            .LowPass(5000f),

        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };
}
