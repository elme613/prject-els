using System;
using System.Collections.Generic;
using System.Linq;
using Els.RelayServer;
using Godot;

namespace Els.Game.Net;

/// <summary>
/// 中継サーバーのルームを通した通信。サーバーは届いたものを転送するだけなので、再送・重複の除去・並べ直しはここで行う。
/// 1つの接続ごとに作り直す。
/// </summary>
/// <remarks>
/// サーバーには相手を追い出す手段がないので、ホストは中身が空の確実な送信で「切断せよ」と伝え、クライアントが自分から抜ける。
/// </remarks>
internal sealed class RelayTransport : INetTransport
{
    // 時間はすべてミリ秒。
    private const ulong RequestResendInterval = 500;
    private const ulong RequestTimeout = 5000;
    private const ulong HeartbeatInterval = 2000;
    private const ulong ServerTimeout = 10000;
    private const ulong ReliableResendInterval = 250;

    /// <summary>確実な送信を送る回数の上限。約10秒で、サーバーが無反応の相手を切断する時間に合わせる。</summary>
    private const int MaxReliableSends = 40;

    /// <summary>順番を飛ばして届いたものを、預かっておく範囲。</summary>
    private const uint ReorderWindow = 256;

    private readonly PacketPeerUdp _socket = new();

    /// <summary>通信できる相手。クライアントではホストだけ。</summary>
    private readonly Dictionary<int, RemotePeer> _peers = [];

    /// <summary>ルームから抜けた相手。番号は再利用されないので、遅れて届いた接続の通知を見分けられる。</summary>
    private readonly HashSet<int> _departedPeers = [];
    private readonly Queue<(int Sender, byte[] Payload)> _received = new();

    /// <summary>部屋の一覧に出す情報のパケット。ホストだけが持つ。</summary>
    private byte[]? _roomInfo;

    private byte[] _request = [];
    private uint _requestId;
    private bool _isHost;
    private ulong _requestStartedAt;
    private ulong _requestSentAt;
    private ulong _heartbeatSentAt;
    private ulong _lastReceivedAt;

    public event Action<int>? PeerConnected;

    public event Action<int>? PeerDisconnected;

    public MultiplayerPeer.ConnectionStatus Status { get; private set; } = MultiplayerPeer.ConnectionStatus.Disconnected;

    public string? CloseReason { get; private set; }

    /// <summary>入っているルームのコード。ルームに入るまでと、抜けた後は空。</summary>
    public string RoomCode { get; private set; } = "";

    /// <summary>サーバーは参加を止められないので、何もしない。</summary>
    public bool RefuseNewConnections
    {
        set { }
    }

    /// <summary>入力されたルームコードを、大文字にそろえて前後の空白を除く。</summary>
    public static string NormalizeRoomCode(string roomCode) => roomCode.Trim().ToUpperInvariant();

    /// <summary>ルームコードとしてあり得る文字列か。</summary>
    public static bool IsValidRoomCode(string roomCode) =>
        roomCode.Length == RelayProtocol.RoomCodeLength && roomCode.All(RelayProtocol.RoomCodeAlphabet.Contains);

    /// <summary>ルームを作り、ホストになる。結果は <see cref="Status"/> に出る。</summary>
    public Error CreateRoom(string serverAddress, int port) =>
        Open(serverAddress, port, isHost: true, RelayProtocol.WriteCreateRoom);

    /// <summary>ルームに入り、クライアントになる。結果は <see cref="Status"/> に出る。</summary>
    public Error JoinRoom(string serverAddress, int port, string roomCode)
    {
        roomCode = NormalizeRoomCode(roomCode);
        return IsValidRoomCode(roomCode)
            ? Open(serverAddress, port, isHost: false, requestId => RelayProtocol.WriteJoinRoom(requestId, roomCode))
            : Error.InvalidParameter;
    }

    /// <summary>部屋の一覧に出す情報を変える。失われても直るよう、以後も定期的に送り直す。ルームのホストだけが呼べる。</summary>
    public void SetRoomInfo(string hostName, byte mode, bool inMatch)
    {
        if (_isHost && Status == MultiplayerPeer.ConnectionStatus.Connected)
        {
            _roomInfo = RelayProtocol.WriteUpdateRoomInfo(hostName, mode, inMatch);
            _socket.PutPacket(_roomInfo);
        }
    }

    public void Poll()
    {
        // Windowsでは、サーバーが動いていないと受信がエラー（-1）になる。起動を待てるよう、時間切れまでは続ける。
        while (Status != MultiplayerPeer.ConnectionStatus.Disconnected && _socket.GetAvailablePacketCount() > 0)
        {
            HandlePacket(_socket.GetPacket());
        }

        // 長く止まっていた後でも切断とみなさないよう、届いているものを読んでから時間を調べる。
        var now = Time.GetTicksMsec();
        if (Status == MultiplayerPeer.ConnectionStatus.Connecting)
        {
            UpdateRequest(now);
        }
        else if (Status == MultiplayerPeer.ConnectionStatus.Connected)
        {
            UpdateConnection(now);
        }
    }

    public bool TryReceive(out int sender, out byte[] packet)
    {
        var received = _received.TryDequeue(out var item);
        (sender, packet) = received ? item : (0, []);
        return received;
    }

    /// <param name="targetPeerId">宛先。0 なら自分以外の全員。</param>
    /// <param name="payload">中身。</param>
    /// <param name="reliable">届くまで再送するか。</param>
    public void Send(int targetPeerId, ReadOnlySpan<byte> payload, bool reliable)
    {
        if (Status != MultiplayerPeer.ConnectionStatus.Connected)
        {
            return;
        }

        if (targetPeerId != RelayProtocol.BroadcastPeerId)
        {
            if (_peers.TryGetValue(targetPeerId, out var peer))
            {
                SendTo(targetPeerId, peer, payload, reliable);
            }
        }
        else if (reliable)
        {
            // ACKを相手ごとに待てるよう、1人ずつ送る。
            foreach (var (id, peer) in _peers)
            {
                SendTo(id, peer, payload, reliable: true);
            }
        }
        else
        {
            _socket.PutPacket(RelayProtocol.WriteRelayData(RelayProtocol.BroadcastPeerId, 0, payload));
        }
    }

    public void DisconnectPeer(int peerId)
    {
        if (_isHost)
        {
            Send(peerId, [], reliable: true);
        }
    }

    /// <summary>送信はためないので、何もしない。</summary>
    public void Flush()
    {
    }

    public void Close()
    {
        if (Status == MultiplayerPeer.ConnectionStatus.Disconnected)
        {
            return;
        }

        // 応答待ちでも、サーバー側ではルームに入っていることがある。失われても、サーバーがタイムアウトで片付ける。
        _socket.PutPacket(RelayProtocol.WriteEmpty(RelayMessageType.LeaveRoom));
        _socket.Close();
        Status = MultiplayerPeer.ConnectionStatus.Disconnected;
        RoomCode = "";
        _peers.Clear();
        _departedPeers.Clear();
        _received.Clear();
    }

    /// <summary>ソケットの相手を中継サーバーにする。失敗したら、ソケットは閉じている。</summary>
    internal static Error Connect(PacketPeerUdp socket, string serverAddress, int port)
    {
        // サーバーはIPv4だけで待ち受けている。
        var address = serverAddress.IsValidIPAddress() ? serverAddress : IP.ResolveHostname(serverAddress, IP.Type.Ipv4);
        if (address.Length == 0)
        {
            return Error.CantResolve;
        }

        var error = socket.ConnectToHost(address, port);
        if (error != Error.Ok)
        {
            socket.Close();
        }

        return error;
    }

    private Error Open(string serverAddress, int port, bool isHost, Func<uint, byte[]> writeRequest)
    {
        Close();
        CloseReason = null;

        var error = Connect(_socket, serverAddress, port);
        if (error != Error.Ok)
        {
            return error;
        }

        _isHost = isHost;
        _requestId = (uint)Random.Shared.Next(1, int.MaxValue);
        _request = writeRequest(_requestId);
        _requestStartedAt = _requestSentAt = Time.GetTicksMsec();
        Status = MultiplayerPeer.ConnectionStatus.Connecting;
        _socket.PutPacket(_request);
        return Error.Ok;
    }

    private void Fail(string reason)
    {
        CloseReason = reason;
        Close();
    }

    // --- 定期的な処理 ---
    private void UpdateRequest(ulong now)
    {
        if (now - _requestStartedAt >= RequestTimeout)
        {
            Fail("中継サーバーから応答がありません");
        }
        else if (now - _requestSentAt >= RequestResendInterval)
        {
            _requestSentAt = now;
            _socket.PutPacket(_request);
        }
    }

    private void UpdateConnection(ulong now)
    {
        if (now - _lastReceivedAt >= ServerTimeout)
        {
            Fail("中継サーバーとの接続が切れました");
            return;
        }

        if (now - _heartbeatSentAt >= HeartbeatInterval)
        {
            _heartbeatSentAt = now;
            _socket.PutPacket(RelayProtocol.WriteEmpty(RelayMessageType.Heartbeat));
            if (_roomInfo is not null)
            {
                _socket.PutPacket(_roomInfo);
            }
        }

        var unreachable = new List<int>();
        foreach (var (id, peer) in _peers)
        {
            if (!ResendUnacked(peer, now))
            {
                unreachable.Add(id);
            }
        }

        foreach (var id in unreachable)
        {
            if (_isHost)
            {
                RemovePeer(id);
            }
            else
            {
                Fail("ホストから応答がありません");
            }
        }
    }

    /// <returns>上限まで送っても届かなければ false。</returns>
    private bool ResendUnacked(RemotePeer peer, ulong now)
    {
        foreach (var message in peer.Unacked)
        {
            if (now - message.SentAt < ReliableResendInterval)
            {
                continue;
            }

            if (message.SendCount >= MaxReliableSends)
            {
                return false;
            }

            message.SentAt = now;
            message.SendCount++;
            _socket.PutPacket(message.Packet);
        }

        return true;
    }

    // --- 受信 ---
    private void HandlePacket(byte[] packet)
    {
        if (!RelayProtocol.TryReadType(packet, out var type))
        {
            return;
        }

        _lastReceivedAt = Time.GetTicksMsec();
        if (type == RelayMessageType.RelayError)
        {
            HandleError(packet);
        }
        else if (Status == MultiplayerPeer.ConnectionStatus.Connecting)
        {
            if (type == (_isHost ? RelayMessageType.RoomCreated : RelayMessageType.RoomJoined))
            {
                HandleRoomReply(packet);
            }
        }
        else
        {
            HandleRoomPacket(type, packet);
        }
    }

    private void HandleError(byte[] packet)
    {
        if (!RelayProtocol.TryReadError(packet, out var requestId, out var code))
        {
            return;
        }

        if (Status == MultiplayerPeer.ConnectionStatus.Connecting && requestId == _requestId)
        {
            Fail(code switch
            {
                RelayErrorCode.RoomNotFound => "ルームが見つかりません。ルームコードを確かめてください",
                RelayErrorCode.RoomFull => "ルームが満員です",
                RelayErrorCode.ServerFull => "中継サーバーが混み合っていて、ルームを作れません",
                _ => "中継サーバーに要求を断られました",
            });
        }
        else if (Status == MultiplayerPeer.ConnectionStatus.Connected && requestId == 0 && code == RelayErrorCode.NotInRoom)
        {
            Fail("ルームとの接続が切れました");
        }
    }

    private void HandleRoomReply(byte[] packet)
    {
        if (!RelayProtocol.TryReadRoomReply(packet, out var requestId, out var roomCode, out _) || requestId != _requestId)
        {
            return;
        }

        RoomCode = roomCode;
        _heartbeatSentAt = Time.GetTicksMsec();
        Status = MultiplayerPeer.ConnectionStatus.Connected;
        if (!_isHost)
        {
            _peers.Add(RelayProtocol.HostPeerId, new RemotePeer());
        }
    }

    private void HandleRoomPacket(RelayMessageType type, byte[] packet)
    {
        switch (type)
        {
            case RelayMessageType.RelayData:
                HandleData(packet);
                break;
            case RelayMessageType.RelayAck when RelayProtocol.TryReadRelayAck(packet, out var from, out var ackSeq):
                _peers.GetValueOrDefault(from)?.Unacked.RemoveAll(message => message.Seq == ackSeq);
                break;
            case RelayMessageType.PeerConnected or RelayMessageType.PeerDisconnected
                when _isHost && RelayProtocol.TryReadPeerNotice(packet, out var peerId, out var noticeSeq):
                _socket.PutPacket(RelayProtocol.WriteRelayAck(RelayProtocol.ServerPeerId, noticeSeq));
                if (type == RelayMessageType.PeerConnected)
                {
                    FindOrAddPeer(peerId);
                }
                else
                {
                    RemovePeer(peerId);
                }

                break;
            case RelayMessageType.RoomClosed:
                Fail("ホストがいなくなり、ルームが閉じました");
                break;
        }
    }

    private void HandleData(byte[] packet)
    {
        if (!RelayProtocol.TryReadRelayData(packet, out var from, out var seq, out var payload))
        {
            return;
        }

        // 送信元はサーバーが保証するので、接続の通知より先に届いた相手もつながったものとして扱う。
        // クライアントは、他のクライアントがホストのふりをできないよう、ホストからのものだけを受け取る。
        var peer = _isHost ? FindOrAddPeer(from) : _peers.GetValueOrDefault(from);
        if (peer is null)
        {
            return;
        }

        if (seq == 0)
        {
            _received.Enqueue((from, payload.ToArray()));
            return;
        }

        if (seq >= peer.NextReceiveSeq + ReorderWindow)
        {
            // 預かれないので、ACKを返さずに再送を待つ。
            return;
        }

        _socket.PutPacket(RelayProtocol.WriteRelayAck(from, seq));
        if (seq < peer.NextReceiveSeq)
        {
            return;
        }

        // 古いロビーの状態で上書きされないよう、送られた順に並べ直して渡す。
        peer.Reordering.TryAdd(seq, payload.ToArray());
        while (peer.Reordering.Remove(peer.NextReceiveSeq, out var next))
        {
            peer.NextReceiveSeq++;
            if (next.Length > 0)
            {
                _received.Enqueue((from, next));
            }
            else if (!_isHost)
            {
                Fail("参加を断られました（満員か、試合中です）");
                return;
            }
        }
    }

    // --- 相手 ---

    /// <returns>切断済みの相手なら null。</returns>
    private RemotePeer? FindOrAddPeer(int peerId)
    {
        if (peerId <= RelayProtocol.HostPeerId || _departedPeers.Contains(peerId))
        {
            return null;
        }

        if (!_peers.TryGetValue(peerId, out var peer))
        {
            peer = new RemotePeer();
            _peers.Add(peerId, peer);
            PeerConnected?.Invoke(peerId);
        }

        return peer;
    }

    private void RemovePeer(int peerId)
    {
        _departedPeers.Add(peerId);
        if (_peers.Remove(peerId))
        {
            PeerDisconnected?.Invoke(peerId);
        }
    }

    private void SendTo(int peerId, RemotePeer peer, ReadOnlySpan<byte> payload, bool reliable)
    {
        var seq = reliable ? peer.NextSendSeq++ : 0;
        var packet = RelayProtocol.WriteRelayData(peerId, seq, payload);
        if (reliable)
        {
            peer.Unacked.Add(new ReliableMessage(seq, packet) { SentAt = Time.GetTicksMsec(), SendCount = 1 });
        }

        _socket.PutPacket(packet);
    }

    /// <summary>1人の相手との、確実な送受信の状態。</summary>
    private sealed class RemotePeer
    {
        public uint NextSendSeq { get; set; } = 1;

        /// <summary>ACKを待っている送信。古い順。</summary>
        public List<ReliableMessage> Unacked { get; } = [];

        /// <summary>次に渡す番号。これより前はすべて受け取り済み。</summary>
        public uint NextReceiveSeq { get; set; } = 1;

        /// <summary>前の番号が届くのを待っている中身。</summary>
        public Dictionary<uint, byte[]> Reordering { get; } = [];
    }

    private sealed class ReliableMessage(uint seq, byte[] packet)
    {
        public uint Seq { get; } = seq;

        public byte[] Packet { get; } = packet;

        public ulong SentAt { get; set; }

        public int SendCount { get; set; }
    }
}
