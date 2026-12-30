using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Els.RelayServer;

const string PortVariable = "ELS_RELAY_PORT";
var tickInterval = TimeSpan.FromMilliseconds(100);

if (!TryParseArgs(args, out var port, out var useUpnp))
{
    Console.Error.WriteLine($"使い方: Els.RelayServer [--port <1-65535>] [--no-upnp]（ポートは環境変数 {PortVariable} でも指定可能）");
    return 1;
}

// 先に動いているサーバーがポートを使っているので、開く前に終了させる
ExistingInstances.TerminateOthers(Console.WriteLine);

UdpClient udp;
try
{
    udp = new UdpClient(port, AddressFamily.InterNetwork);
}
catch (SocketException e)
{
    Console.Error.WriteLine($"UDPポート {port} を開けません: {e.Message}");
    return 1;
}

using var stop = new CancellationTokenSource();
var finished = new ManualResetEventSlim();
void RequestStop(PosixSignalContext context)
{
    context.Cancel = true;
    stop.Cancel();
    if (context.Signal != PosixSignal.SIGINT)
    {
        // Windowsでウィンドウを閉じた場合などは、ここから戻るとすぐ強制終了されるので、後始末を待つ
        finished.Wait(TimeSpan.FromSeconds(4.5));
    }
}

using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, RequestStop);
using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, RequestStop);
using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, RequestStop);

await using var upnp = new UpnpPortMapper();
var opening = Task.CompletedTask;

using (udp)
{
    Console.WriteLine($"中継サーバーを開始しました（UDP {port}）。Ctrl+C で終了します。");
    if (useUpnp)
    {
        // ルーターの応答を待つ間も中継できるよう、並行して進める
        opening = OpenPortAsync(upnp, port, stop.Token);
    }

    var core = new RelayServerCore();
    var clock = Stopwatch.StartNew();
    var nextTick = TimeSpan.Zero;
    var (rooms, peers) = (0, 0);

    while (!stop.IsCancellationRequested)
    {
        if (udp.Client.Poll(tickInterval, SelectMode.SelectRead))
        {
            try
            {
                var from = new IPEndPoint(IPAddress.Any, 0);
                var packet = udp.Receive(ref from);
                Send(udp, core.HandlePacket(clock.Elapsed, from, packet));
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.NetworkReset)
            {
                // Windowsでは、閉じた相手へ送った後の受信がこのエラーになる。切断はタイムアウトで検出する
            }
        }

        if (clock.Elapsed >= nextTick)
        {
            nextTick = clock.Elapsed + tickInterval;
            Send(udp, core.Tick(clock.Elapsed));
            if ((core.RoomCount, core.PeerCount) != (rooms, peers))
            {
                (rooms, peers) = (core.RoomCount, core.PeerCount);
                Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ルーム {rooms} / 接続 {peers}");
            }
        }
    }
}

await opening;
await upnp.CloseAsync();
Console.WriteLine("中継サーバーを終了しました。");
finished.Set();
return 0;

static async Task OpenPortAsync(UpnpPortMapper upnp, int port, CancellationToken cancel)
{
    var result = await upnp.OpenAsync(port, cancel);
    Console.WriteLine(result.Success
        ? $"UPnP ポート開放: 成功 (外部アドレス: {result.ExternalAddress}:{port} UDP)"
        : $"UPnP ポート開放: スキップ/失敗 ({result.Reason}) — LAN内・手動開放・Tailscale ではそのまま利用できます");
}

static void Send(UdpClient udp, IReadOnlyList<OutgoingPacket> packets)
{
    foreach (var (to, data) in packets)
    {
        try
        {
            udp.Send(data, to);
        }
        catch (SocketException e)
        {
            // 1人に送れなくても、ほかのルームは続ける
            Console.Error.WriteLine($"{to} への送信に失敗しました: {e.SocketErrorCode}");
        }
    }
}

// ポートの優先順は、引数、環境変数、既定値
static bool TryParseArgs(string[] args, out int port, out bool useUpnp)
{
    port = RelayProtocol.DefaultPort;
    useUpnp = true;
    string? text = null;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--no-upnp":
                useUpnp = false;
                break;
            case "--port" when text is null && i + 1 < args.Length:
                text = args[++i];
                break;
            default:
                return false;
        }
    }

    if (text is null)
    {
        text = Environment.GetEnvironmentVariable(PortVariable);
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }
    }

    return int.TryParse(text, out port) && port is >= 1 and <= IPEndPoint.MaxPort;
}
