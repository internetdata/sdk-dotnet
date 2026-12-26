using System.Text.Json.Nodes;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The shared <c>retryAfter</c> and <c>unreadable</c> cases, and a null put in place of every member
/// and entry of a lookup's, an AS's and a domain's fullest answer: the API sends one in a place's
/// latitude and longitude alone.
/// </summary>
public class UnreadableAnswerTests
{
    private const string Ip = "146.70.116.130";

    [Fact]
    public async Task EveryRetryAfterIsReadAsAWaitABackoffOrASpentQuota()
    {
        var section = Corpus.Data.GetProperty("retryAfter");
        var body = section.GetProperty("body").GetRawText();
        var failures = new List<string>();

        foreach (var entry in section.GetProperty("cases").EnumerateArray())
        {
            var value = entry.GetProperty("value").GetString()!;
            var expect = entry.GetProperty("expect").GetString()!;
            var handler = StubHandler.Always(new Route(
                body, 429, new Dictionary<string, string> { ["Retry-After"] = value }));
            using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1 });

            var error = await Assert.ThrowsAsync<InternetDataException>(
                () => client.LookupAsync("8.8.8.8").WaitAsync(TimeSpan.FromSeconds(10)));

            var (kind, requests) = expect == "quota"
                ? (ErrorKind.QuotaExceeded, 1)
                : (ErrorKind.RateLimited, 2);
            if (error.Kind != kind || handler.Calls.Count != requests)
            {
                failures.Add($"{value}: {error.Kind} after {handler.Calls.Count}, want {expect}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public async Task A200ThatIsNotTheAnswerIsARetriedServerError()
    {
        var section = Corpus.Data.GetProperty("unreadable");
        var failures = new List<string>();

        foreach (var entry in section.GetProperty("controls").EnumerateArray())
        {
            var (error, _) = await Read("lookup", entry.GetProperty("text").GetString()!);
            if (error is not null)
            {
                failures.Add($"{entry.GetProperty("name")}: {error.Message}, want an answer");
            }
        }
        foreach (var entry in section.GetProperty("cases").EnumerateArray())
        {
            var (error, requests) = await Read("lookup", entry.GetProperty("text").GetString()!);
            if (!Refused(error) || requests != 2)
            {
                failures.Add($"{entry.GetProperty("name")}: {error?.Message ?? "answered"} after {requests}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Theory]
    [InlineData("lookup", "paid-every-detail")]
    [InlineData("lookupAsn", "asn-paid-answer")]
    [InlineData("lookupDomain", "domain-paid-answer")]
    [InlineData("lookupDomain", "domain-paid-unregistered-disposable")]
    public async Task ANullAnywhereButAPlacesPointIsRefused(string call, string name)
    {
        var served = Corpus.Case("lookup", name).GetProperty("body").GetRawText();
        var (whole, _) = await Read(call, served, retries: 0);
        Assert.Null(whole);

        var paths = Paths(JsonNode.Parse(served)!, []).ToList();
        var failures = new List<string>();
        foreach (var path in paths)
        {
            var body = JsonNode.Parse(served)!;
            var holder = path.SkipLast(1).Aggregate(body, (node, step) => step is int i ? node[i]! : node[(string)step]!);
            if (path[^1] is int at)
            {
                holder[at] = null;
            }
            else
            {
                holder[(string)path[^1]] = null;
            }

            var (error, _) = await Read(call, body.ToJsonString(), retries: 0);

            var where = string.Join(".", path);
            var mayBeNull = where is "place.latitude" or "place.longitude";
            if (mayBeNull ? error is not null : !Refused(error))
            {
                failures.Add($"{where}: {error?.Message ?? "answered"}");
            }
        }

        Assert.NotEmpty(paths);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    // A member a release does not know is not judged, or the API could add no nullable one.
    [Fact]
    public async Task AMemberThisReleaseDoesNotKnowMayBeNull()
    {
        var body = JsonNode.Parse(Stub.LookupBody(Ip))!.AsObject();
        body["added_later"] = null;
        body["location"]!["added_later"] = null;

        var (error, _) = await Read("lookup", body.ToJsonString());

        Assert.Null(error);
    }

    private static bool Refused(InternetDataException? error)
        => error is { Kind: ErrorKind.ServerError, Retryable: true, StatusCode: 200 };

    // Every member and list entry of an answer, as the steps that lead to it.
    private static IEnumerable<object[]> Paths(JsonNode node, object[] above)
    {
        var children = node switch
        {
            JsonObject members => members.Select(member => ((object)member.Key, member.Value)),
            JsonArray entries => entries.Select((entry, i) => ((object)i, entry)),
            _ => [],
        };
        foreach (var (step, child) in children)
        {
            object[] path = [.. above, step];
            yield return path;
            if (child is not null)
            {
                foreach (var deeper in Paths(child, path))
                {
                    yield return deeper;
                }
            }
        }
    }

    private static async Task<(InternetDataException? Error, int Requests)> Read(string call, string body, int retries = 1)
    {
        var handler = StubHandler.Always(new Route(body));
        using var client = Stub.Client(
            handler, new InternetDataClientOptions { CacheEnabled = false, Retries = retries });
        var error = await Record.ExceptionAsync(() => call switch
        {
            "lookupAsn" => client.LookupAsnAsync(15169),
            "lookupDomain" => client.LookupDomainAsync("example.com"),
            _ => (Task)client.LookupAsync(Ip),
        });
        return (error is null ? null : Assert.IsType<InternetDataException>(error), handler.Calls.Count);
    }
}
