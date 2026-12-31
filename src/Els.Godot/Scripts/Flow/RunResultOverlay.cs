using System;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ランの決着後に、戦績と受け取った報酬を見せる画面。報酬の計算と保存は済ませてから開く。</summary>
public partial class RunResultOverlay : CanvasLayer
{
    private const int ResultLayer = 30;
    private const float FadeSeconds = 0.3f;

    /// <summary>経験値のバーが伸び始めるまでと、伸び切るまでの秒数。</summary>
    private const float ExpDelay = 0.5f;
    private const float ExpSeconds = 1.3f;

    private ColorRect _shade = null!;
    private Label _title = null!;
    private Label _rank = null!;
    private GridContainer _stats = null!;
    private Label _level = null!;
    private GaugeBar _exp = null!;
    private Label _levelUp = null!;
    private Label _expGained = null!;
    private Label _shards = null!;
    private Label _unlockTitle = null!;
    private Label _unlocks = null!;
    private MetaProgress _before;
    private RunReward _reward;
    private float _age;

    public event Action? ReturnRequested;
    public event Action? RetryRequested;

    public override void _Ready()
    {
        Layer = ResultLayer;
        Visible = false;
        (_shade, var rows) = MenuUi.AddCenteredOverlay(this, 0.74f);
        rows.AddThemeConstantOverride("separation", 14);
        _title = MenuUi.AddLabel(rows, "", 54, MenuUi.Gold, 14);
        _title.HorizontalAlignment = HorizontalAlignment.Center;

        var columns = MenuUi.AddRow(rows, 18);
        var record = MenuUi.AddCard(columns, 8);
        record.CustomMinimumSize = new Vector2(400f, 0f);
        var recordHead = MenuUi.AddLabel(record, "戦績", 17, MenuUi.Sky);
        recordHead.HorizontalAlignment = HorizontalAlignment.Center;
        _rank = MenuUi.AddLabel(record, "", 96, MenuUi.Gold, 18);
        _rank.HorizontalAlignment = HorizontalAlignment.Center;
        _rank.CustomMinimumSize = new Vector2(0f, 118f);
        _stats = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _stats.AddThemeConstantOverride("h_separation", 44);
        _stats.AddThemeConstantOverride("v_separation", 6);
        record.AddChild(_stats);

        var reward = MenuUi.AddCard(columns, 10);
        reward.CustomMinimumSize = new Vector2(400f, 0f);
        MenuUi.AddLabel(reward, "報酬", 17, MenuUi.Sky).HorizontalAlignment = HorizontalAlignment.Center;
        var levelRow = MenuUi.AddRow(reward);
        _level = MenuUi.AddLabel(levelRow, "", 24);
        _level.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _levelUp = MenuUi.AddLabel(levelRow, "LEVEL UP!!", 22, MenuUi.Gold, 6);
        _exp = new GaugeBar { Caption = "EXP", FillColor = new Color("f0b429"), CustomMinimumSize = new Vector2(0f, 26f) };
        reward.AddChild(_exp);
        _expGained = MenuUi.AddLabel(reward, "", 19);
        _shards = MenuUi.AddLabel(reward, "", 19, new Color("9fe8ff"));
        reward.AddChild(new HSeparator());
        _unlockTitle = MenuUi.AddLabel(reward, "", 17, MenuUi.Gold);
        _unlocks = MenuUi.AddParagraph(reward, "", 17);

        var buttons = MenuUi.AddRow(rows, 18);
        buttons.Alignment = BoxContainer.AlignmentMode.Center;
        MenuUi.AddButton(buttons, "拠点へ戻る", 22, new Vector2(240f, 56f), new Color("4a90d9"), () => ReturnRequested?.Invoke());
        MenuUi.AddButton(buttons, "もう一度出撃", 22, new Vector2(240f, 56f), new Color("e08a2e"), () => RetryRequested?.Invoke());
    }

    /// <param name="before">報酬を受け取る前の成長の状態。</param>
    public void Open(in MetaProgress before, in RunResult result, in RunReward reward)
    {
        (_before, _reward) = (before, reward);
        _age = 0f;
        Visible = true;
        _title.Text = result.Cleared ? "RUN CLEAR!!" : "DEFEATED...";
        _title.AddThemeColorOverride("font_color", result.Cleared ? MenuUi.Gold : new Color("f0747a"));
        _rank.Text = result.Cleared ? result.Rank.ToString() : "—";
        _rank.AddThemeColorOverride("font_color", !result.Cleared ? new Color("8a94a6") : DungeonHud.GetRankColor(result.Rank));

        MenuUi.Clear(_stats);
        AddStat("到達フロア", result.FloorReached == RunRules.BossFloor ? $"{result.FloorReached} / {RunRules.FloorCount}（BOSS）" : $"{result.FloorReached} / {RunRules.FloorCount}");
        AddStat("タイム", DungeonHud.FormatTime(result.ElapsedTicks), result.Cleared && reward.After.BestClearTicks == result.ElapsedTicks);
        AddStat("最大コンボ", $"{result.MaxCombo} HIT", result.MaxCombo > before.BestCombo);
        AddStat("撃破数", $"{result.EnemiesDefeated}");
        AddStat("被ダメージ", $"{result.DamageTaken}");

        _expGained.Text = $"獲得EXP　　　+{reward.ExpGained}";
        _shards.Text = $"遺跡シャード　+{reward.ShardsGained}　（所持 {reward.After.Shards}）";
        var names = string.Empty;
        foreach (var unlock in UnlockCatalog.All)
        {
            if (reward.NewUnlocks.Contains(unlock.Id))
            {
                names += $"{(names.Length > 0 ? "\n" : "")}★ {GetCategoryName(unlock.Category)}「{unlock.DisplayName}」";
            }
        }

        _unlockTitle.Text = names.Length > 0 ? "新しい着せ替えを解放！" : "新しい着せ替えの解放はありません";
        _unlockTitle.AddThemeColorOverride("font_color", names.Length > 0 ? MenuUi.Gold : MenuUi.Hint);
        _unlocks.Text = names;
        Animate();
    }

    public void Close() => Visible = false;

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            Animate();
        }
    }

    internal static string GetCategoryName(UnlockCategory category) => category switch
    {
        UnlockCategory.Hat => "帽子",
        UnlockCategory.Outfit => "服",
        _ => "武器スキン",
    };

    /// <summary>画面を浮かび上がらせ、ランクの判を押し、経験値のバーを伸ばす。</summary>
    private void Animate()
    {
        _shade.Modulate = Colors.White with { A = Mathf.Clamp(_age / FadeSeconds, 0f, 1f) };
        var stamp = Mathf.Clamp((_age - 0.3f) / 0.2f, 0f, 1f);
        _rank.PivotOffset = _rank.Size * 0.5f;
        _rank.Scale = Vector2.One * Mathf.Lerp(2.2f, 1f, stamp * stamp);
        _rank.Modulate = Colors.White with { A = stamp };

        // 獲得した分を少しずつ足し、レベルが上がるたびにバーを空に戻す。
        var progress = Mathf.Clamp((_age - ExpDelay) / ExpSeconds, 0f, 1f);
        var level = _before.Level;
        var exp = _before.Exp + Mathf.RoundToInt(_reward.ExpGained * progress);
        while (MetaRules.GetExpToNextLevel(level) is > 0 and var needed && exp >= needed)
        {
            exp -= needed;
            level++;
        }

        _level.Text = level > _before.Level ? $"Lv {_before.Level} → {level}" : $"Lv {level}";
        _levelUp.Visible = level > _before.Level;
        ShowExp(_exp, level, exp);
    }

    /// <summary>次のレベルまでの経験値を出す。最大レベルでは、満たしたまま MAX と出す。</summary>
    internal static void ShowExp(GaugeBar bar, int level, int exp)
    {
        var needed = MetaRules.GetExpToNextLevel(level);
        bar.Caption = needed > 0 ? "EXP" : "EXP MAX";
        bar.SetValue(needed > 0 ? exp : 1f, needed > 0 ? needed : 1f);
    }

    private void AddStat(string name, string value, bool isBest = false)
    {
        MenuUi.AddLabel(_stats, name, 18, MenuUi.Hint);
        MenuUi.AddLabel(_stats, isBest ? $"{value}  NEW!" : value, 18, isBest ? MenuUi.Gold : null);
    }
}
