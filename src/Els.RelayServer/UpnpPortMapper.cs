using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Els.RelayServer;

/// <summary>ポート開放の結果。失敗時は <see cref="Reason"/> に利用者向けの理由が入る。</summary>
public sealed record UpnpResult(IPAddress? ExternalAddress, string? Reason)
{
    public bool Success => ExternalAddress is not null;
}

/// <summary>UPnP IGD でルーターのUDPポートを開け、終了時に閉じる。1インスタンスで開けるのは1ポート。</summary>
public sealed class UpnpPortMapper : IAsyncDisposable
{
    private const string Description = "Els.RelayServer";
    private const int FallbackLeaseSeconds = 3600;
    private const int ConflictErrorCode = 718;

    private static readonly IPEndPoint SsdpEndPoint = new(IPAddress.Parse("239.255.255.250"), 1900);
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(3);

    private static readonly string[] SearchTargets =
    [
        "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
        "urn:schemas-upnp-org:service:WANIPConnection:1",
        "urn:schemas-upnp-org:service:WANPPPConnection:1",
    ];

    private static readonly string[] ServiceTypes =
    [
        "urn:schemas-upnp-org:service:WANIPConnection:1",
        "urn:schemas-upnp-org:service:WANIPConnection:2",
        "urn:schemas-upnp-org:service:WANPPPConnection:1",
    ];

    private readonly HttpClient _http;
    private readonly CancellationTokenSource _renewStop = new();
    private Mapping? _mapping;
    private Task _renewal = Task.CompletedTask;

    public UpnpPortMapper()
        : this(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
    }

    internal UpnpPortMapper(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler) { Timeout = HttpTimeout, MaxResponseContentBufferSize = 1024 * 1024 };
    }

    /// <summary>ルーターを探してポートを開ける。失敗や中止は例外ではなく結果で返す。</summary>
    public async Task<UpnpResult> OpenAsync(int port, CancellationToken cancel = default)
    {
        try
        {
            var locations = await SearchAsync(cancel);
            return locations.Count == 0
                ? Failure("UPnP対応ルーターが見つかりません。ルーターのUPnP設定が無効の可能性があります")
                : await OpenAsync(port, locations, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Failure("処理を中止しました");
        }
        catch (Exception e)
        {
            return Failure(Describe(e));
        }
    }

    internal async Task<UpnpResult> OpenAsync(int port, IEnumerable<Uri> locations, CancellationToken cancel)
    {
        var reason = "ルーターにポート開放用のサービスがありません";
        foreach (var location in locations)
        {
            try
            {
                var services = ParseServices(await _http.GetStringAsync(location, cancel), location);
                foreach (var service in services)
                {
                    try
                    {
                        return new UpnpResult(await OpenAsync(port, service, cancel), null);
                    }
                    catch (Exception e) when (!cancel.IsCancellationRequested)
                    {
                        reason = Describe(e);
                    }
                }
            }
            catch (Exception e) when (!cancel.IsCancellationRequested)
            {
                reason = Describe(e);
            }
        }

        return Failure(reason);
    }

    private async Task<IPAddress> OpenAsync(int port, UpnpService service, CancellationToken cancel)
    {
        // 開けても外から届かない回線なら、開ける前にやめる
        var external = ParseExternalAddress(await InvokeAsync(service, "GetExternalIPAddress", [], cancel))
            ?? throw new UpnpException("ルーターから外部アドレスを取得できません。インターネット未接続の可能性があります");
        if (!IsPublicAddress(external))
        {
            throw new UpnpException($"外部アドレス {external} がグローバルIPではありません。二重ルーターまたはCGNATの可能性があります");
        }

        var mapping = new Mapping(service, port, GetLocalAddress(service.ControlUrl));

        // 応答を受け取れなくても開いている可能性があるので、送る前に記録しておく
        _mapping = mapping;
        try
        {
            var lease = 0;
            try
            {
                await AddAsync(mapping, lease, cancel);
            }
            catch (UpnpException e) when (e.ErrorCode is not null and not ConflictErrorCode)
            {
                lease = FallbackLeaseSeconds;
                await AddAsync(mapping, lease, cancel);
            }

            if (lease > 0)
            {
                _renewal = RenewAsync(mapping, lease, _renewStop.Token);
            }

            return external;
        }
        catch (UpnpException e) when (e.ErrorCode is not null)
        {
            // 明確に拒否された。削除を送ると、ほかの機器の設定を消すおそれがある
            _mapping = null;
            throw;
        }
        catch
        {
            await DeleteAsync();
            throw;
        }
    }

    private Task AddAsync(Mapping mapping, int leaseSeconds, CancellationToken cancel) =>
        InvokeAsync(
            mapping.Service,
            "AddPortMapping",
            [
                ("NewRemoteHost", ""),
                ("NewExternalPort", Text(mapping.Port)),
                ("NewProtocol", "UDP"),
                ("NewInternalPort", Text(mapping.Port)),
                ("NewInternalClient", mapping.LocalAddress.ToString()),
                ("NewEnabled", "1"),
                ("NewPortMappingDescription", Description),
                ("NewLeaseDuration", Text(leaseSeconds)),
            ],
            cancel);

    // 期限付きでしか開けられないルーターでは、切れる前に延長し続ける
    private async Task RenewAsync(Mapping mapping, int leaseSeconds, CancellationToken cancel)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(leaseSeconds / 3.0));
        try
        {
            while (await timer.WaitForNextTickAsync(cancel))
            {
                try
                {
                    await AddAsync(mapping, leaseSeconds, cancel);
                }
                catch (Exception) when (!cancel.IsCancellationRequested)
                {
                    // 一時的な失敗なら、次の周期で延長できる
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>開けたポートを閉じる。開けていなければ何もしない。</summary>
    public async Task CloseAsync()
    {
        // 削除の後に延長が届かないよう、先に止める
        await _renewStop.CancelAsync();
        await _renewal;
        await DeleteAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _http.Dispose();
    }

    private async Task DeleteAsync()
    {
        if (_mapping is not { } mapping)
        {
            return;
        }

        _mapping = null;
        using var timeout = new CancellationTokenSource(CloseTimeout);
        try
        {
            await InvokeAsync(
                mapping.Service,
                "DeletePortMapping",
                [("NewRemoteHost", ""), ("NewExternalPort", Text(mapping.Port)), ("NewProtocol", "UDP")],
                timeout.Token);
        }
        catch (Exception)
        {
            // 終了処理なので、ルーターが応答しなくても先へ進む
        }
    }

    private async Task<string> InvokeAsync(
        UpnpService service, string action, (string Name, string Value)[] arguments, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, service.ControlUrl);
        request.Content = new StringContent(BuildSoap(service.ServiceType, action, arguments), Encoding.UTF8, "text/xml");
        request.Headers.TryAddWithoutValidation("SOAPAction", $"\"{service.ServiceType}#{action}\"");

        using var response = await _http.SendAsync(request, cancel);
        var body = await response.Content.ReadAsStringAsync(cancel);
        if (response.IsSuccessStatusCode)
        {
            return body;
        }

        var code = ParseErrorCode(body);
        throw new UpnpException(
            code switch
            {
                ConflictErrorCode => "このポートはルーターで別の機器に割り当て済みです (エラー 718)",
                606 => "ルーターがポート開放を許可していません (エラー 606)",
                not null => $"ルーターが {action} を拒否しました (エラー {code})",
                null => $"ルーターが {action} を拒否しました (HTTP {(int)response.StatusCode})",
            },
            code);
    }

    // 仮想アダプターやVPNがあっても届くよう、すべてのIPv4インターフェースから探す
    private static async Task<IReadOnlyList<Uri>> SearchAsync(CancellationToken cancel)
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up
                && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(SearchTimeout);
        var found = await Task.WhenAll(addresses.Select(address => SearchFromAsync(address, timeout.Token)));
        cancel.ThrowIfCancellationRequested();
        return found.SelectMany(locations => locations).Distinct().ToList();
    }

    private static async Task<List<Uri>> SearchFromAsync(IPAddress local, CancellationToken cancel)
    {
        var locations = new List<Uri>();
        try
        {
            using var udp = new UdpClient(new IPEndPoint(local, 0));
            udp.Client.SetSocketOption(
                SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
            foreach (var target in SearchTargets)
            {
                await udp.SendAsync(Encoding.ASCII.GetBytes(BuildSearch(target)), SsdpEndPoint, cancel);
            }

            while (true)
            {
                var packet = await udp.ReceiveAsync(cancel);
                if (ParseLocation(Encoding.UTF8.GetString(packet.Buffer)) is { } location)
                {
                    locations.Add(location);
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException)
        {
            // 時間切れ、またはマルチキャストを使えないインターフェース
        }

        return locations;
    }

    // UDPのConnectは何も送らず、経路に使うローカルアドレスだけが決まる
    private static IPAddress GetLocalAddress(Uri router)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Connect(router.Host, router.Port);
        return ((IPEndPoint)udp.Client.LocalEndPoint!).Address;
    }

    private static string BuildSearch(string target) =>
        "M-SEARCH * HTTP/1.1\r\n"
        + $"HOST: {SsdpEndPoint}\r\n"
        + "MAN: \"ssdp:discover\"\r\n"
        + "MX: 2\r\n"
        + $"ST: {target}\r\n\r\n";

    internal static string BuildSoap(string serviceType, string action, (string Name, string Value)[] arguments)
    {
        var body = string.Concat(arguments.Select(a => $"<{a.Name}>{SecurityElement.Escape(a.Value)}</{a.Name}>"));
        return "<?xml version=\"1.0\"?>"
            + "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\""
            + " s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>"
            + $"<u:{action} xmlns:u=\"{serviceType}\">{body}</u:{action}>"
            + "</s:Body></s:Envelope>";
    }

    /// <summary>SSDP応答の LOCATION を読む。成功応答でない場合や、HTTPのURLでない場合は null。</summary>
    internal static Uri? ParseLocation(string response)
    {
        var lines = response.Split('\n', StringSplitOptions.TrimEntries);
        if (lines[0].Split(' ') is not [var version, "200", ..]
            || !version.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals("LOCATION", StringComparison.OrdinalIgnoreCase))
            {
                return ToHttpUrl(null, line[(colon + 1)..].Trim());
            }
        }

        return null;
    }

    /// <summary>デバイス記述XMLから、ポート開放に使えるサービスと絶対URLの controlURL を取り出す。</summary>
    internal static IReadOnlyList<UpnpService> ParseServices(string xml, Uri location)
    {
        var root = ParseXml(xml);
        var baseUrl = ToHttpUrl(null, ValueOf(root, "URLBase") ?? "") ?? location;
        var services = new List<UpnpService>();
        foreach (var element in root.Descendants().Where(e => e.Name.LocalName == "service"))
        {
            if (ValueOf(element, "serviceType") is { } type
                && ServiceTypes.Contains(type)
                && ValueOf(element, "controlURL") is { Length: > 0 } control
                && ToHttpUrl(baseUrl, control) is { } url)
            {
                services.Add(new UpnpService(type, url));
            }
        }

        return services;
    }

    internal static IPAddress? ParseExternalAddress(string xml) =>
        IPAddress.TryParse(ValueOf(ParseXml(xml), "NewExternalIPAddress"), out var address)
        && address.AddressFamily == AddressFamily.InterNetwork
        && !address.Equals(IPAddress.Any)
            ? address
            : null;

    internal static int? ParseErrorCode(string xml)
    {
        try
        {
            return int.TryParse(ValueOf(ParseXml(xml), "errorCode"), CultureInfo.InvariantCulture, out var code)
                ? code
                : null;
        }
        catch (XmlException)
        {
            // XMLではなくHTMLのエラー画面を返すルーターもある
            return null;
        }
    }

    internal static bool IsPublicAddress(IPAddress address) =>
        address.GetAddressBytes() is not (
            [0 or 10 or 127, ..]
            or [100, >= 64 and <= 127, ..]
            or [169, 254, ..]
            or [172, >= 16 and <= 31, ..]
            or [192, 168, ..]);

    // 名前空間の付け方はルーターごとに違うので、ローカル名だけで探す
    private static string? ValueOf(XElement root, string name) =>
        root.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();

    private static XElement ParseXml(string xml)
    {
        using var reader = XmlReader.Create(
            new StringReader(xml.Trim('\0', '\uFEFF', ' ', '\r', '\n', '\t')),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XElement.Load(reader);
    }

    private static Uri? ToHttpUrl(Uri? baseUrl, string text)
    {
        var parsed = baseUrl is null
            ? Uri.TryCreate(text, UriKind.Absolute, out var url)
            : Uri.TryCreate(baseUrl, text, out url);
        return parsed && url!.Scheme == Uri.UriSchemeHttp ? url : null;
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static UpnpResult Failure(string reason) => new(null, reason);

    private static string Describe(Exception e) => e switch
    {
        UpnpException => e.Message,
        OperationCanceledException => "ルーターの応答がタイムアウトしました",
        XmlException => "ルーターの応答を解釈できません",
        HttpRequestException => $"ルーターと通信できません: {e.Message}",
        _ => $"予期しないエラー: {e.Message}",
    };

    private sealed record Mapping(UpnpService Service, int Port, IPAddress LocalAddress);

    private sealed class UpnpException(string message, int? errorCode = null) : Exception(message)
    {
        public int? ErrorCode { get; } = errorCode;
    }
}

internal sealed record UpnpService(string ServiceType, Uri ControlUrl);
