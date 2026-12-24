using System.Text.Json.Nodes;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// <c>is_ispproxy</c> and <c>ispproxy</c>, a paid plan's members beside the datacenter and mobile proxy
/// ones: an ISP proxy is a proxy server in a datacenter, on address space an internet service provider
/// registers or announces. A free answer lacks both and reads them null, a bogon carries both empty, and
/// a condition on the flag works as one on <c>is_dcproxy</c> does.
/// </summary>
public class IspproxyTests
{
    private const string Ip = "146.70.116.130";
    private const string PublicIp = "45.83.91.1";

    private sealed record Req(Dictionary<string, string> Headers, string Ip)
    {
        internal static Req Of() => new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), "127.0.0.1");
    }

    private static readonly Selectors<Req> Select = new(request => new RequestView(
        name => request.Headers.TryGetValue(name, out var value) ? value : null,
        () => request.Ip));

    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    public async Task AServedIspproxyIsATypedMemberOfEachAnswer(string call)
    {
        var result = await Read(call, Served(isIspproxy: true));

        Assert.True(result.IsIspproxy);
        Assert.Equal("proxyco", result.Ispproxy!.Provider);
        Assert.Equal("ProxyCo", result.Ispproxy.ProviderName);
        Assert.Equal("2026-09-05", result.Ispproxy.FirstSeen);
        Assert.Equal("2026-11-20", result.Ispproxy.LastSeen);
        Assert.Equal(IspproxyDetailConfidence.Medium, result.Ispproxy.Confidence);
        Assert.True(result.Ispproxy.Confidence!.IsKnown);
        // It has no counts, which a ProxyDetail does.
        Assert.Empty(result.Ispproxy.AdditionalProperties);
        Assert.Equal("webshare", result.Dcproxy!.Provider);
    }

    [Theory]
    [InlineData("high")]
    [InlineData("low")]
    [InlineData("certain")]
    public async Task AConfidenceIsReadAsServedAndAnUnknownOneIsNotAnError(string confidence)
    {
        var body = Served(isIspproxy: true);
        body["ispproxy"]!["confidence"] = confidence;

        var result = await Read("lookup", body);

        Assert.Equal(confidence, result.Ispproxy!.Confidence!.Value);
        Assert.Equal(confidence != "certain", result.Ispproxy.Confidence.IsKnown);
    }

    // The dates are strings handed back as served, an ISP proxy's as a datacenter proxy's.
    [Fact]
    public async Task TheDatesAreReadAsServedBesideADatacenterProxys()
    {
        var body = Served(isIspproxy: true);
        body["ispproxy"]!["first_seen"] = "2026-08-04";
        body["ispproxy"]!["last_seen"] = "2026-11-15";
        body["dcproxy"] = new JsonObject
        {
            ["provider"] = "x",
            ["provider_name"] = "X",
            ["first_seen"] = "2026-08-04",
            ["last_seen"] = "2026-11-15",
            ["hits"] = 1,
            ["hits_days_pct"] = 1,
            ["providers_num"] = 1,
        };

        var result = await Read("lookup", body);

        Assert.Equal(result.Dcproxy!.FirstSeen, result.Ispproxy!.FirstSeen);
        Assert.Equal(result.Dcproxy.LastSeen, result.Ispproxy.LastSeen);
        Assert.Equal("2026-11-15", result.Ispproxy.LastSeen);
    }

    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    public async Task AFreeAnswerReadsTheFlagAndItsDetailNullAndTheRestOfTheBasicsStay(string call)
    {
        var result = await Read(call, JsonNode.Parse(Stub.LookupBody(Ip))!.AsObject());

        Assert.Null(result.IsIspproxy);
        Assert.Null(result.Ispproxy);
        Assert.Null(result.IsDcproxy);
        Assert.Null(result.Dcproxy);
        Assert.Equal(Ip, result.Ip);
    }

    [Fact]
    public async Task AFalseFlagReadsFalseWithAnEmptyDetail()
    {
        var result = await Read("lookup", Served(isIspproxy: false));

        Assert.Equal(false, result.IsIspproxy);
        Assert.NotNull(result.Ispproxy);
        Assert.Null(result.Ispproxy.Provider);
        Assert.Null(result.Ispproxy.Confidence);
    }

    [Fact]
    public async Task ABogonCarriesTheFlagFalseAndTheDetailEmpty()
    {
        using var client = Stub.Client(new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody(Ip)))));

        var bogon = await client.LookupAsync("10.0.0.7");

        Assert.Equal(false, bogon.IsIspproxy);
        Assert.NotNull(bogon.Ispproxy);
        Assert.Empty(bogon.Ispproxy.AdditionalProperties);
        Assert.Null(bogon.Ispproxy.Provider);
        var conditions = new[] { new Condition { ["is_ispproxy"] = true } };
        Assert.False(Condition.Matches(conditions, bogon));
        Assert.Empty(Condition.MissingMembers(conditions, bogon));
    }

    // A condition on the flag is refused from an ISP proxy's address and passes another visitor's, and
    // the same condition over a free answer, which lacks the member, is a plan gap and blocks nothing.
    [Fact]
    public async Task AnIspproxyConditionMatchesAServedTrueAndAFreeBodyIsAPlanGap()
    {
        const string Proxy = "66.249.66.1";
        var proxyBody = Served(isIspproxy: true);
        proxyBody["ip"] = Proxy;
        var visitorBody = Served(isIspproxy: false);
        visitorBody["ip"] = PublicIp;
        var freeBody = JsonNode.Parse(Stub.LookupBody("8.8.4.4"))!.AsObject();
        var handler = StubHandler.Lookups(new Dictionary<string, Route>
        {
            [Proxy] = new Route(proxyBody.ToJsonString(), 200),
            [PublicIp] = new Route(visitorBody.ToJsonString(), 200),
            ["8.8.4.4"] = new Route(freeBody.ToJsonString(), 200),
        });
        var client = Stub.Client(handler, new InternetDataClientOptions { CacheEnabled = false, Retries = 0 });
        var conditions = new[] { new Condition { ["is_ispproxy"] = true } };
        string? peer = null;
        var warnings = new List<string>();
        var core = new Core<Req>(
            new MiddlewareOptions<Req>
            {
                Client = client,
                IpSelector = _ => peer!,
                BlockCondition = conditions,
                OnWarn = warnings.Add,
            },
            Select.Default);

        peer = Proxy;
        var proxy = await core.EvaluateAsync(Req.Of());
        Assert.True(proxy!.Blocked);
        Assert.True(proxy.Result!.IsIspproxy);
        Assert.Empty(Condition.MissingMembers(conditions, proxy.Result));
        Assert.Empty(warnings);

        peer = PublicIp;
        var visitor = await core.EvaluateAsync(Req.Of());
        Assert.False(visitor!.Blocked);
        Assert.Equal(false, visitor.Result!.IsIspproxy);
        Assert.Empty(Condition.MissingMembers(conditions, visitor.Result));

        peer = "8.8.4.4";
        var free = await core.EvaluateAsync(Req.Of());
        Assert.False(free!.Blocked);
        Assert.Null(free.Result!.IsIspproxy);
        Assert.Equal(["is_ispproxy"], Condition.MissingMembers(conditions, free.Result));
        Assert.Single(warnings);
        Assert.Contains("is_ispproxy", warnings[0]);

        var detail = new[] { new Condition { ["ispproxy"] = new Condition { ["confidence"] = "medium" } } };
        Assert.True(Condition.Matches(detail, proxy.Result));
        Assert.False(Condition.Matches(detail, visitor.Result));
    }

    // The corpus's paid answer carrying every detail, its ISP proxy populated, with the flag set or not.
    private static JsonObject Served(bool isIspproxy)
    {
        var body = JsonNode.Parse(Corpus.Case("lookup", "paid-every-detail").GetProperty("body").GetRawText())!.AsObject();
        body["ip"] = Ip;
        body["is_ispproxy"] = isIspproxy;
        if (!isIspproxy)
        {
            body["ispproxy"] = new JsonObject();
        }
        return body;
    }

    private static async Task<Result> Read(string call, JsonObject body)
    {
        var served = call == "batch"
            ? "{\"results\":{\"" + Ip + "\":" + body.ToJsonString() + "},\"errors\":{}}"
            : body.ToJsonString();
        using var client = Stub.Client(
            new StubHandler(_ => StubHandler.Json(new Route(served))),
            new InternetDataClientOptions { CacheEnabled = false });
        if (call == "batch")
        {
            var answers = await client.LookupBatchAsync([Ip]);
            Assert.True(answers[Ip].IsSuccess, answers[Ip].Error?.Message);
            return answers[Ip].Result!;
        }
        return call == "myIp" ? await client.MyIpAsync() : await client.LookupAsync(Ip);
    }
}
