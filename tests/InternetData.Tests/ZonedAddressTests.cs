using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// A zone (<c>fe80::1%eth0</c>) names one of the caller's interfaces and is no part of the address,
/// so an address is judged without it, while the answer and a batch's key keep the text as passed.
/// </summary>
public class ZonedAddressTests
{
    // The last zone is one .NET's parser refuses, so only the text cut before it answers.
    [Theory]
    [InlineData("fe80::1%eth0")]
    [InlineData("::1%lo")]
    [InlineData("fe80::1%12")]
    [InlineData("::ffff:10.0.0.1%eth0")]
    [InlineData("fe80::1%eth0/64")]
    public async Task AZonedBogonSendsNoRequestAndKeepsItsText(string ip)
    {
        var handler = StubHandler.Lookups(new Dictionary<string, Route>());
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 });

        Assert.True(Bogon.IsBogon(ip));
        var result = await client.LookupAsync(ip);
        Assert.True(result.IsBogon);
        Assert.Equal(ip, result.Ip);

        // Beside the plain address it carries, which is an entry of its own.
        var got = await client.LookupBatchAsync(new[] { "10.0.0.1", ip });
        Assert.Equal(new[] { "10.0.0.1", ip }, got.Keys.ToArray());
        Assert.Equal(ip, got[ip].Result?.Ip);
        Assert.Equal("10.0.0.1", got["10.0.0.1"].Result?.Ip);

        // The middleware hands the client whatever its selector read.
        var core = new Core<string>(
            new MiddlewareOptions<string> { Client = client, OnWarn = _ => { } }, peer => peer);
        var lookup = await core.EvaluateAsync(ip);
        Assert.Null(lookup!.Error);
        Assert.Equal(ip, lookup.Result?.Ip);
        Assert.Empty(handler.Calls);
    }

    // .NET reads a bracketed address, port and all, where the zone ends at the bracket. A lookup
    // refuses brackets, so only the check and a batch, whose addresses are not checked, see one.
    [Fact]
    public async Task ABracketedAddressWithAZoneIsStillJudged()
    {
        const string Bracketed = "[fe80::1%5]:443";
        var handler = StubHandler.Lookups(new Dictionary<string, Route>());
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 });

        Assert.True(Bogon.IsBogon(Bracketed));
        var got = await client.LookupBatchAsync(new[] { Bracketed });

        Assert.Equal(Bracketed, got[Bracketed].Result?.Ip);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task AZonedPublicAddressIsSentAsPassed()
    {
        const string Zoned = "2606:4700:4700::1111%eth0";
        var handler = StubHandler.Lookups(new Dictionary<string, Route>());
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 });

        Assert.False(Bogon.IsBogon(Zoned));
        var refused = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Zoned));

        // The API's own refusal, from the one request it was sent.
        Assert.Equal(ErrorKind.BadRequest, refused.Kind);
        Assert.Equal(400, refused.StatusCode);
        Assert.Equal(Zoned, Uri.UnescapeDataString(Assert.Single(handler.Calls).TrimStart('/')));
    }

    // IPv4 has no zones, so this is no address, and a lookup refuses it before any request.
    [Fact]
    public async Task AnIPv4AddressWithAZoneIsNoAddress()
    {
        var handler = StubHandler.Lookups(new Dictionary<string, Route>());
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 0 });

        Assert.False(Bogon.IsBogon("10.0.0.1%eth0"));
        var refused = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync("10.0.0.1%eth0"));

        Assert.Equal(ErrorKind.BadRequest, refused.Kind);
        Assert.Null(refused.StatusCode);
        Assert.Empty(handler.Calls);
    }
}
