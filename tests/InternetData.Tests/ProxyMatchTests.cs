using System.Text.Json.Nodes;

using Xunit;

namespace InternetData.Tests;

/// <summary>How an address matched in the residential and mobile proxy details.</summary>
public class ProxyMatchTests
{
    private const string Ip = "146.70.116.130";

    [Theory]
    [InlineData("address", true)]
    [InlineData("block", true)]
    [InlineData("range", false)]
    public async Task AMatchReadsAsServed(string served, bool known)
    {
        var result = await Read(JsonValue.Create(served));

        Assert.Equal(served, result.Resproxy!.Match!.Value);
        Assert.Equal(known, result.Resproxy.Match.IsKnown);
        Assert.Equal(served, result.Mobproxy!.Match!.Value);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("null")]
    public async Task AMatchThatIsNoStringIsRefused(string served)
    {
        var error = await Assert.ThrowsAsync<InternetDataException>(() => Read(JsonNode.Parse(served)));

        Assert.Equal(ErrorKind.ServerError, error.Kind);
    }

    [Fact]
    public void ADetailIsStillBuiltByHandWithoutOne()
        => Assert.Null(new ProxyDetail { Provider = "oxylabs" }.Match);

    private static async Task<Result> Read(JsonNode? match)
    {
        var body = JsonNode.Parse(Corpus.Case("lookup", "paid-every-detail").GetProperty("body").GetRawText())!.AsObject();
        foreach (var detail in new[] { "resproxy", "mobproxy" })
        {
            body[detail]!.AsObject()["match"] = match?.DeepClone();
        }
        using var client = Stub.Client(
            StubHandler.Always(new Route(body.ToJsonString())), new InternetDataClientOptions { Retries = 0 });
        return await client.LookupAsync(Ip);
    }
}
