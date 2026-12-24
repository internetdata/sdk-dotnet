using System.Text;
using System.Text.Json;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The corpus's <c>longAgent</c>: an agent too long to send is cut, and the request is still judged.
/// </summary>
public class LongAgentTests
{
    private const string Ip = "146.70.116.130";

    private static readonly JsonElement Middleware = Corpus.Data.GetProperty("middleware");

    private static Condition Vpn() => new() { ["is_vpn"] = true };

    public static TheoryData<string, string, int, int> LongAgents()
    {
        var data = new TheoryData<string, string, int, int>();
        foreach (var agent in Middleware.GetProperty("longAgent").GetProperty("agents").EnumerateArray())
        {
            data.Add(agent.GetProperty("prefix").GetString()!, agent.GetProperty("repeat").GetString()!,
                agent.GetProperty("times").GetInt32(), agent.GetProperty("sentBytes").GetInt32());
        }
        // 22,004 characters that each take three in a URL, which could not be built at all.
        data.Add("bot ", "\"", 22_000, 1024);
        // A character of two UTF-16 units is never cut in half.
        data.Add("bot ", "\U0001F600", 6_000, 1024);
        return data;
    }

    [Theory]
    [MemberData(nameof(LongAgents))]
    public async Task ALongAgentIsCutAndTheRequestStillRefused(string prefix, string repeat, int times, int sentBytes)
    {
        var expect = Middleware.GetProperty("longAgent").GetProperty("expect");
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody(Ip, isVpn: true))));
        var core = new Core<string>(
            new MiddlewareOptions<string>
            {
                Client = Stub.Client(handler, new InternetDataClientOptions { CacheEnabled = false, Retries = 0 }),
                BlockCondition = [Vpn()],
                AllowBots = true,
                OnWarn = _ => { },
                OnError = _ => { },
            },
            request => request);
        var agent = prefix + string.Concat(Enumerable.Repeat(repeat, times));

        var lookup = await core.EvaluateAsync(Ip, agent);

        Assert.Equal(expect.GetProperty("blocked").GetBoolean(), lookup!.Blocked);
        var call = Assert.Single(handler.Calls);
        var sent = Uri.UnescapeDataString(call.Split("user_agent=")[1]);
        Assert.StartsWith(sent, agent, StringComparison.Ordinal);
        Assert.Equal(sentBytes, Encoding.UTF8.GetByteCount(sent));
    }
}
