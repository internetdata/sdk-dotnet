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
var oauth = corpus.GetProperty("oauth").GetProperty("responses");
string Served(string name) => oauth.GetProperty(name)[0].GetProperty("body").GetRawText();
var routes = new Dictionary<string, string>
{
    ["/.well-known/oauth-authorization-server"] = Served("metadata"),
    ["/oauth/device_authorization"] = Served("deviceAuthorization"),
    ["/oauth/token"] = Served("token"),
    ["/oauth/register"] = """{"client_id":"registered","client_id_issued_at":1,"client_name":"app","redirect_uris":["https://app.example.test/callback"],"token_endpoint_auth_method":"none"}""",
    ["/batch"] = "{\"results\":{\"" + ip + "\":" + body + "},\"errors\":{}}",
    ["/" + ip] = body,
};
using var client = new InternetDataClient(
    new HttpClient(new Canned(routes)),
    new InternetDataClientOptions { ApiKey = "k", CacheEnabled = false, Retries = 0 });

Print(await client.LookupAsync(ip));
var batch = (await client.LookupBatchAsync(new[] { ip }))[ip];
Print(batch.Result ?? throw new InvalidOperationException($"the batch failed: {batch.Error?.Message}"));

// OAuth's calls build and read their own JSON.
var metadata = await client.Oauth.MetadataAsync();
var registered = await client.Oauth.RegisterAsync(new[] { "https://app.example.test/callback" });
var device = await client.Oauth.DeviceAuthorizationAsync("cli");
var token = await client.Oauth.ExchangeRefreshTokenAsync("cli", "refresh");
Console.WriteLine($"oauth {metadata.TokenEndpoint} {registered.ClientId} {device.UserCode} {token.AccessToken}");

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

internal sealed class Canned(IReadOnlyDictionary<string, string> routes) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(routes[request.RequestUri!.AbsolutePath], Encoding.UTF8, "application/json"),
            RequestMessage = request,
        });
}
