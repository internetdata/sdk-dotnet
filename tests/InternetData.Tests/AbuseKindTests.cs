using System.Text.Json.Nodes;

using Xunit;

namespace InternetData.Tests;

public class AbuseKindTests
{
    // How the registry lists the contact: any string, so a value this release has not seen reads.
    [Theory]
    [InlineData("role")]
    [InlineData("irt")]
    [InlineData("")]
    [InlineData("a kind added later")]
    public async Task TheAbuseContactsKindIsATypedMember(string kind)
    {
        var body = JsonNode.Parse(Stub.LookupBody("1.1.1.1"))!;
        body["abuse"] = new JsonObject { ["email"] = "abuse@example.com", ["kind"] = kind };
        using var client = Stub.Client(StubHandler.Always(new Route(body.ToJsonString())));

        var result = await client.LookupAsync("1.1.1.1");

        Assert.Equal(kind, result.Abuse!.Kind);
    }

    [Fact]
    public async Task ABogonsKindIsEmpty()
    {
        using var client = new InternetDataClient();

        var result = await client.LookupAsync("192.168.1.1");

        Assert.Equal("", result.Abuse!.Kind);
    }
}
