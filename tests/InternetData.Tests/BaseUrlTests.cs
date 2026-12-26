using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A base URL no request can be built from is refused as the client is built, never left to fail
/// every call with a raw exception, and a login in it is not repeated.
/// </summary>
public class BaseUrlTests
{
    private const string Ip = "146.70.116.130";

    [Theory]
    [InlineData("")]
    [InlineData("api.internetdata.io")]
    [InlineData("127.0.0.1")]
    [InlineData("localhost:8080")]
    [InlineData("/relative")]
    [InlineData("http://")]
    [InlineData("http:/127.0.0.1")]
    [InlineData("://x")]
    [InlineData("ftp://127.0.0.1")]
    [InlineData("https://[bad")]
    [InlineData("http://ex ample")]
    [InlineData("http://%zz")]
    [InlineData("http://127.0.0.1:99999")]
    [InlineData("http://127.0.0.1:8080\n")]
    [InlineData("http://user:SECRET@127.0.0.1:99999")]
    [InlineData("http://user:p@SECRET@127.0.0.1")]
    public void ABaseUrlNoRequestCanBeBuiltFromIsRefused(string baseUrl)
    {
        var error = Assert.ThrowsAny<ArgumentException>(
            () => new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl }));

        Assert.Equal("BaseUrl", error.ParamName);
        Assert.DoesNotContain("SECRET", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ANullBaseUrlIsRefused()
        => Assert.Equal("BaseUrl", Assert.Throws<ArgumentNullException>(
            () => new InternetDataClient(new InternetDataClientOptions { BaseUrl = null! })).ParamName);

    [Theory]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("HTTPS://api.example.test/")]
    [InlineData("https://api.example.test/prefix//")]
    [InlineData("http://[::1]:8080")]
    [InlineData("http://user:pass@api.example.test")]
    [InlineData(" https://api.example.test")]
    public void AUsableBaseUrlIsTaken(string baseUrl)
    {
        using var client = new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl });
    }

    // A borrowed client may resolve a relative one against its own BaseAddress, or send a scheme its
    // handler knows, and both work today.
    [Theory]
    [InlineData("", "http://origin.test/", "/" + Ip)]
    [InlineData("/prefix", "http://origin.test/", "/prefix/" + Ip)]
    [InlineData("https+http://service", null, "/" + Ip)]
    public async Task ABorrowedClientsOwnResolutionStillWorks(string baseUrl, string? baseAddress, string path)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody(Ip))));
        var http = new HttpClient(handler) { BaseAddress = baseAddress is null ? null : new Uri(baseAddress) };
        using var client = new InternetDataClient(http, new InternetDataClientOptions { BaseUrl = baseUrl });

        await client.LookupAsync(Ip);

        Assert.Equal(path, Assert.Single(handler.Calls));
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost:8080")]
    [InlineData("https://[bad")]
    public void ABorrowedClientIsRefusedOneItCannotSendEither(string baseUrl)
    {
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage()));

        Assert.Throws<ArgumentException>(
            () => new InternetDataClient(http, new InternetDataClientOptions { BaseUrl = baseUrl }));
    }
}
