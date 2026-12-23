using System.Collections;
using System.Reflection;
using System.Text.Json;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The warning of a client address that is not public: said once per middleware, since a header a
/// visitor writes can name a new private address on every request.
/// </summary>
public class BogonWarningTests
{
    private const string PublicIp = "45.83.91.1";

    private static JsonElement Section => Corpus.Data.GetProperty("middleware").GetProperty("bogonWarning");

    // The request is the client address itself, read as a header selector would.
    private static Core<string> CoreOn(StubHandler handler, List<string> warnings)
        => new(new MiddlewareOptions<string>
        {
            Client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 }),
            BlockCondition = [new Condition { ["is_hosting"] = true }],
            OnWarn = warnings.Add,
        }, ip => ip);

    private static StubHandler Origin() => StubHandler.Lookups(Stub.Route(PublicIp, Stub.LookupBody(PublicIp)));

    // How many warnings a core remembers having given.
    private static int Remembered(Core<string> core)
        => ((ICollection)typeof(Core<string>)
            .GetField("warned", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(core)!).Count;

    [Fact]
    public async Task ThePrivateAddressWarningIsSaidOnceWhateverTheAddress()
    {
        var ips = Section.GetProperty("ips").EnumerateArray().Select(e => e.GetString()!).ToList();
        var warned = Section.GetProperty("warnings").GetInt32();
        var handler = Origin();
        var warnings = new List<string>();
        var core = CoreOn(handler, warnings);

        foreach (var ip in ips)
        {
            var lookup = await core.EvaluateAsync(ip);
            Assert.True(lookup!.Result?.IsBogon == true, ip);
        }

        Assert.Equal(warned, warnings.Count);
        Assert.Contains($"as {ips[0]}, which is not a public address", warnings[0]);
        Assert.Empty(handler.Calls);

        // A warning of another kind is still said, once however often its member is missing.
        await core.EvaluateAsync(PublicIp);
        await core.EvaluateAsync(PublicIp);
        Assert.Equal(warned + 1, warnings.Count);
        Assert.Contains("names is_hosting,", warnings[^1]);
    }

    [Fact]
    public async Task TwentyThousandAddressesCostOneWarningAndOneRememberedEntry()
    {
        var warnings = new List<string>();
        var core = CoreOn(Origin(), warnings);

        for (var n = 0; n < 20_000; n++)
        {
            await core.EvaluateAsync($"10.{n >> 16}.{(n >> 8) & 255}.{n & 255}");
        }

        Assert.Single(warnings);
        Assert.Equal(1, Remembered(core));
    }
}
