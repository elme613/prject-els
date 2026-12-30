using System;
using System.Threading;
using Els.Game.Update;
using Godot;

namespace Els.Game.View;

/// <summary>新しいバージョンが見つかったときだけ出すウインドウ。ダウンロードを終えたらゲームを終了し、置き換えをスクリプトに引き継ぐ。</summary>
[GlobalClass]
public partial class UpdateHud : CanvasLayer
{
    /// <summary>オプションなど、他のどのウインドウよりも手前に出す。</summary>
    private const int FrontLayer = 55;
    private const float PanelWidth = 560f;
    private const float NotesHeight = 220f;
    private const int FontSize = 15;

    private static readonly StringName CloseAction = "ui_cancel";
    private static readonly Color HighlightColor = new("ffd166");
    private static readonly Color ErrorColor = new("ff8a8a");
    private static readonly Color HintColor = new("b8c4d4");

    private Label _version = null!;
    private ScrollContainer _notesArea = null!;
    private Label _notes = null!;
    private ProgressBar _progress = null!;
    private Label _status = null!;
    private Button _updateButton = null!;
    private Button _laterButton = null!;
    private UpdateInfo? _info;

    /// <summary>ダウンロードの取り消し。ダウンロード中でなければ null。</summary>
    private CancellationTokenSource? _download;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    public override void _Ready()
    {
        Layer = FrontLayer;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        // 背景の幕は、奥のHUDへマウス操作が抜けるのも防ぐ。
        var overlay = new ColorRect { Name = "Overlay", Color = new Color(0.01f, 0.02f, 0.05f, 0.6f) };
        AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // 中身の増減で大きさが変わっても、中央に置き続ける。
        var center = new CenterContainer { Name = "Center" };
        overlay.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", OptionsHud.CreateWindowStyle());
        center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        panel.AddChild(rows);

        OptionsHud.AddLabel(rows, "アップデートがあります", 24).HorizontalAlignment = HorizontalAlignment.Center;
        _version = OptionsHud.AddLabel(rows, string.Empty, 18);
        _version.HorizontalAlignment = HorizontalAlignment.Center;
        _version.Modulate = HighlightColor;

        _notesArea = new ScrollContainer
        {
            Name = "Notes",
            CustomMinimumSize = new Vector2(0f, NotesHeight),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        rows.AddChild(_notesArea);
        _notes = OptionsHud.AddLabel(_notesArea, string.Empty, FontSize);
        _notes.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _notes.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        _progress = new ProgressBar { Name = "Progress", MinValue = 0, MaxValue = 100, CustomMinimumSize = new Vector2(0f, 24f) };
        rows.AddChild(_progress);
        _status = OptionsHud.AddLabel(rows, string.Empty, FontSize);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rows.AddChild(new HSeparator());

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 12);
        rows.AddChild(footer);
        _updateButton = OptionsHud.AddButton(footer, "今すぐ更新して再起動", StartUpdate);
        _updateButton.CustomMinimumSize = new Vector2(220f, 36f);
        _laterButton = OptionsHud.AddButton(footer, string.Empty, CancelOrClose);
        _laterButton.CustomMinimumSize = new Vector2(140f, 36f);
    }

    public override void _ExitTree() => _download?.Cancel();

    /// <summary>見つかった新しいバージョンを知らせる。</summary>
    public void Open(UpdateInfo info)
    {
        _info = info;
        _version.Text = $"v{AppVersion.Current} → v{info.TagName.TrimStart('v', 'V')}";
        _notes.Text = info.Notes;
        _notesArea.Visible = info.Notes.Length > 0;
        ShowIdle(string.Empty, HintColor);
        Visible = true;
        OpenChanged?.Invoke(true);
    }

    /// <summary>開いている間はキー入力をすべて受け止め、奥のウインドウが開閉するのを防ぐ。</summary>
    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey key)
        {
            return;
        }

        GetViewport().SetInputAsHandled();

        // ダウンロードは、ESC の押し間違いでは止めない。
        if (_download is null && key.IsActionPressed(CloseAction))
        {
            CancelOrClose();
        }
    }

    private async void StartUpdate()
    {
        if (_info is not { } info || _download is not null)
        {
            return;
        }

        // 成功後も終了処理から取り消されるので、破棄はしない（タイマーを使わないため、後始末は要らない）。
        var download = new CancellationTokenSource();
        _download = download;
        _updateButton.Disabled = true;
        _laterButton.Text = "キャンセル";
        _progress.Visible = true;
        ShowProgress(0f);
        try
        {
            await AutoUpdater.DownloadAndLaunchUpdaterAsync(info, new Progress<float>(ShowProgress), download.Token);
            if (IsAlive())
            {
                _laterButton.Disabled = true;
                _status.Text = "再起動しています…";
                GetTree().Quit();
            }
        }
        catch (OperationCanceledException)
        {
            _download = null;
            if (IsAlive())
            {
                ShowIdle("ダウンロードをキャンセルしました。", HintColor);
            }
        }
        catch (Exception e)
        {
            _download = null;
            GD.PushWarning($"アップデートに失敗しました: {e}");
            if (IsAlive())
            {
                ShowIdle($"アップデートに失敗しました。\n{e.Message}", ErrorColor);
            }
        }
    }

    /// <summary>ダウンロード中なら取り消し、そうでなければ閉じる。</summary>
    private void CancelOrClose()
    {
        if (_download is { } download)
        {
            download.Cancel();
            return;
        }

        Visible = false;
        OpenChanged?.Invoke(false);
    }

    private void ShowIdle(string status, Color color)
    {
        _progress.Visible = false;
        _updateButton.Disabled = false;
        _laterButton.Text = "あとで";
        _status.Text = status;
        _status.Modulate = color;
        _status.Visible = status.Length > 0;
    }

    /// <summary>通知は遅れて届くことがあるので、ダウンロードが終わった後のものは捨てる。</summary>
    private void ShowProgress(float ratio)
    {
        if (_download is null || !IsAlive())
        {
            return;
        }

        _progress.Value = ratio * 100f;
        _status.Text = $"ダウンロード中… {ratio * 100f:0}%";
        _status.Modulate = HintColor;
        _status.Visible = true;
    }

    /// <summary>待っている間にゲームが終了していないか。</summary>
    private bool IsAlive() => IsInstanceValid(this) && IsInsideTree();
}
