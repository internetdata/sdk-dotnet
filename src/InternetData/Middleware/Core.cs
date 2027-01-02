using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;

namespace InternetData.Middleware;

/// <summary>How a middleware behaves.</summary>
/// <remarks>
/// Every setting has a default, but a server wants an <see cref="ApiKey"/>: create a free one in the
/// console at https://app.internetdata.io. Every lookup counts against its organization's quota.
///
/// <para>Deliberately not sealed: an adapter adds the one or two settings that only its framework
/// has (ASP.NET Core's <c>OnBlocked</c>) by deriving, which keeps a single flat options object at
/// the call site instead of nesting this one inside another.</para>
/// </remarks>
public class MiddlewareOptions<TRequest>
{
    /// <summary>What to do when a condition names a member the plan does not serve.</summary>
    public enum MissingField
    {
        /// <summary>Say so once, through <see cref="OnWarn"/>.</summary>
        Warn,

        /// <summary>Throw from the request that finds it.</summary>
        Throw,

        /// <summary>Say nothing.</summary>
        Ignore,
    }

    // Defaults set for a request path rather than for a script: failing open quickly beats holding
    // a visitor while we try again.

    /// <summary>How long a lookup may hold the request unless <see cref="Timeout"/> says otherwise.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(2500);

    /// <summary>Retry attempts for a transient failure unless <see cref="Retries"/> says otherwise.</summary>
    public const int DefaultRetries = 0;

    /// <summary>
    /// An existing client to use. Prefer this if you already hold one: two clients mean two
    /// caches, and a cache is per instance because two keys can be on different plans and entitled
    /// to different fields.
    /// </summary>
    public InternetDataClient? Client { get; set; }

    /// <summary>
    /// Your API key. Ignored when <see cref="Client"/> is set. Serializing these options to JSON
    /// writes it as null.
    /// </summary>
    [JsonConverter(typeof(UnwrittenSecretConverter))]
    public string? ApiKey { get; set; }

    /// <summary>
    /// Where the API is. Ignored when <see cref="Client"/> is set. Serializing these options to JSON
    /// leaves a <c>user:password@</c> out of it.
    /// </summary>
    [JsonConverter(typeof(UnwrittenLoginConverter))]
    public string? BaseUrl { get; set; }

    /// <summary>How long a lookup may hold the request. Ignored when <see cref="Client"/> is set.</summary>
    public TimeSpan Timeout { get; set; } = DefaultTimeout;

    /// <summary>Retry attempts for a transient failure. Defaults to 0, unlike the client's 2.</summary>
    public int Retries { get; set; } = DefaultRetries;

    /// <summary>How the client address is decided. Defaults to the framework's own accessor.</summary>
    [JsonIgnore]
    public Func<TRequest, string?>? IpSelector { get; set; }

    /// <summary>What to block on. Leave it null to only enrich the request.</summary>
    public IReadOnlyList<Condition>? BlockCondition { get; set; }

    /// <summary>Block when the lookup itself fails. Our outage should not become yours.</summary>
    public bool FailClosed { get; set; }

    /// <summary>What to do when a condition names a member the plan does not serve.</summary>
    public MissingField OnMissingField { get; set; } = MissingField.Warn;

    /// <summary>Skip classification for this request entirely.</summary>
    [JsonIgnore]
    public Func<TRequest, bool>? Skip { get; set; }

    /// <summary>
    /// Where warnings go, the one for a lookup that failed to get through among them. Defaults to
    /// Console.Error.
    /// </summary>
    [JsonIgnore]
    public Action<string>? OnWarn { get; set; }

    /// <summary>
    /// Where error-level messages go: the one a lookup past its quota raises, and the one a refused
    /// API key or a wrong base URL raises, each at most once a minute. Defaults to Console.Error.
    /// </summary>
    [JsonIgnore]
    public Action<string>? OnError { get; set; }

    /// <summary>
    /// Send the request's own <c>User-Agent</c> with its lookup when it names a crawler, and never
    /// refuse a request whose answer's <see cref="Result.UserAgent"/> verdict is
    /// <see cref="Verdict.Verified"/>, whatever <see cref="BlockCondition"/> matches; the answer is
    /// still attached.
    /// </summary>
    /// <remarks>
    /// Off by default, so the cache holds one answer per address rather than one per agent. Any
    /// other agent, or none, is not sent, since its verdict could only be <c>Not_bot</c>. One
    /// address is looked up with at most <see cref="CrawlerAgents.MaxAgentsPerAddress"/> crawler
    /// agents an hour: past those its lookup sends none, and a request passes as a crawler only
    /// where the answer's <c>Bot.Verified</c> is true. <see cref="Lookup.AgentWithheld"/> says when a
    /// crawler's agent was not sent. The verdict needs a paid plan that includes it: a
    /// key on any other plan is never answered one, so nothing is let through and
    /// <see cref="OnMissingField"/> says so once. A condition naming <c>user_agent</c>
    /// (<c>{ "user_agent": { "verdict": "spoofed" } }</c>) can match only with this on.
    /// </remarks>
    public bool AllowBots { get; set; }
}

/// <summary>
/// The framework-agnostic half of a web middleware: resolve a client address, classify it, and
/// decide whether the condition matched.
/// </summary>
/// <remarks>
/// An adapter - the ASP.NET Core middleware - keeps only the parts that are genuinely
/// framework-shaped and shares everything here, so the shared conformance corpus is asserted once
/// for .NET rather than once per framework.
/// </remarks>
public sealed class Core<TRequest>
{
    private readonly MiddlewareOptions<TRequest> options;
    private readonly InternetDataClient client;
    private readonly Func<TRequest, string?> selector;
    private readonly IReadOnlyList<Condition>? condition;
    private readonly ConcurrentDictionary<string, bool> warned = new();
    private readonly ISystemClock? clock;
    // Each kind of failed lookup line has its own minute, so none of them hides another.
    private static readonly TimeSpan LogEvery = TimeSpan.FromSeconds(60);
    // The most of an agent read for a crawler's name the cut dropped. A longer one counts as naming
    // one, since a name can be padded past any bound.
    private const int MaxNameScanChars = 16 * 1024;
    private readonly object logGate = new();
    private DateTimeOffset? quotaLoggedAt;
    private DateTimeOffset? refusedLoggedAt;
    private DateTimeOffset? failureLoggedAt;
    private AgentMemory? agents;

    /// <param name="options">How the middleware behaves.</param>
    /// <param name="defaultIpSelector">
    /// The framework's own accessor, used when the caller named none.
    /// </param>
    public Core(MiddlewareOptions<TRequest> options, Func<TRequest, string?> defaultIpSelector)
        : this(options, defaultIpSelector, null)
    {
    }

    // The suite moves the clock the crawler agents' hour and the quota log's minute are read from.
    internal Core(
        MiddlewareOptions<TRequest> options, Func<TRequest, string?> defaultIpSelector, ISystemClock? clock)
    {
        this.clock = clock;
        Condition.Validate(options.BlockCondition);
        this.options = options;
        this.condition = options.BlockCondition;
        this.selector = options.IpSelector ?? defaultIpSelector;
        this.client = options.Client ?? OwnClient(options);
        // An unset environment variable reads the same as no key, and every lookup still answers.
        if (options.Client is null && string.IsNullOrWhiteSpace(options.ApiKey))
        {
            Warn("no API key is set, so addresses are looked up on the small quota this server's own "
                + "address has, with the basic fields alone. Pass ApiKey, or a client of your own: "
                + "https://app.internetdata.io");
        }
    }

    // A missing key is this middleware's to warn of, so the client is given one only where there is
    // one: given a blank, it would say so a second time.
    private static InternetDataClient OwnClient(MiddlewareOptions<TRequest> options)
    {
        var own = new InternetDataClientOptions
        {
            BaseUrl = options.BaseUrl ?? InternetDataClient.DefaultBaseUrl,
            RequestTimeout = options.Timeout,
            Retries = options.Retries,
        };
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            own.ApiKey = options.ApiKey;
        }
        return new InternetDataClient(own);
    }

    /// <summary>Whether a condition was configured at all.</summary>
    public bool Blocking => condition is not null;

    /// <summary>
    /// Classify one request. Answers null when <c>Skip</c> claimed it.
    /// </summary>
    /// <remarks>
    /// A failed LOOKUP is not thrown: it lands on <see cref="Lookup.Error"/> and the request is let
    /// through. A lookup past its quota is a failed one, a <c>429</c> or a
    /// <see cref="CappedAnswerException{TAnswer}"/> in the client, so nothing is attached,
    /// <c>FailClosed</c> refuses, and <c>OnError</c> hears <c>quota_exceeded</c>. A refused key
    /// (<c>unauthorized</c>, <c>forbidden</c>) goes to <c>OnError</c> too, and a lookup that could
    /// not get through (<c>network</c>, <c>server_error</c>, <c>rate_limited</c>) to <c>OnWarn</c>,
    /// each at most once a minute. A <c>bad_request</c> is logged nowhere, since a visitor can cause
    /// one, save a <c>404</c> to an address with no IPv6 zone: the API answers no address with one,
    /// so the base URL is wrong and <c>OnError</c> hears it, on the refused key's once-a-minute clock.
    /// What CAN throw is a
    /// misconfiguration - a condition naming a member the plan does not serve, with
    /// <c>OnMissingField</c> set to Throw.
    /// </remarks>
    public Task<Lookup?> EvaluateAsync(
        TRequest request, CancellationToken cancellationToken = default)
        => EvaluateAsync(request, null, cancellationToken);

    /// <summary>
    /// Classify one request whose own <c>User-Agent</c> header an adapter has read, which
    /// <c>AllowBots</c> sends with the lookup when it names a crawler. Off, the agent is never sent.
    /// </summary>
    public async Task<Lookup?> EvaluateAsync(
        TRequest request, string? userAgent, CancellationToken cancellationToken = default)
    {
        if (options.Skip is not null && options.Skip(request))
        {
            return null;
        }
        string ip = ForwardedAddress.WithoutPort((selector(request) ?? string.Empty).Trim());
        if (ip.Length == 0)
        {
            Warn("could not resolve a client address from this request; pass an IpSelector that "
                + "knows where yours comes from");
            return new Lookup(options.FailClosed, null, null,
                new InternetDataException(ErrorKind.BadRequest,
                    "no client address on the request"));
        }
        if (Bogon.IsBogon(ip))
        {
            // Expected in local development. Anywhere else it means a proxy sits in front and its
            // own address is what reached us. It is named as the parser read it: any text may follow
            // a zone's %, and a bracketed address can carry a port of any length.
            var named = IPAddress.Parse(Bogon.Unzoned(ip));
            Warn($"resolved the client address as {named}, which is not a public address. If this "
                + "application runs behind a proxy or load balancer, configure its trusted-proxy "
                + "setting or pass an IpSelector that reads your edge's header.", "bogon");
        }

        // Only a crawler's agent can be answered a verdict other than not_bot, and one address is
        // looked up with at most MaxAgentsPerAddress of them an hour. Only a public address is
        // remembered, under its one text: a bogon is answered here, and anything else a header
        // holds, a zone included, would take a record of its own.
        var whole = options.AllowBots ? userAgent?.Trim() : null;
        var header = whole is null ? null : CrawlerAgents.Cut(whole);
        var crawler = !string.IsNullOrEmpty(header) && CrawlerAgents.NamesCrawler(header);
        // The cut can take a crawler's name, so the whole agent is read only where it dropped some.
        // It is read only so far, since a visitor chooses its length.
        var claimed = crawler || (header?.Length < whole?.Length
            && (whole.Length > MaxNameScanChars || CrawlerAgents.NamesCrawler(whole)));
        var judgeable = claimed && InternetDataClient.IsAddress(ip) && !Bogon.IsBogon(ip);
        var agent = crawler && judgeable ? AgentsOf().Claim(Bogon.Canonical(Bogon.Unmapped(ip)), header!) : null;
        var withheld = judgeable && agent is null;
        Result result;
        try
        {
            result = await client.LookupAsync(
                ip, agent is null ? null : new LookupOptions { UserAgent = agent }, cancellationToken).ConfigureAwait(false);
        }
        catch (InternetDataException e)
        {
            // Zoned as sent: a mapped address goes without its zone.
            ReportFailure(e, zoned: Bogon.AsLookedUp(ip).Contains('%', StringComparison.Ordinal));
            return new Lookup(options.FailClosed, ip, null, e) { AgentWithheld = withheld };
        }
        if (condition is not null)
        {
            // A request that sent no agent has no verdict to lack, whatever the plan serves.
            ReportMissing(result, options.AllowBots && agent is null);
        }
        if (agent is not null && !result.IsBogon && result.UserAgent is null)
        {
            Report("AllowBots sent the request's user agent, and the answer carries no user_agent "
                + "verdict, so no crawler is let through: only a paid plan that includes it is answered one.");
        }
        // Past the bound no agent was sent, so the operator's own word for the address is the claim.
        var verified = crawler && (agent is null
            ? result.Bot?.Verified == true
            : result.UserAgent?.Verdict == Verdict.Verified);
        return new Lookup(
            condition is not null && !verified && Condition.Matches(condition, result), ip, result, null)
        {
            AgentWithheld = withheld,
        };
    }

    private AgentMemory AgentsOf()
        => LazyInitializer.EnsureInitialized(ref agents, () => new AgentMemory(clock))!;

    // A site that fails open runs unchecked when its lookups fail, and these lines are all that says
    // so. Saying it on each request would be an outage of its own, so each is said once a minute per
    // middleware. None holds the error's message or anything from the request, save the quota's own,
    // and a bad_request, which a visitor can cause, is said nowhere but for a 404.
    private void ReportFailure(InternetDataException error, bool zoned)
    {
        var became = options.FailClosed ? "refused" : "let through";
        switch (error.Kind)
        {
            case ErrorKind.QuotaExceeded:
                if (Due(ref quotaLoggedAt))
                {
                    LogError("quota_exceeded: the lookup failed and nothing was attached to the request: "
                        + error.Message);
                }
                break;
            case ErrorKind.Unauthorized or ErrorKind.Forbidden:
                if (Due(ref refusedLoggedAt))
                {
                    var refusal = error.Kind == ErrorKind.Unauthorized ? "unauthorized" : "forbidden";
                    LogError($"a lookup raised {refusal}: the API refused this API key, so requests are not "
                        + $"being checked. This one was {became}, with nothing attached. Set a key that "
                        + "works (logged at most once a minute).");
                }
                break;
            // No address is answered with a 404, so the path the client asked is not the API's. A
            // zone is free text a visitor may write, and a gateway may answer such a path 404.
            case ErrorKind.BadRequest when error.StatusCode == 404 && !zoned:
                if (Due(ref refusedLoggedAt))
                {
                    LogError("a lookup raised bad_request: the API answered 404, which it never does for "
                        + $"an address, so requests are not being checked. This one was {became}, with nothing "
                        + "attached. Check the base URL (logged at most once a minute).");
                }
                break;
            case ErrorKind.Network or ErrorKind.ServerError or ErrorKind.RateLimited:
                if (Due(ref failureLoggedAt))
                {
                    var kind = error.Kind switch
                    {
                        ErrorKind.Network => "network",
                        ErrorKind.ServerError => "server_error",
                        _ => "rate_limited",
                    };
                    LogWarning($"a lookup raised {kind}, so this request was {became} without being "
                        + "checked (logged at most once a minute).");
                }
                break;
        }
    }

    // Whether a minute has passed since the line this stamp belongs to was last said.
    private bool Due(ref DateTimeOffset? loggedAt)
    {
        lock (logGate)
        {
            var now = clock?.UtcNow ?? DateTimeOffset.UtcNow;
            if (loggedAt is { } last && now - last < LogEvery)
            {
                return false;
            }
            loggedAt = now;
            return true;
        }
    }

    private void LogError(string message)
    {
        if (options.OnError is not null)
        {
            options.OnError(message);
            return;
        }
        Console.Error.WriteLine($"[internetdata] error: {message}");
    }

    private void LogWarning(string message)
    {
        if (options.OnWarn is not null)
        {
            options.OnWarn(message);
            return;
        }
        Console.Error.WriteLine($"[internetdata] {message}");
    }

    private void ReportMissing(Result result, bool unsentAgent)
    {
        if (options.OnMissingField == MiddlewareOptions<TRequest>.MissingField.Ignore
            || condition is null)
        {
            return;
        }
        IReadOnlyList<string> missing = Condition.MissingMembers(condition, result)
            .Where(member => !(unsentAgent && member == "user_agent"))
            .ToList();
        if (missing.Count == 0)
        {
            return;
        }
        Report($"BlockCondition names {string.Join(", ", missing)}, which your plan does "
            + "not include, so those terms can never match. An absent member means \"not in your "
            + "plan\", not \"checked, and no\".");
    }

    // Says what the plan does not serve as OnMissingField asks: thrown, warned once, or nothing.
    private void Report(string message)
    {
        switch (options.OnMissingField)
        {
            case MiddlewareOptions<TRequest>.MissingField.Ignore:
                return;
            case MiddlewareOptions<TRequest>.MissingField.Throw:
                throw new InvalidOperationException($"internetdata: {message}");
            default:
                Warn(message);
                return;
        }
    }

    // A misconfiguration is the same on every request, so saying so once is a warning and saying
    // so a million times is an outage of its own. A message holding what a visitor wrote is keyed on
    // its kind, or a new value on every request would be a new warning, kept for good.
    private void Warn(string message, string? kind = null)
    {
        if (warned.TryAdd(kind ?? message, true))
        {
            LogWarning(message);
        }
    }

    // The crawler agents each address was looked up with, for an hour from its first, so a visitor
    // inventing an agent per request spends at most MaxAgentsPerAddress lookups. A MemoryCache is
    // the cache the client already uses, bounded by entries (Size 1) and not by the agents' length,
    // which is why an agent is kept as its digest: a header can be kilobytes long.
    private sealed class AgentMemory
    {
        private const int MaxAddresses = 10_000;
        private static readonly TimeSpan Life = TimeSpan.FromHours(1);

        private readonly MemoryCache seen;
        private readonly object gate = new();

        internal AgentMemory(ISystemClock? clock)
            => seen = new MemoryCache(new MemoryCacheOptions { SizeLimit = MaxAddresses, Clock = clock });

        /// <summary>
        /// The agent the lookup sends: the one given, or null once the address has its four.
        /// </summary>
        internal string? Claim(string ip, string agent)
        {
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(agent)));
            lock (gate)
            {
                if (seen.TryGetValue(ip, out List<string>? known) && known is not null)
                {
                    if (known.Contains(digest))
                    {
                        return agent;
                    }
                    if (known.Count >= CrawlerAgents.MaxAgentsPerAddress)
                    {
                        return null;
                    }
                    // Added in place, so the entry keeps the expiry its first agent set.
                    known.Add(digest);
                    return agent;
                }
                // An address that cannot be remembered sends none: its bound could not hold.
                return Remember(ip, [digest]) ? agent : null;
            }
        }

        // A full cache refuses a new entry until it is compacted, so make room once, least
        // recently used first, and ask again.
        private bool Remember(string ip, List<string> digests)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                seen.Set(ip, digests, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = Life,
                });
                if (seen.TryGetValue(ip, out List<string>? stored) && ReferenceEquals(stored, digests))
                {
                    return true;
                }
                seen.Compact(0.05);
            }
            return false;
        }
    }
}
