using System.Text.Json.Nodes;

using Microsoft.Extensions.Internal;

using Xunit;

// The deprecated member is what these tests are about, until the major that drops it.
#pragma warning disable CS0618

namespace InternetData.Tests;

/// <summary>
/// An answer whose <c>cap_reached</c> is true raises <c>quota_exceeded</c>, never retried, with the
/// answer as its result. The corpus pins each call's raise (<c>ConformanceTests</c>); this holds what it
/// cannot: the calls the corpus does not name, the cache's minute, and callers sharing one request.
/// </summary>
public class CappedAnswerTests
{
    private const string Ip = "8.8.8.8";

    [Fact]
    public async Task AMyIpAnswerWithTheBasicsRaisesEachTimeAndIsNeverCached()
    {
        var handler = StubHandler.Always(new Route(GateHandler.CappedBody(Ip)));
        using var client = Stub.Client(handler);

        for (var turn = 0; turn < 2; turn++)
        {
            var error = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.MyIpAsync());

            Assert.Equal(ErrorKind.QuotaExceeded, error.Kind);
            Assert.False(error.Retryable);
            Assert.Equal(200, error.StatusCode);
            Assert.Equal(Ip, error.Result.Ip);
            Assert.True(error.Result.CapReached);
        }

        // Asked twice, once each: the default retries are 2, so a retry would count here.
        Assert.Equal(2, handler.Calls.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task ACappedLookupIsNeverRetriedWhateverTheRetriesAre(int retries)
    {
        var handler = StubHandler.Always(new Route(GateHandler.CappedBody(Ip)));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = retries, CacheEnabled = false });

        await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
        await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(
            Ip, new LookupOptions { Retries = 3 }));

        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task TheErrorsAnswerIsTheCappedOneAndItsMessageNamesNoFigureOrPlan()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(GateHandler.CappedBody(Ip))));

        var error = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));

        Assert.Equal(
            "this organization's quota is used up; this answer has the basics",
            error.Message);
        Assert.Equal("AT", error.Result.Location.Country);
        Assert.Null(error.Result.IsVpn);
        Assert.Null(error.Result.Company);
        Assert.IsAssignableFrom<InternetDataException>(error);
    }

    // A reset quota or a raised cap ends it: a minute on, the client asks again and reads the full answer.
    [Fact]
    public async Task ACappedAnswerIsAskedAgainAfterItsMinuteAndTheFullAnswerThenReturns()
    {
        var clock = new MovableClock();
        var capped = true;
        var handler = new StubHandler(_ => StubHandler.Json(new Route(
            capped ? GateHandler.CappedBody(Ip) : Stub.LookupBody(Ip, isVpn: false))));
        using var client = Stub.Client(handler, new InternetDataClientOptions { CacheClock = clock });

        await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
        clock.UtcNow += TimeSpan.FromSeconds(60) - TimeSpan.FromMilliseconds(1);
        await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
        Assert.Single(handler.Calls);

        capped = false;
        clock.UtcNow += TimeSpan.FromMilliseconds(1);
        var full = await client.LookupAsync(Ip);

        Assert.Equal(2, handler.Calls.Count);
        Assert.Equal(false, full.IsVpn);
        // Cached as an ordinary answer from here: no raise, no second request.
        Assert.Equal(Ip, (await client.LookupAsync(Ip)).Ip);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task AnAnswerThatSaysCapReachedFalseOrNothingReturns()
    {
        foreach (var flag in new JsonNode?[] { false, null })
        {
            var body = JsonNode.Parse(Stub.LookupBody(Ip))!.AsObject();
            if (flag is not null)
            {
                body["cap_reached"] = flag;
            }
            using var client = Stub.Client(StubHandler.Always(new Route(body.ToJsonString())));

            var result = await client.LookupAsync(Ip);

            Assert.Equal(Ip, result.Ip);
            Assert.Equal(flag is null ? null : false, result.CapReached);
        }
    }

    [Fact]
    public async Task ABogonNeverRaises()
    {
        var handler = StubHandler.Always(new Route(GateHandler.CappedBody(Ip)));
        using var client = Stub.Client(handler);

        var result = await client.LookupAsync("10.0.0.7");

        Assert.True(result.IsBogon);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task EveryConcurrentCallerOfACappedAddressRaisesOnOneRequest()
    {
        var origin = new GateHandler { Capped = true };
        using var client = Stub.Client(origin);

        var lookups = Enumerable.Range(0, 10).Select(_ => client.LookupAsync(Ip)).ToArray();
        await origin.ArrivedAsync(1);
        origin.Release();

        foreach (var lookup in lookups)
        {
            var error = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => lookup);
            Assert.Equal(Ip, error.Result.Ip);
        }
        Assert.Equal(new[] { "/" + Ip }, origin.Calls);
    }

    [Fact]
    public async Task ABatchAwaitingACappedLookupGetsThatEntrysError()
    {
        var origin = new GateHandler { Capped = true };
        using var client = Stub.Client(origin);

        var lookup = client.LookupAsync(Ip);
        await origin.ArrivedAsync(1);
        var batch = client.LookupBatchAsync(new[] { Ip, "1.1.1.1" });
        await origin.ArrivedAsync(2);
        origin.Release();
        await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => lookup);
        var got = await batch;

        foreach (var ip in new[] { Ip, "1.1.1.1" })
        {
            var error = Assert.IsType<CappedAnswerException<Result>>(got[ip].Error);
            Assert.Equal(ip, error.Result.Ip);
        }
        Assert.Equal(new[] { "/" + Ip, "/batch" }, origin.Calls);
    }

    [Fact]
    public async Task ALookupAwaitingACappedBatchRaisesWithTheEntrysAnswer()
    {
        var origin = new GateHandler { Capped = true };
        using var client = Stub.Client(origin);

        var batch = client.LookupBatchAsync(new[] { Ip, "1.1.1.1" });
        await origin.ArrivedAsync(1);
        var lookup = client.LookupAsync(Ip);
        origin.Release();
        var got = await batch;

        var error = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => lookup);
        Assert.Equal(Ip, error.Result.Ip);
        Assert.False(got[Ip].IsSuccess);
        Assert.Equal(new[] { "/batch" }, origin.Calls);
    }

    private sealed class MovableClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
    }
}
