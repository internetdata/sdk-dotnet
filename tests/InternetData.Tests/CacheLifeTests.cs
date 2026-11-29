using System.Text.Json.Nodes;

using Microsoft.Extensions.Internal;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// How long an answer stays cached: the client's TTL, except an answer past a free key's full answers
/// or the overage cap, which a new day or a raised cap ends, so it stays a minute at most, or the TTL
/// where that is shorter, and each hit raises again. The cache's clock is moved rather than waited
/// on, so each row pins the expiry to the instant: still cached a millisecond before it, asked again
/// at it.
/// </summary>
public class CacheLifeTests
{
    private const string Ip = "8.8.8.8";

    // The flag the answer carries (none for neither), its value, the client's TTL and how long the
    // answer must stay cached, all in seconds.
    public static TheoryData<string?, bool, int, int> Lives() => new()
    {
        { "cap_reached", true, 3600, 60 },
        { "cap_reached", true, 30, 30 },
        { "cap_reached", false, 3600, 3600 },
        { null, false, 3600, 3600 },
        { null, false, 30, 30 },
    };

    [Theory]
    [MemberData(nameof(Lives))]
    public async Task ALookupsAnswerStaysCachedForItsLife(string? flag, bool value, int ttl, int life)
    {
        var clock = new MovableClock();
        var handler = StubHandler.Lookups(Stub.Route(Ip, Body(flag, value)));
        using var client = Client(handler, clock, ttl);

        await Ask(client, value);
        clock.UtcNow += TimeSpan.FromSeconds(life) - TimeSpan.FromMilliseconds(1);
        await Ask(client, value);
        Assert.Single(handler.Calls);

        clock.UtcNow += TimeSpan.FromMilliseconds(1);
        await Ask(client, value);
        Assert.Equal(new[] { "/" + Ip, "/" + Ip }, handler.Calls);
    }

    [Theory]
    [MemberData(nameof(Lives))]
    public async Task ABatchEntryStaysCachedForItsLife(string? flag, bool value, int ttl, int life)
    {
        var clock = new MovableClock();
        var handler = StubHandler.Lookups(Stub.Route(Ip, Body(flag, value)));
        using var client = Client(handler, clock, ttl);

        var first = await client.LookupBatchAsync(new[] { Ip });
        Assert.Equal(!value, first[Ip].IsSuccess);
        clock.UtcNow += TimeSpan.FromSeconds(life) - TimeSpan.FromMilliseconds(1);
        await Ask(client, value);
        Assert.Equal(new[] { "/batch" }, handler.Calls);

        clock.UtcNow += TimeSpan.FromMilliseconds(1);
        await Ask(client, value);
        Assert.Equal(new[] { "/batch", "/" + Ip }, handler.Calls);
    }

    // A capped answer raises on every call, from the cache too: this asks and reads the raise.
    private static async Task Ask(InternetDataClient client, bool capped)
    {
        if (capped)
        {
            await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
            return;
        }
        await client.LookupAsync(Ip);
    }

    // The corpus's free answer with neither flag, then the one under test set.
    private static string Body(string? flag, bool value)
    {
        var body = JsonNode.Parse(Stub.LookupBody(Ip))!.AsObject();
        body.Remove("cap_reached");
        if (flag is not null)
        {
            body[flag] = value;
        }
        return body.ToJsonString();
    }

    private static InternetDataClient Client(StubHandler handler, MovableClock clock, int ttl)
        => Stub.Client(handler, new InternetDataClientOptions
        {
            CacheTtl = TimeSpan.FromSeconds(ttl),
            CacheClock = clock,
        });

    private sealed class MovableClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
    }
}
