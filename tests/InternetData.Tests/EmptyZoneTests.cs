using Xunit;

namespace InternetData.Tests;

/// <summary>A <c>%</c> with no zone after it makes no address, though .NET's parser takes one.</summary>
public class EmptyZoneTests
{
    [Theory]
    [InlineData("fe80::1%")]
    [InlineData("[fe80::1%]")]
    [InlineData("::1%")]
    public void AnEmptyZoneIsNoBogon(string ip) => Assert.False(Bogon.IsBogon(ip));

    // A batch sends such an entry as it was passed, for the API to refuse, never as the IPv4
    // address it would carry if it were one.
    [Fact]
    public async Task ABatchSendsAMappedAddressWithAnEmptyZoneAsPassed()
    {
        const string Text = "::ffff:8.8.8.8%";
        var sent = new List<string>();
        var handler = new StubHandler(request =>
        {
            sent.AddRange(StubHandler.Ips(request));
            return StubHandler.Json(new Route("""{"results":{},"errors":{}}"""));
        });
        using var client = Stub.Client(handler);

        await client.LookupBatchAsync([Text]);

        Assert.Equal([Text], sent);
    }
}
