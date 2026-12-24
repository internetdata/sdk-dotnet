using System.Text.Json;
using System.Text.Json.Nodes;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

// The middleware half of the shared conformance corpus, plus the .NET-specific parts of it.
//
// The corpus is language-neutral JSON, so a bound arrives as an object with gte/gt/lte/lt keys and
// an any-of as an array. Rebuilding them into the .NET types here is what keeps the corpus
// readable by twelve languages instead of carrying one language's spelling.
public class MiddlewareTests
{
    private const string PublicIp = "45.83.91.1";
    private static readonly JsonElement Middleware = Corpus.Data.GetProperty("middleware");

    /// <summary>The least a framework can offer, so the core is exercised without one.</summary>
    private sealed record Req(Dictionary<string, string> Headers, string Ip)
    {
        internal static Req Of(string ip = "127.0.0.1", Dictionary<string, string>? headers = null)
            => new(headers ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), ip);
    }

    private static readonly Selectors<Req> Select = new(request => new RequestView(
        name => request.Headers.TryGetValue(name, out var value) ? value : null,
        () => request.Ip));

    private static Core<Req> CoreFor(MiddlewareOptions<Req> options)
        => new(options, Select.Default);

    private static InternetDataClient Serving(string ip, string body, int status = 200)
        => Stub.Client(StubHandler.Lookups(Stub.Route(ip, body, status)),
            new InternetDataClientOptions { CacheEnabled = false, Retries = 0 });

    [Fact]
    public async Task CorpusConditions()
    {
        foreach (var c in Middleware.GetProperty("conditions").EnumerateArray())
        {
            var why = $"{c.GetProperty("name").GetString()}: {c.GetProperty("why").GetString()}";
            var result = await ResultFor(c);
            var conditions = ToConditions(c.GetProperty("condition"));

            Assert.True(c.GetProperty("expect").GetProperty("blocked").GetBoolean()
                == Condition.Matches(conditions, result), $"{why} (blocked)");

            var missing = Condition.MissingMembers(conditions, result).OrderBy(m => m).ToList();
            var want = c.GetProperty("expect").GetProperty("missing").EnumerateArray()
                .Select(m => m.GetString()!).OrderBy(m => m).ToList();
            Assert.True(want.SequenceEqual(missing), $"{why} (got {string.Join(",", missing)})");
        }
    }

    [Fact]
    public void CorpusRefusesAConditionThatConstrainsNothing()
    {
        foreach (var c in Middleware.GetProperty("invalidConditions").EnumerateArray())
        {
            var why = $"{c.GetProperty("name").GetString()}: {c.GetProperty("why").GetString()}";
            var error = Assert.Throws<ArgumentException>(
                () => Condition.Validate(ToConditions(c.GetProperty("condition"))));
            Assert.Contains("constrains nothing", error.Message);
        }
    }

    [Fact]
    public async Task EnrichesWithoutBlockingWhenNoConditionIsConfigured()
    {
        var core = CoreFor(new MiddlewareOptions<Req>
        {
            Client = Serving(PublicIp, Stub.LookupBody(PublicIp, isVpn: true)),
            IpSelector = _ => PublicIp,
        });

        var lookup = await core.EvaluateAsync(Req.Of());

        Assert.NotNull(lookup);
        Assert.False(lookup!.Blocked);
        Assert.True(lookup.Result!.IsVpn);
        Assert.Equal("AT", lookup.Result.Location.Country);
        Assert.Equal(PublicIp, lookup.Ip);
    }

    // An upper bound is met by a zero, so only it tells an absent member from its zero value:
    // The free answer carries no latitude and no resproxy.
    [Fact]
    public async Task AnUpperBoundOnAMemberTheAnswerDoesNotCarryNeverMatches()
    {
        var result = await Serving(PublicIp, Stub.LookupBody(PublicIp)).LookupAsync(PublicIp);
        IReadOnlyList<Condition>[] conditions =
        {
            new[] { new Condition { ["location"] = new Condition { ["latitude"] = Bound.Lt(90) } } },
            new[] { new Condition { ["resproxy"] = new Condition { ["hits"] = Bound.Lte(7) } } },
            new[] { new Condition { ["is_hosting"] = new object[] { true, false } } },
        };

        foreach (var condition in conditions)
        {
            Assert.False(Condition.Matches(condition, result));
        }
    }

    // Every comparison with NaN is false, so Gte(NaN) held for every answer and blocked them all.
    [Fact]
    public void ABoundWithANaNLimitIsRefusedWhenBuilt()
    {
        Func<Bound>[] builds =
        {
            () => Bound.Gte(double.NaN),
            () => Bound.Gt(double.NaN),
            () => Bound.Lte(double.NaN),
            () => Bound.Lt(double.NaN),
            () => Bound.Gte(1).AndGte(double.NaN),
            () => Bound.Gte(1).AndGt(double.NaN),
            () => Bound.Gte(1).AndLte(double.NaN),
            () => Bound.Gte(1).AndLt(double.NaN),
        };

        foreach (var build in builds)
        {
            var refused = Assert.Throws<ArgumentException>(build);
            Assert.Contains("NaN", refused.Message);
        }
        Assert.True(Bound.Gte(double.NegativeInfinity).AndLt(double.PositiveInfinity).Matches(5));
    }

    [Fact]
    public async Task SkipClaimsTheRequest()
    {
        var core = CoreFor(new MiddlewareOptions<Req>
        {
            Client = Serving(PublicIp, Stub.LookupBody(PublicIp)),
            Skip = _ => true,
        });

        Assert.Null(await core.EvaluateAsync(Req.Of()));
    }

    [Fact]
    public async Task FailsOpenOnALookupErrorAndClosedOnlyWhenAsked()
    {
        var failing = Serving(PublicIp, """{"error":"boom"}""", 500);
        var opened = CoreFor(new MiddlewareOptions<Req>
        {
            Client = failing,
            IpSelector = _ => PublicIp,
            BlockCondition = new[] { new Condition { ["is_vpn"] = true } },
        });

        var lookup = await opened.EvaluateAsync(Req.Of());
        Assert.False(lookup!.Blocked);
        Assert.NotNull(lookup.Error);
        Assert.Null(lookup.Result);

        var closed = CoreFor(new MiddlewareOptions<Req>
        {
            Client = failing,
            IpSelector = _ => PublicIp,
            BlockCondition = new[] { new Condition { ["is_vpn"] = true } },
            FailClosed = true,
        });
        Assert.True((await closed.EvaluateAsync(Req.Of()))!.Blocked);
    }

    // The corpus's capped case: a capped lookup is a failed one. Nothing is attached, the request
    // fails open (a failClosed middleware refuses it), and one error-level log names quota_exceeded
    // per 60 seconds however many requests fail open. Asked through a client with a cache and the
    // default retries, so a capped answer served from the cache or retried would show.
    [Fact]
    public async Task ACappedLookupFailsOpenWithNothingAttachedAndLogsQuotaExceededOnceAMinute()
    {
        var c = Middleware.GetProperty("capped");
        var expect = c.GetProperty("expect");
        Assert.False(expect.GetProperty("attached").GetBoolean());
        Assert.Equal("next", expect.GetProperty("failOpen").GetString());
        Assert.Equal("refuse", expect.GetProperty("failClosed").GetString());
        var log = expect.GetProperty("log");
        Assert.Equal("error", log.GetProperty("level").GetString());
        var every = TimeSpan.FromSeconds(log.GetProperty("atMostPerSeconds").GetInt32());
        var body = c.GetProperty("body").GetRawText();
        var ip = c.GetProperty("body").GetProperty("ip").GetString()!;
        var conditions = new[] { new Condition { ["is_vpn"] = true } };
        var clock = new MovableClock();

        Core<Req> Build(bool failClosed, List<string> errors, List<string> warnings)
        {
            var handler = StubHandler.Lookups(Stub.Route(ip, body));
            return new Core<Req>(
                new MiddlewareOptions<Req>
                {
                    Client = Stub.Client(handler, new InternetDataClientOptions { CacheClock = clock }),
                    IpSelector = _ => ip,
                    BlockCondition = conditions,
                    FailClosed = failClosed,
                    OnError = errors.Add,
                    OnWarn = warnings.Add,
                },
                Select.Default,
                clock);
        }

        var errors = new List<string>();
        var warnings = new List<string>();
        var open = Build(false, errors, warnings);
        for (var request = 0; request < 5; request++)
        {
            var lookup = await open.EvaluateAsync(Req.Of());

            Assert.NotNull(lookup);
            Assert.False(lookup!.Blocked);
            Assert.Null(lookup.Result);
            Assert.IsType<CappedAnswerException<Result>>(lookup.Error);
        }
        Assert.Single(errors);
        Assert.Contains(log.GetProperty("names").GetString()!, errors[0]);
        clock.UtcNow += every - TimeSpan.FromMilliseconds(1);
        await open.EvaluateAsync(Req.Of());
        Assert.Single(errors);
        clock.UtcNow += TimeSpan.FromMilliseconds(1);
        await open.EvaluateAsync(Req.Of());
        Assert.Equal(2, errors.Count);
        Assert.Empty(warnings);

        var closedErrors = new List<string>();
        var closed = Build(true, closedErrors, warnings);
        Assert.True((await closed.EvaluateAsync(Req.Of()))!.Blocked);
        Assert.Single(closedErrors);
        // Each middleware keeps its own minute.
        Assert.Equal(2, errors.Count);
    }

    // Any other failure is not the capped one's loud signal.
    [Fact]
    public async Task AnotherFailedLookupLogsNoError()
    {
        var errors = new List<string>();
        var core = CoreFor(new MiddlewareOptions<Req>
        {
            Client = Serving(PublicIp, """{"error":"boom"}""", 500),
            IpSelector = _ => PublicIp,
            OnError = errors.Add,
        });

        Assert.NotNull((await core.EvaluateAsync(Req.Of()))!.Error);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task APrivateClientAddressWarnsOnceAndNeverReachesTheNetwork()
    {
        var handler = StubHandler.Lookups(Stub.Route(PublicIp, Stub.LookupBody(PublicIp)));
        var warnings = new List<string>();
        var core = CoreFor(new MiddlewareOptions<Req>
        {
            Client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 }),
            BlockCondition = new[] { new Condition { ["is_vpn"] = true } },
            OnWarn = warnings.Add,
        });

        for (var i = 0; i < 2; i++)
        {
            var lookup = await core.EvaluateAsync(Req.Of("10.0.0.7"));
            Assert.False(lookup!.Blocked);
            Assert.True(lookup.Result!.IsBogon);
        }

        Assert.Empty(handler.Calls);
        Assert.Single(warnings);
        Assert.Contains("not a public address", warnings[0]);
    }

    // A condition on the bot flag, which the answer carries on a paid plan: a crawler's public address
    // is refused and another visitor's is not, and a private address answered locally carries the flag
    // false, so a strict core neither blocks it nor reports the member missing.
    [Fact]
    public async Task ABotConditionMatchesFromAPublicPeerAndAPrivateAddressCarriesTheFlag()
    {
        const string Crawler = "66.249.66.1";
        var crawlerBody = JsonNode.Parse(Stub.LookupBody(Crawler))!.AsObject();
        crawlerBody["is_bot"] = true;
        var visitorBody = JsonNode.Parse(Stub.LookupBody(PublicIp))!.AsObject();
        visitorBody["is_bot"] = false;
        var handler = StubHandler.Lookups(new Dictionary<string, Route>
        {
            [Crawler] = new Route(crawlerBody.ToJsonString(), 200),
            [PublicIp] = new Route(visitorBody.ToJsonString(), 200),
        });
        var client = Stub.Client(handler, new InternetDataClientOptions { CacheEnabled = false, Retries = 0 });
        var conditions = new[] { new Condition { ["is_bot"] = true } };
        string? peer = null;
        var core = CoreFor(new MiddlewareOptions<Req>
        {
            Client = client,
            IpSelector = _ => peer!,
            BlockCondition = conditions,
            OnMissingField = MiddlewareOptions<Req>.MissingField.Throw,
        });

        peer = Crawler;
        var crawler = await core.EvaluateAsync(Req.Of());
        Assert.True(crawler!.Blocked);
        Assert.True(crawler.Result!.IsBot);

        peer = PublicIp;
        var visitor = await core.EvaluateAsync(Req.Of());
        Assert.False(visitor!.Blocked);
        Assert.False(visitor.Result!.IsBot);

        var calls = handler.Calls.Count;
        var bogon = await client.LookupAsync("10.0.0.7");
        Assert.False(bogon.IsBot);
        Assert.False(Condition.Matches(conditions, bogon));
        Assert.Empty(Condition.MissingMembers(conditions, bogon));
        Assert.Equal(calls, handler.Calls.Count);
    }

    [Fact]
    public async Task AMissingMemberWarnsOnceOrThrowsOnRequest()
    {
        var free = Serving(PublicIp, Stub.LookupBody(PublicIp, isVpn: true));
        var warnings = new List<string>();
        var warned = CoreFor(new MiddlewareOptions<Req>
        {
            Client = free,
            IpSelector = _ => PublicIp,
            BlockCondition = new[] { new Condition { ["is_hosting"] = true } },
            OnWarn = warnings.Add,
        });

        await warned.EvaluateAsync(Req.Of());
        await warned.EvaluateAsync(Req.Of());
        Assert.Single(warnings);
        Assert.Contains("is_hosting", warnings[0]);

        var strict = CoreFor(new MiddlewareOptions<Req>
        {
            Client = free,
            IpSelector = _ => PublicIp,
            BlockCondition = new[] { new Condition { ["is_hosting"] = true } },
            OnMissingField = MiddlewareOptions<Req>.MissingField.Throw,
        });
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => strict.EvaluateAsync(Req.Of()));
    }

    [Fact]
    public void SelectorsReadWhatTheySayTheyRead()
    {
        var chained = Req.Of("10.0.0.1", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["X-Forwarded-For"] = "203.0.113.9, 70.41.3.18, 150.172.238.178",
        });

        Assert.Equal("10.0.0.1", Select.Default(chained));
        Assert.Equal("203.0.113.9", Select.ForwardedFor()(chained));
        Assert.Equal("150.172.238.178", Select.ForwardedFor(1)(chained));
        Assert.Equal("70.41.3.18", Select.ForwardedFor(2)(chained));
        Assert.Equal("10.0.0.1", Select.Header("CF-Connecting-IP")(chained));

        var cloudflared = Req.Of("10.0.0.1", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["CF-Connecting-IP"] = "198.51.100.4",
        });
        Assert.Equal("198.51.100.4", Select.Header("CF-Connecting-IP")(cloudflared));
        Assert.Equal("10.0.0.1", Select.ForwardedFor()(Req.Of("10.0.0.1")));
    }

    [Fact]
    public async Task AnUnresolvableAddressWarnsAndDoesNotBlock()
    {
        var warnings = new List<string>();
        var core = new Core<Req>(
            new MiddlewareOptions<Req>
            {
                ApiKey = "k",
                BlockCondition = new[] { new Condition { ["is_vpn"] = true } },
                OnWarn = warnings.Add,
            },
            _ => null);

        var lookup = await core.EvaluateAsync(Req.Of());
        Assert.False(lookup!.Blocked);
        Assert.NotNull(lookup.Error);
        Assert.Contains("could not resolve a client address", warnings[0]);
    }

    private static async Task<Result> ResultFor(JsonElement c)
    {
        if (c.TryGetProperty("bogon", out var bogon))
        {
            // Answered locally, so this needs no transport and pins the synthesized shape rather
            // than a fixture's idea of it.
            var client = Stub.Client(StubHandler.Lookups(new Dictionary<string, Route>()));
            return await client.LookupAsync(bogon.GetString()!);
        }
        var body = c.GetProperty("body");
        var ip = body.GetProperty("ip").GetString()!;
        return await Serving(ip, body.GetRawText()).LookupAsync(ip);
    }

    private static readonly HashSet<string> BoundKeys = new() { "gte", "gt", "lte", "lt" };

    private sealed class MovableClock : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
    }

    private static IReadOnlyList<Condition> ToConditions(JsonElement raw)
    {
        if (raw.ValueKind == JsonValueKind.Array)
        {
            return raw.EnumerateArray().Select(ToCondition).ToList();
        }
        return new[] { ToCondition(raw) };
    }

    private static Condition ToCondition(JsonElement raw)
    {
        var condition = new Condition();
        foreach (var property in raw.EnumerateObject())
        {
            condition[property.Name] = ToValue(property.Value);
        }
        return condition;
    }

    private static object? ToValue(JsonElement raw) => raw.ValueKind switch
    {
        JsonValueKind.Array => raw.EnumerateArray().Select(ToValue).ToList(),
        JsonValueKind.Object => IsBound(raw) ? ToBound(raw) : ToCondition(raw),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => raw.GetDouble(),
        JsonValueKind.Null => null,
        _ => raw.GetString(),
    };

    private static Bound ToBound(JsonElement raw)
    {
        Bound? bound = null;
        foreach (var property in raw.EnumerateObject())
        {
            var value = property.Value.GetDouble();
            bound = property.Name switch
            {
                "gte" => bound is null ? Bound.Gte(value) : bound.AndGte(value),
                "gt" => bound is null ? Bound.Gt(value) : bound.AndGt(value),
                "lte" => bound is null ? Bound.Lte(value) : bound.AndLte(value),
                _ => bound is null ? Bound.Lt(value) : bound.AndLt(value),
            };
        }
        return bound!;
    }

    private static bool IsBound(JsonElement raw)
        => raw.EnumerateObject().Any() && raw.EnumerateObject().All(p => BoundKeys.Contains(p.Name));
}
