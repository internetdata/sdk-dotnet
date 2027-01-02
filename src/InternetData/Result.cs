using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace InternetData;

/// <summary>
/// What a lookup answers.
/// </summary>
/// <remarks>
/// <para>A <c>null</c> member is one your plan does not include. It never means "we could not
/// check", so null and <c>false</c> are genuinely different answers: null is "not in your plan",
/// <c>false</c> is "checked, and no". Write <c>result.IsHosting ?? false</c> when you only care
/// whether the address is flagged, and compare against <c>null</c> when the difference matters. The
/// same holds inside the shared objects: <c>Location.City</c> is null on a plan without it.</para>
/// <para>A detail object that is present but empty (Web IP's empty list) means the flag above it is
/// false. A populated one always carries every one of its keys.</para>
/// <para>That holds for the bot, carrier, satellite, SSH, SMTP, web, DNS resolver, BitTorrent and place
/// flags, the AS's <see cref="InternetData.Asn.Type"/>, <see cref="Company"/> and <see cref="Abuse"/>
/// too: an answer without them reads <c>null</c>, never <c>false</c>, an empty string or an empty
/// object.</para>
/// <para>An answer with <see cref="CapReached"/> true (none is today) raises
/// <see cref="CappedAnswerException{TAnswer}"/>, which carries it as
/// <see cref="CappedAnswerException{TAnswer}.Result"/>.</para>
/// </remarks>
public sealed class Result
{
    private static readonly JsonSerializerOptions CopyOptions = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    private readonly LookupResponse raw;

    // The answer as JSON, written once: what the cache keeps is never handed out, so it never changes.
    private byte[]? kept;

    private Result(LookupResponse raw)
    {
        this.raw = raw;
    }

    internal static Result Of(LookupResponse body) => new(body);

    // A caller's own of an answer the client keeps: the wire object's members can be set.
    internal Result Copy() => new(JsonSerializer.Deserialize<LookupResponse>(
        kept ??= JsonSerializer.SerializeToUtf8Bytes(raw, CopyOptions), CopyOptions)!);

    /// <summary>
    /// The answer a bogon gets, in the full shape the API serves one on a paid plan: every flag
    /// present and false, every detail object present and empty, and the location, AS, company,
    /// abuse contact and registry records with every field empty, as the API answers a bogon.
    /// </summary>
    /// <remarks>
    /// This is deliberately the WIDEST shape regardless of your plan, so do not infer which fields
    /// your plan includes from a bogon answer.
    /// </remarks>
    internal static Result Bogon(string ip) => new(
        new LookupResponse
        {
            Ip = ip,
            IsBogon = true,
            IsVpn = false,
            IsTor = false,
            IsRelay = false,
            IsResproxy = false,
            IsDcproxy = false,
            IsMobproxy = false,
            IsIspproxy = false,
            IsPubproxy = false,
            IsHosting = false,
            IsCdn = false,
            IsBot = false,
            IsAnycast = false,
            IsCarrier = false,
            IsSatellite = false,
            IsSsh = false,
            IsSmtp = false,
            IsWeb = false,
            IsDnsResolver = false,
            IsBittorrent = false,
            IsPlace = false,
            Vpn = new ClassDetail(),
            Tor = new ClassDetail(),
            Relay = new ClassDetail(),
            Resproxy = new ProxyDetail(),
            Dcproxy = new ProxyDetail(),
            Mobproxy = new ProxyDetail(),
            Ispproxy = new IspproxyDetail(),
            Pubproxy = new PubproxyDetail(),
            Hosting = new ClassDetail(),
            Cdn = new ClassDetail(),
            Bot = new BotDetail(),
            Carrier = new CarrierDetail(),
            Satellite = new SatelliteDetail(),
            Ssh = new SshDetail(),
            Smtp = new SmtpDetail(),
            Web = Array.Empty<WebDetail>(),
            DnsResolver = new DnsResolverDetail(),
            Bittorrent = new BitTorrentDetail(),
            Place = new PlaceDetail(),
            Location = new Location
            {
                Continent = "",
                ContinentName = "",
                Country = "",
                CountryName = "",
                Timezone = "",
                CurrencyCode = "",
                CurrencyName = "",
                CurrencySymbol = "",
                FlagEmoji = "",
                FlagUnicode = "",
                Region = "",
                RegionCode = "",
                City = "",
                PostalCode = "",
                Latitude = 0,
                Longitude = 0,
                AccuracyRadius = 0,
                GeonameId = "",
                DmaCode = "",
                LastChanged = "",
            },
            Asn = new Asn { Number = 0, Name = "", Domain = "", Type = "", Prefix = "", Country = "", RpkiStatus = "" },
            Company = new Company { Name = "", Domain = "", Type = "", Country = "" },
            Hostname = "",
            Abuse = new AbuseContact
            {
                Email = "",
                Name = "",
                Phone = "",
                Address = "",
                Country = "",
                Network = "",
                Validated = false,
                UnvalidatedSince = "",
                Kind = "",
            },
            Whois = new Whois
            {
                Id = "",
                Name = "",
                Org = "",
                Country = "",
                Status = "",
                Source = "",
                Domain = "",
                AbuseEmail = "",
                Asn = 0,
            },
            Rwhois = new Rwhois { Id = "", Name = "", Country = "", Source = "", Domain = "", AbuseEmail = "" },
            ReverseIp = new ReverseIp { Total = 0, Domains = Array.Empty<string>() },
#pragma warning disable CS0618 // the deprecated twin is served beside its replacement
            HostedDomains = new HostedDomains { Total = 0, Domains = Array.Empty<string>() },
#pragma warning restore CS0618
        });

    /// <summary>The address that was looked up, as parsed: <c>::ffff:a.b.c.d</c> answers as <c>a.b.c.d</c>.</summary>
    public string Ip => raw.Ip;

    /// <summary>Whether the address is reserved space, answered from the address alone. On every answer.</summary>
    /// <remarks>
    /// This client answers a bogon itself, so a lookup of one never reaches the network.
    /// </remarks>
    public bool IsBogon => raw.IsBogon;

    /// <summary>Whether the address is in VPN IP: a VPN service's server. On a paid plan that includes it.</summary>
    public bool? IsVpn => raw.IsVpn;

    /// <summary>Whether the address is in Tor IP: a Tor node. On every answer.</summary>
    public bool IsTor => raw.IsTor;

    /// <summary>
    /// Whether the address is in Relay IP: an anonymizing relay such as iCloud Private Relay. On every
    /// answer.
    /// </summary>
    public bool IsRelay => raw.IsRelay;

    /// <summary>
    /// Whether the address is in Residential Proxy IP's 90-day window. On a paid plan that includes it.
    /// </summary>
    public bool? IsResproxy => raw.IsResproxy;

    /// <summary>
    /// Whether the address is in Datacenter Proxy IP's 90-day window. On a paid plan that includes it.
    /// </summary>
    public bool? IsDcproxy => raw.IsDcproxy;

    /// <summary>Whether the address is in Mobile Proxy IP's 90-day window. On a paid plan that includes it.</summary>
    public bool? IsMobproxy => raw.IsMobproxy;

    /// <summary>
    /// Whether the address is in ISP Proxy IP's 90-day window: a proxy server in a datacenter, on address
    /// space an internet service provider registers or announces. On a paid plan that includes it.
    /// </summary>
    public bool? IsIspproxy => raw.IsIspproxy;

    /// <summary>
    /// Whether the address is in Public Proxy IP's 90-day window: a public proxy listens on it, or its
    /// traffic left from it. On a paid plan that includes it.
    /// </summary>
    public bool? IsPubproxy => raw.IsPubproxy;

    /// <summary>
    /// Whether the address is in Hosting IP: a hosting or cloud network. On a paid plan that includes it.
    /// </summary>
    public bool? IsHosting => raw.IsHosting;

    /// <summary>
    /// Whether the address is in CDN IP: a content delivery network. On a paid plan that includes it.
    /// </summary>
    public bool? IsCdn => raw.IsCdn;

    /// <summary>
    /// Whether the address is in Bot IP: an automated client's, such as a search engine's or an AI
    /// company's crawler, an uptime monitor, an internet scanner or a webhook sender. On a paid plan
    /// that includes it.
    /// </summary>
    public bool? IsBot => raw.IsBot;

    /// <summary>Whether the address is in Anycast IP: announced from many places at once. On every answer.</summary>
    public bool IsAnycast => raw.IsAnycast;

    /// <summary>
    /// Whether the address is in Carrier IP: a mobile carrier's address space. On a paid plan that includes it.
    /// </summary>
    public bool? IsCarrier => raw.IsCarrier;

    /// <summary>
    /// Whether the address is in Satellite IP: a satellite operator's address space. On a paid plan that includes it.
    /// </summary>
    public bool? IsSatellite => raw.IsSatellite;

    /// <summary>
    /// Whether the address is in SSH IP: an SSH server answered on it. On a paid plan that includes it.
    /// </summary>
    public bool? IsSsh => raw.IsSsh;

    /// <summary>
    /// Whether the address is in SMTP IP: a mail server answered on it. On a paid plan that includes it.
    /// </summary>
    public bool? IsSmtp => raw.IsSmtp;

    /// <summary>
    /// Whether the address is in Web IP: a web server answered on it on port 80 or 443. On a paid plan that
    /// includes it.
    /// </summary>
    public bool? IsWeb => raw.IsWeb;

    /// <summary>
    /// Whether the address is in DNS Resolver IP: a DNS server answered there, which may be a name
    /// server that answers for its own domains alone. On a paid plan that includes it.
    /// </summary>
    public bool? IsDnsResolver => raw.IsDnsResolver;

    /// <summary>
    /// Whether the address is in BitTorrent IP: a BitTorrent client was seen on it in the last 90
    /// days. On a paid plan that includes it.
    /// </summary>
    public bool? IsBittorrent => raw.IsBittorrent;

    /// <summary>
    /// Whether the address is in IP Place: its range serves a place, such as an airport, a hotel or a
    /// campus. On a paid plan that includes it.
    /// </summary>
    public bool? IsPlace => raw.IsPlace;

    /// <summary>VPN IP's row. Empty when <see cref="IsVpn"/> is false. On a paid plan that includes it.</summary>
    public ClassDetail? Vpn => raw.Vpn;

    /// <summary>Tor IP's row. Empty when <see cref="IsTor"/> is false. On every answer.</summary>
    public ClassDetail Tor => raw.Tor;

    /// <summary>Relay IP's row. Empty when <see cref="IsRelay"/> is false. On every answer.</summary>
    public ClassDetail Relay => raw.Relay;

    /// <summary>
    /// Detail behind <see cref="IsResproxy"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public ProxyDetail? Resproxy => raw.Resproxy;

    /// <summary>
    /// Detail behind <see cref="IsDcproxy"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public ProxyDetail? Dcproxy => raw.Dcproxy;

    /// <summary>
    /// Detail behind <see cref="IsMobproxy"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public ProxyDetail? Mobproxy => raw.Mobproxy;

    /// <summary>
    /// Detail behind <see cref="IsIspproxy"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public IspproxyDetail? Ispproxy => raw.Ispproxy;

    /// <summary>
    /// Detail behind <see cref="IsPubproxy"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public PubproxyDetail? Pubproxy => raw.Pubproxy;

    /// <summary>
    /// Detail behind <see cref="IsHosting"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public ClassDetail? Hosting => raw.Hosting;

    /// <summary>Detail behind <see cref="IsCdn"/>. Empty when it is false. On a paid plan that includes it.</summary>
    public ClassDetail? Cdn => raw.Cdn;

    /// <summary>
    /// Whose bot uses the address, what it does and whether its operator vouches for the address.
    /// Empty when <see cref="IsBot"/> is false. On a paid plan that includes it.
    /// </summary>
    public BotDetail? Bot => raw.Bot;

    /// <summary>
    /// Detail behind <see cref="IsCarrier"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public CarrierDetail? Carrier => raw.Carrier;

    /// <summary>
    /// Detail behind <see cref="IsSatellite"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public SatelliteDetail? Satellite => raw.Satellite;

    /// <summary>Detail behind <see cref="IsSsh"/>. Empty when it is false. On a paid plan that includes it.</summary>
    public SshDetail? Ssh => raw.Ssh;

    /// <summary>
    /// Detail behind <see cref="IsSmtp"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public SmtpDetail? Smtp => raw.Smtp;

    /// <summary>
    /// When the lookup sent a user agent (<see cref="LookupOptions.UserAgent"/>,
    /// <see cref="BatchOptions.UserAgents"/>), on a paid plan that includes it: the agent it names, what kind of
    /// client that is, and its <see cref="UserAgentVerdict.Verdict"/>. Null when none was sent, on
    /// a plan that does not serve it, and on a bogon, which is answered locally.
    /// </summary>
    public UserAgentVerdict? UserAgent => raw.UserAgent;

    /// <summary>
    /// A row per port that answered, lowest first. Empty when <see cref="IsWeb"/> is false. On a paid plan that
    /// includes it.
    /// </summary>
    public IReadOnlyList<WebDetail>? Web => raw.Web;

    /// <summary>
    /// Detail behind <see cref="IsDnsResolver"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public DnsResolverDetail? DnsResolver => raw.DnsResolver;

    /// <summary>
    /// Detail behind <see cref="IsBittorrent"/>. Empty when it is false. On a paid plan that includes it.
    /// </summary>
    public BitTorrentDetail? Bittorrent => raw.Bittorrent;

    /// <summary>
    /// The place the range serves: its kind, name, brand, city, region, country, IATA code and
    /// confidence, and its <see cref="PlaceDetail.Latitude"/> and <see cref="PlaceDetail.Longitude"/>,
    /// as exact as <see cref="PlaceDetail.CoordPrecision"/> says and null for a place that moves.
    /// Empty when <see cref="IsPlace"/> is false. On a paid plan that includes it.
    /// </summary>
    public PlaceDetail? Place => raw.Place;

    /// <summary>
    /// Where the address is, on every answer: the country and its currency on every plan, and the
    /// region, city and coordinates on a paid one, null on a plan without them.
    /// </summary>
    public Location Location => raw.Location;

    /// <summary>
    /// The AS announcing the address, on every answer: <see cref="InternetData.Asn.Number"/> is 0
    /// where none does. Its <see cref="InternetData.Asn.Type"/> is null on a plan without it.
    /// </summary>
    public Asn Asn => raw.Asn;

    /// <summary>
    /// The organization the address belongs to, on a paid plan that includes it. Null on
    /// an answer without it.
    /// </summary>
    public Company? Company => raw.Company;

    /// <summary>
    /// The name the address's reverse DNS (PTR) record points to, empty when it has none. On every
    /// answer.
    /// </summary>
    public string Hostname => raw.Hostname;

    /// <summary>
    /// Where to report abuse from the address, on a paid plan that includes it. Null on
    /// an answer without it.
    /// </summary>
    public AbuseContact? Abuse => raw.Abuse;

    /// <summary>The registry's record for the range. On a paid plan that includes it.</summary>
    public Whois? Whois => raw.Whois;

    /// <summary>The RWhois record for the range. On a paid plan that includes it.</summary>
    public Rwhois? Rwhois => raw.Rwhois;

    /// <summary>
    /// How many registered domains resolve to the address, and the 10 most popular. On a paid plan
    /// that includes it.
    /// </summary>
    public ReverseIp? ReverseIp => raw.ReverseIp;

    /// <summary>
    /// <see cref="ReverseIp"/> under its name before 2026-12-02, the same object, served beside it until
    /// the next major version.
    /// </summary>
    [Obsolete("Use ReverseIp, the same object.")]
    public HostedDomains? HostedDomains => raw.HostedDomains;

    /// <summary>
    /// On every answer, <c>false</c>: a key past its organization's quota, or a paid key's overage
    /// cap, is refused with a <c>429</c> rather than answered, and the member stays for the clients
    /// that read it.
    /// </summary>
    /// <remarks>
    /// A lookup never returns an answer with this true: it raises
    /// <see cref="CappedAnswerException{TAnswer}"/>, which holds the answer.
    /// </remarks>
    [Obsolete("No longer returned.")]
#pragma warning disable CS0618 // read until the major that drops it
    public bool? CapReached => raw.CapReached;
#pragma warning restore CS0618

    /// <summary>The response exactly as it came off the wire.</summary>
    /// <remarks>
    /// Each call's answer is a copy of its own, so an edit to it never reaches the cache or another
    /// caller.
    /// </remarks>
    public LookupResponse Raw => raw;

    /// <inheritdoc/>
    public override string ToString()
        => $"{Ip} isBogon={IsBogon}";
}
