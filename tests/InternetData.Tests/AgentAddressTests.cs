using System.Reflection;

using InternetData.Middleware;

using Microsoft.Extensions.Caching.Memory;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// Tests allocating tens of megabytes, run by themselves: a test measuring the process's
/// allocations beside them would count theirs.
/// </summary>
[CollectionDefinition(nameof(AllocationHeavyTests), DisableParallelization = true)]
public sealed class AllocationHeavyTests;

/// <summary>
/// With <c>AllowBots</c> a crawler's agent is remembered for a public address alone, under that
/// address's one text, so nothing a visitor writes into a header makes a record of its own.
/// </summary>
[Collection(nameof(AllocationHeavyTests))]
public class AgentAddressTests
{
    private const string Address = "2606:4700:4700::1111";

    private static Core<string> CoreOn(AgentOrigin origin)
        => new(new MiddlewareOptions<string>
        {
            Client = Stub.Client(origin, new InternetDataClientOptions { Retries = 0, CacheEnabled = false }),
            AllowBots = true,
            OnWarn = _ => { },
        }, ip => ip);

    // How many addresses have agents remembered for them.
    private static int Records(Core<string> core)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var agents = typeof(Core<string>).GetField("agents", Hidden)!.GetValue(core);
        return agents is null
            ? 0
            : ((MemoryCache)agents.GetType().GetField("seen", Hidden)!.GetValue(agents)!).Count;
    }

    private static string Crawler(int n) => $"Mozilla/5.0 (compatible; Examplebot/{n})";

    [Fact]
    public async Task NoRecordIsKeptForWhatIsNoPublicAddress()
    {
        var core = CoreOn(new AgentOrigin());
        var padding = new string('a', 8192);

        for (var n = 0; n < 2000; n++)
        {
            await core.EvaluateAsync($"{n}-{padding}", Crawler(1));
        }
        foreach (var ip in new[] { "10.0.0.1", "fd00::7", $"fe80::1%{padding}", $"{Address}%{padding}", "999.1.1.1" })
        {
            await core.EvaluateAsync(ip, Crawler(1));
        }

        Assert.Equal(0, Records(core));
    }

    [Fact]
    public async Task NeitherAZoneNorAnotherSpellingResetsTheBoundOfFour()
    {
        var origin = new AgentOrigin();
        var core = CoreOn(origin);

        for (var n = 1; n <= 4; n++)
        {
            await core.EvaluateAsync(Address, Crawler(n));
        }
        string[] others =
        [
            "2606:4700:4700:0:0:0:0:1111", "2606:4700:4700:0000:0000:0000:0000:1111", $"{Address}%eth0",
            $"{Address}%1", "2606:4700:4700::1111",
        ];
        for (var n = 0; n < others.Length; n++)
        {
            await core.EvaluateAsync(others[n], Crawler(5 + n));
        }

        Assert.Equal(1, Records(core));
        Assert.Equal(4, origin.Seen.Count(seen => seen.Agent is not null));
    }

    // A mapped address is the IPv4 one it carries, and shares its record.
    [Fact]
    public async Task AMappedAddressIsRememberedAsTheOneItCarries()
    {
        var core = CoreOn(new AgentOrigin());

        await core.EvaluateAsync("8.8.8.8", Crawler(1));
        await core.EvaluateAsync("::ffff:8.8.8.8", Crawler(2));
        await core.EvaluateAsync("::FFFF:808:808", Crawler(3));

        Assert.Equal(1, Records(core));
    }
}
