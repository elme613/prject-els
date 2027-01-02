# 音声クレジット

## 効果音

| ファイル | 用途 | 出典 |
|---|---|---|
| `SwingLight.mp3` | 軽い素振り | ElevenLabs Sound Effects v3 で生成 |
| `SwingHeavy.mp3` | 重い素振り | ElevenLabs Sound Effects v3 で生成 |
| `SwingDive.mp3` | 急降下攻撃の素振り | ElevenLabs Sound Effects v3 で生成 |
| `HitLight.mp3` | 軽いヒット | ElevenLabs Sound Effects v3 で生成 |
| `Land.mp3` | 着地 | ElevenLabs Sound Effects v3 で生成 |
| `HitMedium.mp3` | 中ヒット | ElevenLabs Sound Effects v3 で生成 |
| `HitHeavy.mp3` | 重いヒット | ElevenLabs Sound Effects v3 で生成 |
| `SkillFreeze.mp3` | スキル発動（暗転） | ElevenLabs Sound Effects v3 で生成 |
| `SkillCharge.mp3` | スキルの溜め | ElevenLabs Sound Effects v3 で生成 |
| `SkillBurst.mp3` | スキル炸裂 | ElevenLabs Sound Effects v3 で生成 |
| `SuperArmorHit.mp3` | スーパーアーマー中の相手へのヒット | ElevenLabs Sound Effects v3 で生成 |
| `BossTelegraph.mp3` | ボスの攻撃予告 | ElevenLabs Sound Effects v3 で生成 |
| `Wakeup.mp3` | 起き上がり | ElevenLabs Sound Effects v3 で生成 |
| `BowShot.mp3` | 弓の矢を放つ音 | ElevenLabs Sound Effects v3 で生成 |
| `MagicCast.mp3` | 杖の魔法弾・火球を放つ音 | ElevenLabs Sound Effects v3 で生成 |
| `Explosion.mp3` | 火球の着弾・爆発 | ElevenLabs Sound Effects v3 で生成 |

生成した音源から1発分を切り出し、切れ目のノイズを防ぐ短いフェードと音量の調整だけを行っている。EQやフィルタなどの音質加工はしていない。

上記にない効果音は起動時にコードで合成する。

ElevenLabs の無料プランで生成した音は商用利用できず、公開時には出典（elevenlabs.io）の表記が必要。

## BGM

| ファイル | 出典 |
|---|---|
| `stage_bgm.mp3`（道中・朝） | Google Flow Music で生成（`gflow-cli`） |
| `stage_dusk_bgm.mp3`（道中・黄昏） | Google Flow Music で生成（`gflow-cli`） |
| `stage_night_bgm.mp3`（道中・月光） | Google Flow Music で生成（`gflow-cli`） |
| `rest_bgm.mp3`（休憩エリア） | Google Flow Music で生成（`gflow-cli`） |
| `elite_boss_bgm.mp3`（精鋭ボス戦） | Google Flow Music で生成（`gflow-cli`） |
| `area_boss_bgm.mp3`（エリアボス戦） | Google Flow Music で生成（`gflow-cli`） |
| `boss_bgm.mp3`（大型ボス戦・対戦） | Google Flow Music で生成（`gflow-cli`） |
