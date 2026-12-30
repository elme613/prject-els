using System.Net;

namespace Els.RelayServer.Tests;

public class UpnpPortMapperTests
{
    private const string IpService = "urn:schemas-upnp-org:service:WANIPConnection:1";
    private const string PppService = "urn:schemas-upnp-org:service:WANPPPConnection:1";
    private static readonly Uri Location = new("http://192.168.1.1:5000/desc/root.xml");

    private static string DeviceXml(string type, string controlUrl, string urlBase = "") =>
        $"""
        <?xml version="1.0"?>
        <root xmlns="urn:schemas-upnp-org:device-1-0">
          {urlBase}
          <device>
            <serviceList><service>
              <serviceType>urn:schemas-upnp-org:service:Layer3Forwarding:1</serviceType>
              <controlURL>/wrong</controlURL>
            </service></serviceList>
            <deviceList><device><serviceList><service>
              <serviceType>{type}</serviceType>
              <controlURL>{controlUrl}</controlURL>
            </service></serviceList></device></deviceList>
          </device>
        </root>
        """;

    private static string ExternalAddressXml(string address) =>
        $"""
        <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
          <u:GetExternalIPAddressResponse xmlns:u="{IpService}">
            <NewExternalIPAddress>{address}</NewExternalIPAddress>
          </u:GetExternalIPAddressResponse>
        </s:Body></s:Envelope>
        """;

    private static string FaultXml(int code) =>
        $"""
        <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body><s:Fault><detail>
          <UPnPError xmlns="urn:schemas-upnp-org:control-1-0"><errorCode>{code}</errorCode></UPnPError>
        </detail></s:Fault></s:Body></s:Envelope>
        """;

    [Theory]
    [InlineData("LOCATION: http://192.168.1.1:5000/root.xml")]
    [InlineData("location:http://192.168.1.1:5000/root.xml")]
    [InlineData("Location :   http://192.168.1.1:5000/root.xml  ")]
    public void ParseLocation_ReadsHeader(string header)
    {
        var response = $"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=120\r\n{header}\r\nST: upnp:rootdevice\r\n\r\n";
        Assert.Equal(new Uri("http://192.168.1.1:5000/root.xml"), UpnpPortMapper.ParseLocation(response));
    }

    [Theory]
    [InlineData("")]
    [InlineData("HTTP/1.1 200 OK\r\nST: upnp:rootdevice\r\n\r\n")]
    [InlineData("HTTP/1.1 200 OK\r\nLOCATION: /root.xml\r\n\r\n")]
    [InlineData("HTTP/1.1 200 OK\r\nLOCATION: file:///c:/root.xml\r\n\r\n")]
    [InlineData("HTTP/1.1 404 Not Found\r\nLOCATION: http://192.168.1.1/root.xml\r\n\r\n")]
    [InlineData("NOTIFY * HTTP/1.1\r\nLOCATION: http://192.168.1.1/root.xml\r\n\r\n")]
    public void ParseLocation_RejectsInvalidResponse(string response)
    {
        Assert.Null(UpnpPortMapper.ParseLocation(response));
    }

    [Theory]
    [InlineData("/ctl/IPConn", "", "http://192.168.1.1:5000/ctl/IPConn")]
    [InlineData("ctl/IPConn", "", "http://192.168.1.1:5000/desc/ctl/IPConn")]
    [InlineData("http://192.168.1.1:80/ctl", "", "http://192.168.1.1/ctl")]
    [InlineData("/ctl", "<URLBase>http://192.168.1.1:8080/</URLBase>", "http://192.168.1.1:8080/ctl")]
    [InlineData("/ctl", "<URLBase></URLBase>", "http://192.168.1.1:5000/ctl")]
    public void ParseServices_ResolvesControlUrl(string controlUrl, string urlBase, string expected)
    {
        var service = Assert.Single(UpnpPortMapper.ParseServices(DeviceXml(IpService, controlUrl, urlBase), Location));
        Assert.Equal(new UpnpService(IpService, new Uri(expected)), service);
    }

    [Theory]
    [InlineData(IpService, 1)]
    [InlineData("urn:schemas-upnp-org:service:WANIPConnection:2", 1)]
    [InlineData(PppService, 1)]
    [InlineData("urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1", 0)]
    public void ParseServices_SelectsOnlyConnectionServices(string type, int count)
    {
        Assert.Equal(count, UpnpPortMapper.ParseServices(DeviceXml(type, "/ctl"), Location).Count);
    }

    [Fact]
    public void ParseExternalAddress_ReadsAddress()
    {
        Assert.Equal(IPAddress.Parse("203.0.113.5"), UpnpPortMapper.ParseExternalAddress(ExternalAddressXml("203.0.113.5")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0.0.0.0")]
    [InlineData("unknown")]
    public void ParseExternalAddress_RejectsMissingAddress(string address)
    {
        Assert.Null(UpnpPortMapper.ParseExternalAddress(ExternalAddressXml(address)));
    }

    [Fact]
    public void ParseErrorCode_ReadsFaultAndIgnoresHtml()
    {
        Assert.Equal(718, UpnpPortMapper.ParseErrorCode(FaultXml(718)));
        Assert.Null(UpnpPortMapper.ParseErrorCode("<html><br></html>"));
        Assert.Null(UpnpPortMapper.ParseErrorCode(""));
    }

    [Theory]
    [InlineData("203.0.113.5", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("100.128.0.1", true)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("169.254.0.1", false)]
    public void IsPublicAddress_DetectsNestedNat(string address, bool expected)
    {
        Assert.Equal(expected, UpnpPortMapper.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Fact]
    public void BuildSoap_EscapesValues()
    {
        Assert.Contains("<Name>a&lt;b&amp;c</Name>", UpnpPortMapper.BuildSoap(IpService, "Test", [("Name", "a<b&c")]));
    }

    [Fact]
    public async Task Open_AddsPermanentMappingAndCloseDeletesItOnce()
    {
        var router = new FakeRouter();
        await using var mapper = new UpnpPortMapper(router);

        var result = await router.OpenAsync(mapper);
        await mapper.CloseAsync();
        await mapper.CloseAsync();

        Assert.True(result.Success);
        Assert.Equal(IPAddress.Parse("203.0.113.5"), result.ExternalAddress);
        Assert.Equal(["GetExternalIPAddress", "AddPortMapping", "DeletePortMapping"], router.Actions);
        Assert.Contains("<NewInternalClient>127.0.0.1</NewInternalClient>", router.Bodies[1]);
        Assert.Contains("<NewExternalPort>7777</NewExternalPort><NewProtocol>UDP</NewProtocol>", router.Bodies[1]);
        Assert.Contains("<NewLeaseDuration>0</NewLeaseDuration>", router.Bodies[1]);
        Assert.Contains("<NewExternalPort>7777</NewExternalPort><NewProtocol>UDP</NewProtocol>", router.Bodies[2]);
    }

    [Fact]
    public async Task Open_RetriesWithLeaseWhenPermanentIsRejected()
    {
        var router = new FakeRouter { AddError = body => body.Contains("<NewLeaseDuration>0<") ? 402 : null };
        await using var mapper = new UpnpPortMapper(router);

        Assert.True((await router.OpenAsync(mapper)).Success);
        await mapper.CloseAsync();

        Assert.Equal(
            ["GetExternalIPAddress", "AddPortMapping", "AddPortMapping", "DeletePortMapping"], router.Actions);
        Assert.Contains("<NewLeaseDuration>3600</NewLeaseDuration>", router.Bodies[2]);
    }

    [Fact]
    public async Task Open_DoesNotDeleteMappingOfAnotherDeviceOnConflict()
    {
        var router = new FakeRouter { AddError = _ => 718 };
        await using var mapper = new UpnpPortMapper(router);

        var result = await router.OpenAsync(mapper);
        await mapper.CloseAsync();

        Assert.False(result.Success);
        Assert.Contains("718", result.Reason);
        Assert.Equal(["GetExternalIPAddress", "AddPortMapping"], router.Actions);
    }

    [Fact]
    public async Task Open_FailsWithoutMappingBehindNestedNat()
    {
        var router = new FakeRouter { ExternalAddress = "192.168.0.10" };
        await using var mapper = new UpnpPortMapper(router);

        var result = await router.OpenAsync(mapper);

        Assert.False(result.Success);
        Assert.Contains("二重ルーター", result.Reason);
        Assert.Equal(["GetExternalIPAddress"], router.Actions);
    }

    [Fact]
    public async Task Open_DeletesMappingWhenReplyIsLost()
    {
        var router = new FakeRouter { AddError = _ => throw new HttpRequestException("lost") };
        await using var mapper = new UpnpPortMapper(router);

        Assert.False((await router.OpenAsync(mapper)).Success);
        Assert.Equal(["GetExternalIPAddress", "AddPortMapping", "DeletePortMapping"], router.Actions);
    }

    /// <summary>HTTPを送らずに応答するルーター。</summary>
    private sealed class FakeRouter : HttpMessageHandler
    {
        public string ExternalAddress { get; init; } = "203.0.113.5";
        public Func<string, int?> AddError { get; init; } = _ => null;
        public List<string> Actions { get; } = [];
        public List<string> Bodies { get; } = [];

        public Task<UpnpResult> OpenAsync(UpnpPortMapper mapper) =>
            mapper.OpenAsync(7777, [new Uri("http://127.0.0.1:5000/root.xml")], CancellationToken.None);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.Method == HttpMethod.Get)
            {
                return Reply(HttpStatusCode.OK, DeviceXml(IpService, "/ctl"));
            }

            var action = request.Headers.GetValues("SOAPAction").Single().Trim('"').Split('#')[1];
            var body = await request.Content!.ReadAsStringAsync(cancel);
            Actions.Add(action);
            Bodies.Add(body);
            return action == "AddPortMapping" && AddError(body) is { } code
                ? Reply(HttpStatusCode.InternalServerError, FaultXml(code))
                : Reply(HttpStatusCode.OK, ExternalAddressXml(ExternalAddress));
        }

        private static HttpResponseMessage Reply(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body) };
    }
}
