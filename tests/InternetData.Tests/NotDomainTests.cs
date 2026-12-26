using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A domain is a path of its own on the API, and a URL resolves <c>.</c> and <c>..</c> out of one,
/// so those and a blank text are refused before anything is sent.
/// </summary>
public class NotDomainTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task ATextThatIsNoDomainIsRefusedWithNothingSent(string domain)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route("""{"error":"not found"}""", 404)));
        using var client = Stub.Client(handler);

        var error = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupDomainAsync(domain));

        Assert.Equal(ErrorKind.BadRequest, error.Kind);
        Assert.Null(error.StatusCode);
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [InlineData("...")]
    [InlineData("a..")]
    [InlineData("..%2F")]
    [InlineData("example.com.")]
    public async Task AnyOtherTextIsStillAskedAsADomain(string domain)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route("""{"error":"not a domain"}""", 400)));
        using var client = Stub.Client(handler);

        await Assert.ThrowsAsync<InternetDataException>(() => client.LookupDomainAsync(domain));

        Assert.StartsWith("/domain/", Assert.Single(handler.Calls), StringComparison.Ordinal);
    }
}
