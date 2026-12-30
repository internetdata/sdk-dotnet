using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A base URL no call could reach the API through is refused as the client is built, never left to
/// fail every call, and a login in it is not repeated.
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
    // A path appended to these lands in the query or the fragment.
    [InlineData("https://api.example.test?key=SECRET")]
    [InlineData("https://api.example.test/prefix?")]
    [InlineData("https://api.example.test#SECRET")]
    [InlineData("https://api.example.test/#")]
    public void ABaseUrlNoRequestCanBeBuiltFromIsRefused(string baseUrl)
    {
        var error = Assert.ThrowsAny<ArgumentException>(
            () => new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl }));

        Assert.Equal("BaseUrl", error.ParamName);
        Assert.DoesNotContain("SECRET", error.ToString(), StringComparison.Ordinal);
    }

    // A raw /, ? or # in a password ends the host early, and the key would go to the host named there.
    [Fact]
    public void CorpusAPasswordThatEndsTheHostEarlyIsRefused()
    {
        foreach (var url in Corpus.Data.GetProperty("baseUrlLogin").GetProperty("refused").EnumerateArray())
        {
            var baseUrl = url.GetString()!;
            foreach (var borrowed in new[] { false, true })
            {
                var handler = new StubHandler(_ => new HttpResponseMessage());
                var options = new InternetDataClientOptions { ApiKey = "k", BaseUrl = baseUrl };

                var error = Record.Exception(() => borrowed
                    ? new InternetDataClient(new HttpClient(handler), options)
                    : new InternetDataClient(options));

                Assert.True(error is ArgumentException { ParamName: "BaseUrl" }, $"taken: {baseUrl}");
                foreach (var part in new[] { "alice", "123", "456", "internetdata" })
                {
                    Assert.DoesNotContain(part, error.Message, StringComparison.Ordinal);
                }
                Assert.Empty(handler.Calls);
            }
        }
    }

    [Fact]
    public void CorpusAPercentEncodedAtIsTaken()
    {
        foreach (JsonElement url in Corpus.Data.GetProperty("baseUrlLogin").GetProperty("accepted").EnumerateArray())
        {
            using var client = new InternetDataClient(new InternetDataClientOptions { BaseUrl = url.GetString()! });
        }
    }

    // More of the same shapes: a password of one segment before a host with no dot, a backslash,
    // which .NET reads as a slash, and a username alone.
    [Theory]
    [InlineData("http://alice:123/456@localhost")]
    [InlineData("http://alice:/456@proxy")]
    [InlineData(@"https://alice:123\456@api.example.test")]
    [InlineData("https://SEC/RET@api.example.test")]
    [InlineData("https://SEC/RET@127.0.0.1:8080")]
    // A host with no dot, after a password holding an @ too, or after a username alone.
    [InlineData("http://alice:p@ss/word@proxy")]
    [InlineData("http://SEC/RET@localhost")]
    [InlineData(@"https:\\alice:123/456@api.example.test")]
    [InlineData(@"https:/\alice:123/456@api.example.test")]
    public void AnAtThatMayEndAPasswordIsRefused(string baseUrl)
    {
        var error = Assert.Throws<ArgumentException>(
            () => new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl }));

        Assert.Equal("BaseUrl", error.ParamName);
        Assert.DoesNotContain("RET", error.Message, StringComparison.Ordinal);
    }

    // No rule tells a path's own @ from the end of a password, so each is refused, and `%40` says it.
    [Theory]
    [InlineData("https://origin.test/a@b")]
    [InlineData("https://origin.test/v1/@edge")]
    [InlineData("https://origin.test/@v1")]
    [InlineData("https://user:pass@origin.test/a@b")]
    [InlineData("https://origin.test/prefix?to=SEC@RET")]
    [InlineData("https://origin.test/prefix#SEC@RET")]
    [InlineData("  https://origin.test/SEC@RET")]
    [InlineData(@"https:\\origin.test\SEC@RET")]
    [InlineData("https:////SEC@origin.test")]
    public void AnAtPastTheHostIsRefused(string baseUrl) => AssertStrayAtRefused(baseUrl, borrowed: null);

    // A borrowed client resolves these against its BaseAddress, `//` to a host of the URL's own.
    [Theory]
    [InlineData("/users/@me")]
    [InlineData("SEC@RET")]
    [InlineData("/prefix/https://SEC@RET")]
    [InlineData("//alice:123/456@gateway")]
    [InlineData(@"\\alice:123/456@gateway")]
    public void AnAtPastTheHostOfABorrowedClientsOwnIsRefused(string baseUrl)
        => AssertStrayAtRefused(baseUrl, new HttpClient(new StubHandler(_ => new HttpResponseMessage()))
        {
            BaseAddress = new Uri("http://origin.test/"),
        });

    private static void AssertStrayAtRefused(string baseUrl, HttpClient? borrowed)
    {
        var options = new InternetDataClientOptions { BaseUrl = baseUrl };

        var error = Assert.Throws<ArgumentException>(() => borrowed is null
            ? new InternetDataClient(options)
            : new InternetDataClient(borrowed, options));

        Assert.Equal("BaseUrl", error.ParamName);
        Assert.Contains("%40", error.Message, StringComparison.Ordinal);
        foreach (var part in new[] { "SEC", "RET", "origin", "alice", "gateway" })
        {
            Assert.DoesNotContain(part, error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("https://user:p%40ss@origin.test/")]
    [InlineData("https://origin.test/a%40b")]
    public void AnAtInTheLoginOrWrittenAsAnEscapeIsTaken(string baseUrl)
    {
        using var client = new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl });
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

    // The link is for a person's browser, so a login in the base URL never goes into it.
    [Theory]
    [InlineData("http://user:SECRET@127.0.0.1:8080", "http://127.0.0.1:8080/oauth/authorize?")]
    [InlineData("http://SECRET@origin.test/prefix", "http://origin.test/prefix/oauth/authorize?")]
    [InlineData("https://user:SE CRET@api.internetdata.io", "https://internetdata.io/oauth/authorize?")]
    [InlineData("https://origin.test/a%40b", "https://origin.test/a%40b/oauth/authorize?")]
    [InlineData(@"https:\\user:SECRET@api.internetdata.io", "https://internetdata.io/oauth/authorize?")]
    [InlineData(@"https:/\user:SECRET@origin.test\prefix", "https://origin.test/prefix/oauth/authorize?")]
    public void ALoginInTheBaseUrlStaysOutOfTheAuthorizationUrl(string baseUrl, string starts)
    {
        using var client = new InternetDataClient(new InternetDataClientOptions { BaseUrl = baseUrl });

        var url = client.Oauth.AuthorizationUrl("id", "http://127.0.0.1/callback", client.Oauth.CreatePkce().Challenge);

        Assert.StartsWith(starts, url, StringComparison.Ordinal);
    }

    // A borrowed client resolves `//host` against its BaseAddress, and a login there stays out too.
    [Theory]
    [InlineData("//user:SECRET@origin.test")]
    [InlineData(@"\\user:SECRET@origin.test")]
    public void ALoginBeforeABorrowedClientsHostStaysOutOfTheAuthorizationUrl(string baseUrl)
    {
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage()))
        {
            BaseAddress = new Uri("http://origin.test/"),
        };
        using var client = new InternetDataClient(http, new InternetDataClientOptions { BaseUrl = baseUrl });

        var url = client.Oauth.AuthorizationUrl("id", "http://127.0.0.1/callback", client.Oauth.CreatePkce().Challenge);

        Assert.StartsWith("//origin.test/oauth/authorize?", url, StringComparison.Ordinal);
    }

    // A relative one is the borrowed client's to resolve, but not with a fragment in it.
    [Fact]
    public void ABorrowedClientsRelativeOneWithAFragmentIsRefused()
    {
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage()))
        {
            BaseAddress = new Uri("http://origin.test/"),
        };

        Assert.Throws<ArgumentException>(
            () => new InternetDataClient(http, new InternetDataClientOptions { BaseUrl = "/prefix#top" }));
    }

    // The apex is another host, so a login for the API host neither keeps OAuth on the API host nor
    // goes on to the apex.
    [Theory]
    [InlineData("https://user:SECRET@api.internetdata.io", "https://internetdata.io")]
    [InlineData("https://SECRET@API-qa.example.test/", "https://qa.example.test")]
    public async Task OauthBehindALoginIsStillAskedOfTheApex(string baseUrl, string apex)
    {
        var seen = new List<Uri>();
        var handler = new StubHandler(request =>
        {
            seen.Add(request.RequestUri!);
            return StubHandler.Json(new Route("""{"issuer":"i","authorization_endpoint":"a","token_endpoint":"t"}"""));
        });
        using var client = Stub.Client(handler, new InternetDataClientOptions { BaseUrl = baseUrl });

        await client.Oauth.MetadataAsync();

        Assert.Equal(apex + "/.well-known/oauth-authorization-server", Assert.Single(seen).AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost:8080")]
    [InlineData("https://[bad")]
    [InlineData("https://origin.test?x=1")]
    public void ABorrowedClientIsRefusedOneItCannotSendEither(string baseUrl)
    {
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage()));

        Assert.Throws<ArgumentException>(
            () => new InternetDataClient(http, new InternetDataClientOptions { BaseUrl = baseUrl }));
    }

    // A login in the base URL beside an API key: every API request carries the key, once, and the
    // login is never sent in its place. Read off the wire, past .NET's own transport.
    [Fact]
    public async Task AnApiKeyIsSentOnceAndALoginInTheBaseUrlNeverReplacesIt()
    {
        using var origin = new Recorder(Stub.LookupBody("8.8.8.8"));
        using var client = new InternetDataClient(new InternetDataClientOptions
        {
            ApiKey = "k",
            BaseUrl = $"http://user:pass@{origin.Authority}",
            Retries = 0,
        });

        await client.LookupAsync("8.8.8.8");
        await client.LookupBatchAsync(["1.1.1.1", "9.9.9.9"]);
        await client.Database.ListAsync();
        await client.Database.DownloadUrlAsync("bogon_ip_v1", DatabaseFormat.Csvgz);

        Assert.Equal(4, origin.Requests.Count);
        Assert.All(origin.Requests, sent => Assert.Equal(["Authorization: Bearer k"], sent));
    }

    // A local HTTP server that keeps each request's Authorization lines as they arrived.
    private sealed class Recorder : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly List<string[]> requests = [];
        private readonly string lookup;

        internal Recorder(string lookup)
        {
            this.lookup = lookup;
            listener.Start();
            _ = ServeAsync();
        }

        internal string Authority => $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";

        internal IReadOnlyList<string[]> Requests
        {
            get
            {
                lock (requests)
                {
                    return requests.ToArray();
                }
            }
        }

        public void Dispose() => listener.Stop();

        private async Task ServeAsync()
        {
            while (true)
            {
                using var connection = await listener.AcceptTcpClientAsync();
                var stream = connection.GetStream();
                var reader = new StreamReader(stream, Encoding.Latin1);
                var line = await reader.ReadLineAsync() ?? "";
                var sent = new List<string>();
                var length = 0;
                for (var header = await reader.ReadLineAsync(); !string.IsNullOrEmpty(header); header = await reader.ReadLineAsync())
                {
                    if (header.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                    {
                        sent.Add(header);
                    }
                    if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    {
                        length = int.Parse(header.AsSpan("Content-Length:".Length), CultureInfo.InvariantCulture);
                    }
                }
                // A read into an empty buffer waits for data a GET never sends.
                if (length > 0)
                {
                    await reader.ReadBlockAsync(new char[length]);
                }
                lock (requests)
                {
                    requests.Add(sent.ToArray());
                }
                var answer = line.Contains("/database/download", StringComparison.Ordinal)
                    ? "HTTP/1.1 302 Found\r\nLocation: http://storage.test/x\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"
                    : Ok(line.Contains("/database/list", StringComparison.Ordinal) ? "{\"databases\":[]}"
                        : line.StartsWith("POST", StringComparison.Ordinal) ? "{\"results\":{},\"errors\":{}}" : lookup);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(answer));
            }
        }

        private static string Ok(string body)
            => "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\n"
                + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";
    }
}
