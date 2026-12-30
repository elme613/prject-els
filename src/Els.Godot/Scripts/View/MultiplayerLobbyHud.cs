using System;
using System.Globalization;
using Els.Game.Character;
using Els.Game.Net;
using Els.RelayServer;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// F4 で開閉するマルチプレイのウインドウ。通信の状態に合わせて、接続・ロビー・試合中の3つの画面を切り替える。
/// 開閉は <see cref="OpenChanged"/> で伝え、ゲームの一時停止は受け取った側が行う。
/// </summary>
/// <remarks>文字の入力欄は接続の画面にだけ置く。ボタンはフォーカスを取らない。</remarks>
public partial class MultiplayerLobbyHud : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションウインドウより奥に出す。</summary>
    private const int LobbyLayer = 45;
    private const float PanelWidth = 680f;
    private const float TitleWidth = 96f;
    private const int FontSize = 15;
    private const int MaxNameLength = 16;
    private const int MaxPort = 65535;

    /// <summary>閉じている間に届いた知らせを、画面の隅に出しておく秒数。</summary>
    private const float ToastSeconds = 6f;

    /// <summary>ルームコードをコピーした後、ボタンでそれを知らせておく秒数。</summary>
    private const float CopiedSeconds = 2f;

    private static readonly StringName ToggleAction = "toggle_multiplayer";
    private static readonly StringName CloseAction = "toggle_options";
    private static readonly Color HeadingColor = new("8fd0ff");
    private static readonly Color HighlightColor = new("ffd166");
    private static readonly Color HintColor = new("b8c4d4");
    private static readonly Color ErrorColor = new("ff8a7a");
    private static readonly Color ReadyColor = new("8fe07a");
    private static readonly MatchMode[] Modes = [MatchMode.CoopDungeon, MatchMode.Pvp];

    private readonly Button[] _weaponButtons = new Button[Enum.GetValues<WeaponKind>().Length];
    private readonly Button[] _modeButtons = new Button[Modes.Length];
    private readonly SlotRow[] _slotRows = new SlotRow[NetProtocol.MaxPlayers];
    private NetSessionManager _net = null!;
    private ColorRect _overlay = null!;
    private Control _profile = null!;
    private Control _nameRow = null!;
    private Control _offlinePage = null!;
    private Control _relayPage = null!;
    private Control _directPage = null!;
    private Control _lobbyPage = null!;
    private Control _matchPage = null!;
    private LineEdit _name = null!;
    private Button _relayChoice = null!;
    private Button _directChoice = null!;
    private LineEdit _relayAddress = null!;
    private LineEdit _relayPort = null!;
    private LineEdit _joinCode = null!;
    private Control _roomCodeRow = null!;
    private Label _roomCode = null!;
    private Button _copyButton = null!;
    private LineEdit _hostPort = null!;
    private LineEdit _joinAddress = null!;
    private LineEdit _joinPort = null!;
    private Label _preset = null!;
    private Label _inputDelay = null!;
    private Button _delayDown = null!;
    private Button _delayUp = null!;
    private Button _readyButton = null!;
    private Button _startButton = null!;
    private Label _matchInfo = null!;
    private Label _syncInfo = null!;
    private Button _returnButton = null!;
    private Button _disconnectButton = null!;
    private Label _status = null!;
    private Label _hint = null!;
    private Label _toast = null!;

    private WeaponKind _weapon;
    private int _presetIndex;

    /// <summary>オフラインの画面で、中継サーバーを選んでいるか。false なら直接接続。</summary>
    private bool _useRelay = true;

    /// <summary>自分の準備完了。ホストからの反映を待たずに続けて操作できるよう、手元でも覚える。</summary>
    private bool _ready;

    /// <summary>通信の状況より優先して出す知らせ。なければ null。</summary>
    private string? _notice;
    private bool _noticeIsError;
    private NetSessionState _shownState;
    private float _toastRemaining;
    private float _copiedRemaining;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    public bool IsOpen => _overlay.Visible;

    /// <summary>オプションウインドウなど、手前の画面が開いていてキーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    /// <summary>試合中の画面に状況を出す試合。試合中でなければ null。</summary>
    public RollbackSession? Session { get; set; }

    public override void _Ready()
    {
        Layer = LobbyLayer;
        ProcessMode = ProcessModeEnum.Always;
        AddCornerLabels();

        // 背景の幕は、奥のHUDへマウス操作が抜けるのも防ぐ。
        _overlay = new ColorRect { Name = "Overlay", Color = new Color(0.01f, 0.02f, 0.05f, 0.6f), Visible = false };
        AddChild(_overlay);
        _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer { Name = "Center", MouseFilter = Control.MouseFilterEnum.Ignore };
        _overlay.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", OptionsHud.CreateWindowStyle());
        center.AddChild(panel);
        var rows = AddPage(panel, "Rows");

        OptionsHud.AddLabel(rows, "マルチプレイ", 24).HorizontalAlignment = HorizontalAlignment.Center;
        BuildRoomCode(rows);
        BuildProfile(rows);
        BuildOfflinePage(rows);
        BuildLobbyPage(rows);
        BuildMatchPage(rows);

        rows.AddChild(new HSeparator());
        _status = OptionsHud.AddLabel(rows, "", FontSize);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        footer.AddThemeConstantOverride("separation", 12);
        rows.AddChild(footer);
        _disconnectButton = OptionsHud.AddButton(footer, "切断してソロに戻る", LeaveToSolo);
        _disconnectButton.CustomMinimumSize = new Vector2(180f, 36f);
        OptionsHud.AddButton(footer, "閉じる (F4)", () => SetOpen(false)).CustomMinimumSize = new Vector2(160f, 36f);
    }

    /// <summary>操作する通信を渡す。<see cref="Node._Ready"/> の後に1度だけ呼ぶ。</summary>
    public void Setup(NetSessionManager net)
    {
        _net = net;
        _shownState = net.State;
        _net.StateChanged += OnStateChanged;
        _net.LobbyChanged += Refresh;
        Refresh();
    }

    public void SetOpen(bool open)
    {
        if (IsOpen == open)
        {
            return;
        }

        _overlay.Visible = open;
        if (open)
        {
            _toastRemaining = 0f;
            Refresh();
        }
        else
        {
            GetViewport().GuiReleaseFocus();
        }

        OpenChanged?.Invoke(open);
    }

    /// <summary>次に通信の状態が変わるまで、状況の欄に知らせを出す。</summary>
    public void ShowNotice(string text, bool isError = false)
    {
        _notice = text;
        _noticeIsError = isError;
        Refresh();
    }

    /// <summary>ウインドウを閉じている間も見えるよう、画面の隅にしばらく知らせを出す。</summary>
    public void ShowToast(string text)
    {
        _toast.Text = text;
        _toastRemaining = ToastSeconds;
    }

    /// <summary>GUIより先に受け取り、文字の入力中でも F4 と ESC で閉じられるようにする。</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || IsBlocked?.Invoke() == true)
        {
            return;
        }

        if (key.IsActionPressed(ToggleAction))
        {
            SetOpen(!IsOpen);
        }
        else if (IsOpen && key.IsActionPressed(CloseAction))
        {
            SetOpen(false);
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        _toastRemaining = Mathf.Max(_toastRemaining - (float)delta, 0f);
        _toast.Visible = !IsOpen && _toastRemaining > 0f;
        _hint.Visible = !IsOpen;
        _copiedRemaining = Mathf.Max(_copiedRemaining - (float)delta, 0f);
        _copyButton.Text = _copiedRemaining > 0f ? "コピーしました" : "コピー";
        if (IsOpen && _net.State == NetSessionState.InMatch)
        {
            RefreshMatch();
        }
    }

    private void OnStateChanged()
    {
        var previous = _shownState;
        _shownState = _net.State;
        _ready = false;
        _notice = null;
        if (_shownState == NetSessionState.Offline && previous != NetSessionState.Offline && !IsOpen)
        {
            // 閉じたまま接続が切れても、ソロへ戻った理由が分かるようにする。
            ShowToast(_net.StatusMessage);
        }

        Refresh();
    }

    // --- 操作 ---
    private void SelectRelay(bool useRelay)
    {
        _useRelay = useRelay;
        _notice = null;
        Refresh();
    }

    private void HostRelayLobby()
    {
        if (TryReadPort(_relayPort, out var port))
        {
            _net.HostViaRelay(_relayAddress.Text, port, GetPlayerName(), _weapon, _presetIndex);
        }
    }

    private void JoinRelayLobby()
    {
        if (TryReadPort(_relayPort, out var port))
        {
            _net.JoinViaRelay(_relayAddress.Text, port, _joinCode.Text, GetPlayerName(), _weapon, _presetIndex);
        }
    }

    private void CopyRoomCode()
    {
        DisplayServer.ClipboardSet(_net.RoomCode);
        _copiedRemaining = CopiedSeconds;
    }

    /// <summary>入力中の文字を大文字にする。書き換えるとカーソルが先頭に戻るので、元の位置に直す。</summary>
    private void CapitalizeJoinCode(string text)
    {
        var upper = text.ToUpperInvariant();
        if (upper != text)
        {
            var caret = _joinCode.CaretColumn;
            _joinCode.Text = upper;
            _joinCode.CaretColumn = caret;
        }
    }

    private void HostLobby()
    {
        if (TryReadPort(_hostPort, out var port))
        {
            _net.Host(port, GetPlayerName(), _weapon, _presetIndex);
        }
    }

    private void JoinLobby()
    {
        if (TryReadPort(_joinPort, out var port))
        {
            _net.Join(_joinAddress.Text, port, GetPlayerName(), _weapon, _presetIndex);
        }
    }

    private void LeaveToSolo()
    {
        _net.Disconnect();
        SetOpen(false);
    }

    private string GetPlayerName() => _name.Text.Trim() is { Length: > 0 } name ? name : "Player";

    private bool TryReadPort(LineEdit edit, out int port)
    {
        _notice = null;
        if (int.TryParse(edit.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= MaxPort)
        {
            return true;
        }

        ShowNotice($"ポートは 1〜{MaxPort} の数字で入力してください", isError: true);
        return false;
    }

    /// <summary>スキル配置など、ロビーの外で変えた自分の設定をホストへ送り直す。</summary>
    public void RefreshProfile() => _net.UpdateLocalProfile(_weapon, _presetIndex, _ready);

    private void ChangeProfile(WeaponKind weapon, int presetIndex, bool ready)
    {
        _weapon = weapon;
        _presetIndex = Mathf.PosMod(presetIndex, ChibiPresets.All.Length);
        _ready = ready;
        _net.UpdateLocalProfile(_weapon, _presetIndex, _ready);
        Refresh();
    }

    // --- 表示 ---
    private void Refresh()
    {
        var state = _net.State;
        var inLobby = state == NetSessionState.Lobby;
        _profile.Visible = state is NetSessionState.Offline or NetSessionState.Lobby;
        _nameRow.Visible = _offlinePage.Visible = state == NetSessionState.Offline;
        _relayPage.Visible = _useRelay;
        _directPage.Visible = !_useRelay;
        ShowChoice(_relayChoice, "中継サーバー (ルームコード)", _useRelay, enabled: true);
        ShowChoice(_directChoice, "直接接続 (LAN / IP)", !_useRelay, enabled: true);
        _roomCodeRow.Visible = _net.RoomCode.Length > 0;
        _roomCode.Text = $"ルームコード: {_net.RoomCode}";
        _lobbyPage.Visible = inLobby;
        _matchPage.Visible = state == NetSessionState.InMatch;
        _disconnectButton.Visible = state != NetSessionState.Offline;
        for (var i = 0; i < _weaponButtons.Length; i++)
        {
            ShowChoice(_weaponButtons[i], ViewParts.GetWeaponName((WeaponKind)i), i == (int)_weapon, enabled: true);
        }

        _preset.Text = ChibiPresets.All[_presetIndex].Name;
        if (inLobby)
        {
            RefreshLobby();
        }
        else if (state == NetSessionState.InMatch)
        {
            RefreshMatch();
        }

        _status.Text = _notice ?? (_net.StatusMessage.Length > 0 ? _net.StatusMessage
            : _useRelay ? "部屋を作るか、ルームコードを入力して部屋に入ってください"
            : "ホストを作成するか、IPアドレスを入力して参加してください");
        _status.Modulate = _notice is not null && _noticeIsError ? ErrorColor : HighlightColor;
        _hint.Text = state switch
        {
            NetSessionState.Connecting => "[F4] 接続中…",
            NetSessionState.Lobby => $"[F4] ロビー ({CountPlayers()}/{NetProtocol.MaxPlayers}人)",
            NetSessionState.InMatch => "[F4] 試合メニュー",
            _ => "[F4] マルチプレイ",
        };
    }

    private void RefreshLobby()
    {
        for (var i = 0; i < _modeButtons.Length; i++)
        {
            ShowChoice(_modeButtons[i], GetModeName(Modes[i]), Modes[i] == _net.Mode, _net.IsHost);
        }

        _inputDelay.Text = $"{_net.InputDelay} F";
        _delayDown.Disabled = !_net.IsHost || _net.InputDelay <= 0;
        _delayUp.Disabled = !_net.IsHost || _net.InputDelay >= NetProtocol.MaxInputDelay;
        for (var i = 0; i < _slotRows.Length; i++)
        {
            _slotRows[i].Show(i, _net.Players[i], isLocal: i == _net.LocalPlayerIndex);
        }

        _readyButton.Visible = !_net.IsHost;
        _readyButton.Text = _ready ? "準備完了を取り消す" : "準備完了にする";
        _startButton.Visible = _net.IsHost;
    }

    private void RefreshMatch()
    {
        _returnButton.Visible = _net.IsHost;
        _matchInfo.Text = $"モード : {GetModeName(_net.Mode)}\n参加人数 : {CountPlayers()} 人"
            + (Session is { } session
                ? $"\nフレーム : {session.CurrentFrame}（確定 {session.ConfirmedFrame}）　入力遅延 {session.Config.InputDelay} F"
                    + $"\nロールバック : {session.RollbackCount} 回（最大 {session.MaxRollbackFrames} F）"
                : "");
        var waiting = Session?.IsWaitingForRemote == true;
        _syncInfo.Text = _net.DesyncDetected ? "警告 : 同期がずれています。ホストがロビーに戻して、試合をやり直してください。"
            : waiting ? "同期 : 他のプレイヤーの入力を待っています"
            : "同期 : 正常";
        _syncInfo.Modulate = _net.DesyncDetected ? ErrorColor : waiting ? HighlightColor : ReadyColor;
    }

    private int CountPlayers()
    {
        var count = 0;
        foreach (var slot in _net.Players)
        {
            count += slot.Occupied ? 1 : 0;
        }

        return count;
    }

    private static string GetModeName(MatchMode mode) => mode == MatchMode.Pvp ? "PvP 対戦" : "Co-op ダンジョン";

    /// <summary>選択肢のボタンの1つを、選ばれているかどうかに合わせる。</summary>
    private static void ShowChoice(Button button, string text, bool selected, bool enabled)
    {
        button.SetPressedNoSignal(selected);
        button.Disabled = !enabled;
        button.Text = $"{(selected ? "●" : "○")} {text}";
        button.AddThemeColorOverride("font_disabled_color", selected ? HighlightColor : HintColor with { A = 0.6f });
    }

    // --- 組み立て ---
    private void AddCornerLabels()
    {
        var corner = new VBoxContainer { Name = "Corner", MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        AddChild(corner);
        corner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight, Control.LayoutPresetMode.Minsize, 12);
        corner.GrowHorizontal = Control.GrowDirection.Begin;
        corner.GrowVertical = Control.GrowDirection.Begin;
        _toast = AddCornerLabel(corner, 16, HighlightColor);
        _hint = AddCornerLabel(corner, 13, HintColor with { A = 0.8f });
        _toast.Visible = false;
    }

    private static Label AddCornerLabel(Control parent, int fontSize, Color color)
    {
        var label = OptionsHud.AddLabel(parent, "", fontSize);
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.Modulate = color;
        label.AddThemeConstantOverride("outline_size", 5);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f));
        return label;
    }

    /// <summary>ロビーと試合中のどちらでも、ウインドウの一番上に出すルームコード。</summary>
    private void BuildRoomCode(Control parent)
    {
        var row = new HBoxContainer { Name = "RoomCode", Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 16);
        parent.AddChild(row);
        _roomCodeRow = row;
        _roomCode = OptionsHud.AddLabel(row, "", 30);
        _roomCode.Modulate = HighlightColor;
        _copyButton = OptionsHud.AddButton(row, "コピー", CopyRoomCode);
        _copyButton.CustomMinimumSize = new Vector2(130f, 36f);
        _copyButton.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
    }

    private void BuildProfile(Control parent)
    {
        var page = AddPage(parent, "Profile");
        _profile = page;
        AddHeading(page, "プレイヤー");
        (_nameRow, _name) = AddEditRow(page, "名前", "Player", MaxNameLength);

        var weapons = AddRow(page, "武器");
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            _weaponButtons[(int)weapon] = AddChoice(weapons, () => ChangeProfile(weapon, _presetIndex, _ready));
        }

        var presets = AddRow(page, "見た目");
        OptionsHud.AddButton(presets, "<", () => ChangeProfile(_weapon, _presetIndex - 1, _ready));
        _preset = OptionsHud.AddLabel(presets, "", FontSize);
        _preset.HorizontalAlignment = HorizontalAlignment.Center;
        _preset.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        OptionsHud.AddButton(presets, ">", () => ChangeProfile(_weapon, _presetIndex + 1, _ready));
    }

    private void BuildOfflinePage(Control parent)
    {
        var page = AddPage(parent, "Offline");
        _offlinePage = page;
        page.AddChild(new HSeparator());
        var methods = AddRow(page, "接続方式");
        _relayChoice = AddChoice(methods, () => SelectRelay(true));
        _directChoice = AddChoice(methods, () => SelectRelay(false));
        BuildRelayPage(page);
        BuildDirectPage(page);
    }

    private void BuildRelayPage(Control parent)
    {
        var page = AddPage(parent, "Relay");
        _relayPage = page;
        page.AddChild(new HSeparator());
        AddHeading(page, "中継サーバー");
        (_, _relayAddress) = AddEditRow(page, "サーバーIP", "127.0.0.1", 253);
        (_, _relayPort) = AddEditRow(page, "ポート", NetSessionManager.DefaultRelayPort.ToString(CultureInfo.InvariantCulture), 5);

        page.AddChild(new HSeparator());
        AddHeading(page, "部屋を作る / 部屋に入る");
        var hostButton = OptionsHud.AddButton(page, "部屋を作る", HostRelayLobby);
        hostButton.CustomMinimumSize = new Vector2(240f, 36f);
        hostButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        (var joinRow, _joinCode) = AddEditRow(page, "ルームコード", "", RelayProtocol.RoomCodeLength);
        _joinCode.PlaceholderText = "例: ABCD";
        _joinCode.TextChanged += CapitalizeJoinCode;
        OptionsHud.AddButton(joinRow, "部屋に入る", JoinRelayLobby).CustomMinimumSize = new Vector2(140f, 32f);
    }

    private void BuildDirectPage(Control parent)
    {
        var page = AddPage(parent, "Direct");
        _directPage = page;
        page.AddChild(new HSeparator());
        AddHeading(page, "ホスト作成");
        var port = NetSessionManager.DefaultPort.ToString(CultureInfo.InvariantCulture);
        (var hostRow, _hostPort) = AddEditRow(page, "ポート", port, 5);
        OptionsHud.AddButton(hostRow, "ホスト作成", HostLobby).CustomMinimumSize = new Vector2(140f, 32f);

        page.AddChild(new HSeparator());
        AddHeading(page, "参加");
        (_, _joinAddress) = AddEditRow(page, "IPアドレス", "127.0.0.1", 253);
        (var joinRow, _joinPort) = AddEditRow(page, "ポート", port, 5);
        OptionsHud.AddButton(joinRow, "参加", JoinLobby).CustomMinimumSize = new Vector2(140f, 32f);
    }

    private void BuildLobbyPage(Control parent)
    {
        var page = AddPage(parent, "Lobby");
        _lobbyPage = page;
        page.AddChild(new HSeparator());
        AddHeading(page, "試合の設定（ホストのみ変更可）");
        var modes = AddRow(page, "モード");
        for (var i = 0; i < Modes.Length; i++)
        {
            var mode = Modes[i];
            _modeButtons[i] = AddChoice(modes, () =>
            {
                _net.SetMode(mode);
                Refresh();
            });
        }

        var delay = AddRow(page, "入力遅延");
        _delayDown = OptionsHud.AddButton(delay, "-", () => _net.SetInputDelay(_net.InputDelay - 1));
        _inputDelay = OptionsHud.AddLabel(delay, "", FontSize);
        _inputDelay.HorizontalAlignment = HorizontalAlignment.Center;
        _inputDelay.CustomMinimumSize = new Vector2(56f, 0f);
        _delayUp = OptionsHud.AddButton(delay, "+", () => _net.SetInputDelay(_net.InputDelay + 1));
        OptionsHud.AddLabel(delay, "　大きいほど巻き戻りが減り、操作は重くなる", 13).Modulate = HintColor;

        page.AddChild(new HSeparator());
        AddHeading(page, "参加プレイヤー");
        var grid = new GridContainer { Columns = SlotRow.ColumnCount };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 4);
        page.AddChild(grid);
        for (var i = 0; i < _slotRows.Length; i++)
        {
            _slotRows[i] = new SlotRow(grid);
        }

        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        page.AddChild(actions);
        _readyButton = OptionsHud.AddButton(actions, "", () => ChangeProfile(_weapon, _presetIndex, !_ready));
        _startButton = OptionsHud.AddButton(actions, "マッチ開始", () =>
        {
            _notice = null;
            _net.StartMatch();
        });
        _readyButton.CustomMinimumSize = _startButton.CustomMinimumSize = new Vector2(240f, 38f);
    }

    private void BuildMatchPage(Control parent)
    {
        var page = AddPage(parent, "Match");
        _matchPage = page;
        AddHeading(page, "試合中");
        _matchInfo = OptionsHud.AddLabel(page, "", FontSize);
        _syncInfo = OptionsHud.AddLabel(page, "", FontSize);
        _syncInfo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        OptionsHud.AddLabel(page, "この画面を開いている間も試合は止まりません。", 13).Modulate = HintColor;
        _returnButton = OptionsHud.AddButton(page, "全員でロビーに戻る", () => _net.ReturnToLobby());
        _returnButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _returnButton.CustomMinimumSize = new Vector2(240f, 38f);
    }

    private static VBoxContainer AddPage(Control parent, string name)
    {
        var page = new VBoxContainer { Name = name };
        page.AddThemeConstantOverride("separation", 8);
        parent.AddChild(page);
        return page;
    }

    private static void AddHeading(Control parent, string text) => OptionsHud.AddLabel(parent, text, 17).Modulate = HeadingColor;

    private static HBoxContainer AddRow(Control parent, string title)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        parent.AddChild(row);
        OptionsHud.AddLabel(row, title, FontSize).CustomMinimumSize = new Vector2(TitleWidth, 0f);
        return row;
    }

    private static (HBoxContainer Row, LineEdit Edit) AddEditRow(Control parent, string title, string text, int maxLength)
    {
        var row = AddRow(parent, title);
        var edit = new LineEdit { Text = text, MaxLength = maxLength, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        edit.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(edit);
        return (row, edit);
    }

    private static Button AddChoice(Control parent, Action pressed)
    {
        var button = OptionsHud.AddButton(parent, "", pressed);
        button.ToggleMode = true;
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.AddThemeColorOverride("font_pressed_color", HighlightColor);
        button.AddThemeColorOverride("font_hover_pressed_color", HighlightColor);
        return button;
    }

    /// <summary>参加プレイヤーの一覧の1行。</summary>
    private sealed class SlotRow
    {
        public const int ColumnCount = 5;

        private readonly Label _title;
        private readonly Label _weapon;
        private readonly Label _preset;
        private readonly Label _ready;
        private readonly Label _marker;

        public SlotRow(Control grid)
        {
            _title = OptionsHud.AddLabel(grid, "", FontSize);
            _title.CustomMinimumSize = new Vector2(250f, 0f);
            _weapon = OptionsHud.AddLabel(grid, "", FontSize);
            _weapon.CustomMinimumSize = new Vector2(44f, 0f);
            _preset = OptionsHud.AddLabel(grid, "", FontSize);
            _preset.CustomMinimumSize = new Vector2(130f, 0f);
            _ready = OptionsHud.AddLabel(grid, "", FontSize);
            _ready.CustomMinimumSize = new Vector2(72f, 0f);
            _marker = OptionsHud.AddLabel(grid, "", FontSize);
            _marker.CustomMinimumSize = new Vector2(64f, 0f);
            _marker.Modulate = HighlightColor;
        }

        public void Show(int index, in LobbySlot slot, bool isLocal)
        {
            _title.Text = slot.Occupied ? ViewParts.GetPlayerTitle(index, slot.Name) : $"P{index + 1} （空き）";
            _title.Modulate = slot.Occupied ? ViewParts.GetPlayerColor(index) : HintColor with { A = 0.5f };
            _weapon.Text = slot.Occupied ? ViewParts.GetWeaponName(slot.Weapon) : "";
            _preset.Text = slot.Occupied ? ChibiPresets.All[slot.PresetIndex].Name : "";
            var isHost = index == 0;
            _ready.Text = !slot.Occupied ? "" : isHost ? "ホスト" : slot.Ready ? "準備完了" : "準備中";
            _ready.Modulate = isHost || slot.Ready ? ReadyColor : HintColor;
            _marker.Text = isLocal ? "◀ 自分" : "";
        }
    }
}
