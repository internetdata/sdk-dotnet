# [<img src="https://s3.internetdata.io/internetdata-public/brand/mark.svg" alt="InternetData" height="28"/>](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet) InternetData .NET Client Library

[![NuGet](https://img.shields.io/nuget/v/InternetData.svg)](https://www.nuget.org/packages/InternetData)
[![license](https://img.shields.io/nuget/l/InternetData.svg)](LICENSE)

The official .NET client library for the [InternetData](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet) API.

It tells you what every InternetData database says about an IP address, an AS or a domain, and downloads the IP and ASN databases your organization is licensed for, with their build metadata, checksums and download history.

## Getting Started

```bash
dotnet add package InternetData
```

Targets .NET 8 and newer.

## Usage

**Start with a free API key**, no card needed: create one in the [console](https://app.internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet) and pass it in. A free key answers the basics on its organization's quota: the Tor, relay and anycast flags, the hostname, `location` to the country and `asn` without its `type`, an AS's registry row, and a domain's registration and record-type flags. Past the quota, each lookup raises `QuotaExceeded` until the quota resets. A paid plan answers more, the company and its abuse contact, the VPN and proxy flags, the city, WHOIS, the services and a domain's records among them, at the volume you need ([pricing](https://internetdata.io/pricing?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet)).

```csharp
using InternetData;

var apiKey = Environment.GetEnvironmentVariable("INTERNETDATA_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException("set INTERNETDATA_API_KEY to your API key");
}
using var client = new InternetDataClient(apiKey);

var result = await client.LookupAsync("8.8.8.8");
Console.WriteLine(result.IsAnycast);          // True
Console.WriteLine(result.Location.Country);   // US
Console.WriteLine(result.Asn.Name);           // Google LLC
```

A key that is given but null or blank is not sent: the client warns on `Console.Error` as it is built, once for one options object, and the answers hold the basic fields alone.

### A paid plan's fields

A paid plan answers more: the VPN, proxy, hosting and CDN flags, the row behind each flag, the address's company and its abuse contact, the city and coordinates, the Whois and RWhois records and how many domains an address hosts, and `user_agent`, when you send the user agent of the request you are deciding on (below), each on a plan that includes it. A member a plan does not include is absent (`null`), never `false`.

```csharp
var result = await client.LookupAsync("146.70.116.130");
Console.WriteLine(result.IsVpn);              // True, on a paid plan
Console.WriteLine(result.Vpn?.Provider);      // mullvad, on a paid plan
Console.WriteLine(result.Location.City);      // Vienna, on a paid plan
Console.WriteLine(result.Bot?.ProviderName);  // Google, for a crawler's address, on a paid plan that includes it
```

`IsIspproxy` and `Ispproxy` (`is_ispproxy` and `ispproxy` on the wire) are a paid plan's members too, where the plan includes them: an ISP proxy, a proxy server in a datacenter on address space an internet service provider registers or announces, so you can treat it apart from a datacenter proxy.

`IsPlace` (`is_place`) says on a paid plan whether the address's range serves a place, such as an airport, a hotel or a campus, and `Place` (`place`) names it on a paid plan that includes it: `Category`, `Name`, `Brand`, `City`, `Region`, `Country`, `Iata` and `Confidence`, and the place's `Latitude` and `Longitude`, as exact as `CoordPrecision` says (`place`, `address`, `postal_code` or `city`). A place that moves has no point: both are `null`, never `0`.

```csharp
var result = await client.LookupAsync("37.218.227.5");
Console.WriteLine(result.IsPlace);            // True, on a paid plan
Console.WriteLine(result.Place?.Name);        // the place's name, on a paid plan that includes it
Console.WriteLine(result.Place?.Latitude);    // a double, or null for a place that moves
```

### When the quota is spent

The API answers a spent quota with a `429`, raised as an `InternetDataException` whose `Kind` is `QuotaExceeded`. It carries no `Retry-After`, since the quota lasts until it resets, so it is never retried. A paid key whose organization's overage cap is reached gets the same refusal.

```csharp
try
{
    var result = await client.LookupAsync("146.70.116.130");
    Console.WriteLine(result.IsVpn);
}
catch (InternetDataException e) when (e.Kind == ErrorKind.QuotaExceeded)  // Retryable is false, StatusCode is 429
{
    Console.Error.WriteLine("the quota is spent until it resets");
}
```

An answer that carries `CapReached` true (none does today) raises a `CappedAnswerException<Result>`, kind `QuotaExceeded`, with the answer as `Result`, so a program built on the fields never runs on without them unnoticed. It is never retried and there is no option that turns it off. An AS raises a `CappedAnswerException<AsnLookupResponse>`, a domain a `CappedAnswerException<DomainLookupResponse>` and `MyIpAsync` a `CappedAnswerException<Result>`. In a batch a refused entry's value is the error, as a failing address's is, and the batch still returns. A web app's [middleware](https://www.nuget.org/packages/InternetData.AspNetCore) treats either as a failed lookup: the request passes with nothing attached, or is refused with `FailClosed`.

### An AS or a domain

```csharp
var asn = await client.LookupAsnAsync(15169);
Console.WriteLine(asn.Name);           // Google LLC
Console.WriteLine(asn.Prefixes?.Count); // every prefix it announces, on a paid plan

var domain = await client.LookupDomainAsync("example.com");
Console.WriteLine(domain.IsRegistered); // True
Console.WriteLine(domain.Dns?.Mx.Count); // its MX records, on a paid plan
```

Neither is cached or batched, and both take the same per-call `LookupOptions` as `LookupAsync`, which takes an IP address alone: it refuses an AS or a domain as a `BadRequest` before sending anything.

### Your own address

```csharp
var result = await client.MyIpAsync();
Console.WriteLine(result.Ip);   // the address we saw this call come from
```

Same answer `LookupAsync` would give for that address, and the same cost against your organization's quota. It is deliberately not cached: which address you are is the whole question, and a machine that moves between networks would otherwise be told where it used to be.

### A visitor's user agent

Pass the `User-Agent` of the request you are deciding on, and on a paid plan that includes it the answer says whether this address bears it out: a crawler claiming to be Googlebot from an address Google does not vouch for comes back `Spoofed`.

```csharp
var result = await client.LookupAsync(visitorIp, new LookupOptions { UserAgent = visitorUserAgent });
Console.WriteLine(result.UserAgent?.Agent);     // Googlebot
Console.WriteLine(result.UserAgent?.Kind);      // bot
if (result.UserAgent?.Verdict == Verdict.Verified)
{
    // the agent's operator vouches for this address
}
```

`Verdict` is `Verified`, `Spoofed`, `Unverifiable` (a bot no published list can confirm) or `Not_bot` (a browser, an app or a script), and a value the API adds later comes back as served (`Verdict.Value`). `MyIpAsync` takes one too, and a batch takes each address's in `BatchOptions.UserAgents`, keyed by the address as you list it; an AS, a domain and `MyEntitlementAsync` refuse one. The answer is cached on the address and the agent together. `UserAgent` is `null` when none was sent, in the basics, and for a private address, which is answered locally. The [ASP.NET Core middleware](https://www.nuget.org/packages/InternetData.AspNetCore) sends each request's own with `AllowBots` when it names a crawler, and never refuses a verified crawler. Any other agent, or none, is not sent, since its verdict could only be `Not_bot`. One address is looked up with at most four crawler agents an hour: past those its lookup sends none, and a request passes as a crawler only where the answer's `Bot.Verified` is true. The attached lookup's `AgentWithheld` is true where a crawler's agent was not sent.

### Your plan and usage

```csharp
var acct = await client.MyEntitlementAsync();
Console.WriteLine(acct.Plan.Key);         // the plan your key is on
Console.WriteLine(acct.Plan.Name);        // its name to show, "Free" on the free plan
Console.WriteLine(acct.Usage.Requests);   // requests counted in the window
Console.WriteLine(acct.Usage.WindowEnd);  // when the quota resets
```

Usage counts against your organization's quota, from `WindowStart` to `WindowEnd`: the same number a lookup is gated on. `HardLimit` is where answers stop (on the free plan, the quota); `null` means never, the normal state of a paid plan with no overage cap, which is not the same as zero. It needs a key, and it's never cached.

### Batch lookup

Look up many addresses at once. Bogons and cached answers are handled locally, and everything else goes to the batch endpoint in chunks of up to 1000 addresses and 512 KB, in parallel. The batch endpoint needs a paid plan:

```csharp
var results = await client.LookupBatchAsync(new[] { "146.70.116.130", "8.8.8.8", "1.1.1.1" });

foreach (var (ip, answer) in results)
{
    if (!answer.IsSuccess)
    {
        Console.Error.WriteLine($"{ip}: {answer.Error!.Message}");
        continue;
    }
    Console.WriteLine($"{ip}: {answer.Result!.Asn.Name}");
}
```

Results are keyed by address, in the order you first listed each one, so duplicates in your list collapse into a single entry and one address failing never loses the rest: it carries its error as its value, with the status the API would have given that address on its own.

How many chunks are in flight at once, how many times a failed chunk is retried, and how long each attempt at a chunk may take, are configurable per call:

```csharp
var results = await client.LookupBatchAsync(manyIps, new BatchOptions
{
    Concurrency = 4,
    Retries = 4,
    RequestTimeout = TimeSpan.FromSeconds(10),
});
```

### Caching

Answers are cached by default, so repeat lookups of the same address are free:

```csharp
var apiKey = Environment.GetEnvironmentVariable("INTERNETDATA_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException("set INTERNETDATA_API_KEY to your API key");
}
using var client = new InternetDataClient(apiKey);

var result = await client.LookupAsync("8.8.8.8");
Console.WriteLine(result.Asn.Name);    // Google LLC, API request

var result2 = await client.LookupAsync("8.8.8.8");
Console.WriteLine(result2.Asn.Name);   // Google LLC, no API request, result was cached
```

You can change the default cache variables (max size, TTL, etc) on initialization, or even disable it:

```csharp
using var client = new InternetDataClient(new InternetDataClientOptions
{
    CacheSize = 50_000,
    CacheTtl = TimeSpan.FromHours(6),
});

using var noCache = new InternetDataClient(new InternetDataClientOptions { CacheEnabled = false });
```

A capped answer (`CapReached` true, which no answer carries today) is cached for a minute at most, and each lookup that finds it there raises `CappedAnswerException<Result>` again: a busy address costs one request a minute, never one per call.

The cache belongs to the client instance, never to the process, because two keys can be on different plans and so entitled to different fields.

### Private and reserved addresses

Private, loopback, link-local, documentation and multicast addresses (and their IPv6 equivalents, including the 6to4 and Teredo ranges) are in no database. The library answers them locally, so they cost no request and no quota:

```csharp
var result = await client.LookupAsync("192.168.1.1");
result.IsBogon;   // True
result.IsVpn;     // False
```

The check is available on the client, which is handy when your inputs are addresses anyway:

```csharp
client.IsBogon("10.0.0.1");   // True
client.IsBogon("8.8.8.8");    // False
```

It is also available on its own, if you want it without a client:

```csharp
InternetData.Bogon.IsBogon("10.0.0.1");   // True
```

### Database downloads

If your key carries the `db.download` scope, the databases your organization is licensed for are available through `client.Database`, which is where the sibling VPNDetection library keeps the same seven calls:

```csharp
foreach (var db in await client.Database.ListAsync())
{
    Console.WriteLine($"{db.Base}: {db.Standing}");   // bogon_ip: licensed
}
```

A license covers a database FAMILY, while a download names one of its versions, so the IDs you pass to the other calls come from `Versions`:

```csharp
var family = (await client.Database.ListAsync()).First(db => db.Standing == Standing.Licensed);
var id = family.Versions[^1].Id;              // "bogon_ip_v1"
var formats = family.Versions[^1].Formats;    // [Csvgz, Mmdb]
```

#### Downloading a database

`DownloadAsync` streams to a path, so nothing bigger than a chunk is ever held in memory:

```csharp
var written = await client.Database.DownloadAsync(id, DatabaseFormat.Csvgz, $"{id}.csv.gz");
```

The library checks the file for you: it takes the SHA-256 of what arrives and compares it with the one the API sends for that file. The bytes land in a `.part` file of their own beside the path, which replaces the file at the path only once they match. A transfer that dies half way, or a file that doesn't match, throws an `InternetDataException` of kind `Network` and leaves the old file as it was. A local failure such as a full disk stays an `IOException`. A process killed part way can't clean up, so its `<path>.<12 characters>.part` file stays, and a scheduled job should remove old ones.

For a small database, take the bytes directly:

```csharp
var bytes = await client.Database.DownloadBytesAsync("bogon_asn_v1", DatabaseFormat.Csvgz);
```

The bytes are checked the same way before they are returned. This holds the whole file in memory, and the catalog spans seven orders of magnitude, so check `MetadataAsync` first for anything you have not measured.

#### Handing the transfer to something else

The API answers a download with a `302` to a time-limited URL that carries its own authorization, so `DownloadUrlAsync` gives you a link you can pass to a downloader, a job queue or another machine without passing your key along with it:

```csharp
var url = await client.Database.DownloadUrlAsync(id, DatabaseFormat.Mmdb);
```

The library follows nothing: you get the link, not the file, so checking what you fetch from it is yours. The link only has to be valid when a transfer starts, so one already running isn't cut off when it lapses.

Because a `302` is the answer, an `HttpClient` you supply yourself must not follow redirects, or it would fetch the whole database in place of the link. A client that does follow them is refused with a clear error rather than quietly downloading gigabytes.

#### Downloading a named build

Each download call fetches the build that is live unless you name one. A `database.updated` webhook names the build it announces and carries its `sha256`, so a receiver that downloads after the next publish asks for that build to get the file the hash is of:

```csharp
await client.Database.DownloadAsync("vpn_ip_v1", DatabaseFormat.Mmdb, "./vpn_ip_v1.mmdb", build);
```

A build is kept 7 days. Past that the call throws `BadRequest` with the message `BUILD_GONE`, and downloading without a build fetches the live one.

#### Is today's build worth fetching?

`MetadataAsync` carries the build date, the row count and a size per format, without downloading anything:

```csharp
var metadata = await client.Database.MetadataAsync(id);
Console.WriteLine($"{metadata.Updated} {metadata.Entries} rows, {metadata.Size["csvgz"]} bytes");
Console.WriteLine(metadata.UpdateFreq);          // "daily"
```

#### Checksums of the live build

`ChecksumsAsync` gives the digests of the build your license gets now, for a file you fetch from a link yourself. A download the library makes is already checked.

```csharp
var sums = await client.Database.ChecksumsAsync(id, DatabaseFormat.Csvgz);
Console.WriteLine(sums.Sha256);
```

#### What has been downloaded

Your organization's recent attempts, newest first. Refusals are listed too, which is what answers "it stopped working":

```csharp
foreach (var attempt in await client.Database.DownloadsAsync(limit: 20))
{
    Console.WriteLine($"{attempt.Created:u} {attempt.DatasetId} {attempt.Outcome} {attempt.Bytes}");
}
```

### Errors

Failures throw an `InternetDataException` carrying a `Kind` and a `Retryable` flag:

```csharp
try
{
    await client.LookupAsync("1.1.1.1");
}
catch (InternetDataException e)
{
    Console.Error.WriteLine($"{e.Kind} {e.Retryable} {e.StatusCode} {e.Message}");
}
```

`Kind` is one of `BadRequest`, `Unauthorized`, `Forbidden`, `RateLimited`, `QuotaExceeded`, `ServerError` or `Network`. `Message` is the API's own reason, so a license refusal reads `NOT_LICENSED` rather than `403`.

Note that `RateLimited` and `QuotaExceeded` both arrive as HTTP 429 and are not the same thing. A rate limit carries `Retry-After` and retrying later works, so the library retries it for you; `QuotaExceeded` is a `429` without it: the organization's quota is spent (or a paid key's overage cap is reached), and it lasts until the quota resets, so the library never retries it (above).

Each attempt is abandoned after 30 seconds by default (`RequestTimeout` on the options), which fails as a retryable `Network` error. One call can set its own, longer or shorter:

```csharp
var result = await client.LookupAsync("8.8.8.8", new LookupOptions { RequestTimeout = TimeSpan.FromSeconds(5) });
```

### Dependency injection

Register one shared client. The answer cache lives in the client, so one built per request scope starts empty every time and pays for a lookup the last scope already made. In a web app, bound each lookup tightly too, so an unreachable API costs a request seconds rather than minutes:

```csharp
services.AddSingleton(new InternetDataClient(new InternetDataClientOptions
{
    ApiKey = builder.Configuration["InternetData:ApiKey"],
    RequestTimeout = TimeSpan.FromSeconds(2),
    Retries = 0,
}));
```

The client also takes an `HttpClient`, so it can register as a typed client and pick up your handler pipeline, pooling and resilience policies:

```csharp
services.AddSingleton(new InternetDataClientOptions { ApiKey = builder.Configuration["InternetData:ApiKey"] });
services.AddHttpClient<InternetDataClient>(http => http.Timeout = TimeSpan.FromSeconds(2))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
```

A typed client is transient, so each scope gets a new `InternetDataClient` with a cache of its own. A borrowed `HttpClient` keeps its own `Timeout`, 100 seconds unless you set one, so `RequestTimeout` on the options does not apply to it; a per-call `RequestTimeout` still does.

### What you can see

`ListAsync` returns the catalog as your organization is entitled to see it.

### Sign in with OAuth (device flow)

A program running on the person's own machine can let them sign in with a browser and pick one of their API keys, instead of asking them to paste it:

```csharp
using var client = new InternetDataClient();

var device = await client.Oauth.DeviceAuthorizationAsync(
    "your-client-id", new DeviceAuthorizationOptions { Scope = "account.read apikeys.read apikeys.reveal" });
Console.WriteLine($"Open {device.VerificationUri} and enter {device.UserCode}");

var token = await client.Oauth.PollDeviceTokenAsync("your-client-id", device);
if (token.Apikey is null)
{
    throw new InvalidOperationException("no API key came back: none was picked, or it can't be shown again");
}
using var keyed = new InternetDataClient(new InternetDataClientOptions { ApiKey = token.Apikey });
```

A denied sign-in throws `OauthAccessDeniedException` and a code that ran out `OauthExpiredTokenException`. `client.Oauth.RevokeAsync("your-client-id", token.RefreshToken)` signs the machine out again. Only a client we registered, such as our CLI, can use the device flow: an app of your own signs people in with the authorization code flow below.

### Sign in with OAuth (authorization code)

An app that can take a browser redirect signs the person in there instead, with a PKCE pair made for that one sign-in:

```csharp
using var client = new InternetDataClient();
var redirectUri = "http://127.0.0.1:8765/callback";
var pkce = client.Oauth.CreatePkce();

var url = client.Oauth.AuthorizationUrl("your-client-id", redirectUri, pkce.Challenge,
    new AuthorizationUrlOptions { Scope = "apikeys.use", State = "your-state" });
// Open url in the browser. Its redirect to redirectUri carries code and state.
var token = await client.Oauth.ExchangeAuthorizationCodeAsync("your-client-id", code, pkce.Verifier, redirectUri);
```

Check that `state` came back as you sent it before you exchange `code`, which works once. The client ID can also be the https URL of a client metadata document your app serves, and such an app is never handed a key, so `token.Apikey` stays `null`.

### Register a client

An app with no client ID, and no client metadata document to use as one, registers itself, then signs in with the `ClientId` it gets back as the client ID for `AuthorizationUrl` and `ExchangeAuthorizationCodeAsync`:

```csharp
using var client = new InternetDataClient();
var registration = await client.Oauth.RegisterAsync(new[] { "http://127.0.0.1:8765/callback" },
    new RegisterOptions { ClientName = "Your App" });
```

Each redirect URI must be https on a public host name, or http on a loopback address, which then matches any port. Nothing is kept until a person approves the client, so an app with no client ID saved can register again.

### Absent is not false

The basics leave out the VPN, proxy, hosting, CDN, bot, carrier, satellite, SSH, SMTP, web, DNS resolver, BitTorrent and place flags, the city and coordinates, the AS's type, and the address's company and its abuse contact. Those members are `null` on an answer without them, which means "not in your plan" rather than "checked, and no": never `false`, an empty string or an empty object. A key past its organization's quota, or a paid key's overage cap, is refused with a `429` rather than answered with fewer fields (above).

```csharp
result.IsHosting ?? false     // when you only want the flag
result.IsHosting is null      // in the basics: not in your plan
result.IsBot is null          // in the basics: not in your plan, whatever the address
result.Bot is null            // in the basics: not in your plan
result.IsPlace is null        // in the basics: not in your plan
result.Place is null          // in the basics: not in your plan
result.Location.City is null  // in the basics: not in your plan
result.Asn.Type is null       // in the basics: not in your plan
result.Company is null        // in the basics: not in your plan
result.Abuse is null          // in the basics: not in your plan
```

### A value the API adds

A plan's tier, a database's standing and license type, a format, a download's outcome and a user agent's verdict are each a class with a property per value this release knows. A value the API adds later reads as itself rather than failing the call, so compare with `==` and keep a fallback:

```csharp
if (database.Standing == Standing.Licensed) { /* download it */ }
database.Standing.Value    // "licensed", as the API spells it
database.Standing.IsKnown  // false for a value added after this release
Standing.Known             // every value this release knows
```

A format you pass in must be one of `DatabaseFormat.Known`; any other is refused with an `ArgumentException` before a request is made.

## Other Libraries

There are official InternetData client libraries available for many languages including PHP, Python, Go, Java, and Ruby. See our GitHub at https://github.com/internetdata for more.

## About InternetData

Geolocation, anonymity, ownership, network, service and domain data for any IP address, AS or domain, by API or as databases you download.

[<picture><source media="(prefers-color-scheme: dark)" srcset="https://s3.internetdata.io/internetdata-public/brand/logo-dark.svg"><img src="https://s3.internetdata.io/internetdata-public/brand/logo.svg" alt="InternetData" height="40"/></picture>](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet)

## License

This project is licensed under the [MIT License](LICENSE).
