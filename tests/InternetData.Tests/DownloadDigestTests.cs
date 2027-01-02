using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A call that transfers a file holds it against the SHA-256 the 302 carries: the corpus's
/// <c>downloadDigest</c>.
/// </summary>
public class DownloadDigestTests
{
    private const string Signature = "X-Amz-Signature=5ec2e7";
    private const string Link = "https://storage.test/blob?" + Signature;
    private const string Key = "key-9f31";

    private static readonly JsonElement Section = Corpus.Data.GetProperty("downloadDigest");

    public static TheoryData<string, string> Calls()
    {
        var data = new TheoryData<string, string>();
        foreach (var c in Section.GetProperty("cases").EnumerateArray())
        {
            foreach (var call in new[] { "path", "path of a build", "bytes", "bytes of a build", "chunked bytes" })
            {
                data.Add(c.GetProperty("name").GetString()!, call);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public async Task ATransferIsCheckedAgainstTheDigestOnTheRedirect(string name, string call)
    {
        var one = Section.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        var body = Encoding.UTF8.GetBytes(one.GetProperty("body").GetString()!);
        var headers = one.GetProperty("headers").EnumerateObject()
            .ToDictionary(h => h.Name, h => h.Value.GetString()!);
        var expect = one.GetProperty("expect");
        var old = Section.GetProperty("old").GetString()!;
        var handler = Served(body, headers, call.StartsWith("chunked", StringComparison.Ordinal));
        using var client = Stub.Client(handler, new InternetDataClientOptions { ApiKey = Key, Retries = 1 });
        var path = Path.Combine(TempDir(), "database.csv.gz");
        await File.WriteAllTextAsync(path, old);
        var build = call.EndsWith("of a build", StringComparison.Ordinal) ? "20261105.0t53s5" : null;
        var toPath = call.StartsWith("path", StringComparison.Ordinal);
        byte[]? bytes = null;

        var failure = await Record.ExceptionAsync(async () =>
        {
            if (toPath)
            {
                var written = await client.Database.DownloadAsync("bogon_ip_v1", DatabaseFormat.Csvgz, path, build);
                Assert.Equal(body.Length, written);
            }
            else
            {
                bytes = await client.Database.DownloadBytesAsync("bogon_ip_v1", DatabaseFormat.Csvgz, build);
            }
        });

        var transfers = handler.Calls.Count(c => c.StartsWith("/blob", StringComparison.Ordinal));
        var links = handler.Calls.Count - transfers;
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
        if (expect.GetProperty("saved").GetBoolean())
        {
            Assert.Null(failure);
            Assert.Equal(1, transfers);
            Assert.Equal(body, toPath ? await File.ReadAllBytesAsync(path) : bytes);
            return;
        }
        var error = Assert.IsType<InternetDataException>(failure);
        Assert.Equal(old, await File.ReadAllTextAsync(path));
        Assert.Equal(expect.GetProperty("transfers").GetInt32(), transfers);
        Assert.Equal(expect.GetProperty("retryable").GetBoolean(), error.Retryable);
        Assert.DoesNotContain("5ec2e7", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Key, error.ToString(), StringComparison.Ordinal);
        if (expect.GetProperty("kind").GetString() == "network")
        {
            Assert.Equal(ErrorKind.Network, error.Kind);
            Assert.Equal(1, links);
            Assert.Contains(headers.Values.Single(), error.Message, StringComparison.Ordinal);
            Assert.Contains(Digest(body), error.Message, StringComparison.Ordinal);
            return;
        }
        Assert.Equal(ErrorKind.ServerError, error.Kind);
        Assert.Equal(expect.GetProperty("status").GetInt32(), error.StatusCode);
        Assert.Contains("the API sent no SHA-256 for the file", error.Message, StringComparison.Ordinal);
        Assert.Contains("not downloaded", error.Message, StringComparison.Ordinal);
        // The link is asked again under the client's retries, as for a redirect with no Location.
        Assert.Equal(2, links);
        // The call for the link alone needs no digest.
        Assert.Equal(Link, await client.Database.DownloadUrlAsync("bogon_ip_v1", DatabaseFormat.Csvgz));
    }

    // Through 4.10.1 both wrote `<path>.part`, so the second failed on the first's open file.
    [Fact]
    public async Task TwoDownloadsToOnePathBothLeaveAWholeFile()
    {
        var body = new byte[200_000];
        new Random(20270102).NextBytes(body);
        using var held = new CountdownEvent(2);
        var handler = new StubHandler(request => request.RequestUri!.Host != "storage.test"
            ? Redirect(new Dictionary<string, string> { ["X-InternetData-SHA256"] = Digest(body) })
            : new HttpResponseMessage { Content = new StreamContent(new Gated(body, held)) });
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 });
        var path = Path.Combine(TempDir(), "database.csv.gz");

        await Task.WhenAll(
            Task.Run(() => client.Database.DownloadAsync("bogon_ip_v1", DatabaseFormat.Csvgz, path)),
            Task.Run(() => client.Database.DownloadAsync("bogon_ip_v1", DatabaseFormat.Csvgz, path)));

        Assert.Equal(body, await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    // A file of the caller's named as the old partial one was is theirs to keep.
    [Fact]
    public async Task AFileNamedLikeAPartialOneIsLeftAlone()
    {
        var body = new byte[] { 1, 2, 3 };
        var handler = Served(body, new Dictionary<string, string> { ["X-InternetData-SHA256"] = Digest(body) }, false);
        using var client = Stub.Client(handler);
        var path = Path.Combine(TempDir(), "database.csv.gz");
        await File.WriteAllTextAsync(path + ".part", "mine");

        await client.Database.DownloadAsync("bogon_ip_v1", DatabaseFormat.Csvgz, path);

        Assert.Equal("mine", await File.ReadAllTextAsync(path + ".part"));
    }

    private static StubHandler Served(byte[] body, Dictionary<string, string> headers, bool chunked)
        => new(request =>
        {
            if (request.RequestUri!.Host != "storage.test")
            {
                return Redirect(headers);
            }
            HttpContent content = chunked
                ? new StreamContent(new Unseekable(body))
                : new ByteArrayContent(body);
            return new HttpResponseMessage { Content = content };
        });

    private static HttpResponseMessage Redirect(Dictionary<string, string> headers)
        => StubHandler.Json(new Route("", 302, new Dictionary<string, string>(headers) { ["Location"] = Link }));

    private static string Digest(byte[] body) => Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();

    private static string TempDir()
        => Directory.CreateTempSubdirectory("internetdata-digest-").FullName;

    // A body with no length to declare.
    private sealed class Unseekable(byte[] body) : MemoryStream(body)
    {
        public override bool CanSeek => false;
    }

    // Holds each body until both transfers have one open, so the two writes overlap.
    private sealed class Gated(byte[] body, CountdownEvent both) : MemoryStream(body)
    {
        private bool waited;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!waited)
            {
                waited = true;
                both.Signal();
                await Task.Run(() => both.Wait(TimeSpan.FromSeconds(10)), cancellationToken);
            }
            return await base.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
