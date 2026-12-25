using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A caller's text too long for a URL is this library's own <c>bad_request</c>, with nothing sent, on
/// every runtime: .NET 8 cannot build a URL past 65,519 characters, where .NET 10 builds any length.
/// </summary>
public class TooLongTests : IDisposable
{
    private const int LongestUrl = 65_519;
    private const string Before = "https://api.internetdata.io/8.8.8.8?user_agent=";

    // Past 65,519 characters once escaped, a space, a letter and an emoji taking 3, 1 and 12 each.
    private static readonly string Spaces = new(' ', 22_000);
    private static readonly string Letters = new('a', 70_000);
    private static readonly string Emoji = string.Concat(Enumerable.Repeat("\U0001F600", 6_000));

    private readonly StubHandler handler = new(_ => StubHandler.Json(new Route(Stub.LookupBody("8.8.8.8"))));
    private readonly InternetDataClient client;
    private readonly string path = Path.Combine(Path.GetTempPath(), "too-long-" + Guid.NewGuid().ToString("N"));

    public TooLongTests() => client = Stub.Client(handler, new InternetDataClientOptions { Retries = 2 });

    public void Dispose() => client.Dispose();

    public static TheoryData<string> Agents() => new() { Spaces, Letters, Emoji };

    [Theory]
    [MemberData(nameof(Agents), DisableDiscoveryEnumeration = true)]
    public async Task AUserAgentTooLongForAUrlIsABadRequestAndNothingIsSent(string agent)
    {
        var options = new LookupOptions { UserAgent = agent };

        await Refused("user agent", agent, () => client.LookupAsync("8.8.8.8", options));
        await Refused("user agent", agent, () => client.MyIpAsync(options));
    }

    [Fact]
    public async Task ADomainTooLongForAUrlIsABadRequestAndNothingIsSent()
    {
        foreach (var domain in new[] { new string('é', 30_000), Letters })
        {
            await Refused("domain", domain, () => client.LookupDomainAsync(domain));
        }
    }

    [Fact]
    public async Task ADatabaseIdOrBuildTooLongForAUrlIsABadRequestAndNothingIsSent()
    {
        var database = client.Database;
        var format = DatabaseFormat.Mmdb;
        var calls = new Func<Task>[]
        {
            () => database.MetadataAsync(Spaces),
            () => database.ChecksumsAsync(Spaces, format),
            () => database.DownloadUrlAsync(Spaces, format),
            () => database.DownloadUrlAsync("cdn_ip_v1", format, Spaces),
            () => database.DownloadAsync("cdn_ip_v1", format, path, Spaces),
            () => database.DownloadBytesAsync("cdn_ip_v1", format, Spaces),
        };

        foreach (var call in calls)
        {
            await Refused("database ID or build", Spaces, call);
        }
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".part"));
    }

    [Fact]
    public async Task AnAddressTooLongIsRefusedAsNoAddressAndAnAsnCallTakesNoAgentOfAnyLength()
    {
        foreach (var address in new[] { new string('1', 70_000), "2001:4860::8888%" + new string('é', 30_000) })
        {
            var refused = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(address));
            Assert.Equal(ErrorKind.BadRequest, refused.Kind);
        }
        var asn = await Assert.ThrowsAsync<InternetDataException>(
            () => client.LookupAsnAsync(15169, new LookupOptions { UserAgent = Letters }));
        Assert.Equal(ErrorKind.BadRequest, asn.Kind);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task TheLongestUrlEveryRuntimeBuildsIsSentWholeAndOneCharacterMoreIsNot()
    {
        var agent = new string('a', LongestUrl - Before.Length);

        await client.LookupAsync("8.8.8.8", new LookupOptions { UserAgent = agent });
        var sent = Assert.Single(handler.Calls);
        Assert.Equal("/8.8.8.8?user_agent=" + agent, sent);

        var refused = await Assert.ThrowsAsync<InternetDataException>(
            () => client.LookupAsync("8.8.8.8", new LookupOptions { UserAgent = agent + "a" }));
        Assert.Equal(ErrorKind.BadRequest, refused.Kind);
        Assert.Single(handler.Calls);
    }

    // The message names what is too long and never repeats it.
    private async Task Refused(string what, string value, Func<Task> call)
    {
        var refused = await Assert.ThrowsAsync<InternetDataException>(call);

        Assert.Equal(ErrorKind.BadRequest, refused.Kind);
        Assert.False(refused.Retryable);
        Assert.Null(refused.StatusCode);
        Assert.Equal($"the {what} is too long to send", refused.Message);
        Assert.DoesNotContain(value[..20], refused.ToString(), StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }
}
