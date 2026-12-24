using Xunit;

namespace InternetData.Tests;

/// <summary>
/// One batch entry the client cannot read is that address's error alone, and the chunk is not sent
/// again for it. Through 4.5.2 it failed every address of the chunk, and was retried.
/// </summary>
public class BatchEntryTests
{
    private const string Readable = "45.83.91.1";
    private const string Unreadable = "45.83.91.2";

    [Theory]
    [InlineData("results", "null")]
    [InlineData("results", "[]")]
    [InlineData("results", "{}")]
    [InlineData("results", "\"x\"")]
    [InlineData("results", """{"ip":null,"is_vpn":false}""")]
    [InlineData("errors", "null")]
    [InlineData("errors", "[]")]
    [InlineData("errors", "{}")]
    [InlineData("errors", """{"status":"x","error":"e"}""")]
    public async Task AnEntryTheCallCannotReadIsThatAddressErrorAlone(string map, string entry)
    {
        var served = "{\"" + Readable + "\":" + Stub.LookupBody(Readable)
            + (map == "results" ? ",\"" + Unreadable + "\":" + entry : "") + "}";
        var failed = map == "errors" ? "{\"" + Unreadable + "\":" + entry + "}" : "{}";
        var body = "{\"results\":" + served + ",\"errors\":" + failed + "}";
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body)));
        using var client = Stub.Client(
            handler, new InternetDataClientOptions { ApiKey = "k", Retries = 2, CacheEnabled = false });

        var batch = await client.LookupBatchAsync(new[] { Readable, Unreadable });

        Assert.Equal(Readable, batch[Readable].Result?.Ip);
        var error = batch[Unreadable].Error;
        Assert.NotNull(error);
        Assert.Equal(ErrorKind.ServerError, error.Kind);
        Assert.Equal(200, error.StatusCode);
        Assert.Contains(Unreadable, error.Message, StringComparison.Ordinal);
        Assert.Single(handler.Calls);
    }

    // A chunk whose map is no object at all is still unreadable whole, and retried.
    [Theory]
    [InlineData("""{"results":[],"errors":{}}""")]
    [InlineData("""{"results":{},"errors":"x"}""")]
    [InlineData("""{"results":null,"errors":{}}""")]
    public async Task ABatchMapThatIsNoObjectFailsTheWholeChunk(string body)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body)));
        using var client = Stub.Client(
            handler, new InternetDataClientOptions { ApiKey = "k", Retries = 1, CacheEnabled = false });

        var batch = await client.LookupBatchAsync(new[] { Readable, Unreadable });

        foreach (var answer in batch.Values)
        {
            Assert.Equal(ErrorKind.ServerError, answer.Error?.Kind);
            Assert.Equal(200, answer.Error?.StatusCode);
        }
        Assert.Equal(2, handler.Calls.Count);
    }
}
