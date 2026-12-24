using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The spec gives <c>first_seen</c> and <c>last_seen</c> <c>format: date</c>. The ones the library
/// hands over as strings are read as a calendar day alone, as the <c>DateOnly</c> members are:
/// through 4.5.2 any string came back as served.
/// </summary>
public class DayMemberTests
{
    private const string Ip = "45.83.91.1";

    public static TheoryData<string> NotADay() =>
    [
        "x",
        "yesterday",
        "2026-13-45",
        "2026-02-30",
        "2026-11-15T10:00:00Z",
        "2026-11-15+05",
        "2026-11-15\n",
        "٢026-11-15",
        "",
    ];

    [Theory]
    [MemberData(nameof(NotADay))]
    public async Task ABotsLastSeenThatIsNotADayIsARetriedServerError(string value)
    {
        var body = JsonSerializer.Serialize(new { first_seen = "2026-08-04", last_seen = value });
        var answer = Stub.LookupBody(Ip).TrimEnd().TrimEnd('}') + ",\"is_bot\":true,\"bot\":" + body + "}";
        var handler = new StubHandler(_ => StubHandler.Json(new Route(answer)));
        using var client = Stub.Client(
            handler, new InternetDataClientOptions { ApiKey = "k", Retries = 1, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Ip));

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(200, failure.StatusCode);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task ADayIsReadAsServed()
    {
        var answer = Stub.LookupBody(Ip).TrimEnd().TrimEnd('}')
            + ",\"is_bot\":true,\"bot\":{\"first_seen\":\"2026-08-04\",\"last_seen\":\"2028-02-29\"}}";
        using var client = Stub.Client(
            new StubHandler(_ => StubHandler.Json(new Route(answer))),
            new InternetDataClientOptions { ApiKey = "k", CacheEnabled = false });

        var result = await client.LookupAsync(Ip);

        Assert.Equal("2026-08-04", result.Bot!.FirstSeen);
        Assert.Equal("2028-02-29", result.Bot.LastSeen);
    }

    // Every string member of an answer named first_seen or last_seen is in the table, so one a new
    // spec adds cannot be handed over unread.
    [Fact]
    public void EveryDateHeldAsTextIsInTheTable()
    {
        var assembly = typeof(InternetDataClient).Assembly;
        var held = assembly.GetTypes()
            .Where(type => type.Namespace == "InternetData" && type.IsClass)
            .SelectMany(type => type.GetProperties()
                .Where(property => property.PropertyType == typeof(string))
                .Select(property => (type, name: property
                    .GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute), false)
                    .Cast<System.Text.Json.Serialization.JsonPropertyNameAttribute>()
                    .SingleOrDefault()?.Name)))
            .Where(member => member.name is "first_seen" or "last_seen")
            // A domain's web page is the one the spec gives no `format: date`: its day may be empty.
            .Where(member => member.type != typeof(DomainWeb))
            .Select(member => $"{member.type.Name}.{member.name}")
            .Order()
            .ToList();

        var listed = WireClient.DayMembers
            .SelectMany(entry => entry.Value.Select(name => $"{entry.Key.Name}.{name}"))
            .Order()
            .ToList();

        Assert.Equal(25, listed.Count);
        Assert.Equal(held, listed);
    }
}
