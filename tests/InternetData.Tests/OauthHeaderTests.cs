using Xunit;

namespace InternetData.Tests;

/// <summary>
/// An authorization server's answer keeps its headers as received. Through 4.5.2 .NET rewrote a
/// <c>Retry-After</c> in no form the library reads into one it does, a date with an offset among them.
/// </summary>
public class OauthHeaderTests
{
    [Theory]
    [InlineData("Thu, 31 Dec 2099 07:00:00 +0000")]
    [InlineData("Thu, 31 Dec 2099 07:00:00 UTC")]
    public async Task ARetryAfterInNoFormTheLibraryReadsIsReadAsSent(string value)
    {
        var headers = new Dictionary<string, string> { ["Retry-After"] = value };
        using var client = Stub.Client(
            StubHandler.Always(new Route("{}", 429, headers)),
            new InternetDataClientOptions { Retries = 0, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.Oauth.MetadataAsync());

        Assert.Null(failure.RetryAfter);
        Assert.Equal(ErrorKind.QuotaExceeded, failure.Kind);
    }
}
