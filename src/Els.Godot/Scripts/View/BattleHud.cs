using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>画面左上の戦闘HUD（HP・MP・スキル枠・敵AIの状態）と、スキル発動時の暗幕・カットイン。</summary>
[GlobalClass]
public partial class BattleHud : CanvasLayer
{
    private const float CurtainAlpha = 0f; // 暗転は背景だけを暗くする3Dの幕で行う。

    /// <summary>炸裂の瞬間に画面を染める光の濃さと、消える速さ。</summary>
    private const float FlashAlpha = 0.34f;
    private const float FlashSharpness = 11f;

    /// <summary>左上のHUDの、画面端からの余白・ゲージの幅・スキル枠の間隔。横1280でも、画面中央のボスHPバーの左に収める。</summary>
    private const float StatusMargin = 14f;
    private const float GaugeWidth = 336f;
    private const int SlotGap = 8;
    private const int BadgeGap = 6;

    private static readonly Vector2 SlotSize = new(64f, 64f);

    /// <summary>職業の枠2つで、ゲージと同じ幅に揃える。</summary>
    private static readonly Vector2 JobSlotSize = new((GaugeWidth - SlotGap) / 2f, 42f);

    /// <summary>スキル枠に表示するキー。<see cref="SetKeyLabels"/> で切り替わる。</summary>
    private string[] _slotKeys = ["", "", "", ""];

    private readonly SkillSlotView?[] _slots = new SkillSlotView?[SkillTable.SlotCount];
    private ColorRect _curtain = null!;
    private ColorRect _flash = null!;
    private GaugeBar _hp = null!;
    private GaugeBar _mp = null!;
    private Label _aiLabel = null!;
    private Label _meditationBadge = null!;
    private Label _mpGainBadge = null!;
    private Label _phantomBladeBadge = null!;
    private Label _attackBuffBadge = null!;
    private Label _trainingBadge = null!;
    private Label _dualClassLabel = null!;
    private JobSlotView _primaryJob = null!;
    private JobSlotView _secondaryJob = null!;
    private HBoxContainer _slotRow = null!;
    private VBoxContainer _build = null!;
    private PanelContainer _coinPanel = null!;
    private Label _coins = null!;

    /// <summary>ダンジョンの進行・ボスHP・結果の表示。</summary>
    public DungeonHud Dungeon { get; private set; } = null!;

    /// <summary>オンラインの試合だけで使う、全員のHP・対戦の合図と勝敗の表示。</summary>
    public MatchHud Match { get; private set; } = null!;

    /// <summary>ラン中か。武器は出撃したときのまま変えられない。変えたら <see cref="Setup"/> を呼び直す。</summary>
    public bool InRun { get; set; }

    /// <summary>休憩マップで選んだ、2つ目の職業の武器。未転職なら null。変えたら <see cref="Setup"/> を呼び直す。</summary>
    public WeaponKind? SecondaryWeapon { get; set; }

    /// <summary>オンラインの試合中か。変えたら <see cref="Setup"/> を呼び直す。</summary>
    public bool InMatch { get; set; }

    private bool? _shownAi;

    public override void _Ready()
    {
        _curtain = new ColorRect { Name = "Curtain", Color = new Color(0.02f, 0.01f, 0.07f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _flash = new ColorRect { Name = "Flash", Color = Colors.Transparent, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_flash);
        _flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Match = new MatchHud { Name = "Match" };
        BuildStatusPanel();
        BuildCoinPanel();
        Dungeon = new DungeonHud { Name = "Dungeon" };
        AddChild(Dungeon);
        AddChild(Match);
    }

    /// <summary>プレイヤーの武器とスキル構成に合わせて、スキル枠と案内を作り直す。</summary>
    public void Setup(FighterSpec spec)
    {
        ShowJobs(spec.Weapon);

        // 試合中は敵AIを変えられないので、切り替えの案内を出さない。
        _aiLabel.Visible = !InMatch;
        foreach (var child in _slotRow.GetChildren())
        {
            // 解放はフレームの終わりなので、新しい枠と並んで見えないよう先に外す。
            _slotRow.RemoveChild(child);
            child.QueueFree();
        }

        for (var i = 0; i < _slots.Length; i++)
        {
            if (spec.Skills[i] is not { } skill)
            {
                // 習得したスキルがどのキーに入るか分かるよう、空き枠も並べておく。
                _slots[i] = new SkillSlotView
                {
                    Name = $"Skill{i + 1}", IsEmpty = true, Key = _slotKeys[i], TooltipText = "空き枠\nスキルを習得すると自動で入る。", CustomMinimumSize = SlotSize,
                };
                _slotRow.AddChild(_slots[i]);
                continue;
            }

            var slot = new SkillSlotView
            {
                Name = $"Skill{i + 1}",
                Key = _slotKeys[i],
                SkillName = spec.Moves[skill.MoveId].Name,
                Icon = SkillIcons.GetIcon(skill.MoveId),
                TooltipText = SkillIcons.Tooltip(skill, spec.Moves),
                MpCost = skill.MpCost,
                CooldownTicks = skill.CooldownTicks,
                UpgradeLevel = spec.Build.GetSkillLevel(i),
                Accent = SwingPose.Get(spec.Moves[skill.MoveId]).Color,
                FrameColor = SkillIcons.IsFreezeSkill(skill) ? HudStyle.Champagne : HudStyle.Aqua,
                CustomMinimumSize = SlotSize,
            };
            _slotRow.AddChild(slot);
            _slots[i] = slot;
        }
    }

    /// <summary>キー割り当てに合わせて、スキル枠のキー表示を切り替える。</summary>
    /// <param name="slotKeys">スキル1〜4のキーの表示名。</param>
    public void SetKeyLabels(string[] slotKeys)
    {
        _slotKeys = slotKeys;
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } slot)
            {
                slot.Key = _slotKeys[i];
            }
        }
    }

    /// <param name="skillFocus">スキルの見せ場の強さ（0〜1）。暗転中が 1 で、その割合だけ画面を暗くする。</param>
    public void Render(in FighterState player, FighterSpec spec, float skillFocus, bool aiEnabled, float delta)
    {
        _hp.SetValue(player.Hp, spec.MaxHp);
        _mp.SetValue(player.Mp, spec.MaxMp);
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i]?.SetState(player.Mp, player.GetSkillCooldown(i));
        }

        _meditationBadge.Visible = player.IsMeditating;
        ShowTimer(_mpGainBadge, player.MpGainBuffTimer, $"MP回収 ×{FighterState.MpGainBuffScale:0}");
        ShowTimer(_phantomBladeBadge, player.PhantomBladeTimer, "幻影の剣");
        ShowTimer(_attackBuffBadge, player.AttackBuffTimer, $"与ダメージ +{(FighterState.AttackBuffScale - 1f) * 100f:0}%");

        _coinPanel.Visible = InRun;
        ShowEnemyAi(aiEnabled);
        var target = CurtainAlpha * skillFocus;
        _curtain.Color = _curtain.Color with { A = Mathf.Lerp(_curtain.Color.A, target, ViewParts.Damp(target > _curtain.Color.A ? 40f : 12f, delta)) };
        _flash.Color = _flash.Color with { A = Mathf.Lerp(_flash.Color.A, 0f, ViewParts.Damp(FlashSharpness, delta)) };
        _flash.Visible = _flash.Color.A > 0.005f;
    }

    /// <summary>画面右上の、このランで持っているコインの枚数を変える。<see cref="InRun"/> の間だけ見える。</summary>
    public void ShowCoins(int coins) => _coins.Text = coins.ToString();

    /// <summary>このランで取った強化カードの一覧を出す。1枚もなければ何も出さない。</summary>
    public void ShowBuild(in UpgradeStackCounts cards)
    {
        foreach (var child in _build.GetChildren())
        {
            _build.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var card in UpgradeCatalog.All)
        {
            var count = cards[card.Id];
            if (count == 0)
            {
                continue;
            }

            var color = ViewParts.GetRarityColor(card.Rarity);
            var label = new Label
            {
                Text = count > 1 ? $"{card.DisplayName} ×{count}" : card.DisplayName,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
                TooltipText = card.Description,
            };
            HudStyle.ApplyText(label, 12, color.Lightened(0.55f));
            label.AddThemeStyleboxOverride("normal", HudStyle.CreatePill(color, verticalMargin: 1f));
            _build.AddChild(label);
        }
    }

    /// <summary>トレーニングモードの表示を切り替える。</summary>
    public void ShowTraining(bool training) => _trainingBadge.Visible = training;

    /// <summary>敵AIの状態の表示を切り替える。一時停止中のオプション画面からも呼ばれる。</summary>
    public void ShowEnemyAi(bool enabled)
    {
        if (_shownAi == enabled)
        {
            return;
        }

        _shownAi = enabled;
        _aiLabel.Text = $"敵AI : {(enabled ? "ON（実戦）" : "OFF（練習カカシ）")}   [B] 切替";
        _aiLabel.Modulate = enabled ? new Color("ffd2c6") : Colors.White;
    }

    /// <summary>スキルが炸裂した瞬間、画面を技の色で一瞬だけ染める。</summary>
    public void Flash(Color color) => _flash.Color = color.Lerp(Colors.White, 0.55f) with { A = FlashAlpha };

    public void Clear()
    {
        _curtain.Color = _curtain.Color with { A = 0f };
        _flash.Color = Colors.Transparent;
    }

    /// <summary>2つの職業の枠と、転職していれば組み合わせた職業の名前を出す。</summary>
    private void ShowJobs(WeaponKind primary)
    {
        var dualClass = SecondaryWeapon is { } secondary ? DualClassCatalog.Get(primary, secondary) : null;
        _primaryJob.SetJob(primary, $"職業1 : {ViewParts.GetWeaponName(primary)}\n{ViewParts.DescribeWeapon(primary)}");
        _secondaryJob.SetJob(SecondaryWeapon, dualClass is null
            ? "職業2 : 未転職\nランの休憩マップで転職すると、2つ目の職業を組み合わせられる。"
            : $"職業2 : {ViewParts.GetWeaponName(dualClass.Secondary)}\n{DescribeDualClass(dualClass)}");
        _dualClassLabel.Visible = dualClass is not null;
        _dualClassLabel.Text = $"組み合わせ職業 : {dualClass?.DisplayName}";
    }

    private static string DescribeDualClass(DualClassDef def) =>
        $"{def.DisplayName}（{ViewParts.GetWeaponName(def.Primary)} ＋ {ViewParts.GetWeaponName(def.Secondary)}）\n"
        + string.Join("\n", ViewParts.DescribeDualClass(def).Select(bonus => $"{bonus.Name} {bonus.Value}"));

    private void BuildStatusPanel()
    {
        var status = new VBoxContainer { Name = "Status", Position = new Vector2(StatusMargin, StatusMargin), MouseFilter = Control.MouseFilterEnum.Ignore };
        status.AddThemeConstantOverride("separation", 8);
        AddChild(status);

        // 下地の板は敷かず、ゲージと枠を3Dの背景に直接浮かべる。バッジで列が広がっても、ゲージの幅は変えない。
        _hp = new GaugeBar
        {
            Name = "Hp", Caption = "HP", FillColor = new Color("2fbd85"), FillEndColor = new Color("86e8b4"), CustomMinimumSize = new Vector2(GaugeWidth, 20f),
        };
        _mp = new GaugeBar
        {
            Name = "Mp", Caption = "MP", FillColor = new Color("3a93e6"), FillEndColor = new Color("7cdcf2"), TickInterval = 100f,
            CustomMinimumSize = new Vector2(GaugeWidth, 20f),
        };
        var playerBars = Match.CreatePlayerBars(GaugeWidth);
        _hp.SizeFlagsHorizontal = _mp.SizeFlagsHorizontal = playerBars.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        status.AddChild(_hp);
        status.AddChild(_mp);

        _slotRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, SlotSize.Y), MouseFilter = Control.MouseFilterEnum.Ignore };
        _slotRow.AddThemeConstantOverride("separation", SlotGap);
        status.AddChild(_slotRow);

        var jobs = new VBoxContainer { Name = "Jobs", MouseFilter = Control.MouseFilterEnum.Ignore };
        jobs.AddThemeConstantOverride("separation", 3);
        status.AddChild(jobs);
        var jobRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        jobRow.AddThemeConstantOverride("separation", SlotGap);
        jobs.AddChild(jobRow);
        _primaryJob = new JobSlotView { Name = "PrimaryJob", Caption = "職業1", CustomMinimumSize = JobSlotSize };
        _secondaryJob = new JobSlotView { Name = "SecondaryJob", Caption = "職業2", CustomMinimumSize = JobSlotSize };
        jobRow.AddChild(_primaryJob);
        jobRow.AddChild(_secondaryJob);
        _dualClassLabel = AddNote(jobs);
        HudStyle.ApplyText(_dualClassLabel, 15, HudStyle.Champagne);

        var notes = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        notes.AddThemeConstantOverride("separation", -1);
        status.AddChild(notes);
        _aiLabel = AddNote(notes);
        AddNote(notes).Text = "[ESC] オプション   [Tab] スキル配置";

        status.AddChild(playerBars);

        // 出入りしても上の表示が動かないよう、状態のバッジは下に並べる。
        var badges = new HBoxContainer { Name = "Badges", MouseFilter = Control.MouseFilterEnum.Ignore };
        badges.AddThemeConstantOverride("separation", BadgeGap);
        status.AddChild(badges);
        _meditationBadge = AddBadge(badges, "集中モード", HudStyle.Aqua);
        _mpGainBadge = AddBadge(badges, string.Empty, new Color("8fbcff"));
        _phantomBladeBadge = AddBadge(badges, string.Empty, new Color("ffb63a"));
        _attackBuffBadge = AddBadge(badges, string.Empty, new Color("ff7a5a"));
        _trainingBadge = AddBadge(badges, "トレーニングモード（Rキーで出撃）", HudStyle.Champagne);
        _trainingBadge.Visible = false;
        _build = new VBoxContainer { Name = "Build", MouseFilter = Control.MouseFilterEnum.Ignore };
        _build.AddThemeConstantOverride("separation", 3);
        status.AddChild(_build);
    }

    /// <summary>画面右上のコイン。戦闘の邪魔をしないよう、小さなピルに収め、桁が増えたら左へ伸ばす。</summary>
    private void BuildCoinPanel()
    {
        _coinPanel = new PanelContainer { Name = "Coins", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _coinPanel.AddThemeStyleboxOverride("panel", HudStyle.CreatePill(HudStyle.Champagne, horizontalMargin: 12f, verticalMargin: 3f));
        AddChild(_coinPanel);
        _coinPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, (int)StatusMargin);
        _coinPanel.GrowHorizontal = Control.GrowDirection.Begin;
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 7);
        _coinPanel.AddChild(row);
        row.AddChild(CoinIcon.Create(22f));
        _coins = new Label { Text = "0", MouseFilter = Control.MouseFilterEnum.Ignore };
        HudStyle.ApplyText(_coins, 20, CoinIcon.TextColor);
        row.AddChild(_coins);
    }

    /// <summary>効果の残り秒数を添えたバッジを、効果が続く間だけ出す。</summary>
    private static void ShowTimer(Label badge, int ticks, string title)
    {
        badge.Visible = ticks > 0;
        if (badge.Visible)
        {
            badge.Text = $"{title}  {Mathf.CeilToInt((float)ticks / FighterSim.TicksPerSecond)}秒";
        }
    }

    private static Label AddNote(Control parent)
    {
        var label = new Label();
        HudStyle.ApplyText(label, 12, Colors.White);
        parent.AddChild(label);
        return label;
    }

    private static Label AddBadge(Control parent, string text, Color accent)
    {
        var label = new Label { Text = text, Visible = false };
        HudStyle.ApplyText(label, 12, accent.Lightened(0.6f));
        label.AddThemeStyleboxOverride("normal", HudStyle.CreatePill(accent));
        parent.AddChild(label);
        return label;
    }
}
