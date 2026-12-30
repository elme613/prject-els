using System.Net;

namespace Els.RelayServer.Tests;

public class RelayServerCoreTests
{
    private static readonly IPEndPoint Host = EndPoint(1);
    private static readonly IPEndPoint ClientA = EndPoint(2);
    private static readonly IPEndPoint ClientB = EndPoint(3);
    private static readonly IPEndPoint ClientC = EndPoint(4);
    private static readonly IPEndPoint Outsider = EndPoint(5);

    private readonly RelayServerCore _core = new();
    private TimeSpan _now = TimeSpan.FromSeconds(100);

    // 実際の受信と同じく、同じ相手でも毎回別のインスタンスになるようにする
    private static IPEndPoint EndPoint(int number) => new(IPAddress.Parse($"192.0.2.{number}"), 5000);

    private IReadOnlyList<OutgoingPacket> Send(IPEndPoint from, byte[] packet) =>
        _core.HandlePacket(_now, new IPEndPoint(from.Address, from.Port), packet);

    private IReadOnlyList<OutgoingPacket> Heartbeat(IPEndPoint from) =>
        Send(from, RelayProtocol.WriteEmpty(RelayMessageType.Heartbeat));

    private IReadOnlyList<OutgoingPacket> Leave(IPEndPoint from) =>
        Send(from, RelayProtocol.WriteEmpty(RelayMessageType.LeaveRoom));

    private IReadOnlyList<OutgoingPacket> Advance(double seconds)
    {
        _now += TimeSpan.FromSeconds(seconds);
        return _core.Tick(_now);
    }

    private string CreateRoom()
    {
        var reply = Assert.Single(Send(Host, RelayProtocol.WriteCreateRoom(1)));
        Assert.True(RelayProtocol.TryReadRoomReply(reply.Data, out _, out var code, out _));
        return code;
    }

    /// <summary>参加させ、ホストへの通知にもACKを返す。</summary>
    private int Join(IPEndPoint from, string code)
    {
        var output = Send(from, RelayProtocol.WriteJoinRoom(1, code));
        var (seq, _) = ReadNotice(output, RelayMessageType.PeerConnected);
        Assert.Empty(Send(Host, RelayProtocol.WriteRelayAck(RelayProtocol.ServerPeerId, seq)));
        return ReadJoined(output, from).PeerId;
    }

    private static RelayMessageType TypeOf(OutgoingPacket packet)
    {
        Assert.True(RelayProtocol.TryReadType(packet.Data, out var type));
        return type;
    }

    private static (uint RequestId, string Code, int PeerId) ReadJoined(IReadOnlyList<OutgoingPacket> output, IPEndPoint to)
    {
        var packet = Assert.Single(output, p => TypeOf(p) == RelayMessageType.RoomJoined);
        Assert.Equal(to, packet.To);
        Assert.True(RelayProtocol.TryReadRoomReply(packet.Data, out var requestId, out var code, out var peerId));
        return (requestId, code, peerId);
    }

    private static (uint Seq, int PeerId) ReadNotice(IReadOnlyList<OutgoingPacket> output, RelayMessageType type)
    {
        var packet = Assert.Single(output, p => TypeOf(p) == type);
        Assert.Equal(Host, packet.To);
        Assert.True(RelayProtocol.TryReadPeerNotice(packet.Data, out var peerId, out var seq));
        return (seq, peerId);
    }

    private static void AssertError(
        IReadOnlyList<OutgoingPacket> output, IPEndPoint to, uint requestId, RelayErrorCode code)
    {
        var packet = Assert.Single(output);
        Assert.Equal(to, packet.To);
        Assert.True(RelayProtocol.TryReadError(packet.Data, out var actualId, out var actualCode));
        Assert.Equal((requestId, code), (actualId, actualCode));
    }

    private static void AssertData(OutgoingPacket packet, IPEndPoint to, int from, uint seq, byte[] payload)
    {
        Assert.Equal(to, packet.To);
        Assert.True(RelayProtocol.TryReadRelayData(packet.Data, out var actualFrom, out var actualSeq, out var actual));
        Assert.Equal((from, seq), (actualFrom, actualSeq));
        Assert.Equal(payload, actual.ToArray());
    }

    [Fact]
    public void CreateRoom_ReturnsCodeAndHostPeerId()
    {
        var packet = Assert.Single(Send(Host, RelayProtocol.WriteCreateRoom(42)));

        Assert.Equal(Host, packet.To);
        Assert.Equal(RelayMessageType.RoomCreated, TypeOf(packet));
        Assert.True(RelayProtocol.TryReadRoomReply(packet.Data, out var requestId, out var code, out var peerId));
        Assert.Equal((42u, 1), (requestId, peerId));
        Assert.Matches("^[A-HJ-NP-Z2-9]{4}$", code);
        Assert.Equal(1, _core.RoomCount);
    }

    [Fact]
    public void CreateRoom_RetriesWhenCodeIsInUse()
    {
        var codes = new Queue<string>(["AAAA", "AAAA", "BBBB"]);
        var core = new RelayServerCore(generateRoomCode: codes.Dequeue);

        core.HandlePacket(_now, Host, RelayProtocol.WriteCreateRoom(1));
        var packet = Assert.Single(core.HandlePacket(_now, ClientA, RelayProtocol.WriteCreateRoom(1)));

        Assert.True(RelayProtocol.TryReadRoomReply(packet.Data, out _, out var code, out _));
        Assert.Equal("BBBB", code);
    }

    [Fact]
    public void CreateRoom_FailsWhenServerIsFull()
    {
        var core = new RelayServerCore(new RelayServerOptions { MaxRooms = 1 });
        core.HandlePacket(_now, Host, RelayProtocol.WriteCreateRoom(1));

        AssertError(core.HandlePacket(_now, ClientA, RelayProtocol.WriteCreateRoom(7)),
            ClientA, 7, RelayErrorCode.ServerFull);
    }

    [Fact]
    public void JoinRoom_AssignsPeerIdsAndNotifiesHost()
    {
        var code = CreateRoom();

        var output = Send(ClientA, RelayProtocol.WriteJoinRoom(9, code.ToLowerInvariant()));

        Assert.Equal(2, output.Count);
        Assert.Equal((9u, code, 2), ReadJoined(output, ClientA));
        Assert.Equal(2, ReadNotice(output, RelayMessageType.PeerConnected).PeerId);
        Assert.Equal(3, Join(ClientB, code));
        Assert.Equal(4, Join(ClientC, code));
    }

    [Fact]
    public void JoinRoom_FailsWhenRoomIsFull()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Join(ClientB, code);
        Join(ClientC, code);

        AssertError(Send(Outsider, RelayProtocol.WriteJoinRoom(5, code)), Outsider, 5, RelayErrorCode.RoomFull);

        // 空きができれば入れる。番号は再利用しない
        Leave(ClientA);
        Assert.Equal(5, Join(Outsider, code));
    }

    [Fact]
    public void JoinRoom_FailsWhenCodeDoesNotExist()
    {
        // 0 は使われない文字なので、必ず存在しない
        AssertError(Send(ClientA, RelayProtocol.WriteJoinRoom(6, "0000")), ClientA, 6, RelayErrorCode.RoomNotFound);
        Assert.Equal(0, _core.PeerCount);
    }

    [Fact]
    public void RelayData_BroadcastReachesEveryoneExceptSender()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Join(ClientB, code);
        byte[] payload = [5, 1, 2, 3];

        var output = Send(ClientA, RelayProtocol.WriteRelayData(RelayProtocol.BroadcastPeerId, 0, payload));

        Assert.Equal(2, output.Count);
        AssertData(output.Single(p => p.To.Equals(Host)), Host, 2, 0, payload);
        AssertData(output.Single(p => p.To.Equals(ClientB)), ClientB, 2, 0, payload);
    }

    [Fact]
    public void RelayData_AndAckReachOnlyTheTarget()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Join(ClientB, code);
        byte[] payload = [4, 9];

        AssertData(Assert.Single(Send(Host, RelayProtocol.WriteRelayData(3, 77, payload))), ClientB, 1, 77, payload);

        var ack = Assert.Single(Send(ClientB, RelayProtocol.WriteRelayAck(1, 77)));
        Assert.Equal(Host, ack.To);
        Assert.True(RelayProtocol.TryReadRelayAck(ack.Data, out var from, out var seq));
        Assert.Equal((3, 77u), (from, seq));
    }

    [Theory]
    [InlineData(1)] // 自分自身
    [InlineData(9)] // いない相手
    [InlineData(-1)]
    public void RelayData_ToInvalidTargetIsDropped(int target)
    {
        Join(ClientA, CreateRoom());

        Assert.Empty(Send(Host, RelayProtocol.WriteRelayData(target, 1, [1])));
    }

    [Fact]
    public void RelayData_DoesNotLeakIntoOtherRooms()
    {
        Join(ClientA, CreateRoom());
        Send(Outsider, RelayProtocol.WriteCreateRoom(1));

        Assert.Empty(Send(Outsider, RelayProtocol.WriteRelayData(RelayProtocol.BroadcastPeerId, 0, [1])));
        Assert.Empty(Send(Outsider, RelayProtocol.WriteRelayData(2, 0, [1])));
    }

    [Fact]
    public void Leave_ByClientNotifiesHost()
    {
        Join(ClientA, CreateRoom());

        var output = Leave(ClientA);

        Assert.Single(output);
        Assert.Equal(2, ReadNotice(output, RelayMessageType.PeerDisconnected).PeerId);
        Assert.Equal(1, _core.PeerCount);
        Assert.Empty(Leave(ClientA));
    }

    [Fact]
    public void Leave_ByHostClosesRoom()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Join(ClientB, code);

        var output = Leave(Host);

        Assert.All(output, p => Assert.Equal(RelayMessageType.RoomClosed, TypeOf(p)));
        Assert.Equal([ClientA, ClientB], output.Select(p => p.To));
        Assert.Equal((0, 0), (_core.RoomCount, _core.PeerCount));
        AssertError(Send(ClientA, RelayProtocol.WriteJoinRoom(2, code)), ClientA, 2, RelayErrorCode.RoomNotFound);

        // RoomClosed を取りこぼしても、次の Heartbeat で気づける
        AssertError(Heartbeat(ClientB), ClientB, 0, RelayErrorCode.NotInRoom);
    }

    [Fact]
    public void Timeout_OfClientNotifiesHost()
    {
        Join(ClientA, CreateRoom());

        Assert.Empty(Advance(9));
        Assert.Equal(RelayMessageType.Heartbeat, TypeOf(Assert.Single(Heartbeat(Host))));
        var output = Advance(1);

        Assert.Single(output);
        Assert.Equal(2, ReadNotice(output, RelayMessageType.PeerDisconnected).PeerId);
        Assert.Equal((1, 1), (_core.RoomCount, _core.PeerCount));
    }

    [Fact]
    public void Timeout_OfHostClosesRoom()
    {
        Join(ClientA, CreateRoom());

        Assert.Empty(Advance(9));
        Heartbeat(ClientA);
        var packet = Assert.Single(Advance(1));

        Assert.Equal(ClientA, packet.To);
        Assert.Equal(RelayMessageType.RoomClosed, TypeOf(packet));
        Assert.Equal((0, 0), (_core.RoomCount, _core.PeerCount));
    }

    [Fact]
    public void Timeout_OfWholeRoomRemovesEverything()
    {
        Join(ClientA, CreateRoom());

        Advance(10);

        Assert.Equal((0, 0), (_core.RoomCount, _core.PeerCount));
    }

    [Fact]
    public void Resend_OfCreateRoomReturnsSameReply()
    {
        var first = Assert.Single(Send(Host, RelayProtocol.WriteCreateRoom(3)));
        var second = Assert.Single(Send(Host, RelayProtocol.WriteCreateRoom(3)));

        Assert.Equal(first.Data, second.Data);
        Assert.Equal(1, _core.RoomCount);
    }

    [Fact]
    public void Resend_OfJoinRoomReturnsSameReplyWithoutNotifyingAgain()
    {
        var code = CreateRoom();
        var first = Send(ClientA, RelayProtocol.WriteJoinRoom(3, code));
        var second = Send(ClientA, RelayProtocol.WriteJoinRoom(3, code));

        Assert.Single(second);
        Assert.Equal(ReadJoined(first, ClientA), ReadJoined(second, ClientA));
        Assert.Equal(2, _core.PeerCount);
    }

    [Fact]
    public void CreateRoom_WithNewRequestReplacesOldRoom()
    {
        var oldCode = CreateRoom();
        Join(ClientA, oldCode);

        var output = Send(Host, RelayProtocol.WriteCreateRoom(2));

        Assert.Equal([RelayMessageType.RoomClosed, RelayMessageType.RoomCreated], output.Select(TypeOf));
        Assert.Equal((1, 1), (_core.RoomCount, _core.PeerCount));
    }

    [Fact]
    public void Notice_IsResentUntilAcked()
    {
        var code = CreateRoom();
        var (seq, _) = ReadNotice(Send(ClientA, RelayProtocol.WriteJoinRoom(1, code)), RelayMessageType.PeerConnected);

        Assert.Empty(Advance(0.4));
        Assert.Equal((seq, 2), ReadNotice(Advance(0.1), RelayMessageType.PeerConnected));

        Send(Host, RelayProtocol.WriteRelayAck(RelayProtocol.ServerPeerId, seq));
        Assert.Empty(Advance(1));
    }

    [Fact]
    public void Notice_OfConnectionIsNotResentAfterDisconnection()
    {
        var code = CreateRoom();
        Send(ClientA, RelayProtocol.WriteJoinRoom(1, code));
        Leave(ClientA);

        var output = Advance(1);

        Assert.Single(output);
        ReadNotice(output, RelayMessageType.PeerDisconnected);
    }

    [Fact]
    public void Notice_StopsAfterMaxSends()
    {
        Send(ClientA, RelayProtocol.WriteJoinRoom(1, CreateRoom()));

        var resent = 0;
        for (var i = 0; i < 60; i++)
        {
            Heartbeat(Host);
            Heartbeat(ClientA);
            resent += Advance(0.5).Count;
        }

        Assert.Equal(new RelayServerOptions().MaxNoticeSends - 1, resent);
    }

    private RelayRoomInfo[] ListRooms(IPEndPoint from, uint requestId = 11)
    {
        var packet = Assert.Single(Send(from, RelayProtocol.WriteListRooms(requestId)));
        Assert.Equal(from, packet.To);
        Assert.InRange(packet.Data.Length, 1, RelayProtocol.MaxRoomListSize);
        Assert.True(RelayProtocol.TryReadRoomList(packet.Data, out var actualId, out var rooms));
        Assert.Equal(requestId, actualId);
        return rooms;
    }

    [Fact]
    public void ListRooms_IsEmptyForOutsiderWithoutRooms()
    {
        Assert.Empty(ListRooms(Outsider));
        Assert.Equal(0, _core.PeerCount);
    }

    [Fact]
    public void ListRooms_ReturnsEveryRoomToOutsider()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Assert.Empty(Send(Host, RelayProtocol.WriteUpdateRoomInfo("ホスト", 1, inMatch: false)));
        var reply = Assert.Single(Send(ClientB, RelayProtocol.WriteCreateRoom(1)));
        Assert.True(RelayProtocol.TryReadRoomReply(reply.Data, out _, out var otherCode, out _));

        var rooms = ListRooms(Outsider);

        Assert.Equal(2, rooms.Length);
        Assert.Contains(new RelayRoomInfo(code, "ホスト", 1, 2, 4, false), rooms);
        Assert.Contains(new RelayRoomInfo(otherCode, "", 0, 1, 4, false), rooms);
        Assert.Equal(3, _core.PeerCount);
    }

    [Fact]
    public void ListRooms_ReflectsLeavingPeersAndHost()
    {
        var code = CreateRoom();
        Join(ClientA, code);
        Leave(ClientA);
        Assert.Equal(1, Assert.Single(ListRooms(Outsider)).PlayerCount);

        Leave(Host);
        Assert.Empty(ListRooms(Outsider));
    }

    [Fact]
    public void ListRooms_DropsRoomOfTimedOutHost()
    {
        CreateRoom();
        Advance(10);

        Assert.Empty(ListRooms(Outsider));
    }

    [Fact]
    public void ListRooms_PutsJoinableRoomsFirstAndFitsInOnePacket()
    {
        // 上限いっぱいの名前では、件数より先に大きさの上限に達する
        var name = new string('あ', RelayProtocol.MaxHostNameBytes / 3);
        for (var i = 1; i <= 40; i++)
        {
            Send(EndPoint(i), RelayProtocol.WriteCreateRoom(1));
            Send(EndPoint(i), RelayProtocol.WriteUpdateRoomInfo(name, 0, inMatch: i <= 30));
        }

        var rooms = ListRooms(EndPoint(100));

        Assert.InRange(rooms.Length, 20, RelayProtocol.MaxListedRooms);
        Assert.All(rooms, room => Assert.Equal(name, room.HostName));
        Assert.All(rooms[..10], room => Assert.False(room.InMatch));
        Assert.All(rooms[10..], room => Assert.True(room.InMatch));
    }

    [Fact]
    public void ListRooms_IsLimitedToMaxCount()
    {
        for (var i = 1; i <= RelayProtocol.MaxListedRooms + 1; i++)
        {
            Send(EndPoint(i), RelayProtocol.WriteCreateRoom(1));
        }

        Assert.Equal(RelayProtocol.MaxListedRooms, ListRooms(EndPoint(100)).Length);
    }

    [Fact]
    public void UpdateRoomInfo_OverwritesPreviousInfo()
    {
        var code = CreateRoom();
        Send(Host, RelayProtocol.WriteUpdateRoomInfo("A", 0, inMatch: false));
        Send(Host, RelayProtocol.WriteUpdateRoomInfo("B", 1, inMatch: true));

        Assert.Equal(new RelayRoomInfo(code, "B", 1, 1, 4, true), Assert.Single(ListRooms(Outsider)));
    }

    [Fact]
    public void UpdateRoomInfo_IsIgnoredUnlessSentByHost()
    {
        var code = CreateRoom();
        Join(ClientA, code);

        Assert.Empty(Send(ClientA, RelayProtocol.WriteUpdateRoomInfo("X", 1, inMatch: true)));
        Assert.Empty(Send(Outsider, RelayProtocol.WriteUpdateRoomInfo("X", 1, inMatch: true)));

        Assert.Equal(new RelayRoomInfo(code, "", 0, 2, 4, false), Assert.Single(ListRooms(Outsider)));
    }

    [Fact]
    public void UpdateRoomInfo_TruncatesLongNameAtCharacterBoundary()
    {
        CreateRoom();
        Send(Host, RelayProtocol.WriteUpdateRoomInfo("a" + new string('あ', 30), 0, inMatch: false));

        Assert.Equal("a" + new string('あ', 15), Assert.Single(ListRooms(Outsider)).HostName);
    }

    [Fact]
    public void UpdateRoomInfo_IgnoresInvalidUtf8AndWrongLength()
    {
        CreateRoom();
        var valid = RelayProtocol.WriteUpdateRoomInfo("ab", 1, inMatch: true);
        byte[] invalidUtf8 = [.. valid];
        invalidUtf8[^1] = 0xFF;

        Assert.All([invalidUtf8, valid[..^1], [.. valid, 0], valid[..5]], packet => Assert.Empty(Send(Host, packet)));

        Assert.Equal("", Assert.Single(ListRooms(Outsider)).HostName);
    }

    [Fact]
    public void TryReadRoomList_RejectsMalformedPackets()
    {
        var valid = RelayProtocol.WriteRoomList(1, [new("ABCD", "host", 0, 1, 4, false)]);

        for (var length = 0; length < valid.Length; length++)
        {
            Assert.False(RelayProtocol.TryReadRoomList(valid.AsSpan(0, length), out _, out _));
        }

        Assert.False(RelayProtocol.TryReadRoomList([.. valid, 0], out _, out _));
    }

    [Fact]
    public void MalformedPacketsAreIgnored()
    {
        CreateRoom();
        byte[][] packets =
        [
            [], [(byte)'E'], [(byte)'E', (byte)'R'], [(byte)'X', (byte)'R', 4], [(byte)'E', (byte)'R', 255],
            RelayProtocol.WriteCreateRoom(1)[..^1],
            RelayProtocol.WriteJoinRoom(1, "ABCD")[..^1],
            RelayProtocol.WriteListRooms(1)[..^1],
            RelayProtocol.WriteRelayData(0, 0, [])[..^1],
            RelayProtocol.WriteRelayAck(0, 1)[..^1],
            [.. RelayProtocol.WriteRelayData(0, 0, new byte[RelayProtocol.MaxPayloadSize]), 0],
            RelayProtocol.WriteEmpty(RelayMessageType.RoomClosed), // サーバーからしか送られない種類
        ];

        Assert.All(packets, packet => Assert.Empty(Send(Host, packet)));
    }
}
