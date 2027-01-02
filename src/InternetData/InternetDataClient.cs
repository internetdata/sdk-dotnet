using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;

namespace InternetData;

/// <summary>
/// A client for the InternetData API.
/// </summary>
/// <remarks>
/// <para>Build one and keep it: it owns a connection pool and a cache, both of which are wasted if
/// it is rebuilt per request. It is safe to use from several threads at once.</para>
/// <para>The cache is per instance, so an answer is never shared between two clients holding
/// different API keys and therefore entitled to different fields.</para>
/// <para>Pass the API key you were issued: create a free one in the console at
/// https://app.internetdata.io.</para>
/// </remarks>
public sealed class InternetDataClient : IDisposable
{
    /// <summary>The production API, used when no other base URL is configured.</summary>
    public const string DefaultBaseUrl = "https://api.internetdata.io";

    // The most addresses POST /batch takes in one call; a larger batch is sent in chunks of this
    // size.
    private const int BatchMax = 1000;

    // The longest body POST /batch reads: a longer one is refused whole, with a 413.
    private const int BatchMaxBytes = 512 * 1024;

    // The longest zone, its % included, a public address is sent with.
    private const int LongestZone = 256;

    private readonly WireClient wire;
    private readonly HttpClient? ownedHttpClient;
    private readonly MemoryCache? cache;
    // The requests in the air, by address and user agent (KeyOf), so concurrent misses for one pair
    // share one request: a lookup's, or the batch chunk carrying it. Only kept with a cache on,
    // since without one every lookup is served. Guarded by locking the dictionary itself.
    private readonly Dictionary<string, TaskCompletionSource<Result>> flights = new(StringComparer.Ordinal);
    private readonly TimeSpan cacheTtl;
    private readonly int concurrency;
    private readonly int retries;
    private readonly TimeSpan? requestTimeout;

    /// <summary>A client with every default, on the key you were issued.</summary>
    /// <remarks>
    /// A null or blank key sends none, and the client warns once on <see cref="Console.Error"/>.
    /// </remarks>
    public InternetDataClient(string apiKey)
        : this(new InternetDataClientOptions { ApiKey = apiKey }, null)
    {
    }

    /// <summary>A client with every default settings. Pass the key you were issued to <see cref="InternetDataClient(string)"/>.</summary>
    public InternetDataClient()
        : this(new InternetDataClientOptions(), null)
    {
    }

    /// <summary>A client that owns its <see cref="HttpClient"/>.</summary>
    public InternetDataClient(InternetDataClientOptions options)
        : this(options ?? throw new ArgumentNullException(nameof(options)), null)
    {
    }

    /// <summary>
    /// A client that borrows an <see cref="HttpClient"/>, which is how this plays with
    /// <c>IHttpClientFactory</c> and typed-client registration.
    /// </summary>
    /// <remarks>
    /// The supplied client MUST NOT follow redirects, or
    /// <see cref="DatabaseApi.DownloadUrlAsync(string, DatabaseFormat, CancellationToken)"/> would
    /// fetch a database that routinely runs to
    /// gigabytes instead of returning its link. Register it with
    /// <c>.ConfigurePrimaryHttpMessageHandler(() =&gt; new HttpClientHandler { AllowAutoRedirect = false })</c>.
    /// A borrowed client is never disposed by this one, and its timeout and default headers are
    /// left alone.
    /// </remarks>
    public InternetDataClient(HttpClient httpClient, InternetDataClientOptions? options = null)
        : this(options ?? new InternetDataClientOptions(),
               httpClient ?? throw new ArgumentNullException(nameof(httpClient)))
    {
    }

    /// <summary>The longest an answer stays cached, whatever longer TTL the client is given.</summary>
    internal static readonly TimeSpan LongestCacheTtl = TimeSpan.FromDays(36_500);

    // MemoryCache checks an entry's life only when an answer is stored, so a TTL of zero or below, or
    // TimeSpan.MaxValue (past DateTimeOffset.MaxValue), would fail every lookup after its request and
    // lose the answer, and a TTL under a millisecond would keep nothing. Both options are checked here
    // instead, and Timeout.InfiniteTimeSpan, like any TTL past the longest, keeps an answer that long.
    private static TimeSpan CacheTtlOf(TimeSpan ttl)
    {
        if (ttl == Timeout.InfiniteTimeSpan || ttl > LongestCacheTtl)
        {
            return LongestCacheTtl;
        }
        if (ttl < TimeSpan.FromMilliseconds(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(InternetDataClientOptions.CacheTtl), ttl,
                "a cache TTL must be 1 ms or more, or Timeout.InfiniteTimeSpan");
        }
        return ttl;
    }

    // A size of 0 kept nothing, and MemoryCache refused a negative one naming its own `value`.
    private static long CacheSizeOf(long size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1, nameof(InternetDataClientOptions.CacheSize));
        return size;
    }

    // Trimmed, so a key read from a file loses its newline, and blanks alone are no key. A control
    // character left inside would fail every call, or go out on the wire through a handler that
    // passes it, and SocketsHttpHandler sends a header value as ASCII alone, so a key holding `é`
    // failed every call as a retried Network error with nothing sent (2.4.7, measured 2026-10-16).
    // Either is refused here, naming the cause and not the key.
    private static string? ApiKeyOf(string? key)
    {
        var trimmed = key?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        if (trimmed.Any(c => c < '\u0020' || c >= '\u007f'))
        {
            throw new ArgumentException(
                "the API key holds a control character or one outside ASCII", nameof(InternetDataClientOptions.ApiKey));
        }
        return trimmed;
    }

    // The authorization server is the apex, not the API host: `api.` is dropped and `api-<env>.`
    // becomes `<env>.`, so https://api.internetdata.io signs in at https://internetdata.io. Any other
    // base URL is used as given.
    internal static string OauthBaseOf(string baseUrl)
    {
        var host = baseUrl.IndexOf("://", StringComparison.Ordinal) + 3;
        if (host < 3 || baseUrl.Length < host + 4)
        {
            return baseUrl;
        }
        if (string.Compare(baseUrl, host, "api.", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
        {
            return baseUrl.Remove(host, 4);
        }
        if (string.Compare(baseUrl, host, "api-", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
        {
            var end = baseUrl.IndexOfAny(['.', ':', '/'], host + 4);
            if (end > host + 4 && baseUrl[end] == '.')
            {
                return baseUrl.Remove(host, 4);
            }
        }
        return baseUrl;
    }

    // The URL less any `user:password@` before its host.
    internal static string WithoutLogin(string url)
    {
        var host = url.StartsWith("//", StringComparison.Ordinal) ? 2 : url.IndexOf("://", StringComparison.Ordinal) + 3;
        if (host < 3 && !url.StartsWith("//", StringComparison.Ordinal))
        {
            return url;
        }
        var end = url.IndexOfAny(['/', '\\', '?', '#'], host);
        var at = url[host..(end < 0 ? url.Length : end)].LastIndexOf('@');
        return at < 0 ? url : url.Remove(host, at + 1);
    }

    // A raw /, ? or # in a password ends the host early, so `alice:123/456@api.example.com` is the
    // host `alice`, port 123, and the key would go there. No rule tells that from a path holding an
    // @, so every @ past the host is refused. Only `scheme://` or `//` opens a host here: any other
    // text is a path to a borrowed client, or refused anyway.
    private static bool HoldsStrayAt(string url)
    {
        var slashes = url.IndexOf("//", StringComparison.Ordinal);
        if (slashes != 0 && !(slashes > 1 && url[slashes - 1] == ':' && Uri.CheckSchemeName(url[..(slashes - 1)])))
        {
            return url.Contains('@');
        }
        var end = url.IndexOfAny(['/', '?', '#'], slashes + 2);
        return end >= 0 && url.IndexOf('@', end) >= 0;
    }

    // The spellings the API reads as an address: four decimal octets with no leading zero, or IPv6
    // with no zone, brackets or port. It refuses every other one, `1.2.3`, `010.0.0.1` and
    // `fe80::1%eth0` among them, and reads `AS15169` and `example.com` as an AS and a domain.
    internal static bool IsAddress(string ip)
    {
        if (ip.Contains(':', StringComparison.Ordinal))
        {
            return ip.All(c => char.IsAsciiHexDigit(c) || c is ':' or '.')
                && IPAddress.TryParse(ip, out var v6)
                && v6.AddressFamily == AddressFamily.InterNetworkV6;
        }
        var octets = ip.Split('.');
        return octets.Length == 4 && octets.All(octet =>
            octet.Length is >= 1 and <= 3
            && octet.All(char.IsAsciiDigit)
            && (octet.Length == 1 || octet[0] != '0')
            && int.Parse(octet, CultureInfo.InvariantCulture) <= 255);
    }

    // A base URL .NET builds no request from failed every call with a raw UriFormatException,
    // InvalidOperationException or NotSupportedException, so it is refused as the client is built,
    // in words that leave it out, since it may hold a login. A borrowed HttpClient may resolve a
    // relative one against its BaseAddress, or send a scheme its handler knows, so both stay.
    private static string BaseUrlOf(string? configured, HttpClient? borrowed)
    {
        ArgumentNullException.ThrowIfNull(configured, nameof(InternetDataClientOptions.BaseUrl));
        // .NET skips this whitespace and reads a backslash as a slash, `https:\\host` included, so both
        // go first: a login is found, and left out of the authorization URL, in one spelling.
        // Every path is appended after a `/`, so a second trailing slash doubled into it, and
        // `//api/...` is another path, which prod answers with a 308. All of them are dropped here,
        // once, for the generated calls and OAuth alike.
        var baseUrl = configured.TrimStart(' ', '\t', '\r', '\n').Replace('\\', '/').TrimEnd('/');
        var path = baseUrl + "/";
        if (HoldsStrayAt(path))
        {
            throw new ArgumentException(
                "BaseUrl holds an @ past its host: write a literal @ as %40, and percent-encode a /, ? or # in a password",
                nameof(InternetDataClientOptions.BaseUrl));
        }
        // Appended to a query or a fragment, a path becomes part of it, and no call reaches the API.
        if (baseUrl.IndexOfAny(['?', '#']) >= 0)
        {
            throw new ArgumentException(
                "BaseUrl holds a query or a fragment", nameof(InternetDataClientOptions.BaseUrl));
        }
        if (borrowed?.BaseAddress is not null && !path.Contains("://", StringComparison.Ordinal)
            && (path.StartsWith('/') || !Uri.TryCreate(path, UriKind.Absolute, out _)))
        {
            return baseUrl;
        }
        if (Uri.TryCreate(path, UriKind.Absolute, out var url) && url.Host.Length > 0
            && (borrowed is not null || url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
        {
            return baseUrl;
        }
        throw new ArgumentException(
            "BaseUrl is not an http or https URL with a host", nameof(InternetDataClientOptions.BaseUrl));
    }

    private InternetDataClient(InternetDataClientOptions o, HttpClient? supplied)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(o.Concurrency, 1, nameof(o.Concurrency));
        ArgumentOutOfRangeException.ThrowIfNegative(o.Retries, nameof(o.Retries));
        Wire.CheckTimeout(o.RequestTimeout, nameof(o.RequestTimeout));
        var http = supplied ?? o.HttpClient;
        var baseUrl = BaseUrlOf(o.BaseUrl, http);
        if (http is null)
        {
            // Redirects OFF: unlike the JDK's client, .NET's follows them by default, and the
            // download endpoint answers 302 with the link this library exists to hand back. No
            // HttpClient.Timeout either: it ends at the response head, so a JSON body that stalls
            // after it would hang forever. The bound is this library's own, per attempt.
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            this.ownedHttpClient = http;
            this.requestTimeout = o.RequestTimeout;
        }

        this.wire = new WireClient(http) { BaseUrl = baseUrl, ApiKey = ApiKeyOf(o.ApiKey) };
        this.retries = o.Retries;
        this.concurrency = o.Concurrency;
        this.cacheTtl = o.CacheEnabled ? CacheTtlOf(o.CacheTtl) : o.CacheTtl;
        this.cache = o.CacheEnabled
            ? new MemoryCache(new MemoryCacheOptions { SizeLimit = CacheSizeOf(o.CacheSize), Clock = o.CacheClock })
            : null;
        this.Database = new DatabaseApi(this.wire, http, o.Retries, this.requestTimeout);
        // The apex is another host than the API's, so a login in the base URL does not go on to it.
        var browserBase = OauthBaseOf(WithoutLogin(baseUrl));
        this.Oauth = new OauthApi(
            http, browserBase == WithoutLogin(baseUrl) ? baseUrl : browserBase, browserBase,
            o.Retries, this.requestTimeout);
        // Said only where a key was handed over and nothing is in it, as when a variable never
        // reached the deploy. Last, so a client that is refused says nothing.
        if (o.ApiKeyGiven && !o.EmptyKeySaid && this.wire.ApiKey is null)
        {
            o.EmptyKeySaid = true;
            Console.Error.WriteLine("[internetdata] ApiKey is set but empty, so no API key is sent and "
                + "answers hold the basic fields alone");
        }
    }

    /// <summary>
    /// The database catalog and its downloads.
    /// </summary>
    /// <remarks>
    /// They hang off here rather than off the client itself, which is where the sibling
    /// VPNDetection library keeps the same calls, so one program holding both spells the two the
    /// same way.
    /// </remarks>
    public DatabaseApi Database { get; }

    /// <summary>
    /// Sign a person in with OAuth's device flow and receive one of their API keys. Its requests
    /// never carry this client's key.
    /// </summary>
    public OauthApi Oauth { get; }

    /// <summary>
    /// Whether an address is private, loopback, link-local, documentation, multicast or otherwise
    /// not routable, including the IPv6 equivalents and the 6to4 and Teredo ranges.
    /// </summary>
    /// <remarks>
    /// These are the addresses <see cref="LookupAsync(string, CancellationToken)"/> answers locally.
    /// Exposed here so the check is reachable from the client you already hold;
    /// <see cref="Bogon.IsBogon"/> is the same check without one. C# cannot carry a static and an
    /// instance method of the same signature on one type, which is the whole reason
    /// <see cref="Bogon"/> exists.
    /// </remarks>
    public bool IsBogon(string ip) => Bogon.IsBogon(ip);

    /// <summary>Look up one address with the client's defaults.</summary>
    public Task<Result> LookupAsync(string ip, CancellationToken cancellationToken = default)
        => LookupAsync(ip, null, cancellationToken);

    /// <summary>
    /// Look up what every database says about one address.
    /// </summary>
    /// <remarks>
    /// A bogon is answered locally and never reaches the network. Everything else is served, then
    /// cached for this instance. An AS or a domain is not an address: look those up with
    /// <see cref="LookupAsnAsync(uint, CancellationToken)"/> and
    /// <see cref="LookupDomainAsync(string, CancellationToken)"/>. An IPv6 zone (<c>fe80::1%eth0</c>)
    /// is no part of an address: a zoned bogon is answered under the text you passed, and a zoned
    /// public address is sent as passed, which the API refuses.
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// The lookup failed. Read <see cref="InternetDataException.Kind"/>. Anything but an IP address
    /// is refused as <see cref="ErrorKind.BadRequest"/> before any request, in a message that does
    /// not repeat the text. A spent quota is a
    /// <c>429</c> without <c>Retry-After</c>, <see cref="ErrorKind.QuotaExceeded"/>, and is never
    /// retried.
    /// </exception>
    /// <exception cref="CappedAnswerException{TAnswer}">
    /// The answer carries <c>cap_reached</c> true (none does today): <see cref="ErrorKind.QuotaExceeded"/>,
    /// status 200, never retried. Its <see cref="CappedAnswerException{TAnswer}.Result"/> is the
    /// answer; no option turns it off. A bogon never raises it.
    /// </exception>
    public async Task<Result> LookupAsync(
        string ip, LookupOptions? options, CancellationToken cancellationToken = default)
    {
        var result = await LookupOneAsync(ip, options, cancellationToken).ConfigureAwait(false);
        // With a cache on, this is the answer the cache and every caller sharing its request hold.
        return Capped(cache is null ? result : result.Copy());
    }

    private async Task<Result> LookupOneAsync(
        string ip, LookupOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ip);
        Wire.CheckRetries(options?.Retries);
        var timeout = Wire.TimeoutFor(options?.RequestTimeout, requestTimeout);
        // The API answers an AS or a domain at this path too, in a shape this call cannot read, so
        // one sent here came back as three retried ServerErrors. A zone is no part of an address,
        // so the address it follows is what is judged. A public one is sent with its zone, for the
        // API to refuse, so a zone longer than any interface's name is refused here: escaped into
        // the URL it outgrows what .NET can build, which threw a UriFormatException.
        var address = Bogon.Unzoned(ip);
        if (!IsAddress(address) || (ip.Length - address.Length > LongestZone && !Bogon.IsBogon(ip)))
        {
            // The text is left out: a visitor may have written it into a forwarded header.
            throw new InternetDataException(
                ErrorKind.BadRequest,
                "not an IP address: look up an AS with LookupAsnAsync, and a domain with LookupDomainAsync");
        }
        // Judged, cached and sent as the IPv4 address it carries, if it is mapped, and as one text
        // whatever the spelling of an IPv6 address; a bogon answers with the address as it was read,
        // and a zoned one with the text as passed.
        ip = Bogon.AsLookedUp(ip);
        if (Bogon.IsBogon(ip))
        {
            return Result.Bogon(ip);
        }
        ip = Bogon.Canonical(ip);
        var agent = AgentOf(options?.UserAgent);
        var key = KeyOf(ip, agent);
        if (cache is null)
        {
            return await FetchAsync(ip, agent, key, options, timeout, cancellationToken).ConfigureAwait(false);
        }
        TaskCompletionSource<Result> led;
        while (true)
        {
            TaskCompletionSource<Result>? flight;
            lock (flights)
            {
                // Checked under the lock: a request that lands caches its answer before it leaves
                // the board, so a miss here with nothing on the board means nobody is asking.
                if (cache.TryGetValue(key, out Result? hit) && hit is not null)
                {
                    return hit;
                }
                if (!flights.TryGetValue(key, out flight))
                {
                    flights[key] = led = NewFlight();
                    break;
                }
            }
            try
            {
                return await flight.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The call that led it was cancelled, which is no answer for this one: ask again.
            }
        }

        try
        {
            var result = await FetchAsync(ip, agent, key, options, timeout, cancellationToken).ConfigureAwait(false);
            Land(key, led, result, null);
            return result;
        }
        catch (Exception e)
        {
            Land(key, led, null, e);
            throw;
        }
    }

    // The member is deprecated, and still read until the major that drops it.
#pragma warning disable CS0618
    private static bool IsCapped(Result result) => result.CapReached == true;
    private static bool IsCapped(AsnLookupResponse answer) => answer.CapReached == true;
    private static bool IsCapped(DomainLookupResponse answer) => answer.CapReached == true;
#pragma warning restore CS0618

    // An answer whose cap_reached is true is a failed lookup: it raises, fresh or from the cache, and
    // still lands in the cache (LifeOf), so every hit within its minute raises again.
    private static Result Capped(Result result)
        => IsCapped(result) ? throw new CappedAnswerException<Result>(result) : result;

    // A batch entry's value: the answer, or the capped one's error.
    private static BatchResult Entry(Result result)
        => IsCapped(result)
            ? BatchResult.Failed(new CappedAnswerException<Result>(result))
            : BatchResult.Found(result);

    // A batch entry holding the caller's own copy of an answer the cache keeps.
    private static BatchResult Own(BatchResult entry) => entry switch
    {
        { Result: { } result } => BatchResult.Found(result.Copy()),
        { Error: CappedAnswerException<Result> capped } => BatchResult.Failed(new CappedAnswerException<Result>(capped.Result.Copy())),
        _ => entry,
    };

    // One GET for one address, cached once it answers. The agent goes in the query as it is, so
    // one past the API's 1024 characters is sent for the API to cut, never refused here.
    private async Task<Result> FetchAsync(
        string ip, string? agent, string key, LookupOptions? options, TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        var result = await Wire.ExecuteAsync(
            options?.Retries ?? retries,
            timeout,
            async ct => Result.Of(await wire.LookupIpAsync(ip, agent, ct).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        Remember(key, result);
        return result;
    }

    // Only an address's answer depends on an agent (LookupAsync, MyIpAsync), so one passed to any
    // other call is a mistake, refused before a request rather than dropped.
    private static void RefuseAgent(LookupOptions? options, string call)
    {
        if (AgentOf(options?.UserAgent) is not null)
        {
            throw new InternetDataException(ErrorKind.BadRequest, $"{call} takes no user agent");
        }
    }

    // An empty user agent is none, as the API reads `user_agent=`.
    private static string? AgentOf(string? agent) => string.IsNullOrEmpty(agent) ? null : agent;

    // What an answer is cached and shared under: the address alone, or the address and the agent
    // sent with it, since that answer carries the agent's verdict. An address holds no newline, so
    // no pair reads as another.
    private static string KeyOf(string ip, string? agent) => agent is null ? ip : ip + "\n" + agent;

    // Size 1 per entry, so MemoryCache's SizeLimit counts answers rather than bytes and CacheSize
    // means what every other SDK's cache size means.
    private void Remember(string key, Result result)
        => cache?.Set(key, result, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = LifeOf(result, cacheTtl),
        });

    /// <summary>The longest an answer with <c>cap_reached</c> true stays cached.</summary>
    internal static readonly TimeSpan ReducedAnswerLife = TimeSpan.FromSeconds(60);

    // An answer whose CapReached is true holds only until the quota resets or the plan changes, so
    // it is kept a minute at most rather than the whole TTL. It is still kept, so a busy address is
    // asked once a minute and not on every lookup.
    internal static TimeSpan LifeOf(Result result, TimeSpan ttl)
        => IsCapped(result) && ttl > ReducedAnswerLife
            ? ReducedAnswerLife
            : ttl;

    private static TaskCompletionSource<Result> NewFlight()
        => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Takes a request off the board and hands its outcome to everyone waiting on it. A failure is
    // passed on and never cached; a cancelled leader cancels the flight, which sends each waiter
    // to ask again rather than fail with it. Called after the answer is cached, so nobody finds
    // the board empty and the cache empty for an address that has just been answered.
    private void Land(string key, TaskCompletionSource<Result> flight, Result? result, Exception? error)
    {
        lock (flights)
        {
            if (flights.TryGetValue(key, out var current) && current == flight)
            {
                flights.Remove(key);
            }
        }
        if (result is not null)
        {
            flight.TrySetResult(result);
        }
        else if (error is OperationCanceledException || error is null)
        {
            flight.TrySetCanceled();
        }
        else
        {
            flight.TrySetException(error);
            // Observed here, so a failure nobody else was waiting for is not reported as unobserved.
            _ = flight.Task.Exception;
        }
    }

    /// <summary>Look up one autonomous system with the client's defaults.</summary>
    public Task<AsnLookupResponse> LookupAsnAsync(uint asn, CancellationToken cancellationToken = default)
        => LookupAsnAsync(asn, null, cancellationToken);

    /// <summary>
    /// Look up what InternetData knows about one autonomous system: its registration on every plan,
    /// and more on a paid plan, by what the plan includes: its Whois record, the prefixes it announces,
    /// its rank, upstreams, peers and downstreams, and the domains it hosts.
    /// </summary>
    /// <remarks>
    /// Sent as given; an AS no database knows answers its number with empty values. Not cached, and
    /// not part of a batch.
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// The lookup failed. Read <see cref="InternetDataException.Kind"/>.
    /// </exception>
    /// <exception cref="CappedAnswerException{TAnswer}">
    /// The answer carries <c>cap_reached</c> true (none does today). Its
    /// <see cref="CappedAnswerException{TAnswer}.Result"/> is the answer.
    /// </exception>
    public async Task<AsnLookupResponse> LookupAsnAsync(
        uint asn, LookupOptions? options, CancellationToken cancellationToken = default)
    {
        RefuseAgent(options, nameof(LookupAsnAsync));
        var answer = await Wire.ExecuteAsync(
            Wire.CheckRetries(options?.Retries) ?? retries,
            Wire.TimeoutFor(options?.RequestTimeout, requestTimeout),
            ct => wire.LookupAsnAsync(asn.ToString(CultureInfo.InvariantCulture), ct),
            cancellationToken).ConfigureAwait(false);
        return IsCapped(answer) ? throw new CappedAnswerException<AsnLookupResponse>(answer) : answer;
    }

    /// <summary>Look up one domain with the client's defaults.</summary>
    public Task<DomainLookupResponse> LookupDomainAsync(string domain, CancellationToken cancellationToken = default)
        => LookupDomainAsync(domain, null, cancellationToken);

    /// <summary>
    /// Look up what InternetData knows about one domain: on every plan whether it is registered and
    /// which DNS record types it has, and more on a paid plan, by what the plan includes: the records
    /// themselves, the organization's IP ranges, whether it is a disposable email domain, the network
    /// announcing each address and what its home page links to.
    /// </summary>
    /// <remarks>
    /// Sent as given, path-escaped; the API answers an internationalized name under its punycode
    /// spelling, and refuses what it cannot read as <see cref="ErrorKind.BadRequest"/>. Not cached,
    /// and not part of a batch.
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// The lookup failed. Read <see cref="InternetDataException.Kind"/>. An empty or blank domain,
    /// <c>.</c> and <c>..</c> are refused as <see cref="ErrorKind.BadRequest"/> before any request.
    /// </exception>
    /// <exception cref="CappedAnswerException{TAnswer}">
    /// The answer carries <c>cap_reached</c> true (none does today). Its
    /// <see cref="CappedAnswerException{TAnswer}.Result"/> is the answer.
    /// </exception>
    public async Task<DomainLookupResponse> LookupDomainAsync(
        string domain, LookupOptions? options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domain);
        RefuseAgent(options, nameof(LookupDomainAsync));
        // `.` and `..` are resolved out of a URL's path, so `..` asked the API's front page.
        if (string.IsNullOrWhiteSpace(domain) || domain is "." or "..")
        {
            throw new InternetDataException(ErrorKind.BadRequest, "not a domain name");
        }
        var answer = await Wire.ExecuteAsync(
            Wire.CheckRetries(options?.Retries) ?? retries,
            Wire.TimeoutFor(options?.RequestTimeout, requestTimeout),
            ct => wire.LookupDomainAsync(domain, ct),
            cancellationToken).ConfigureAwait(false);
        return IsCapped(answer) ? throw new CappedAnswerException<DomainLookupResponse>(answer) : answer;
    }

    /// <summary>Look up the address this client is calling from, with the client's defaults.</summary>
    public Task<Result> MyIpAsync(CancellationToken cancellationToken = default)
        => MyIpAsync(null, cancellationToken);

    /// <summary>
    /// Look up the address this client is calling from.
    /// </summary>
    /// <remarks>
    /// The same answer <see cref="LookupAsync(string, CancellationToken)"/> would give for that
    /// address, at the same cost against your organization's quota. The address is the one our edge observed,
    /// so a call made through a proxy or a VPN reports the exit it left through - usually the point
    /// of asking.
    /// <para>
    /// Deliberately NOT cached. The cache is keyed by address, and which address this is IS the
    /// question: a machine that moves between networks would otherwise be told where it used to be.
    /// </para>
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// The lookup failed. Read <see cref="InternetDataException.Kind"/>.
    /// </exception>
    /// <exception cref="CappedAnswerException{TAnswer}">
    /// The answer carries <c>cap_reached</c> true (none does today). Its
    /// <see cref="CappedAnswerException{TAnswer}.Result"/> is the answer.
    /// </exception>
    public async Task<Result> MyIpAsync(
        LookupOptions? options, CancellationToken cancellationToken = default)
        => Capped(await Wire.ExecuteAsync(
            Wire.CheckRetries(options?.Retries) ?? retries,
            Wire.TimeoutFor(options?.RequestTimeout, requestTimeout),
            async ct => Result.Of(await wire.LookupMyIpAsync(AgentOf(options?.UserAgent), ct).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false));

    /// <summary>What this client's key is entitled to, with the client's defaults.</summary>
    public Task<Entitlement> MyEntitlementAsync(CancellationToken cancellationToken = default)
        => MyEntitlementAsync(null, cancellationToken);

    /// <summary>
    /// What this client's key is entitled to, and how much of it has been used.
    /// </summary>
    /// <remarks>
    /// Named for what it answers rather than <c>Me</c>, which sits one letter from
    /// <see cref="MyIpAsync(CancellationToken)"/> and means something quite different: one is which
    /// address you are calling FROM, the other is what the key you are calling WITH may spend.
    /// <para>
    /// Needs an API key.
    /// </para>
    /// <para>
    /// Usage counts against your organization's quota, from <c>window_start</c> to <c>window_end</c>:
    /// the same number a lookup is gated on.
    /// </para>
    /// <para>
    /// Deliberately NOT cached: the whole point is what has been spent, and a cached answer is a
    /// wrong one within seconds of the next request.
    /// </para>
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// The call failed. Read <see cref="InternetDataException.Kind"/>.
    /// </exception>
    public Task<Entitlement> MyEntitlementAsync(
        LookupOptions? options, CancellationToken cancellationToken = default)
    {
        RefuseAgent(options, nameof(MyEntitlementAsync));
        return Wire.ExecuteAsync(
            Wire.CheckRetries(options?.Retries) ?? retries,
            Wire.TimeoutFor(options?.RequestTimeout, requestTimeout),
            ct => wire.MyEntitlementAsync(ct),
            cancellationToken);
    }

    /// <summary>Look up many addresses concurrently, with the client's defaults.</summary>
    public Task<IReadOnlyDictionary<string, BatchResult>> LookupBatchAsync(
        IEnumerable<string> ips, CancellationToken cancellationToken = default)
        => LookupBatchAsync(ips, null, cancellationToken);

    /// <summary>
    /// Look up many addresses in as few requests as possible.
    /// </summary>
    /// <remarks>
    /// Bogons are answered locally and cached answers are reused; everything else goes to the
    /// batch endpoint in chunks of up to 1000 addresses and 512 KB, with at most <c>Concurrency</c>
    /// chunks in flight. Keyed by address rather than positional, so duplicates in the input collapse to a
    /// single entry and the caller never has to line two lists up. An address that fails carries
    /// its error as its value, so one bad entry cannot lose the rest of the answers: the API reports
    /// a per-entry failure with the status the single lookup would have answered, and a chunk that
    /// fails as a whole marks every address in it. Iteration order is the order the addresses were
    /// first seen in the input. The batch endpoint needs a paid plan: a free-plan key's request of two
    /// or more is a <see cref="ErrorKind.BadRequest"/> (HTTP 402). A request of one address is
    /// answered as its lookup would be. An entry the API refuses for a spent quota is that entry's
    /// error, <see cref="ErrorKind.QuotaExceeded"/>, and the batch still returns. An entry whose
    /// answer carries <c>cap_reached</c> true (none does today) is a
    /// <see cref="CappedAnswerException{TAnswer}"/> holding the answer, whether it is fresh or from
    /// the cache.
    /// </remarks>
    /// <exception cref="InternetDataException">
    /// <see cref="BatchOptions.Concurrency"/> is below 1, refused as
    /// <see cref="ErrorKind.BadRequest"/> before any request.
    /// </exception>
    public async Task<IReadOnlyDictionary<string, BatchResult>> LookupBatchAsync(
        IEnumerable<string> ips, BatchOptions? options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ips);
        Wire.CheckRetries(options?.Retries);
        var timeout = Wire.TimeoutFor(options?.RequestTimeout, requestTimeout);
        if (options?.Concurrency is < 1)
        {
            throw new InternetDataException(
                ErrorKind.BadRequest, $"concurrency must be at least 1, got {options.Concurrency}");
        }
        // An IPv4-mapped address is sent as the address it carries, and an IPv6 one as one text, with
        // the agent named for the address as it was asked, once per pair however many of its
        // spellings were asked, and answered under each one asked.
        var agents = options?.UserAgents;
        var asked = new List<string>();
        var askedKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        var unique = new List<Pair>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ip in ips)
        {
            if (ip is null || askedKeys.ContainsKey(ip))
            {
                continue;
            }
            var carried = Bogon.AsLookedUp(ip);
            if (!Bogon.IsBogon(carried))
            {
                carried = Bogon.Canonical(carried);
            }
            var agent = agents is not null && agents.TryGetValue(ip, out var named) ? AgentOf(named) : null;
            var pair = new Pair(carried, agent, KeyOf(carried, agent));
            asked.Add(ip);
            askedKeys[ip] = pair.Key;
            if (seen.Add(pair.Key))
            {
                unique.Add(pair);
            }
        }

        // A request keys user_agents by address, so one address asked with two agents (8.8.8.8 and
        // ::ffff:8.8.8.8, each named its own) takes a round per agent. Almost every batch is one.
        var rounds = new List<List<Pair>> { new() };
        var turns = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in unique)
        {
            var turn = turns.TryGetValue(pair.Ip, out var last) ? last + 1 : 0;
            turns[pair.Ip] = turn;
            if (turn == rounds.Count)
            {
                rounds.Add(new List<Pair>());
            }
            rounds[turn].Add(pair);
        }

        var answers = new ConcurrentDictionary<string, BatchResult>(StringComparer.Ordinal);
        foreach (var round in rounds)
        {
            await LookupRoundAsync(round, options, timeout, answers, cancellationToken).ConfigureAwait(false);
        }

        var byAsked = new Dictionary<string, BatchResult>(StringComparer.Ordinal);
        foreach (var ip in asked)
        {
            var answer = answers[askedKeys[ip]];
            byAsked[ip] = cache is null ? answer : Own(answer);
        }
        return new OrderedResults(asked, byAsked);
    }

    // An address as it is sent, the user agent sent with it, and what its answer is cached under.
    private readonly record struct Pair(string Ip, string? Agent, string Key);

    // Answers one round of a batch, which holds each address once, into answers by KeyOf.
    private async Task LookupRoundAsync(
        List<Pair> round, BatchOptions? options, TimeSpan? timeout,
        ConcurrentDictionary<string, BatchResult> answers, CancellationToken cancellationToken)
    {
        var pending = new List<Pair>();
        // A pair already in the air is awaited rather than sent again, and every pair this batch
        // sends is boarded before a chunk is built, so a lookup arriving meanwhile awaits the
        // batch's answer.
        var joined = new List<(Pair Pair, TaskCompletionSource<Result> Flight)>();
        var boarded = new Dictionary<string, TaskCompletionSource<Result>>(StringComparer.Ordinal);
        foreach (var pair in round)
        {
            if (Bogon.IsBogon(pair.Ip))
            {
                answers[pair.Key] = BatchResult.Found(Result.Bogon(pair.Ip));
                continue;
            }
            if (cache is not null)
            {
                lock (flights)
                {
                    if (cache.TryGetValue(pair.Key, out Result? hit) && hit is not null)
                    {
                        answers[pair.Key] = Entry(hit);
                        continue;
                    }
                    if (flights.TryGetValue(pair.Key, out var inAir))
                    {
                        joined.Add((pair, inAir));
                        continue;
                    }
                    flights[pair.Key] = boarded[pair.Key] = NewFlight();
                }
            }
            pending.Add(pair);
        }

        var retries = options?.Retries ?? this.retries;
        try
        {
            // Built in here, so nothing thrown while measuring leaves a boarded address waiting.
            var chunks = ChunksOf(pending);
            // Parallel.ForEachAsync bounds itself, so a per-call concurrency cannot be capped by
            // the client's the way a shared limiter would cap it.
            await Parallel.ForEachAsync(
                chunks,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = options?.Concurrency ?? concurrency,
                    CancellationToken = cancellationToken,
                },
                async (chunk, ct) =>
                {
                    var answered = await LookupChunkAsync(chunk, retries, timeout, ct).ConfigureAwait(false);
                    foreach (var (key, answer) in answered)
                    {
                        answers[key] = answer;
                        if (boarded.TryGetValue(key, out var flight))
                        {
                            // A capped answer lands as an answer, so whoever waits for it raises
                            // with a copy of their own.
                            if (answer.Error is CappedAnswerException<Result> capped)
                            {
                                Land(key, flight, capped.Result, null);
                            }
                            else
                            {
                                Land(key, flight, answer.Result, answer.Error);
                            }
                        }
                    }
                }).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // A chunk that never answered, cancelled or not started, still releases whoever waits
            // on its addresses. Landing twice is harmless: a flight takes its first outcome only.
            foreach (var (key, flight) in boarded)
            {
                Land(key, flight, null, e);
            }
            throw;
        }

        foreach (var (pair, flight) in joined)
        {
            answers[pair.Key] = await AwaitFlightAsync(pair, flight, options, timeout, cancellationToken).ConfigureAwait(false);
        }
    }

    // The requests a round is sent in, each of at most BatchMax addresses and a body the API
    // reads, so over-long lines never take the rest down with them. One too long on its own is
    // sent alone, and the API's 413 is its error. Measured entry by entry, since many enormous
    // lines serialized together could run past what one array holds.
    private static List<List<Pair>> ChunksOf(List<Pair> pending)
    {
        // A batch's body before any entry is in it.
        var empty = "{\"ips\":[],\"user_agents\":{}}".Length;
        var chunks = new List<List<Pair>>();
        var chunk = new List<Pair>();
        long bytes = empty;
        foreach (var pair in pending)
        {
            var ip = SentBytes(pair.Ip);
            // Its text and a comma in `ips`, and the text again beside its agent in `user_agents`.
            var entry = ip + 1 + (pair.Agent is null ? 0 : ip + SentBytes(pair.Agent) + 2);
            if (chunk.Count == BatchMax || (chunk.Count > 0 && bytes + entry > BatchMaxBytes))
            {
                chunks.Add(chunk);
                chunk = new List<Pair>();
                bytes = empty;
            }
            chunk.Add(pair);
            bytes += entry;
        }
        if (chunk.Count > 0)
        {
            chunks.Add(chunk);
        }
        return chunks;
    }

    // What a string takes in a request body, quoted and escaped by the writer the request's body
    // goes through. Written directly, since a trimmed app has no reflection-based serialization.
    // One already longer than any body is not written at all.
    private static long SentBytes(string text)
    {
        if (text.Length > BatchMaxBytes)
        {
            return text.Length;
        }
        var written = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(written))
        {
            writer.WriteStringValue(text);
        }
        return written.WrittenCount;
    }

    // A batch's answer for a pair a lookup was already fetching. Should that lookup be cancelled,
    // the address is asked again, as a lookup of its own under this batch's options.
    private async Task<BatchResult> AwaitFlightAsync(
        Pair pair, TaskCompletionSource<Result> flight, BatchOptions? options, TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        try
        {
            try
            {
                return Entry(await flight.Task.WaitAsync(cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                var again = new LookupOptions { Retries = options?.Retries, RequestTimeout = timeout, UserAgent = pair.Agent };
                return BatchResult.Found(await LookupAsync(pair.Ip, again, cancellationToken).ConfigureAwait(false));
            }
        }
        catch (InternetDataException e)
        {
            return BatchResult.Failed(e);
        }
    }

    // One POST /batch, mapped back onto the pairs it was asked about, by KeyOf. A chunk-level
    // failure - the call refused, the transport failing, the retries exhausted - becomes every
    // address's error, exactly as it would have been had each been looked up alone. user_agents
    // goes only in a chunk where some address carries one.
    private async Task<Dictionary<string, BatchResult>> LookupChunkAsync(
        List<Pair> chunk, int retries, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var answers = new Dictionary<string, BatchResult>(StringComparer.Ordinal);
        var request = new BatchLookupRequest { Ips = chunk.Select(pair => pair.Ip).ToList() };
        var named = chunk.Where(pair => pair.Agent is not null)
            .ToDictionary(pair => pair.Ip, pair => pair.Agent!, StringComparer.Ordinal);
        if (named.Count > 0)
        {
            request.UserAgents = named;
        }
        BatchLookupResponse body;
        try
        {
            body = await Wire.ExecuteAsync(
                retries,
                timeout,
                ct => wire.LookupBatchAsync(request, ct),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InternetDataException e)
        {
            foreach (var pair in chunk)
            {
                answers[pair.Key] = BatchResult.Failed(e);
            }
            return answers;
        }
        foreach (var (ip, _, key) in chunk)
        {
            if (body.Results.TryGetValue(ip, out var served))
            {
                var result = Result.Of(served);
                Remember(key, result);
                answers[key] = Entry(result);
                continue;
            }
            if (body.Errors.TryGetValue(ip, out var failed))
            {
                answers[key] = BatchResult.Failed(Wire.FromEntry(failed.Status, failed.Error));
                continue;
            }
            if ((Unreadable(body.Results, ip) ?? Unreadable(body.Errors, ip)) is { } why)
            {
                answers[key] = BatchResult.Failed(new InternetDataException(
                    ErrorKind.ServerError, $"the batch answer's entry for {ip} could not be read: {why}", body.Status, null, null));
                continue;
            }
            answers[key] = BatchResult.Failed(new InternetDataException(
                ErrorKind.ServerError, $"the batch answer did not include {ip}", body.Status, null, null));
        }
        return answers;
    }

    // Why a batch entry for this address could not be read, or null when nothing says it could not.
    private static string? Unreadable<T>(IDictionary<string, T> map, string ip)
        => map is EntryMap<T> read && read.Unreadable.TryGetValue(ip, out var why) ? why : null;

    /// <summary>Releases the cache, and the <see cref="HttpClient"/> if this client created it.</summary>
    public void Dispose()
    {
        cache?.Dispose();
        ownedHttpClient?.Dispose();
    }
}
