using System.Net;
using System.Text;
using System.Text.Json;

using InternetData;
using InternetData.Middleware;

// Looks one address up, alone and in a batch, and prints what it read, so scripts/check-trim.sh
// can compare a trimmed publish with an untrimmed one. The API is stood in for by the test corpus.
var corpus = JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
var body = corpus.GetProperty("lookup").EnumerateArray()
    .Single(c => c.GetProperty("name").GetString() == "paid-every-detail")
    .GetProperty("body").GetRawText();
var ip = JsonDocument.Parse(body).RootElement.GetProperty("ip").GetString()!;
using var client = new InternetDataClient(
    new HttpClient(new Canned(ip, body)),
    new InternetDataClientOptions { ApiKey = "k", CacheEnabled = false, Retries = 0 });

Print(await client.LookupAsync(ip));
var batch = (await client.LookupBatchAsync(new[] { ip }))[ip];
Print(batch.Result ?? throw new InvalidOperationException($"the batch failed: {batch.Error?.Message}"));

static void Print(Result r)
{
    Console.WriteLine($"{r.Ip} vpn={r.IsVpn} tor={r.IsTor} hosting={r.IsHosting} bot={r.IsBot}");
    Console.WriteLine($"location {r.Location.Country} {r.Location.City} {r.Location.Latitude}");
    Console.WriteLine($"asn {r.Asn.Number} {r.Asn.Name} {r.Asn.Type} company {r.Company?.Name} abuse {r.Abuse?.Email}");
    Console.WriteLine($"vpn {r.Vpn?.Provider} {r.Vpn?.LastSeen} hosting {r.Hosting?.Provider} resproxy {r.Resproxy?.Hits}");
    Console.WriteLine($"bot {r.Bot?.Provider} {r.Bot?.LastSeen} web {r.Web?.Count} {r.Web?.FirstOrDefault()?.Port}");
    Console.WriteLine($"whois {r.Whois?.Org} hosted {r.HostedDomains?.Total}");
    var here = new Condition { ["location"] = new Condition { ["country"] = r.Location.Country } };
    Console.WriteLine($"condition {Condition.Matches(new[] { here }, r)}");
}

internal sealed class Canned(string ip, string body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var answer = request.Method == HttpMethod.Post
            ? $$"""{"results":{"{{ip}}":{{body}}},"errors":{}}"""
            : body;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(answer, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        });
    }
}
