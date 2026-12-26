using System.Text.Json.Nodes;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// <c>is_place</c> and <c>place</c>, a paid plan's members: whether the address's range serves a place,
/// such as an airport, and which. The place's own point is a number or <c>null</c>, the spec's first
/// nullable members: a null reads null and never 0, a number reads as a double, and anything else is an
/// answer this client cannot read, as it is for every other member.
/// </summary>
public class PlaceTests
{
    private const string Ip = "37.218.227.5";
    private const string PublicIp = "45.83.91.1";

    private sealed record Req(Dictionary<string, string> Headers, string Ip)
    {
        internal static Req Of() => new(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), "127.0.0.1");
    }

    private static readonly Selectors<Req> Select = new(request => new RequestView(
        name => request.Headers.TryGetValue(name, out var value) ? value : null,
        () => request.Ip));

    public static TheoryData<string, string> EachPointMemberOnEachCall()
    {
        var data = new TheoryData<string, string>();
        foreach (var call in new[] { "lookup", "batch", "myIp" })
        {
            foreach (var member in new[] { "latitude", "longitude" })
            {
                data.Add(call, member);
            }
        }
        return data;
    }

    public static TheoryData<string, string> UnreadablePoints()
    {
        var data = new TheoryData<string, string>();
        foreach (var member in new[] { "latitude", "longitude" })
        {
            foreach (var form in new[] { "\"x\"", "\"51.4775\"", "\"\"", "true", "false", "[]", "{}", "[51.4]" })
            {
                data.Add(member, form);
            }
        }
        return data;
    }

    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    public async Task AServedPlaceWithANumericPointIsATypedMemberOfEachAnswer(string call)
    {
        var result = await Read(call, Served());

        Assert.True(result.IsPlace);
        Assert.Equal("airport", result.Place!.Category);
        Assert.Equal("London Heathrow Airport", result.Place.Name);
        Assert.Equal("Heathrow Airport Holdings", result.Place.Brand);
        Assert.Equal("London", result.Place.City);
        Assert.Equal("England", result.Place.Region);
        Assert.Equal("place", result.Place.CoordPrecision);
        Assert.Equal("GB", result.Place.Country);
        Assert.Equal("LHR", result.Place.Iata);
        Assert.Equal("medium", result.Place.Confidence);
        Assert.Equal(51.472, result.Place.Latitude);
        Assert.Equal(-0.46145, result.Place.Longitude);
        Assert.Empty(result.Place.AdditionalProperties);
        // The location's own point stays beside it, as served.
        Assert.NotNull(result.Location.Latitude);
    }

    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    public async Task AServedNullPointReadsNullAndNeverZero(string call)
    {
        var body = Served();
        body["place"]!["latitude"] = null;
        body["place"]!["longitude"] = null;

        var result = await Read(call, body);

        Assert.True(result.IsPlace);
        Assert.Null(result.Place!.Latitude);
        Assert.Null(result.Place.Longitude);
        Assert.Equal("airport", result.Place.Category);
        Assert.Equal("LHR", result.Place.Iata);
        Assert.Empty(result.Place.AdditionalProperties);
    }

    [Theory]
    [MemberData(nameof(EachPointMemberOnEachCall))]
    public async Task OnePointMemberNullAndTheOtherANumberAreEachReadAsServed(string call, string nullMember)
    {
        var body = Served();
        body["place"]![nullMember] = null;

        var result = await Read(call, body);

        var (kept, gone) = nullMember == "latitude"
            ? (result.Place!.Longitude, result.Place.Latitude)
            : (result.Place!.Latitude, result.Place.Longitude);
        Assert.Null(gone);
        Assert.NotNull(kept);
        Assert.NotEqual(0, kept);
    }

    // A place with no point at all: the members are left out, as a plan below the one that serves them
    // would leave them.
    [Fact]
    public async Task APointLeftOutReadsNullToo()
    {
        var body = Served();
        Assert.True(body["place"]!.AsObject().Remove("latitude"));
        Assert.True(body["place"]!.AsObject().Remove("longitude"));

        var result = await Read("lookup", body);

        Assert.Null(result.Place!.Latitude);
        Assert.Null(result.Place.Longitude);
        Assert.Equal("London Heathrow Airport", result.Place.Name);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.0")]
    [InlineData("-0.0")]
    [InlineData("51")]
    [InlineData("-90")]
    [InlineData("180.5")]
    [InlineData("1e1")]
    [InlineData("51.47750000000001")]
    public async Task APointNumberIsADoubleAndAZeroIsAZeroNotAbsent(string number)
    {
        var body = Served();
        body["place"]!["latitude"] = JsonNode.Parse(number);
        body["place"]!["longitude"] = JsonNode.Parse(number);

        var result = await Read("lookup", body);

        var expected = double.Parse(number, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, result.Place!.Latitude);
        Assert.Equal(expected, result.Place.Longitude);
    }

    [Theory]
    [MemberData(nameof(UnreadablePoints))]
    public async Task APointThatIsNotANumberOrNullIsARetriedServerError(string member, string form)
    {
        var body = Served();
        body["place"]![member] = JsonNode.Parse(form);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body.ToJsonString())));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Ip));

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(200, failure.StatusCode);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("\"x\"")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("[]")]
    [InlineData("{}")]
    public async Task AFlagThatIsNotABooleanIsARetriedServerError(string form)
    {
        var body = Served();
        body["is_place"] = JsonNode.Parse(form);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body.ToJsonString())));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Ip));

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Theory]
    [InlineData("\"x\"")]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData("[]")]
    public async Task APlaceThatIsNotAnObjectIsARetriedServerError(string form)
    {
        var body = Served();
        body["place"] = JsonNode.Parse(form);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body.ToJsonString())));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Ip));

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    public async Task AFreeAnswerReadsTheFlagAndItsDetailNullAndTheRestOfTheBasicsStay(string call)
    {
        var result = await Read(call, JsonNode.Parse(Stub.LookupBody(Ip))!.AsObject());

        Assert.Null(result.IsPlace);
        Assert.Null(result.Place);
        Assert.Equal(Ip, result.Ip);
        var conditions = new[] { new Condition { ["is_place"] = true } };
        Assert.Equal(["is_place"], Condition.MissingMembers(conditions, result));
        Assert.False(Condition.Matches(conditions, result));
    }

    [Fact]
    public async Task AFalseFlagReadsFalseWithAnEmptyDetail()
    {
        var body = Served();
        body["is_place"] = false;
        body["place"] = new JsonObject();

        var result = await Read("lookup", body);

        Assert.Equal(false, result.IsPlace);
        Assert.NotNull(result.Place);
        Assert.Empty(result.Place.AdditionalProperties);
        Assert.Null(result.Place.Category);
        Assert.Null(result.Place.Latitude);
        Assert.Null(result.Place.Longitude);
        Assert.Empty(Condition.MissingMembers([new Condition { ["is_place"] = true }], result));
    }

    [Fact]
    public async Task ABogonCarriesTheFlagFalseAndTheDetailEmpty()
    {
        using var client = Stub.Client(new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody(Ip)))));

        var bogon = await client.LookupAsync("10.0.0.7");

        Assert.Equal(false, bogon.IsPlace);
        Assert.NotNull(bogon.Place);
        Assert.Empty(bogon.Place.AdditionalProperties);
        Assert.Null(bogon.Place.Category);
        Assert.Null(bogon.Place.Latitude);
        var conditions = new[] { new Condition { ["is_place"] = true } };
        Assert.False(Condition.Matches(conditions, bogon));
        Assert.Empty(Condition.MissingMembers(conditions, bogon));
    }

    // A condition on the flag, on the place's category and on its point is refused from a place's
    // address (a PUBLIC peer, which the lookup is made for) and passes another visitor's; over a free
    // answer, which lacks the members, it is a plan gap and blocks nothing; and a null point is
    // reported missing and never matches a bound.
    [Fact]
    public async Task APlaceConditionMatchesAServedPlaceAndAFreeBodyIsAPlanGap()
    {
        const string Airport = "66.249.66.1";
        const string NoPoint = "66.249.66.2";
        var airportBody = Served();
        airportBody["ip"] = Airport;
        var noPointBody = Served();
        noPointBody["ip"] = NoPoint;
        noPointBody["place"]!["latitude"] = null;
        noPointBody["place"]!["longitude"] = null;
        var visitorBody = Served();
        visitorBody["ip"] = PublicIp;
        visitorBody["is_place"] = false;
        visitorBody["place"] = new JsonObject();
        var freeBody = JsonNode.Parse(Stub.LookupBody("8.8.4.4"))!.AsObject();
        var handler = StubHandler.Lookups(new Dictionary<string, Route>
        {
            [Airport] = new Route(airportBody.ToJsonString(), 200),
            [NoPoint] = new Route(noPointBody.ToJsonString(), 200),
            [PublicIp] = new Route(visitorBody.ToJsonString(), 200),
            ["8.8.4.4"] = new Route(freeBody.ToJsonString(), 200),
        });
        var client = Stub.Client(handler, new InternetDataClientOptions { CacheEnabled = false, Retries = 0 });
        var flag = new[] { new Condition { ["is_place"] = true } };
        var category = new[] { new Condition { ["place"] = new Condition { ["category"] = "airport" } } };
        var point = new[] { new Condition { ["place"] = new Condition { ["latitude"] = Bound.Gte(50) } } };
        string? peer = null;
        var warnings = new List<string>();

        Core<Req> CoreOn(IReadOnlyList<Condition> conditions) => new(
            new MiddlewareOptions<Req>
            {
                Client = client,
                IpSelector = _ => peer!,
                BlockCondition = conditions,
                OnWarn = warnings.Add,
            },
            Select.Default);

        peer = Airport;
        foreach (var conditions in new[] { flag, category, point })
        {
            var blocked = await CoreOn(conditions).EvaluateAsync(Req.Of());
            Assert.True(blocked!.Blocked);
            Assert.True(blocked.Result!.IsPlace);
            Assert.Empty(Condition.MissingMembers(conditions, blocked.Result));
        }
        Assert.Empty(warnings);

        peer = PublicIp;
        foreach (var conditions in new[] { flag, category, point })
        {
            var visitor = await CoreOn(conditions).EvaluateAsync(Req.Of());
            Assert.False(visitor!.Blocked);
            Assert.Equal(false, visitor.Result!.IsPlace);
            Assert.Empty(Condition.MissingMembers(conditions, visitor.Result));
        }

        peer = NoPoint;
        Assert.True((await CoreOn(flag).EvaluateAsync(Req.Of()))!.Blocked);
        Assert.True((await CoreOn(category).EvaluateAsync(Req.Of()))!.Blocked);
        var noPoint = await CoreOn(point).EvaluateAsync(Req.Of());
        Assert.False(noPoint!.Blocked);
        Assert.Null(noPoint.Result!.Place!.Latitude);
        Assert.Equal(["place.latitude"], Condition.MissingMembers(point, noPoint.Result));

        warnings.Clear();
        peer = "8.8.4.4";
        var free = await CoreOn(flag).EvaluateAsync(Req.Of());
        Assert.False(free!.Blocked);
        Assert.Null(free.Result!.IsPlace);
        Assert.Equal(["is_place"], Condition.MissingMembers(flag, free.Result));
        Assert.Single(warnings);
        Assert.Contains("is_place", warnings[0]);
    }

    // The corpus's paid answer carrying every detail, its place populated.
    private static JsonObject Served()
    {
        var body = JsonNode.Parse(Corpus.Case("lookup", "paid-every-detail").GetProperty("body").GetRawText())!.AsObject();
        body["ip"] = Ip;
        Assert.Equal(true, (bool?)body["is_place"]);
        Assert.Equal("airport", (string?)body["place"]!["category"]);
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
