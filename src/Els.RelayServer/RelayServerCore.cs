using System.Net;
using System.Security.Cryptography;

namespace Els.RelayServer;

/// <summary>サーバーが送るべきパケット。</summary>
public readonly record struct OutgoingPacket(IPEndPoint To, byte[] Data);

public sealed record RelayServerOptions
{
    /// <summary>1ルームの最大人数（ホストを含む）。</summary>
    public int MaxPeersPerRoom { get; init; } = 4;

    public int MaxRooms { get; init; } = 1000;

    /// <summary>この時間なにも届かない相手を切断する。</summary>
    public TimeSpan PeerTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>ACKのないホストへの通知を再送する間隔。</summary>
    public TimeSpan NoticeResendInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>1つの通知を送る回数の上限。</summary>
    public int MaxNoticeSends { get; init; } = 20;
}

/// <summary>
/// ルームの管理と中継のロジック。ソケットも時計も持たず、受信した内容と現在時刻から、送るべきパケットを返す。
/// 時刻は単調に増える任意の基準でよい。スレッドセーフではない。
/// </summary>
/// <param name="generateRoomCode">ルームコードの生成器。使用中のコードを返したら、もう一度呼ばれる。</param>
public sealed class RelayServerCore(RelayServerOptions? options = null, Func<string>? generateRoomCode = null)
{
    private readonly RelayServerOptions _options = options ?? new RelayServerOptions();
    private readonly Func<string> _generateRoomCode = generateRoomCode ?? GenerateRoomCode;
    private readonly Dictionary<string, Room> _rooms = [];
    private readonly Dictionary<IPEndPoint, Peer> _peers = [];

    public int RoomCount => _rooms.Count;

    public int PeerCount => _peers.Count;

    /// <summary>受信した1パケットを処理する。不正なパケットは黙って捨てる。</summary>
    public IReadOnlyList<OutgoingPacket> HandlePacket(TimeSpan now, IPEndPoint from, ReadOnlySpan<byte> packet)
    {
        var output = new List<OutgoingPacket>();
        if (!RelayProtocol.TryReadType(packet, out var type))
        {
            return output;
        }

        var sender = _peers.GetValueOrDefault(from);
        if (sender is not null)
        {
            sender.LastSeen = now;
        }

        switch (type)
        {
            case RelayMessageType.CreateRoom:
                if (RelayProtocol.TryReadCreateRoom(packet, out var createId))
                {
                    HandleCreate(now, from, sender, createId, output);
                }

                break;

            case RelayMessageType.JoinRoom:
                if (RelayProtocol.TryReadJoinRoom(packet, out var joinId, out var code))
                {
                    HandleJoin(now, from, sender, joinId, code, output);
                }

                break;

            case RelayMessageType.LeaveRoom:
                if (sender is not null)
                {
                    Remove(now, sender, output);
                }

                break;

            case RelayMessageType.UpdateRoomInfo:
                if (sender is { IsHost: true }
                    && RelayProtocol.TryReadUpdateRoomInfo(packet, out var hostName, out var mode, out var inMatch))
                {
                    sender.Room.HostName = hostName;
                    sender.Room.Mode = mode;
                    sender.Room.InMatch = inMatch;
                }

                break;

            case RelayMessageType.ListRooms:
                if (RelayProtocol.TryReadListRooms(packet, out var listId))
                {
                    output.Add(new(from, RelayProtocol.WriteRoomList(listId, ListRooms())));
                }

                break;

            case RelayMessageType.Heartbeat:
            case RelayMessageType.RelayData:
            case RelayMessageType.RelayAck:
                if (sender is null)
                {
                    // 切断の通知を取りこぼした相手に、もうルームにいないことを知らせる
                    output.Add(new(from, RelayProtocol.WriteError(0, RelayErrorCode.NotInRoom)));
                }
                else if (type == RelayMessageType.Heartbeat)
                {
                    output.Add(new(from, RelayProtocol.WriteEmpty(RelayMessageType.Heartbeat)));
                }
                else if (type == RelayMessageType.RelayData)
                {
                    HandleData(sender, packet, output);
                }
                else
                {
                    HandleAck(sender, packet, output);
                }

                break;
        }

        return output;
    }

    /// <summary>タイムアウトの検出と、通知の再送を行う。定期的に呼ぶ。</summary>
    public IReadOnlyList<OutgoingPacket> Tick(TimeSpan now)
    {
        var output = new List<OutgoingPacket>();
        foreach (var peer in _peers.Values.Where(p => now - p.LastSeen >= _options.PeerTimeout).ToList())
        {
            // 先にホストが切れて、ルームごと消えていることがある
            if (_peers.ContainsKey(peer.EndPoint))
            {
                Remove(now, peer, output);
            }
        }

        foreach (var room in _rooms.Values)
        {
            foreach (var notice in room.PendingNotices)
            {
                if (now - notice.LastSent >= _options.NoticeResendInterval)
                {
                    notice.LastSent = now;
                    notice.SendCount++;
                    output.Add(new(room.Host.EndPoint, notice.Packet));
                }
            }

            room.PendingNotices.RemoveAll(n => n.SendCount >= _options.MaxNoticeSends);
        }

        return output;
    }

    private void HandleCreate(TimeSpan now, IPEndPoint from, Peer? sender, uint requestId, List<OutgoingPacket> output)
    {
        // 再送された要求には、作成済みのルームを答える
        if (sender is { IsHost: true } && sender.Room.CreateRequestId == requestId)
        {
            output.Add(new(from, RelayProtocol.WriteRoomReply(
                RelayMessageType.RoomCreated, requestId, sender.Room.Code, sender.PeerId)));
            return;
        }

        // 別の要求なら、前のルームからは離脱したとみなす（LeaveRoom が失われた場合など）
        if (sender is not null)
        {
            Remove(now, sender, output);
        }

        if (_rooms.Count >= _options.MaxRooms)
        {
            output.Add(new(from, RelayProtocol.WriteError(requestId, RelayErrorCode.ServerFull)));
            return;
        }

        string code;
        do
        {
            code = _generateRoomCode();
        }
        while (_rooms.ContainsKey(code));

        var room = new Room(code, requestId);
        _rooms.Add(code, room);
        var host = AddPeer(now, from, room);
        output.Add(new(from, RelayProtocol.WriteRoomReply(
            RelayMessageType.RoomCreated, requestId, code, host.PeerId)));
    }

    private void HandleJoin(
        TimeSpan now, IPEndPoint from, Peer? sender, uint requestId, string code, List<OutgoingPacket> output)
    {
        if (!_rooms.TryGetValue(code, out var room))
        {
            output.Add(new(from, RelayProtocol.WriteError(requestId, RelayErrorCode.RoomNotFound)));
            return;
        }

        // 参加済みのルームへの要求は再送とみなし、同じ番号を答える
        if (sender is null || sender.Room != room)
        {
            if (room.Peers.Count >= _options.MaxPeersPerRoom)
            {
                output.Add(new(from, RelayProtocol.WriteError(requestId, RelayErrorCode.RoomFull)));
                return;
            }

            if (sender is not null)
            {
                Remove(now, sender, output);
            }

            sender = AddPeer(now, from, room);
            NotifyHost(now, room, RelayMessageType.PeerConnected, sender.PeerId, output);
        }

        output.Add(new(from, RelayProtocol.WriteRoomReply(
            RelayMessageType.RoomJoined, requestId, code, sender.PeerId)));
    }

    /// <summary>1パケットに収まらない分は載らないので、参加できるルームを先に並べる。</summary>
    private IEnumerable<RelayRoomInfo> ListRooms() =>
        _rooms.Values
            .OrderBy(room => room.InMatch || room.Peers.Count >= _options.MaxPeersPerRoom)
            .Select(room => new RelayRoomInfo(
                room.Code, room.HostName, room.Mode, (byte)room.Peers.Count, (byte)_options.MaxPeersPerRoom, room.InMatch));

    private static void HandleData(Peer sender, ReadOnlySpan<byte> packet, List<OutgoingPacket> output)
    {
        if (!RelayProtocol.TryReadRelayData(packet, out var target, out var seq, out var payload))
        {
            return;
        }

        byte[]? forwarded = null;
        foreach (var peer in sender.Room.Peers)
        {
            if (peer != sender && (target == RelayProtocol.BroadcastPeerId || target == peer.PeerId))
            {
                forwarded ??= RelayProtocol.WriteRelayData(sender.PeerId, seq, payload);
                output.Add(new(peer.EndPoint, forwarded));
            }
        }
    }

    private static void HandleAck(Peer sender, ReadOnlySpan<byte> packet, List<OutgoingPacket> output)
    {
        if (!RelayProtocol.TryReadRelayAck(packet, out var target, out var seq))
        {
            return;
        }

        if (target == RelayProtocol.ServerPeerId)
        {
            if (sender.IsHost)
            {
                sender.Room.PendingNotices.RemoveAll(n => n.Seq == seq);
            }

            return;
        }

        var peer = sender.Room.Peers.Find(p => p.PeerId == target);
        if (peer is not null && peer != sender)
        {
            output.Add(new(peer.EndPoint, RelayProtocol.WriteRelayAck(sender.PeerId, seq)));
        }
    }

    private Peer AddPeer(TimeSpan now, IPEndPoint endPoint, Room room)
    {
        var peer = new Peer(endPoint, room, room.NextPeerId++) { LastSeen = now };
        room.Peers.Add(peer);
        _peers.Add(endPoint, peer);
        return peer;
    }

    /// <summary>ルームから外す。ホストならルームごと閉じる。</summary>
    private void Remove(TimeSpan now, Peer peer, List<OutgoingPacket> output)
    {
        var room = peer.Room;
        _peers.Remove(peer.EndPoint);
        room.Peers.Remove(peer);

        if (!peer.IsHost)
        {
            // 接続の通知が後から再送され、切断の通知と前後するのを防ぐ
            room.PendingNotices.RemoveAll(n => n.PeerId == peer.PeerId);
            NotifyHost(now, room, RelayMessageType.PeerDisconnected, peer.PeerId, output);
            return;
        }

        _rooms.Remove(room.Code);
        var closed = RelayProtocol.WriteEmpty(RelayMessageType.RoomClosed);
        foreach (var client in room.Peers)
        {
            _peers.Remove(client.EndPoint);
            output.Add(new(client.EndPoint, closed));
        }
    }

    private static void NotifyHost(
        TimeSpan now, Room room, RelayMessageType type, int peerId, List<OutgoingPacket> output)
    {
        var seq = room.NextNoticeSeq++;
        var notice = new Notice(seq, peerId, RelayProtocol.WritePeerNotice(type, peerId, seq))
        {
            LastSent = now,
            SendCount = 1,
        };
        room.PendingNotices.Add(notice);
        output.Add(new(room.Host.EndPoint, notice.Packet));
    }

    private static string GenerateRoomCode() =>
        RandomNumberGenerator.GetString(RelayProtocol.RoomCodeAlphabet, RelayProtocol.RoomCodeLength);

    private sealed class Room(string code, uint createRequestId)
    {
        public string Code { get; } = code;

        public uint CreateRequestId { get; } = createRequestId;

        /// <summary>一覧に出すホストの名前。ホストから届くまでは空。</summary>
        public string HostName { get; set; } = "";

        /// <summary>一覧に出す試合の種類。中身は解釈しない。</summary>
        public byte Mode { get; set; }

        public bool InMatch { get; set; }

        /// <summary>参加順。先頭がホスト。</summary>
        public List<Peer> Peers { get; } = [];

        public Peer Host => Peers[0];

        /// <summary>次に割り当てる番号。前の人宛ての遅れたパケットが届かないよう、再利用しない。</summary>
        public int NextPeerId { get; set; } = RelayProtocol.HostPeerId;

        public uint NextNoticeSeq { get; set; } = 1;

        /// <summary>ホストのACKを待っている通知。</summary>
        public List<Notice> PendingNotices { get; } = [];
    }

    private sealed class Peer(IPEndPoint endPoint, Room room, int peerId)
    {
        public IPEndPoint EndPoint { get; } = endPoint;

        public Room Room { get; } = room;

        public int PeerId { get; } = peerId;

        public bool IsHost => PeerId == RelayProtocol.HostPeerId;

        public TimeSpan LastSeen { get; set; }
    }

    private sealed class Notice(uint seq, int peerId, byte[] packet)
    {
        public uint Seq { get; } = seq;

        public int PeerId { get; } = peerId;

        public byte[] Packet { get; } = packet;

        public TimeSpan LastSent { get; set; }

        public int SendCount { get; set; }
    }
}
