using System;
using Godot;

namespace Els.Game.Net;

/// <summary>
/// <see cref="NetSessionManager"/> が使う通信路。相手は番号で表し、ホストは常に 1。
/// 確実に届ける送信は、相手ごとに送った順で1度だけ届く。
/// </summary>
internal interface INetTransport
{
    /// <summary>相手がつながった。ホスト側だけで起きる。</summary>
    event Action<int>? PeerConnected;

    /// <summary>相手が切断した。ホスト側だけで起きる。</summary>
    event Action<int>? PeerDisconnected;

    MultiplayerPeer.ConnectionStatus Status { get; }

    /// <summary>接続に失敗した・切れた理由。特に分からなければ null。</summary>
    string? CloseReason { get; }

    /// <summary>新しい相手を受け付けない。通信路で断れない場合は、参加の挨拶が届いてから <see cref="DisconnectPeer"/> で断る。</summary>
    bool RefuseNewConnections { set; }

    /// <summary>受信と、再送などの定期的な処理を行う。</summary>
    void Poll();

    /// <summary>届いているパケットを1つ取り出す。</summary>
    bool TryReceive(out int sender, out byte[] packet);

    void Send(int targetPeerId, ReadOnlySpan<byte> payload, bool reliable);

    /// <summary>ホストから相手を切断する。</summary>
    void DisconnectPeer(int peerId);

    /// <summary>ためている送信を、次の <see cref="Poll"/> を待たずに送り出す。</summary>
    void Flush();

    void Close();
}
