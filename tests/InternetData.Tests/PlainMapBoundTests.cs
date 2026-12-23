using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A bound written as a plain map reads as a nested condition on a member named <c>gte</c>, which no
/// answer holds: it built, never blocked and warned nothing.
/// </summary>
public class PlainMapBoundTests
{
    private const string PublicIp = "45.83.91.1";

    private static Core<string> CoreOn(
        Condition condition,
        List<string>? warnings = null,
        MiddlewareOptions<string>.MissingField onMissing = MiddlewareOptions<string>.MissingField.Warn)
    {
        var handler = StubHandler.Lookups(Stub.Route(PublicIp, Stub.LookupBody(PublicIp)));
        return new Core<string>(new MiddlewareOptions<string>
        {
            Client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 }),
            BlockCondition = [condition],
            OnMissingField = onMissing,
            OnWarn = message => warnings?.Add(message),
        }, ip => ip);
    }

    private static Condition AsnNumber(object bound) => new() { ["asn"] = new Condition { ["asn"] = bound } };

    [Fact]
    public void ABoundWrittenAsAPlainMapIsRefusedWhenTheMiddlewareIsBuilt()
    {
        object[] written =
        [
            new Dictionary<string, object?> { ["gte"] = 5 },
            new Dictionary<string, object?> { ["gt"] = 5 },
            new Dictionary<string, int> { ["lte"] = 5 },
            new Dictionary<string, int> { ["lt"] = 5 },
            new Condition { ["gte"] = 1, ["lt"] = 100 },
        ];
        foreach (var bound in written)
        {
            var refused = Assert.Throws<ArgumentException>(() => CoreOn(AsnNumber(bound)));
            Assert.Contains("block condition asn.asn has a bound written as a plain map", refused.Message);
            Assert.Contains("Bound.Gte", refused.Message);
        }

        // One alternative of an any-of, in a second condition of the list, is walked too.
        IReadOnlyList<Condition> inAnyOf =
        [
            new() { ["is_anycast"] = true },
            new()
            {
                ["web"] = new Condition
                {
                    ["port"] = new object[] { 80, new Dictionary<string, object?> { ["gte"] = 8000 } },
                },
            },
        ];
        var nested = Assert.Throws<ArgumentException>(() => Condition.Validate(inAnyOf));
        Assert.Contains("block condition web.port has a bound", nested.Message);
    }

    [Fact]
    public async Task TheBoundTheRefusalPointsAtMatches()
    {
        var lookup = await CoreOn(AsnNumber(Bound.Gte(5))).EvaluateAsync(PublicIp);

        Assert.True(lookup!.Blocked);
    }

    // A number, a string or a flag holds no members, so a nested condition inside one can never
    // match: its terms are reported by their paths, as a member the plan does not serve is.
    [Fact]
    public async Task ANestedConditionInsideAScalarMemberIsReportedByItsPath()
    {
        var nested = new Dictionary<string, Condition>
        {
            ["asn.asn.foo"] = AsnNumber(new Condition { ["foo"] = 5 }),
            ["ip.foo"] = new() { ["ip"] = new Condition { ["foo"] = "x" } },
            ["is_anycast.foo"] = new() { ["is_anycast"] = new Condition { ["foo"] = true } },
        };

        foreach (var (path, condition) in nested)
        {
            var warnings = new List<string>();
            var lookup = await CoreOn(condition, warnings).EvaluateAsync(PublicIp);

            Assert.False(lookup!.Blocked, path);
            var warning = Assert.Single(warnings);
            Assert.Contains($"names {path},", warning);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => CoreOn(condition, onMissing: MiddlewareOptions<string>.MissingField.Throw)
                    .EvaluateAsync(PublicIp));
        }
    }

    [Fact]
    public async Task AnEmptyNestedConditionBesideAnotherTermIsIgnored()
    {
        var warnings = new List<string>();
        var condition = new Condition
        {
            ["asn"] = new Condition { ["asn"] = new Condition() },
            ["location"] = new Condition { ["country"] = "AT" },
        };

        var lookup = await CoreOn(condition, warnings).EvaluateAsync(PublicIp);

        Assert.True(lookup!.Blocked);
        Assert.Empty(warnings);
    }
}
