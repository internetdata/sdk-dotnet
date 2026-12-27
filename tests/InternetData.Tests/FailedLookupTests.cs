using System.Text.Json;

using Microsoft.Extensions.Internal;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The corpus's <c>failedLookups</c> and <c>noKey</c>: what a site that fails open, or one with no
/// key, is told.
/// </summary>
public class FailedLookupTests
{
    private const string Ip = "146.70.116.130";

    private static readonly JsonElement Middleware = Corpus.Data.GetProperty("middleware");

    private sealed class MovableClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);
    }

    private static Condition Vpn() => new() { ["is_vpn"] = true };

    public static TheoryData<string, bool> FailedCases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var c in Middleware.GetProperty("failedLookups").GetProperty("cases").EnumerateArray())
        {
            data.Add(c.GetProperty("name").GetString()!, false);
            data.Add(c.GetProperty("name").GetString()!, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(FailedCases))]
    public async Task AFailedLookupIsSaidOnceAMinute(string name, bool failClosed)
    {
        var failed = Middleware.GetProperty("failedLookups");
        var c = failed.GetProperty("cases").EnumerateArray()
            .Single(one => one.GetProperty("name").GetString() == name);
        var headers = c.GetProperty("headers").EnumerateObject()
            .ToDictionary(h => h.Name, h => h.Value.GetString()!);
        var route = new Route(c.GetProperty("body").GetRawText(), c.GetProperty("status").GetInt32(), headers);
        var errors = new List<string>();
        var warnings = new List<string>();
        var clock = new MovableClock();
        var core = new Core<string>(
            new MiddlewareOptions<string>
            {
                Client = Stub.Client(
                    new StubHandler(_ => StubHandler.Json(route)),
                    new InternetDataClientOptions { CacheEnabled = false, Retries = 0 }),
                BlockCondition = [Vpn()],
                FailClosed = failClosed,
                OnError = errors.Add,
                OnWarn = warnings.Add,
            },
            request => request,
            clock);

        for (var i = 0; i < 3; i++)
        {
            var lookup = await core.EvaluateAsync(Ip);
            var expect = failed.GetProperty("expect").GetProperty(failClosed ? "failClosed" : "failOpen");
            Assert.Equal(!expect.GetProperty("passes").GetBoolean(), lookup!.Blocked);
            Assert.Null(lookup.Result);
        }

        var log = c.GetProperty("log");
        if (log.ValueKind == JsonValueKind.Null)
        {
            Assert.Empty(errors);
            Assert.Empty(warnings);
            return;
        }
        var isError = log.GetProperty("level").GetString() == "error";
        var said = isError ? errors : warnings;
        Assert.Empty(isError ? warnings : errors);
        var line = Assert.Single(said);
        var kind = log.GetProperty("names").GetString()!;
        var became = failClosed ? "refused" : "let through";
        var status = c.GetProperty("status").GetInt32();
        Assert.Equal((isError, status) switch
        {
            (true, 404) => $"a lookup raised {kind}: the API answered 404, which it never does for an address, "
                + $"so requests are not being checked. This one was {became}, with nothing attached. Check the "
                + "base URL (logged at most once a minute).",
            (true, _) => $"a lookup raised {kind}: the API refused this API key, so requests are not being "
                + $"checked. This one was {became}, with nothing attached. Set a key that works (logged at most "
                + "once a minute).",
            _ => $"a lookup raised {kind}, so this request was {became} without being checked (logged at most "
                + "once a minute).",
        }, line);

        clock.UtcNow += TimeSpan.FromSeconds(log.GetProperty("atMostPerSeconds").GetInt32() - 1);
        await core.EvaluateAsync(Ip);
        Assert.Single(said);
        clock.UtcNow += TimeSpan.FromSeconds(1);
        await core.EvaluateAsync(Ip);
        Assert.Equal(2, said.Count);
    }

    // A zoned address is sent with its zone, free text a visitor may write, so its 404 is said
    // nowhere and does not spend the minute of the line a wrong base URL raises.
    [Fact]
    public async Task A404ToAZonedAddressIsSaidNowhere()
    {
        const string Address = "2606:4700:4700::1111";
        var errors = new List<string>();
        var warnings = new List<string>();
        var core = new Core<string>(
            new MiddlewareOptions<string>
            {
                Client = Stub.Client(
                    StubHandler.Always(new Route("""{"error":"not found"}""", 404)),
                    new InternetDataClientOptions { CacheEnabled = false, Retries = 0 }),
                BlockCondition = [Vpn()],
                OnError = errors.Add,
                OnWarn = warnings.Add,
            },
            request => request);

        var zoned = await core.EvaluateAsync(Address + "%x/y");

        Assert.False(zoned!.Blocked);
        Assert.Equal(404, Assert.IsType<InternetDataException>(zoned.Error).StatusCode);
        Assert.Empty(errors);
        Assert.Empty(warnings);

        await core.EvaluateAsync(Address);

        Assert.Single(errors);
        Assert.Empty(warnings);
    }

    [Fact]
    public void AMiddlewareWithNoKeyWarnsOnceWhenItIsBuilt()
    {
        var noKey = Middleware.GetProperty("noKey");
        foreach (var key in noKey.GetProperty("keys").EnumerateArray())
        {
            var warnings = new List<string>();
            _ = new Core<string>(
                new MiddlewareOptions<string> { ApiKey = key.GetString(), OnWarn = warnings.Add },
                request => request);

            Assert.Equal(noKey.GetProperty("warnings").GetInt32(), warnings.Count);
            Assert.Contains(noKey.GetProperty("names").GetString()!, warnings[0], StringComparison.Ordinal);
        }

        var said = new List<string>();
        _ = new Core<string>(
            new MiddlewareOptions<string> { ApiKey = "k", OnWarn = said.Add }, request => request);
        _ = new Core<string>(
            new MiddlewareOptions<string> { Client = new InternetDataClient(), OnWarn = said.Add },
            request => request);
        Assert.Empty(said);
    }
}
