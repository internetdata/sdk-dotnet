using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The shared <c>notAddresses</c> cases. The address is a path of its own on the API, so a text that
/// is no address is refused before anything is sent, in words that never repeat it: a visitor may
/// have written it.
/// </summary>
public class NotAddressTests
{
    private const string Refusal =
        "not an IP address: look up an AS with LookupAsnAsync, and a domain with LookupDomainAsync";

    [Fact]
    public async Task TextThatIsNoAddressIsRefusedWithNothingSent()
    {
        var section = Corpus.Data.GetProperty("notAddresses");
        var starts = section.GetProperty("expect").GetProperty("messageStarts").GetString()!;
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody("8.8.8.8"))));
        using var client = Stub.Client(handler);
        var failures = new List<string>();

        foreach (var entry in section.GetProperty("texts").EnumerateArray())
        {
            var text = entry.GetString()!;
            var error = await Record.ExceptionAsync(() => client.LookupAsync(text));
            if (error is not InternetDataException
                {
                    Kind: ErrorKind.BadRequest, Retryable: false, StatusCode: null, Message: Refusal,
                }
                || !Refusal.StartsWith(starts, StringComparison.Ordinal))
            {
                failures.Add($"'{text}': {error?.Message ?? "answered"}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.Empty(handler.Calls);
    }
}
