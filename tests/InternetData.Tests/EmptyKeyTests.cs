using Xunit;

namespace InternetData.Tests;

/// <summary>A key that is given and empty is said out loud, once, as the client is built.</summary>
[Collection(nameof(AllocationHeavyTests))]
public class EmptyKeyTests
{
    private const string Metadata = """
        {"id":"bogon_ip_v1","update_freq":"daily","updated":"2026-09-04","entries":42,
        "schema":{},"sample":{},"size":{}}
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n ")]
    public async Task AKeyGivenEmptyWarnsOnceAndSendsNone(string? key)
    {
        foreach (var build in new Func<HttpClient, InternetDataClient>[]
        {
            http => new InternetDataClient(new InternetDataClientOptions { ApiKey = key, HttpClient = http }),
            http => new InternetDataClient(http, new InternetDataClientOptions { ApiKey = key }),
        })
        {
            var handler = StubHandler.Always(new Route(Metadata));
            var said = await Said(async () =>
            {
                using var client = build(new HttpClient(handler));
                await client.Database.MetadataAsync("bogon_ip_v1");
                await client.Database.MetadataAsync("bogon_ip_v1");
            });

            var line = Assert.Single(said);
            Assert.StartsWith("[internetdata] ApiKey ", line, StringComparison.Ordinal);
            Assert.Contains("no API key is sent", line, StringComparison.Ordinal);
            Assert.Contains("basic fields alone", line, StringComparison.Ordinal);
            Assert.All(handler.Authorizations, Assert.Null);
        }
        Assert.Single(await Said(() => Dispose(new InternetDataClient(key!))));
    }

    // A typed HttpClient registration builds a client per request from one options object.
    [Fact]
    public async Task ClientsOfOneOptionsObjectWarnOnceBetweenThem()
    {
        var options = new InternetDataClientOptions { ApiKey = null };
        using var http = new HttpClient();

        Assert.Single(await Said(() =>
        {
            new InternetDataClient(http, options).Dispose();
            new InternetDataClient(http, options).Dispose();
            return Task.CompletedTask;
        }));
    }

    [Fact]
    public async Task AKeyLeftOutOrGoodSaysNothing()
    {
        Assert.Empty(await Said(() => Dispose(new InternetDataClient())));
        Assert.Empty(await Said(() => Dispose(new InternetDataClient(new InternetDataClientOptions()))));
        Assert.Empty(await Said(() => Dispose(new InternetDataClient(" abc123\r\n"))));
    }

    // The middleware's own warning covers the client it builds, and a client of the caller's
    // warned as they built it.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task TheMiddlewareStillWarnsOnce(string? key)
    {
        var line = Assert.Single(await Said(() =>
        {
            _ = new Middleware.Core<string>(
                new Middleware.MiddlewareOptions<string> { ApiKey = key }, request => request);
            return Task.CompletedTask;
        }));
        Assert.Contains("no API key is set", line, StringComparison.Ordinal);

        using var own = new InternetDataClient();
        Assert.Empty(await Said(() =>
        {
            _ = new Middleware.Core<string>(
                new Middleware.MiddlewareOptions<string> { Client = own, ApiKey = key }, request => request);
            return Task.CompletedTask;
        }));
    }

    private static Task Dispose(IDisposable client)
    {
        client.Dispose();
        return Task.CompletedTask;
    }

    private static async Task<string[]> Said(Func<Task> act)
    {
        var before = Console.Error;
        var written = new StringWriter();
        Console.SetError(written);
        try
        {
            await act();
        }
        finally
        {
            Console.SetError(before);
        }
        return written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
