using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.RelayServer;
using Els.Sim;
using Godot;

namespace Els.Game.Net;

/// <summary>通信の状態。</summary>
public enum NetSessionState
{
    Offline,

    /// <summary>ホストに接続し、ロビーの状態が届くのを待っている。または、中継サーバーにルームができるのを待っている。</summary>
    Connecting,
    Lobby,
    InMatch,
}

/// <summary>
/// LAN / IP直接接続か中継サーバーを通した、ロビーの同期と試合中の入力の送受信。ホストを中心とする星型で、クライアント同士の入力はホストが中継する。
/// <para>
/// 自動では動かない。試合中以外は毎フレーム <see cref="Poll"/> を呼ぶ。試合中は毎ティック <see cref="PollInGame"/> →
/// <see cref="RollbackSession.SetLocalInput"/> → <see cref="SendLocalInputs"/> → <see cref="RollbackSession.AdvanceFrame"/> の順に呼び、
/// 相手の入力を待っていて進めない間も続ける。
/// </para>
/// </summary>
public partial class NetSessionManager : Node
{
    public const int DefaultPort = 7777;
    public const string DefaultRelayAddress = "222.9.167.136";
    public const int DefaultRelayPort = RelayProtocol.DefaultPort;

    private const int HostPeerId = (int)MultiplayerPeer.TargetPeerServer;
    private const int HostSlot = 0;
    private const int NoSlot = -1;
    private const int DefaultInputDelay = 2;

    private readonly LobbySlot[] _slots = new LobbySlot[NetProtocol.MaxPlayers];
    private readonly byte[] _sendBuffer = new byte[NetProtocol.MaxPacketSize];
    private readonly InputFrame[] _receivedInputs = new InputFrame[NetProtocol.MaxBundleInputs];
    private readonly InputFrame[] _localInputs = new InputFrame[RollbackSession.BufferFrames];

    /// <summary>ホストに今つながっている相手。挨拶がまだの相手も含む。</summary>
    private readonly HashSet<int> _connectedPeers = [];

    /// <summary>切断の後始末を待つ相手。通信路の処理の最中に接続を操作しないよう、ためてから処理する。</summary>
    private readonly Queue<int> _departedPeers = new();

    private readonly RelayRoomListRequest _roomListRequest = new();

    private INetTransport? _transport;

    /// <summary>接続できたら使う自分の設定。クライアントは挨拶として送り、ホストは自分の枠に入れる。使った後は null。</summary>
    private HelloMessage? _pendingHello;

    /// <summary>試合中の入力の届け先。呼び出し側から渡されるまでは null で、その間に届いた入力は捨てる（後で送り直される）。</summary>
    private RollbackSession? _session;
    private ChecksumExchange _checksums = new();
    private byte _matchId;
    private int _matchPlayerCount;

    /// <summary>相手を待つ間に送り直す範囲の、最新の入力から数えた位置。</summary>
    private int _resendOffset;

    public NetSessionManager() => ResetLobby();

    /// <summary><see cref="State"/> が変わった。</summary>
    public event Action? StateChanged;

    /// <summary>ロビーの枠・設定・<see cref="StatusMessage"/> のいずれかが変わった。</summary>
    public event Action? LobbyChanged;

    /// <summary>試合が始まった。渡された構成と <see cref="LocalPlayerIndex"/> から <see cref="RollbackSession"/> を作る。</summary>
    public event Action<StartMatchMessage>? MatchStarted;

    /// <summary>ホストの操作で、試合からロビーへ戻った。</summary>
    public event Action? ReturnedToLobby;

    /// <summary>試合中にプレイヤーが切断した。引数はプレイヤー番号。0 ならホストを失い、<see cref="NetSessionState.Offline"/> になっている。</summary>
    public event Action<int>? PeerDisconnectedInMatch;

    /// <summary>他のプレイヤーと状態が食い違った。引数は食い違ったフレーム。1試合に1度だけ起きる。</summary>
    public event Action<int>? DesyncOccurred;

    /// <summary><see cref="Rooms"/>・<see cref="IsRequestingRoomList"/>・<see cref="RoomListError"/> のいずれかが変わった。</summary>
    public event Action? RoomListUpdated;

    /// <summary>最後に取得した、中継サーバーの部屋の一覧。まだ取得していないか、取得できなければ null。</summary>
    public IReadOnlyList<RelayRoomInfo>? Rooms { get; private set; }

    /// <summary>部屋の一覧が届くのを待っているか。</summary>
    public bool IsRequestingRoomList => _roomListRequest.IsActive;

    /// <summary>部屋の一覧を取得できなかった理由。なければ null。</summary>
    public string? RoomListError { get; private set; }

    public NetSessionState State { get; private set; } = NetSessionState.Offline;

    /// <summary>自分のスキル配置を武器種から引く。未設定なら初期配置で参加する。</summary>
    public Func<WeaponKind, SkillLoadout>? LoadoutProvider { get; set; }

    private SkillLoadout LoadoutFor(WeaponKind weapon) => LoadoutProvider?.Invoke(weapon) ?? SkillLoadout.Default;

    public bool IsHost { get; private set; }

    /// <summary>自分の枠。試合中のプレイヤー番号と同じ。決まっていなければ -1。</summary>
    public int LocalPlayerIndex { get; private set; }

    public MatchMode Mode { get; private set; }

    public int InputDelay { get; private set; }

    /// <summary>ロビーの全4枠。空きは <see cref="LobbySlot.Occupied"/> が false。</summary>
    public IReadOnlyList<LobbySlot> Players => _slots;

    /// <summary>入っている中継サーバーのルームのコード。直接接続とオフラインでは空。</summary>
    public string RoomCode => (_transport as RelayTransport)?.RoomCode ?? "";

    public bool DesyncDetected { get; private set; }

    /// <summary>画面に出す、今の状況の説明。</summary>
    public string StatusMessage { get; private set; } = "";

    /// <summary>終了時は、先に片付いているかもしれない受け取り側へは知らせずに切断する。</summary>
    public override void _ExitTree()
    {
        StateChanged = null;
        LobbyChanged = null;
        MatchStarted = null;
        ReturnedToLobby = null;
        PeerDisconnectedInMatch = null;
        DesyncOccurred = null;
        RoomListUpdated = null;
        _roomListRequest.Cancel();
        Disconnect();
    }

    /// <summary>ホストとしてロビーを開く。接続中なら、先に切断する。</summary>
    public Error Host(int port, string playerName, WeaponKind weapon, ChibiAppearance appearance)
    {
        Disconnect();
        var transport = new EnetTransport();
        var error = transport.Host(port, NetProtocol.MaxPlayers - 1);
        if (error != Error.Ok)
        {
            SetStatus($"ポート {port} でロビーを開けませんでした（{error}）");
            return error;
        }

        StartHosting(transport);
        OpenLobby(new HelloMessage(playerName, weapon, appearance, LoadoutFor(weapon)), $"ポート {port} で参加者を待っています");
        return Error.Ok;
    }

    /// <summary>ホストへの接続を始める。結果は <see cref="StateChanged"/> で知らせる。接続中なら、先に切断する。</summary>
    public Error Join(string address, int port, string playerName, WeaponKind weapon, ChibiAppearance appearance)
    {
        Disconnect();
        address = address.Trim();
        var transport = new EnetTransport();
        var error = address.Length == 0 ? Error.InvalidParameter : transport.Join(address, port);
        if (error != Error.Ok)
        {
            SetStatus($"{address}:{port} への接続を始められませんでした（{error}）");
            return error;
        }

        _transport = transport;
        BeginConnecting($"{address}:{port} に接続しています", playerName, weapon, appearance);
        return Error.Ok;
    }

    /// <summary>
    /// 中継サーバーにルームを作り、ホストとしてロビーを開く。結果は <see cref="StateChanged"/> で知らせ、
    /// ロビーが開くと <see cref="RoomCode"/> が決まっている。接続中なら、先に切断する。
    /// </summary>
    public Error HostViaRelay(string serverAddress, int port, string playerName, WeaponKind weapon, ChibiAppearance appearance)
    {
        Disconnect();
        serverAddress = serverAddress.Trim();
        var transport = new RelayTransport();
        var error = serverAddress.Length == 0 ? Error.InvalidParameter : transport.CreateRoom(serverAddress, port);
        if (error != Error.Ok)
        {
            SetStatus($"中継サーバー {serverAddress}:{port} への接続を始められませんでした（{error}）");
            return error;
        }

        StartHosting(transport);
        BeginConnecting($"中継サーバー {serverAddress}:{port} にルームを作っています", playerName, weapon, appearance);
        return Error.Ok;
    }

    /// <summary>
    /// 中継サーバーのルームに入り、ホストへ参加を申し込む。結果は <see cref="StateChanged"/> で知らせる。接続中なら、先に切断する。
    /// </summary>
    /// <param name="roomCode">ホストから伝えられたルームコード。大文字と小文字は区別しない。</param>
    public Error JoinViaRelay(string serverAddress, int port, string roomCode, string playerName, WeaponKind weapon, ChibiAppearance appearance)
    {
        Disconnect();
        serverAddress = serverAddress.Trim();
        roomCode = RelayTransport.NormalizeRoomCode(roomCode);
        if (!RelayTransport.IsValidRoomCode(roomCode))
        {
            SetStatus($"ルームコードは、0・1・I・O を除く英数字{RelayProtocol.RoomCodeLength}文字で入力してください");
            return Error.InvalidParameter;
        }

        var transport = new RelayTransport();
        var error = serverAddress.Length == 0 ? Error.InvalidParameter : transport.JoinRoom(serverAddress, port, roomCode);
        if (error != Error.Ok)
        {
            SetStatus($"中継サーバー {serverAddress}:{port} への接続を始められませんでした（{error}）");
            return error;
        }

        _transport = transport;
        BeginConnecting($"ルーム {roomCode} に接続しています", playerName, weapon, appearance);
        return Error.Ok;
    }

    /// <summary>
    /// 中継サーバーから部屋の一覧を取得する。オフラインのときだけ効く。
    /// 結果は <see cref="Poll"/> の中で届き、時間切れも含めて <see cref="RoomListUpdated"/> で知らせる。
    /// </summary>
    public Error RequestRoomList(string serverAddress, int port)
    {
        if (State != NetSessionState.Offline)
        {
            return Error.Busy;
        }

        serverAddress = serverAddress.Trim();
        var error = _roomListRequest.Start(serverAddress, port);
        RoomListError = null;
        if (error != Error.Ok)
        {
            Rooms = null;
            RoomListError = $"中継サーバー {serverAddress}:{port} に問い合わせできませんでした（{error}）";
        }

        RoomListUpdated?.Invoke();
        return error;
    }

    /// <summary>切断してオフラインに戻る。</summary>
    public void Disconnect()
    {
        if (_transport is not null)
        {
            GoOffline("切断しました");
        }
    }

    /// <summary>届いたパケットをすべて処理する。試合中の入力は、最後に渡された <see cref="RollbackSession"/> へ流す。</summary>
    public void Poll()
    {
        PollRoomList();
        if (_transport is null)
        {
            return;
        }

        _transport.Poll();
        if (_transport.Status == MultiplayerPeer.ConnectionStatus.Disconnected)
        {
            HandleConnectionLost();
            return;
        }

        while (_departedPeers.TryDequeue(out var peerId))
        {
            ReleaseSlot(peerId);
        }

        if (_pendingHello is { } hello && _transport?.Status == MultiplayerPeer.ConnectionStatus.Connected)
        {
            _pendingHello = null;
            if (IsHost)
            {
                OpenLobby(hello, "参加者を待っています。ルームコードを伝えてください");
            }
            else
            {
                Send(HostPeerId, NetProtocol.Write(_sendBuffer, hello));
            }
        }

        // 処理中に通知を受けた側が切断することもあるため、毎回確かめる。
        while (_transport is { } transport && transport.TryReceive(out var sender, out var packet))
        {
            HandlePacket(sender, packet);
        }

        CheckDesync();
        _transport?.Flush();
    }

    private void PollRoomList()
    {
        if (_roomListRequest.Poll(out var rooms))
        {
            Rooms = rooms;
            RoomListError = rooms is null ? "中継サーバーから応答がないため、部屋リストを取得できませんでした" : null;
            RoomListUpdated?.Invoke();
        }
    }

    /// <summary>中継サーバーの部屋の一覧に出る情報を更新する。中継サーバーのホストでなければ何もしない。</summary>
    private void PublishRoomInfo(bool inMatch)
    {
        if (IsHost && _transport is RelayTransport relay)
        {
            relay.SetRoomInfo(_slots[HostSlot].Name, (byte)Mode, inMatch);
        }
    }

    /// <summary>届いたパケットを処理し、入力を <paramref name="session"/> へ流す。</summary>
    public void PollInGame(RollbackSession session)
    {
        AttachSession(session);
        Poll();
    }

    /// <summary>
    /// 直近の自分の入力を送る。相手の入力を待っている間は、相手にもこちらの入力が届いていないおそれがあるので、
    /// 古い入力も少しずつ送り直す。
    /// </summary>
    public void SendLocalInputs(RollbackSession session)
    {
        if (State != NetSessionState.InMatch)
        {
            return;
        }

        AttachSession(session);
        _checksums.Record(session);
        var count = session.CopyRecentLocalInputs(_localInputs, out var firstFrame);
        SendInputWindow(firstFrame, count, offset: 0);
        if (session.IsWaitingForRemote)
        {
            _resendOffset += NetProtocol.MaxBundleInputs;
            if (_resendOffset >= count)
            {
                _resendOffset = NetProtocol.MaxBundleInputs;
            }

            SendInputWindow(firstFrame, count, _resendOffset);
        }
        else
        {
            _resendOffset = 0;
        }

        // ここで送り出さないと、次の Poll まで1フレーム遅れる。
        _transport?.Flush();
    }

    /// <summary>試合の種類を変える。ホストがロビーにいるときだけ効く。</summary>
    public void SetMode(MatchMode mode)
    {
        if (IsHost && State == NetSessionState.Lobby && Mode != mode)
        {
            Mode = mode;
            PublishRoomInfo(inMatch: false);
            BroadcastLobby();
        }
    }

    /// <summary>入力遅延を変える。0〜<see cref="NetProtocol.MaxInputDelay"/> に収める。ホストがロビーにいるときだけ効く。</summary>
    public void SetInputDelay(int frames)
    {
        frames = Math.Clamp(frames, 0, NetProtocol.MaxInputDelay);
        if (IsHost && State == NetSessionState.Lobby && InputDelay != frames)
        {
            InputDelay = frames;
            BroadcastLobby();
        }
    }

    /// <summary>自分の設定を変える。クライアントでは、ホストから反映結果が届いてから <see cref="Players"/> が変わる。</summary>
    public void UpdateLocalProfile(WeaponKind weapon, ChibiAppearance appearance, bool ready)
    {
        if (State != NetSessionState.Lobby)
        {
            return;
        }

        var update = new PlayerUpdateMessage(weapon, appearance, LoadoutFor(weapon), ready);
        if (IsHost)
        {
            ApplyUpdate(HostSlot, update);
        }
        else
        {
            Send(HostPeerId, NetProtocol.Write(_sendBuffer, update));
        }
    }

    /// <summary>
    /// 試合を始める。ホストがロビーにいて、他の全員が準備完了のときだけ効く（ホスト自身の準備完了は問わない）。
    /// プレイヤー番号が途切れないよう、空き枠は前へ詰める。
    /// </summary>
    /// <returns>始められたら true。始められない理由は <see cref="StatusMessage"/> に入る。</returns>
    public bool StartMatch()
    {
        if (!IsHost || State != NetSessionState.Lobby)
        {
            return false;
        }

        LobbySlot[] occupied = Array.FindAll(_slots, slot => slot.Occupied);
        if (Mode == MatchMode.Pvp && occupied.Length < 2)
        {
            SetStatus("対戦には2人以上必要です");
            return false;
        }

        if (Array.Exists(occupied, slot => slot.PeerId != HostPeerId && !slot.Ready))
        {
            SetStatus("準備完了していない参加者がいます");
            return false;
        }

        Array.Fill(_slots, LobbySlot.Empty);
        occupied.CopyTo(_slots, 0);
        _transport!.RefuseNewConnections = true;
        PublishRoomInfo(inMatch: true);
        StatusMessage = "試合中";
        BroadcastLobby();
        if (_transport is null)
        {
            // 通知を受けた側が切断した。
            return false;
        }

        var message = new StartMatchMessage(
            (byte)(_matchId + 1), Mode, InputDelay, Array.ConvertAll(occupied, slot => new MatchPlayer(slot.Weapon, slot.Appearance, slot.Loadout, slot.Name)));
        SendToClients(NetProtocol.Write(_sendBuffer, message));
        _transport.Flush();
        BeginMatch(message);
        return true;
    }

    /// <summary>全員を試合からロビーへ戻す。ホストが試合中のときだけ効く。</summary>
    public void ReturnToLobby()
    {
        if (!IsHost || State != NetSessionState.InMatch)
        {
            return;
        }

        SendToClients(NetProtocol.WriteReturnToLobby(_sendBuffer));
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = _slots[i] with { Ready = false };
        }

        _transport!.RefuseNewConnections = false;
        PublishRoomInfo(inMatch: false);
        EndMatch();
        BroadcastLobby();
    }

    private static LobbySlot CreateSlot(int peerId, int slot, string name, WeaponKind weapon, ChibiAppearance appearance, SkillLoadout loadout)
    {
        name = NetProtocol.SanitizeName(name);
        return new LobbySlot(
            true, peerId, name.Length > 0 ? name : $"Player {slot + 1}", weapon, appearance, loadout, false);
    }

    private int FindSlot(int peerId) => Array.FindIndex(_slots, slot => slot.Occupied && slot.PeerId == peerId);

    // --- 受信 ---
    private void HandlePacket(int sender, byte[] packet)
    {
        if (!NetProtocol.TryReadType(packet, out var type))
        {
            return;
        }

        if (type == NetMessageType.InputBundle)
        {
            HandleInputBundle(sender, packet);
        }
        else if (IsHost)
        {
            HandleClientMessage(sender, type, packet);
        }
        else
        {
            HandleHostMessage(type, packet);
        }
    }

    private void HandleClientMessage(int sender, NetMessageType type, byte[] packet)
    {
        // 切断した相手のパケットが後から出てくることがある。
        if (!_connectedPeers.Contains(sender))
        {
            return;
        }

        var slot = FindSlot(sender);
        switch (type)
        {
            case NetMessageType.Hello when slot == NoSlot && NetProtocol.TryRead(packet, out HelloMessage hello):
                Admit(sender, hello);
                break;
            case NetMessageType.PlayerUpdate when slot != NoSlot && State == NetSessionState.Lobby
                && NetProtocol.TryRead(packet, out PlayerUpdateMessage update):
                ApplyUpdate(slot, update);
                break;
        }
    }

    private void Admit(int peerId, HelloMessage hello)
    {
        var slot = Array.FindIndex(_slots, candidate => !candidate.Occupied);
        if (State != NetSessionState.Lobby || slot == NoSlot)
        {
            // 試合開始と入れ違いに接続してきた。
            _transport!.DisconnectPeer(peerId);
            return;
        }

        _slots[slot] = CreateSlot(peerId, slot, hello.Name, hello.Weapon, hello.Appearance, hello.Loadout);
        StatusMessage = $"{_slots[slot].Name} が参加しました";
        BroadcastLobby();
    }

    private void ApplyUpdate(int slot, PlayerUpdateMessage update)
    {
        _slots[slot] = _slots[slot] with { Weapon = update.Weapon, Appearance = update.Appearance, Loadout = update.Loadout, Ready = update.Ready };
        BroadcastLobby();
    }

    private void ReleaseSlot(int peerId)
    {
        var slot = FindSlot(peerId);
        if (slot == NoSlot)
        {
            return;
        }

        StatusMessage = $"{_slots[slot].Name} が切断しました";
        _slots[slot] = LobbySlot.Empty;
        BroadcastLobby();
        if (State == NetSessionState.InMatch)
        {
            PeerDisconnectedInMatch?.Invoke(slot);
        }
    }

    private void HandleHostMessage(NetMessageType type, byte[] packet)
    {
        switch (type)
        {
            case NetMessageType.LobbyState when NetProtocol.TryRead(packet, out LobbyStateMessage lobby):
                ApplyLobbyState(lobby);
                break;
            case NetMessageType.StartMatch when State == NetSessionState.Lobby
                && NetProtocol.TryRead(packet, out StartMatchMessage start) && LocalPlayerIndex < start.Players.Length:
                Mode = start.Mode;
                InputDelay = start.InputDelay;
                StatusMessage = "試合中";
                BeginMatch(start);
                break;
            case NetMessageType.ReturnToLobby when State == NetSessionState.InMatch:
                EndMatch();
                break;
        }
    }

    private void ApplyLobbyState(LobbyStateMessage lobby)
    {
        LobbySlot[] previous = [.. _slots];
        lobby.Slots.CopyTo(_slots, 0);
        Mode = lobby.Mode;
        InputDelay = lobby.InputDelay;
        LocalPlayerIndex = lobby.YourSlot;
        if (State == NetSessionState.Connecting)
        {
            StatusMessage = "ロビーに参加しました";
            SetState(NetSessionState.Lobby);
        }

        LobbyChanged?.Invoke();
        for (var i = 0; i < previous.Length && State == NetSessionState.InMatch; i++)
        {
            if (previous[i].Occupied && !lobby.Slots[i].Occupied)
            {
                SetStatus($"{previous[i].Name} が切断しました");
                PeerDisconnectedInMatch?.Invoke(i);
            }
        }
    }

    private void HandleInputBundle(int sender, byte[] packet)
    {
        if (State != NetSessionState.InMatch || !NetProtocol.TryRead(packet, _receivedInputs, out var bundle)
            || bundle.MatchId != _matchId || bundle.PlayerIndex >= _matchPlayerCount || bundle.PlayerIndex == LocalPlayerIndex)
        {
            return;
        }

        if (IsHost)
        {
            // 他人になりすました入力は受け取らない。
            if (FindSlot(sender) != bundle.PlayerIndex)
            {
                return;
            }

            SendToClients(packet, reliable: false, except: sender);
        }

        if (_session is null)
        {
            return;
        }

        _session.ReceiveRemoteInputs(bundle.PlayerIndex, bundle.FirstFrame, bundle.Inputs);
        if (bundle.Checksum is { } checksum)
        {
            _checksums.Receive(bundle.PlayerIndex, checksum);
        }
    }

    // --- 状態の移り変わり ---
    private void BeginMatch(StartMatchMessage message)
    {
        ClearMatch();
        _matchId = message.MatchId;
        _matchPlayerCount = message.Players.Length;
        DesyncDetected = false;
        SetState(NetSessionState.InMatch);
        MatchStarted?.Invoke(message);
    }

    private void EndMatch()
    {
        ClearMatch();
        StatusMessage = "ロビーに戻りました";
        SetState(NetSessionState.Lobby);
        ReturnedToLobby?.Invoke();
    }

    private void ClearMatch()
    {
        _session = null;
        _checksums = new ChecksumExchange();
        _resendOffset = 0;
    }

    private void AttachSession(RollbackSession session)
    {
        if (State == NetSessionState.InMatch)
        {
            _session = session;
        }
    }

    private void CheckDesync()
    {
        if (State != NetSessionState.InMatch || _session is null)
        {
            return;
        }

        _checksums.Record(_session);
        if (_checksums.FindMismatch() is { } frame && !DesyncDetected)
        {
            DesyncDetected = true;
            SetStatus($"同期がずれました（フレーム {frame}）");
            DesyncOccurred?.Invoke(frame);
        }
    }

    /// <summary>通信路を使ってホストになる。</summary>
    private void StartHosting(INetTransport transport)
    {
        transport.PeerConnected += id => _connectedPeers.Add(id);
        transport.PeerDisconnected += id =>
        {
            _connectedPeers.Remove(id);
            _departedPeers.Enqueue(id);
        };
        _transport = transport;
        IsHost = true;
    }

    private void OpenLobby(HelloMessage profile, string status)
    {
        LocalPlayerIndex = HostSlot;
        _slots[HostSlot] = CreateSlot(HostPeerId, HostSlot, profile.Name, profile.Weapon, profile.Appearance, profile.Loadout);
        PublishRoomInfo(inMatch: false);
        SetStatus(status);
        SetState(NetSessionState.Lobby);
    }

    private void BeginConnecting(string status, string playerName, WeaponKind weapon, ChibiAppearance appearance)
    {
        _pendingHello = new HelloMessage(playerName, weapon, appearance, LoadoutFor(weapon));
        SetStatus(status);
        SetState(NetSessionState.Connecting);
    }

    /// <summary>ホストか中継サーバーとの接続を失った。</summary>
    private void HandleConnectionLost()
    {
        var previous = State;
        GoOffline(_transport?.CloseReason
            ?? (previous == NetSessionState.Connecting ? "ホストに接続できませんでした" : "ホストとの接続が切れました"));
        if (previous == NetSessionState.InMatch)
        {
            PeerDisconnectedInMatch?.Invoke(HostSlot);
        }
    }

    private void GoOffline(string status)
    {
        _transport?.Close();
        _transport = null;
        _pendingHello = null;
        _connectedPeers.Clear();
        _departedPeers.Clear();
        ClearMatch();
        ResetLobby();
        StatusMessage = status;
        SetState(NetSessionState.Offline);
        LobbyChanged?.Invoke();
    }

    private void ResetLobby()
    {
        IsHost = false;
        LocalPlayerIndex = NoSlot;
        Mode = MatchMode.CoopDungeon;
        InputDelay = DefaultInputDelay;
        DesyncDetected = false;
        Array.Fill(_slots, LobbySlot.Empty);
    }

    private void SetState(NetSessionState state)
    {
        if (State != state)
        {
            if (state != NetSessionState.Offline)
            {
                _roomListRequest.Cancel();
            }

            State = state;
            StateChanged?.Invoke();
        }
    }

    private void SetStatus(string message)
    {
        StatusMessage = message;
        LobbyChanged?.Invoke();
    }

    // --- 送信 ---
    private void BroadcastLobby()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i].Occupied && _slots[i].PeerId != HostPeerId)
            {
                Send(_slots[i].PeerId, NetProtocol.Write(_sendBuffer, new LobbyStateMessage(Mode, InputDelay, i, _slots)));
            }
        }

        LobbyChanged?.Invoke();
    }

    /// <summary>自分の入力のうち、最新から <paramref name="offset"/> だけ古い位置までの一続きを送る。</summary>
    private void SendInputWindow(int firstFrame, int count, int offset)
    {
        var end = count - offset;
        if (end <= 0)
        {
            return;
        }

        var start = Math.Max(end - NetProtocol.MaxBundleInputs, 0);
        var length = NetProtocol.Write(_sendBuffer, new InputBundle
        {
            MatchId = _matchId,
            PlayerIndex = LocalPlayerIndex,
            LatestFrame = firstFrame + end - 1,
            Inputs = _localInputs.AsSpan(start, end - start),
            Checksum = _checksums.Latest,
        });
        if (IsHost)
        {
            SendToClients(_sendBuffer.AsSpan(0, length), reliable: false);
        }
        else
        {
            Send(HostPeerId, _sendBuffer.AsSpan(0, length), reliable: false);
        }
    }

    private void SendToClients(int length) =>
        SendToClients(_sendBuffer.AsSpan(0, length), reliable: true);

    private void SendToClients(ReadOnlySpan<byte> packet, bool reliable, int except = 0)
    {
        foreach (var slot in _slots)
        {
            if (slot.Occupied && slot.PeerId != HostPeerId && slot.PeerId != except)
            {
                Send(slot.PeerId, packet, reliable);
            }
        }
    }

    private void Send(int peerId, int length) =>
        Send(peerId, _sendBuffer.AsSpan(0, length), reliable: true);

    private void Send(int peerId, ReadOnlySpan<byte> packet, bool reliable)
    {
        // 切断を処理し終えるまでの間は、枠に残っていても送れない。
        if (_transport is null || (IsHost && !_connectedPeers.Contains(peerId)))
        {
            return;
        }

        _transport.Send(peerId, packet, reliable);
    }
}
