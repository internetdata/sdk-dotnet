using Xunit;

namespace InternetData.Tests;

/// <summary>A visitor's user agent is any text, and half a surrogate pair goes out as U+FFFD.</summary>
public class LoneSurrogateTests
{
    private const string Ip = "146.70.116.130";

    [Fact]
    public async Task ALoneSurrogateInAUserAgentIsSentAsTheReplacementCharacter()
    {
        var sent = new List<string>();
        var handler = new StubHandler(request =>
        {
            if (request.Method == HttpMethod.Post)
            {
                sent.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return StubHandler.Json(new Route("""{"results":{},"errors":{}}"""));
            }
            sent.Add(request.RequestUri!.Query);
            return StubHandler.Json(new Route(Stub.LookupBody(Ip)));
        });
        using var client = Stub.Client(handler);

        await client.LookupAsync(Ip, new LookupOptions { UserAgent = "a\uD800b\uDC00" });
        await client.LookupBatchAsync(["1.1.1.1"], new BatchOptions
        {
            UserAgents = new Dictionary<string, string> { ["1.1.1.1"] = "a\uD800b" },
        });

        Assert.Equal("?user_agent=a%EF%BF%BDb%EF%BF%BD", sent[0]);
        Assert.Contains("\"a\\uFFFDb\"", sent[1], StringComparison.Ordinal);
    }
}
