using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Text.Unicode;

namespace Els.RelayServer;

/// <summary>中継パケットの種類。マジックの直後の1バイトに入る。</summary>
public enum RelayMessageType : byte
{
    // --- クライアント→サーバー ---

    /// <summary>requestId(uint)</summary>
    CreateRoom = 1,

    /// <summary>requestId(uint), roomCode(ASCII 4文字)</summary>
    JoinRoom = 2,

    /// <summary>本体なし。応答もない。</summary>
    LeaveRoom = 3,

    /// <summary>
    /// mode(byte), inMatch(byte), hostNameLength(byte), hostName(UTF-8)。部屋の一覧に出す情報。ホストからのものだけが有効で、応答はない。
    /// 失われても直るよう、クライアントは変わったときのほかに定期的にも送ること。
    /// </summary>
    UpdateRoomInfo = 7,

    /// <summary>requestId(uint)。ルームに入っていなくても送れる。</summary>
    ListRooms = 8,

    // --- 双方向 ---

    /// <summary>
    /// 本体なし。クライアントが定期的に送り、サーバーが同じものを返す。
    /// 往復が止まらなくなるため、クライアントは受け取っても返信しないこと。
    /// </summary>
    Heartbeat = 4,

    /// <summary>
    /// peerId(int), reliableSeq(uint), payload。peerId は、サーバー行きでは宛先（0 = 自分以外の全員）、
    /// クライアント行きでは送信元。reliableSeq が 0 でなければ、受信側は <see cref="RelayAck"/> を返す。
    /// 再送と重複の除去は両端のクライアントが受け持つ。
    /// </summary>
    RelayData = 5,

    /// <summary>
    /// peerId(int), ackSeq(uint)。peerId の向きは <see cref="RelayData"/> と同じ。
    /// 宛先 0 は、サーバーからの通知（<see cref="PeerConnected"/> / <see cref="PeerDisconnected"/>）へのACK。
    /// </summary>
    RelayAck = 6,

    // --- サーバー→クライアント ---

    /// <summary>requestId(uint), roomCode(ASCII 4文字), peerId(int)</summary>
    RoomCreated = 16,

    /// <summary>requestId(uint), roomCode(ASCII 4文字), peerId(int)</summary>
    RoomJoined = 17,

    /// <summary>requestId(uint), errorCode(byte)。要求への応答でなければ requestId は 0。</summary>
    RelayError = 18,

    /// <summary>
    /// peerId(int), noticeSeq(uint)。ホストだけに届く。宛先 0 の <see cref="RelayAck"/> で noticeSeq を返すまで再送される。
    /// 順序が入れ替わりうるので、切断済みの peerId への接続通知は無視すること（番号はルーム内で再利用されない）。
    /// </summary>
    PeerConnected = 19,

    /// <summary>peerId(int), noticeSeq(uint)。扱いは <see cref="PeerConnected"/> と同じ。</summary>
    PeerDisconnected = 20,

    /// <summary>
    /// 本体なし。ホストがいなくなり、ルームが閉じた。再送はしないが、取りこぼしても
    /// 次の <see cref="Heartbeat"/> に <see cref="RelayErrorCode.NotInRoom"/> が返る。
    /// </summary>
    RoomClosed = 21,

    /// <summary>
    /// requestId(uint), count(byte), ルームの情報の並び。1件は roomCode(ASCII 4文字), mode(byte), playerCount(byte),
    /// maxPlayers(byte), inMatch(byte), hostNameLength(byte), hostName(UTF-8)。
    /// </summary>
    RoomList = 22,
}

public enum RelayErrorCode : byte
{
    RoomNotFound = 1,
    RoomFull = 2,

    /// <summary>サーバー全体のルーム数が上限に達している。</summary>
    ServerFull = 3,

    /// <summary>送信元がどのルームにも属していない（タイムアウトやルーム閉鎖の後など）。</summary>
    NotInRoom = 4,
}

/// <summary>部屋の一覧に出す、1つのルームの情報。</summary>
/// <param name="HostName">ホストの名前。ホストからまだ届いていなければ空。</param>
/// <param name="Mode">試合の種類。サーバーは中身を解釈しない。</param>
public readonly record struct RelayRoomInfo(
    string RoomCode, string HostName, byte Mode, byte PlayerCount, byte MaxPlayers, bool InMatch);

/// <summary>
/// 中継パケットの読み書き（リトルエンディアン）。先頭は 'E' 'R' と <see cref="RelayMessageType"/> の3バイト。
/// 読む側は相手を信用せず、長さや値が不正なら false を返す。
/// </summary>
public static class RelayProtocol
{
    public const int DefaultPort = 7778;

    public const int HostPeerId = 1;

    /// <summary><see cref="RelayMessageType.RelayData"/> の宛先に使う、自分以外の全員。</summary>
    public const int BroadcastPeerId = 0;

    /// <summary><see cref="RelayMessageType.RelayAck"/> の宛先に使う、サーバー自身。</summary>
    public const int ServerPeerId = 0;

    public const int RoomCodeLength = 4;

    /// <summary>ルームコードに使う文字。紛らわしい 0/O/1/I を除く。</summary>
    public const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public const int HeaderSize = 3;

    public const int RelayDataHeaderSize = HeaderSize + 8;

    /// <summary>1パケットで運べる中身の上限。IPの断片化を避けられる大きさにする。</summary>
    public const int MaxPayloadSize = 1200;

    /// <summary>ホスト名の上限（UTF-8のバイト数）。</summary>
    public const int MaxHostNameBytes = 48;

    /// <summary>1つの <see cref="RelayMessageType.RoomList"/> に入れるルームの数の上限。</summary>
    public const int MaxListedRooms = 24;

    /// <summary><see cref="RelayMessageType.RoomList"/> のパケット全体の上限。</summary>
    public const int MaxRoomListSize = 1200;

    /// <summary>一覧の1件のうち、ホスト名を除いた大きさ。</summary>
    private const int RoomInfoFixedSize = RoomCodeLength + 5;

    private const byte Magic0 = (byte)'E';
    private const byte Magic1 = (byte)'R';

    public static bool TryReadType(ReadOnlySpan<byte> packet, out RelayMessageType type)
    {
        type = default;
        if (packet.Length < HeaderSize || packet[0] != Magic0 || packet[1] != Magic1)
        {
            return false;
        }

        type = (RelayMessageType)packet[2];
        return Enum.IsDefined(type);
    }

    // --- 書き込み ---

    /// <summary>本体のないパケット（LeaveRoom / Heartbeat / RoomClosed）。</summary>
    public static byte[] WriteEmpty(RelayMessageType type) => NewPacket(type, 0);

    public static byte[] WriteCreateRoom(uint requestId)
    {
        var packet = NewPacket(RelayMessageType.CreateRoom, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        return packet;
    }

    public static byte[] WriteJoinRoom(uint requestId, string roomCode)
    {
        var packet = NewPacket(RelayMessageType.JoinRoom, 4 + RoomCodeLength);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        WriteRoomCode(packet.AsSpan(HeaderSize + 4), roomCode);
        return packet;
    }

    /// <param name="type"><see cref="RelayMessageType.RoomCreated"/> か <see cref="RelayMessageType.RoomJoined"/>。</param>
    public static byte[] WriteRoomReply(RelayMessageType type, uint requestId, string roomCode, int peerId)
    {
        var packet = NewPacket(type, 8 + RoomCodeLength);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        WriteRoomCode(packet.AsSpan(HeaderSize + 4), roomCode);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(HeaderSize + 4 + RoomCodeLength), peerId);
        return packet;
    }

    public static byte[] WriteError(uint requestId, RelayErrorCode code)
    {
        var packet = NewPacket(RelayMessageType.RelayError, 5);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        packet[HeaderSize + 4] = (byte)code;
        return packet;
    }

    /// <summary>長すぎるホスト名は、文字の境目で切り詰める。</summary>
    public static byte[] WriteUpdateRoomInfo(string hostName, byte mode, bool inMatch)
    {
        var name = EncodeHostName(hostName);
        var packet = NewPacket(RelayMessageType.UpdateRoomInfo, 3 + name.Length);
        packet[HeaderSize] = mode;
        packet[HeaderSize + 1] = ToByte(inMatch);
        packet[HeaderSize + 2] = (byte)name.Length;
        name.CopyTo(packet.AsSpan(HeaderSize + 3));
        return packet;
    }

    public static byte[] WriteListRooms(uint requestId)
    {
        var packet = NewPacket(RelayMessageType.ListRooms, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        return packet;
    }

    /// <summary>
    /// 先頭から順に、<see cref="MaxListedRooms"/> 件と <see cref="MaxRoomListSize"/> バイトに収まる分だけを書く。
    /// </summary>
    public static byte[] WriteRoomList(uint requestId, IEnumerable<RelayRoomInfo> rooms)
    {
        var body = new List<byte>(MaxRoomListSize);
        var count = 0;
        foreach (var room in rooms)
        {
            var name = EncodeHostName(room.HostName);
            if (count >= MaxListedRooms
                || HeaderSize + 5 + body.Count + RoomInfoFixedSize + name.Length > MaxRoomListSize)
            {
                break;
            }

            var code = new byte[RoomCodeLength];
            WriteRoomCode(code, room.RoomCode);
            body.AddRange(code);
            body.AddRange([room.Mode, room.PlayerCount, room.MaxPlayers, ToByte(room.InMatch), (byte)name.Length]);
            body.AddRange(name);
            count++;
        }

        var packet = NewPacket(RelayMessageType.RoomList, 5 + body.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize), requestId);
        packet[HeaderSize + 4] = (byte)count;
        body.CopyTo(packet, HeaderSize + 5);
        return packet;
    }

    /// <param name="type"><see cref="RelayMessageType.PeerConnected"/> か <see cref="RelayMessageType.PeerDisconnected"/>。</param>
    public static byte[] WritePeerNotice(RelayMessageType type, int peerId, uint noticeSeq) =>
        WritePeerAndSeq(type, peerId, noticeSeq, []);

    public static byte[] WriteRelayAck(int peerId, uint ackSeq) =>
        WritePeerAndSeq(RelayMessageType.RelayAck, peerId, ackSeq, []);

    public static byte[] WriteRelayData(int peerId, uint reliableSeq, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > MaxPayloadSize)
        {
            throw new ArgumentException($"中身は{MaxPayloadSize}バイトまでです。", nameof(payload));
        }

        return WritePeerAndSeq(RelayMessageType.RelayData, peerId, reliableSeq, payload);
    }

    // --- 読み取り。種類が違うパケットにも false を返す ---

    public static bool TryReadCreateRoom(ReadOnlySpan<byte> packet, out uint requestId)
    {
        requestId = 0;
        if (!IsPacket(packet, RelayMessageType.CreateRoom, 4))
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        return true;
    }

    /// <summary>コードは大文字にそろえて返す。実在するかは確かめない。</summary>
    public static bool TryReadJoinRoom(ReadOnlySpan<byte> packet, out uint requestId, out string roomCode)
    {
        requestId = 0;
        roomCode = "";
        if (!IsPacket(packet, RelayMessageType.JoinRoom, 4 + RoomCodeLength))
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        roomCode = ReadRoomCode(packet[(HeaderSize + 4)..]);
        return true;
    }

    /// <summary>RoomCreated と RoomJoined を読む。</summary>
    public static bool TryReadRoomReply(ReadOnlySpan<byte> packet, out uint requestId, out string roomCode, out int peerId)
    {
        requestId = 0;
        roomCode = "";
        peerId = 0;
        if (!IsPacket(packet, RelayMessageType.RoomCreated, 8 + RoomCodeLength)
            && !IsPacket(packet, RelayMessageType.RoomJoined, 8 + RoomCodeLength))
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        roomCode = ReadRoomCode(packet[(HeaderSize + 4)..]);
        peerId = BinaryPrimitives.ReadInt32LittleEndian(packet[(HeaderSize + 4 + RoomCodeLength)..]);
        return true;
    }

    public static bool TryReadError(ReadOnlySpan<byte> packet, out uint requestId, out RelayErrorCode code)
    {
        requestId = 0;
        code = default;
        if (!IsPacket(packet, RelayMessageType.RelayError, 5))
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        code = (RelayErrorCode)packet[HeaderSize + 4];
        return Enum.IsDefined(code);
    }

    /// <summary>PeerConnected と PeerDisconnected を読む。</summary>
    public static bool TryReadPeerNotice(ReadOnlySpan<byte> packet, out int peerId, out uint noticeSeq)
    {
        peerId = 0;
        noticeSeq = 0;
        if (!IsPacket(packet, RelayMessageType.PeerConnected, 8)
            && !IsPacket(packet, RelayMessageType.PeerDisconnected, 8))
        {
            return false;
        }

        ReadPeerAndSeq(packet, out peerId, out noticeSeq);
        return true;
    }

    public static bool TryReadRelayAck(ReadOnlySpan<byte> packet, out int peerId, out uint ackSeq)
    {
        peerId = 0;
        ackSeq = 0;
        if (!IsPacket(packet, RelayMessageType.RelayAck, 8))
        {
            return false;
        }

        ReadPeerAndSeq(packet, out peerId, out ackSeq);
        return true;
    }

    public static bool TryReadRelayData(
        ReadOnlySpan<byte> packet, out int peerId, out uint reliableSeq, out ReadOnlySpan<byte> payload)
    {
        peerId = 0;
        reliableSeq = 0;
        payload = default;
        if (!TryReadType(packet, out var type) || type != RelayMessageType.RelayData
            || packet.Length < RelayDataHeaderSize || packet.Length > RelayDataHeaderSize + MaxPayloadSize)
        {
            return false;
        }

        ReadPeerAndSeq(packet, out peerId, out reliableSeq);
        payload = packet[RelayDataHeaderSize..];
        return true;
    }

    public static bool TryReadUpdateRoomInfo(
        ReadOnlySpan<byte> packet, out string hostName, out byte mode, out bool inMatch)
    {
        hostName = "";
        mode = 0;
        inMatch = false;
        if (!TryReadType(packet, out var type) || type != RelayMessageType.UpdateRoomInfo || packet.Length < HeaderSize + 3
            || !TryReadHostName(packet[(HeaderSize + 2)..], out var name, out var size)
            || packet.Length != HeaderSize + 2 + size)
        {
            return false;
        }

        hostName = name;
        mode = packet[HeaderSize];
        inMatch = packet[HeaderSize + 1] != 0;
        return true;
    }

    public static bool TryReadListRooms(ReadOnlySpan<byte> packet, out uint requestId)
    {
        requestId = 0;
        if (!IsPacket(packet, RelayMessageType.ListRooms, 4))
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        return true;
    }

    public static bool TryReadRoomList(ReadOnlySpan<byte> packet, out uint requestId, out RelayRoomInfo[] rooms)
    {
        requestId = 0;
        rooms = [];
        if (!TryReadType(packet, out var type) || type != RelayMessageType.RoomList
            || packet.Length < HeaderSize + 5 || packet.Length > MaxRoomListSize || packet[HeaderSize + 4] > MaxListedRooms)
        {
            return false;
        }

        var result = new RelayRoomInfo[packet[HeaderSize + 4]];
        var rest = packet[(HeaderSize + 5)..];
        for (var i = 0; i < result.Length; i++)
        {
            if (rest.Length < RoomInfoFixedSize
                || !TryReadHostName(rest[(RoomInfoFixedSize - 1)..], out var name, out var size))
            {
                return false;
            }

            var info = rest[RoomCodeLength..];
            result[i] = new(ReadRoomCode(rest), name, info[0], info[1], info[2], info[3] != 0);
            rest = rest[(RoomInfoFixedSize - 1 + size)..];
        }

        if (!rest.IsEmpty)
        {
            return false;
        }

        requestId = BinaryPrimitives.ReadUInt32LittleEndian(packet[HeaderSize..]);
        rooms = result;
        return true;
    }

    private static byte ToByte(bool value) => value ? (byte)1 : (byte)0;

    private static byte[] EncodeHostName(string hostName)
    {
        var buffer = new byte[MaxHostNameBytes];
        Utf8.FromUtf16(hostName, buffer, out _, out var written);
        return buffer[..written];
    }

    /// <summary>先頭の長さと、それに続くホスト名を読む。UTF-8として不正なら false。</summary>
    /// <param name="size">長さのバイトも含めて読んだ大きさ。</param>
    private static bool TryReadHostName(ReadOnlySpan<byte> source, out string hostName, out int size)
    {
        hostName = "";
        size = 1 + source[0];
        if (source[0] > MaxHostNameBytes || source.Length < size || !Utf8.IsValid(source[1..size]))
        {
            return false;
        }

        hostName = Encoding.UTF8.GetString(source[1..size]);
        return true;
    }

    private static byte[] NewPacket(RelayMessageType type, int bodySize)
    {
        var packet = new byte[HeaderSize + bodySize];
        packet[0] = Magic0;
        packet[1] = Magic1;
        packet[2] = (byte)type;
        return packet;
    }

    private static bool IsPacket(ReadOnlySpan<byte> packet, RelayMessageType expected, int bodySize) =>
        TryReadType(packet, out var type) && type == expected && packet.Length == HeaderSize + bodySize;

    private static byte[] WritePeerAndSeq(RelayMessageType type, int peerId, uint seq, ReadOnlySpan<byte> payload)
    {
        var packet = NewPacket(type, 8 + payload.Length);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(HeaderSize), peerId);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(HeaderSize + 4), seq);
        payload.CopyTo(packet.AsSpan(HeaderSize + 8));
        return packet;
    }

    private static void ReadPeerAndSeq(ReadOnlySpan<byte> packet, out int peerId, out uint seq)
    {
        peerId = BinaryPrimitives.ReadInt32LittleEndian(packet[HeaderSize..]);
        seq = BinaryPrimitives.ReadUInt32LittleEndian(packet[(HeaderSize + 4)..]);
    }

    private static void WriteRoomCode(Span<byte> destination, string roomCode)
    {
        if (roomCode.Length != RoomCodeLength)
        {
            throw new ArgumentException($"ルームコードは{RoomCodeLength}文字です。", nameof(roomCode));
        }

        Encoding.ASCII.GetBytes(roomCode, destination);
    }

    private static string ReadRoomCode(ReadOnlySpan<byte> source) =>
        Encoding.ASCII.GetString(source[..RoomCodeLength]).ToUpperInvariant();
}
