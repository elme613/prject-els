using System;
using System.Threading;
using Els.Game.Audio;
using Els.Game.Data;
using Els.Game.Main;
using Els.Game.Update;
using Els.Game.View;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// 起動してから終わるまで常駐し、タイトル・拠点・ステージをフェードで切り替える。
/// セーブデータとBGMはここが1つだけ持ち、各画面へ渡す。ステージ中のオプションは、ステージ側が自分で出す。
/// </summary>
public partial class AppRoot : Node
{
    private const string StageScene = "res://Scenes/PrototypeStage.tscn";

    /// <summary>オプションなど、すべてのウインドウより手前。</summary>
    private const int FaderLayer = 100;

    private GameOptions _gameOptions = new();
    private SaveManager _save = null!;
    private BattleAudio _audio = null!;
    private ScreenFader _fader = null!;

    /// <summary>タイトルと拠点の背景と、その間だけ使うオプション。ステージ中は null。</summary>
    private Showcase3D? _showcase;
    private OptionsHud? _options;
    private UpdateHud? _update;

    /// <summary>今の画面（<see cref="TitleScreen"/>・<see cref="HubScreen"/>・<see cref="BattleRunner"/>）。</summary>
    private Node? _screen;

    public override void _Ready()
    {
        _gameOptions.Load();
        _save = SaveManager.Load(_gameOptions);
        _audio = new BattleAudio { Name = "Audio" };
        AddChild(_audio);
        _fader = new ScreenFader { Name = "Fader", Layer = FaderLayer };
        AddChild(_fader);
        ShowTitle();
        _fader.OpenFromBlack();
        AddUpdate();
    }

    // --- 画面 ---
    private void ShowTitle()
    {
        PrepareMenu();
        _showcase!.SetView(0.42f, 5.2f, 0.98f);
        _showcase.Face(14f);
        var title = new TitleScreen { Name = "Title", HasSave = _save.HasSave, IsBlocked = () => _fader.IsBusy || _options is { Visible: true } || _update is { Visible: true } };
        title.StartRequested += () => _fader.Run(ShowHub);
        title.OptionsRequested += () => _options?.SetOpen(true);
        title.QuitRequested += () => GetTree().Quit();
        SetScreen(title);
    }

    private void ShowHub()
    {
        PrepareMenu();
        if (!_save.HasSave)
        {
            // 初回にランダムで決まった見た目を、ここで確定させる。
            _save.Save();
        }

        _showcase!.SetView(-0.5f, 4.7f, 0.86f);
        var hub = new HubScreen { Name = "Hub", Save = _save, Showcase = _showcase };
        hub.RunRequested += () => _fader.Run(() => ShowStage(StageLaunch.Run));
        hub.TrainingRequested += () => _fader.Run(() => ShowStage(StageLaunch.Training));
        hub.OnlineRequested += () => _fader.Run(() => ShowStage(StageLaunch.Online));
        hub.OptionsRequested += () => _options?.SetOpen(true);
        hub.TitleRequested += () => _fader.Run(ShowTitle);
        SetScreen(hub);
    }

    private void ShowStage(StageLaunch launch)
    {
        FreeNow(ref _screen);
        FreeNow(ref _options);
        FreeNow(ref _showcase);
        var stage = ResourceLoader.Load<PackedScene>(StageScene).Instantiate<BattleRunner>();

        // BGMが途切れないよう、ステージに付いている音の代わりに、常駐の音を使わせる。
        stage.Audio.Free();
        stage.Audio = _audio;
        stage.Save = _save;
        stage.Launch = launch;
        stage.ReturnRequested += () => _fader.Run(ShowHub);
        _audio.Calm = false;
        SetScreen(stage);
    }

    private void SetScreen(Node screen)
    {
        FreeNow(ref _screen);
        _screen = screen;
        AddChild(screen);
    }

    /// <summary>タイトルと拠点で共通の、背景・オプション・BGMを用意する。</summary>
    private void PrepareMenu()
    {
        // ステージがオプションを開いたまま終わると、ツリーが止まったままになる。
        FreeNow(ref _screen);
        GetTree().Paused = false;
        if (_showcase is null)
        {
            _showcase = new Showcase3D { Name = "Showcase" };
            AddChild(_showcase);
            _showcase.SetWeapon(_save.Weapon);
            _showcase.SetAppearance(_save.Appearance);
            AddOptions();
        }

        _audio.Calm = true;
        _audio.PlayBgm(BgmTrack.Stage);
    }

    /// <summary>シグナルの処理が終わった後に呼ばれるので、画面をその場で解放してよい。次の画面のカメラや入力と重ならないようにする。</summary>
    private static void FreeNow<T>(ref T? node)
        where T : Node
    {
        node?.Free();
        node = null;
    }

    // --- オプション ---
    /// <summary>設定はステージ中にも変わるので、メニューに戻るたびに読み直して作る。</summary>
    private void AddOptions()
    {
        _gameOptions = new GameOptions();
        _gameOptions.Load();
        ApplyAudio();
        var bindings = new KeyBindings();
        bindings.Load();

        var options = new OptionsHud { Name = "OptionsHud", IsBlocked = () => _fader.IsBusy };
        _options = options;
        AddChild(options);
        options.Setup(bindings, _gameOptions.BgmVolume, _gameOptions.SeVolume, _gameOptions.Muted);
        options.HideTraining();
        options.SetWeapon(_save.Weapon);
        options.SetUnlocks(_save.Unlocks, _save.UnlockAllCosmetics);
        options.SetAppearance(_save.Appearance);
        ShowSwitches();
        options.BgmVolumeChanged += volume => Change(o => o.BgmVolume = volume);
        options.SeVolumeChanged += volume => Change(o => o.SeVolume = volume);
        options.MuteToggled += () =>
        {
            Change(o => o.Muted = !o.Muted);
            options.SetMuted(_gameOptions.Muted);
        };
        options.ZeroCooldownsChanged += on => Change(o => o.ZeroCooldowns = on);
        options.InfiniteHpMpChanged += on => Change(o => o.InfiniteHpMp = on);
        options.EnemyAiChanged += on => Change(o => o.EnemyAiEnabled = on);
        options.WeaponSelected += weapon =>
        {
            _save.Weapon = weapon;
            options.SetWeapon(weapon);
            ApplyPlayer();
        };
        options.AppearanceChanged += look =>
        {
            _save.Appearance = look;
            ApplyPlayer();
        };
        options.UnlockAllChanged += on =>
        {
            _save.SetUnlockAllCosmetics(on);
            options.SetUnlocks(_save.Unlocks, on);
            options.SetAppearance(_save.Appearance);
            ApplyPlayer();
        };

        // 拠点で変えた武器と見た目を、開いたときに反映する。
        options.OpenChanged += open =>
        {
            if (open)
            {
                options.SetWeapon(_save.Weapon);
                options.SetUnlocks(_save.Unlocks, _save.UnlockAllCosmetics);
                options.SetAppearance(_save.Appearance);
            }
        };
    }

    private void ShowSwitches() => _options!.SetSwitches(_gameOptions.ZeroCooldowns, _gameOptions.InfiniteHpMp, _gameOptions.EnemyAiEnabled, training: false);

    private void Change(Action<GameOptions> change)
    {
        change(_gameOptions);
        ApplyAudio();
        _gameOptions.Save();
    }

    private void ApplyAudio()
    {
        _audio.BgmVolume = _gameOptions.BgmVolume;
        _audio.SeVolume = _gameOptions.SeVolume;
        _audio.Muted = _gameOptions.Muted;
    }

    /// <summary>オプションで変えた武器と見た目を、保存して背景と拠点へ反映する。</summary>
    private void ApplyPlayer()
    {
        _save.Save();
        _showcase?.SetWeapon(_save.Weapon);
        _showcase?.SetAppearance(_save.Appearance);
        (_screen as HubScreen)?.Refresh();
    }

    // --- 更新の確認 ---
    /// <summary>配布したビルドなら、起動時に1度だけ新しいバージョンを探す。</summary>
    private async void AddUpdate()
    {
        if (OS.HasFeature("editor"))
        {
            return;
        }

        _update = new UpdateHud { Name = "UpdateHud" };
        AddChild(_update);

        // 調べ終える前に出撃していたら、戦闘の邪魔をしないよう次の起動まで知らせない。
        if (await AutoUpdater.CheckForUpdateAsync(CancellationToken.None) is { } info
            && IsInstanceValid(this) && IsInsideTree() && _screen is not BattleRunner)
        {
            _update.Open(info);
        }
    }
}
