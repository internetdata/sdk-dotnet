using System.Text.Json;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The wire object's members can be set, so each caller gets a copy of an answer the client keeps.
/// </summary>
public class OwnCopyTests
{
    private const string Ip = "146.70.116.130";

    private static readonly string Body = Full();

    [Fact]
    public async Task AnEditNeverReachesTheNextCaller()
    {
        var handler = StubHandler.Lookups(Stub.Route(Ip, Body));
        using var client = Stub.Client(handler);

        var first = await client.LookupAsync(Ip);
        var served = JsonSerializer.Serialize(first.Raw);
        Edit(first);
        var second = await client.LookupAsync(Ip);
        Assert.Equal(served, JsonSerializer.Serialize(second.Raw));

        Edit(second);
        var batched = (await client.LookupBatchAsync([Ip]))[Ip].Result!;
        Assert.Equal(served, JsonSerializer.Serialize(batched.Raw));

        Edit(batched);
        Assert.Equal(served, JsonSerializer.Serialize((await client.LookupAsync(Ip)).Raw));
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task CallersSharingARequestEachGetTheirOwn()
    {
        var origin = new GateHandler();
        using var client = Stub.Client(origin);

        var lookups = new[] { client.LookupAsync(Ip), client.LookupAsync(Ip) };
        await origin.ArrivedAsync(1);
        var batch = client.LookupBatchAsync([Ip]);
        origin.Release();
        var results = await Task.WhenAll(lookups);

        Assert.NotSame(results[0].Raw, results[1].Raw);
        Assert.NotSame(results[0].Raw.Location, results[1].Raw.Location);
        Assert.NotSame(results[0].Raw, (await batch)[Ip].Result!.Raw);
        Assert.Single(origin.Calls);
    }

    [Fact]
    public async Task ACappedAnswerIsEachCallersOwnToo()
    {
        var handler = StubHandler.Always(new Route(GateHandler.CappedBody(Ip)));
        using var client = Stub.Client(handler);

        var first = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
        first.Result.Raw.Location.Country = "edited";
        var again = await Assert.ThrowsAsync<CappedAnswerException<Result>>(() => client.LookupAsync(Ip));
        Assert.NotEqual("edited", again.Result.Location.Country);

        again.Result.Raw.Location.Country = "edited";
        var entry = (CappedAnswerException<Result>)(await client.LookupBatchAsync([Ip]))[Ip].Error!;
        Assert.NotEqual("edited", entry.Result.Location.Country);
        Assert.Single(handler.Calls);
    }

    private static void Edit(Result result)
    {
        result.Raw.Hostname = "edited";
        result.Location.City = "edited";
        result.Vpn!.Provider = "edited";
        ((IList<WebDetail>)result.Web!).Clear();
        result.Raw.AdditionalProperties["added"] = "edited";
    }

    // A full answer with a member this library has no property for, at the top and in an object.
    private static string Full()
    {
        var body = System.Text.Json.Nodes.JsonNode.Parse(
            Corpus.Case("lookup", "paid-every-detail").GetProperty("body").GetRawText())!.AsObject();
        body["ip"] = Ip;
        body["later"] = System.Text.Json.Nodes.JsonNode.Parse("""{"a":[1,2.5,null]}""");
        body["location"]!.AsObject()["later"] = 12345678901234567890UL;
        return body.ToJsonString();
    }
}
