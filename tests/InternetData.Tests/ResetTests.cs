using System.Net;
using System.Net.Sockets;
using System.Text;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A connection reset part way through a body, which .NET raises as the socket's plain
/// <see cref="IOException"/> rather than as one of <c>HttpClient</c>'s own.
/// </summary>
public class ResetTests
{
    private const string Ip = "45.83.91.1";

    private static InternetDataClient Client(ResettingOrigin origin) => new(new InternetDataClientOptions
    {
        BaseUrl = origin.BaseUrl,
        ApiKey = "k",
        CacheEnabled = false,
        Retries = 1,
    });

    [Theory]
    [InlineData("lookup", 200)]
    [InlineData("lookup", 400)]
    [InlineData("lookup", 500)]
    [InlineData("lookup", 502)]
    [InlineData("my ip", 200)]
    [InlineData("asn", 200)]
    [InlineData("domain", 200)]
    [InlineData("entitlement", 401)]
    [InlineData("list", 200)]
    [InlineData("metadata", 200)]
    [InlineData("checksums", 200)]
    [InlineData("downloads", 200)]
    [InlineData("download link", 302)]
    [InlineData("download link", 403)]
    [InlineData("oauth metadata", 200)]
    [InlineData("oauth metadata", 400)]
    public async Task AResetWhileAnAnswerIsReadIsARetriedNetworkError(string call, int status)
    {
        using var origin = new ResettingOrigin(status);
        using var client = Client(origin);
        var cancel = TestContext.Current.CancellationToken;

        var error = await Assert.ThrowsAsync<InternetDataException>(() => call switch
        {
            "lookup" => client.LookupAsync(Ip, cancel),
            "my ip" => client.MyIpAsync(cancel),
            "asn" => client.LookupAsnAsync(15169, cancel),
            "domain" => client.LookupDomainAsync("example.com", cancel),
            "entitlement" => client.MyEntitlementAsync(cancel),
            "list" => client.Database.ListAsync(cancel),
            "metadata" => client.Database.MetadataAsync("bogon_asn_v1", cancel),
            "checksums" => client.Database.ChecksumsAsync("bogon_asn_v1", DatabaseFormat.Csvgz, cancel),
            "downloads" => client.Database.DownloadsAsync(null, cancel),
            "download link" => client.Database.DownloadUrlAsync("bogon_asn_v1", DatabaseFormat.Csvgz, cancel),
            "oauth metadata" => client.Oauth.MetadataAsync(cancel),
            _ => throw new ArgumentOutOfRangeException(nameof(call), call, null),
        });

        Assert.Equal(ErrorKind.Network, error.Kind);
        Assert.Equal(2, origin.Requests);
    }

    [Fact]
    public async Task AResetWhileABatchIsReadFailsItsAddressesAsNetwork()
    {
        using var origin = new ResettingOrigin(200);
        using var client = Client(origin);

        var answers = await client.LookupBatchAsync([Ip, "1.1.1.1"], TestContext.Current.CancellationToken);

        Assert.All(answers.Values, answer => Assert.Equal(ErrorKind.Network, answer.Error?.Kind));
        Assert.Equal(2, answers.Count);
        Assert.Equal(2, origin.Requests);
    }

    [Fact]
    public async Task TheMiddlewareLetsAVisitorThroughWhenTheAnswerIsReset()
    {
        using var origin = new ResettingOrigin(200);
        using var client = Client(origin);
        var core = new Core<string>(
            new MiddlewareOptions<string> { Client = client, OnWarn = _ => { } }, ip => ip);

        var lookup = await core.EvaluateAsync(Ip);

        Assert.False(lookup!.Blocked);
        Assert.Equal(ErrorKind.Network, lookup.Error?.Kind);
    }

    // A transfer cut off is a Network error, so a full disk never reads as one: the file is asked
    // for once, and nothing is left behind.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AResetWhileAFileIsTransferredIsANetworkError(bool toPath)
    {
        using var origin = new ResettingOrigin(200, redirects: true);
        using var client = Client(origin);
        var cancel = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "database.csv.gz");

            var error = await Assert.ThrowsAsync<InternetDataException>(() => toPath
                ? client.Database.DownloadAsync("bogon_asn_v1", DatabaseFormat.Csvgz, path, cancel)
                : client.Database.DownloadBytesAsync("bogon_asn_v1", DatabaseFormat.Csvgz, cancel));

            Assert.Equal(ErrorKind.Network, error.Kind);
            Assert.IsAssignableFrom<IOException>(error.InnerException);

            Assert.Empty(folder.GetFiles());
            // The link, then the file.
            Assert.Equal(2, origin.Requests);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // Answers every request with a head promising more than it sends, then resets the connection.
    // With redirects, the first request is answered whole, as the download link is.
    private sealed class ResettingOrigin : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stopped = new();
        private readonly int status;
        private readonly bool redirects;
        private int requests;

        internal ResettingOrigin(int status, bool redirects = false)
        {
            this.status = status;
            this.redirects = redirects;
            listener.Start();
            BaseUrl = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
            _ = Task.Run(ServeAsync);
        }

        internal string BaseUrl { get; }

        internal int Requests => Volatile.Read(ref requests);

        public void Dispose()
        {
            stopped.Cancel();
            listener.Stop();
        }

        // Of no file: every transfer here is cut off before it could be compared.
        private static readonly string Digest = $"X-InternetData-SHA256: {new string('0', 64)}\r\n";

        private async Task ServeAsync()
        {
            while (true)
            {
                using var socket = await listener.AcceptSocketAsync(stopped.Token);
                await ReadRequestAsync(socket);
                if (Interlocked.Increment(ref requests) == 1 && redirects)
                {
                    await SendAsync(socket, $"HTTP/1.1 302 Found\r\nLocation: {BaseUrl}/file\r\n{Digest}"
                        + "Content-Length: 0\r\nConnection: close\r\n\r\n");
                    continue;
                }
                var location = status == 302 ? $"Location: {BaseUrl}/file\r\n{Digest}" : "";
                await SendAsync(socket, $"HTTP/1.1 {status} Answer\r\nContent-Type: application/json\r\n"
                    + location + "Content-Length: 100\r\n\r\n{\"ip\":\"45.83.91.1\",");
                // Long enough for the client to have read what came, so the reset lands mid-body.
                await Task.Delay(200, stopped.Token);
                socket.LingerState = new LingerOption(true, 0);
            }
        }

        private async Task SendAsync(Socket socket, string text)
            => await socket.SendAsync(Encoding.ASCII.GetBytes(text), SocketFlags.None, stopped.Token);

        // The head, then as much body as it declares, so a POST has arrived whole before the reset.
        private async Task ReadRequestAsync(Socket socket)
        {
            var request = new byte[8192];
            var got = 0;
            while (true)
            {
                var read = await socket.ReceiveAsync(request.AsMemory(got), SocketFlags.None, stopped.Token);
                if (read == 0)
                {
                    return;
                }
                got += read;
                var text = Encoding.ASCII.GetString(request, 0, got);
                var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0)
                {
                    continue;
                }
                var length = text[..end].Split("\r\n")
                    .Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    .Select(line => int.Parse(line["Content-Length:".Length..].Trim()))
                    .FirstOrDefault();
                if (got >= end + 4 + length)
                {
                    return;
                }
            }
        }
    }
}
