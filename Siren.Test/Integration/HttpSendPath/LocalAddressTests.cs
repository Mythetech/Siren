using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;
using Siren.Components.Http.Models;
using HttpRequest = Siren.Components.Http.Models.HttpRequest;

namespace Siren.Test.Integration.HttpSendPath;

public class LocalAddressTests : IClassFixture<EchoHostFixture>
{
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(30);

    private readonly EchoHostFixture _host;

    public LocalAddressTests(EchoHostFixture host)
    {
        _host = host;
    }

    private static HttpRequest Get(string url) => new() { Method = HttpMethod.Get, RequestUri = url, Content = null! };

    private static Task<RequestResult> SendAsync(string url)
        => TestHttpRequestClient.Create().SendHttpRequestAsync(Get(url), CancellationToken.None).WaitAsync(TestLimit);

    [Fact(DisplayName = "A send never looks up this machine's own name, which macOS can hold back for a permission prompt")]
    public async Task Send_NeverLooksUpThisMachinesName()
    {
        using var lookups = new NameLookups();

        var result = await SendAsync(_host.BaseUrl.Replace("127.0.0.1", "localhost") + "/echo");

        result.Error.ShouldBeNull();
        lookups.Names.ShouldContain("localhost");
        lookups.Names.ShouldNotContain(Dns.GetHostName());
    }

    [Theory(DisplayName = "The local address is the one the connection was made from")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task LocalAddress_IsTheConnectionsOwn(string address)
    {
        if (address == "::1" && !Socket.OSSupportsIPv6)
            return;

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Parse(address), 0));
        await using var server = builder.Build();
        server.MapGet("/caller", (HttpContext ctx) => ctx.Response.WriteAsync(ctx.Connection.RemoteIpAddress!.ToString()));
        await server.StartAsync();

        var result = await SendAsync($"{server.Urls.First()}/caller");

        result.ResponseText.ShouldBe(address);
        result.NetworkInfo!.LocalAddress.ShouldBe(address);
    }

    [Fact(DisplayName = "A request that never connects has no local address")]
    public async Task LocalAddress_WithoutAConnection_IsEmpty()
    {
        // Nothing listens on port 1, so the connection is refused at once
        var result = await SendAsync("http://127.0.0.1:1/");

        result.Error.ShouldBeOfType<HttpRequestException>().HttpRequestError.ShouldBe(HttpRequestError.ConnectionError);
        result.NetworkInfo!.LocalAddress.ShouldBeNull();
    }

    private sealed class NameLookups : EventListener
    {
        private readonly ConcurrentQueue<string> _names = new();

        public IReadOnlyCollection<string> Names => _names;

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.NameResolution")
                EnableEvents(source, EventLevel.Informational);
        }

        protected override void OnEventWritten(EventWrittenEventArgs written)
        {
            if (written is { EventName: "ResolutionStart", Payload: [string name, ..] })
                _names.Enqueue(name);
        }
    }
}
