using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// What a lookup does with an answer it cannot read, one without a member the spec requires, a
/// null inside a list, a date in another form, and a per-call value that cannot apply: the
/// database calls' cases in DatabaseTests and AnswerFormTests, held to the lookups too.
/// </summary>
public class LookupAnswerTests
{
    private const string Ip = "146.70.116.130";

    // Answers the corpus's paid bodies by path, and a batch with the address's lookup body.
    private static readonly Dictionary<string, string> Bodies = new()
    {
        ["lookup"] = Corpus.Case("lookup", "paid-services").GetProperty("body").GetRawText()
            .Replace("1.1.1.1", Ip, StringComparison.Ordinal),
        ["lookupAsn"] = Corpus.Case("lookup", "asn-paid-answer").GetProperty("body").GetRawText(),
        ["lookupDomain"] = Corpus.Case("lookup", "domain-paid-answer").GetProperty("body").GetRawText(),
        ["lookupDomainGrouped"] = GroupedRanges(Corpus.Case("lookup", "domain-paid-answer").GetProperty("body").GetRawText()),
        ["myEntitlement"] = """{"org_id":"85bb51e4-2eb6-4a31-8e4d-02ba8b98fe61","apikey":{"id":"0ab424cc-7619-4dad-b027-afacdc2cedb0","expires":null,"allowed_cidrs":[]},"plan":{"key":"max","name":"Max","tier":"max"},"usage":{"requests":5,"quota":50,"hard_limit":null,"window_start":"2026-10-04T07:00:00Z","window_end":"2026-11-04T07:00:00Z"}}""",
    };

    public static TheoryData<string, string> Unreadable()
    {
        var data = new TheoryData<string, string>();
        foreach (var call in new[] { "lookup", "myIp", "myEntitlement", "batch", "lookupAsn", "lookupDomain" })
        {
            foreach (var body in new[] { "<html>gateway</html>", "", "null", "[]", "{}" })
            {
                data.Add(call, body);
            }
        }
        data.Add("batch", """{"results":{}}""");
        data.Add("myEntitlement", """{"org_id":"o","apikey":{"id":"a","expires":null,"allowed_cidrs":[]},"plan":{"key":"k","name":"n","tier":"t"}}""");
        return data;
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task A200TheCallCannotReadIsARetriedServerErrorWithItsStatus(string call, string body)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body)));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Failure(client, call);

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(200, failure.StatusCode);
        Assert.Equal(2, handler.Calls.Count);
    }

    // One member per case, left out and then sent as null, from an otherwise whole answer: a body
    // missing several at once lets a decoder that defaults all but one of them pass. The eight flags,
    // the AS's `type` and the answer's `company` and `abuse` are not here: an answer may lack them
    // (HeldAbsentTests).
    public static TheoryData<string, string, string> RequiredMembers()
    {
        var data = new TheoryData<string, string, string>();
        void Add(string call, string at, params string[] members)
        {
            foreach (var member in members)
            {
                data.Add(call, at, member);
            }
        }
        Add("lookup", "", "ip", "is_bogon", "is_tor", "is_relay", "is_anycast", "tor", "relay", "location", "asn",
            "hostname");
        Add("lookup", "location", "continent", "continent_name", "country", "country_name", "timezone",
            "currency_code", "currency_name", "currency_symbol", "flag_emoji", "flag_unicode");
        Add("lookup", "asn", "asn", "name", "domain", "prefix", "country", "rpki_status");
        Add("lookup", "company", "name", "domain");
        Add("lookup", "abuse", "email");
        Add("lookup", "whois", "id", "name", "org", "country", "status", "source", "domain", "abuse_email", "asn");
        Add("lookup", "rwhois", "id", "name", "country", "source", "domain", "abuse_email");
        Add("lookup", "reverse_ip", "total");
        Add("lookup", "hosted_domains", "total");
        Add("lookup", "web.0", "port", "tls_ok", "session_ok", "status_code", "server", "location", "title",
            "cert_subject_cn", "cert_subject_o", "cert_issuer_dn", "cert_browser_trusted", "tls_version",
            "first_seen", "last_seen");
        Add("batch", "location", "country");
        Add("batch", "asn", "country", "rpki_status");
        Add("myIp", "", "ip", "location");
        Add("myIp", "asn", "country", "rpki_status");
        Add("myEntitlement", "", "org_id", "apikey", "plan", "usage");
        Add("myEntitlement", "apikey", "id", "allowed_cidrs");
        Add("myEntitlement", "plan", "key", "name", "tier");
        Add("myEntitlement", "usage", "requests", "quota", "window_start", "window_end");
        Add("lookupAsn", "", "asn", "name", "country", "registry", "allocated", "domain");
        Add("lookupAsn", "prefixes.0", "prefix", "peer_count", "rpki_status", "first_seen", "country", "size",
            "other_origins");
        Add("lookupAsn", "reverse_asn", "total");
        Add("lookupAsn", "hosted_domains", "total");
        Add("lookupDomain", "", "domain", "is_registered", "has_a", "has_aaaa", "has_mx", "has_ns", "has_cname");
        Add("lookupDomain", "dns", "a", "aaaa", "mx", "ns", "cname");
        Add("lookupDomain", "dns.a.0", "ip", "last_seen");
        Add("lookupDomain", "dns.mx.0", "priority", "host", "last_seen");
        Add("lookupDomain", "dns.ns.0", "host", "last_seen");
        Add("lookupDomain", "ip_ranges", "domain", "redirects_to", "total", "ipv4", "ranges");
        Add("lookupDomain", "ip_ranges.ranges.0", "range", "name", "country");
        Add("lookupDomainGrouped", "ip_ranges.domains.0", "domain", "total", "ipv4");
        Add("lookupDomainGrouped", "ip_ranges.domains.1", "domain", "total", "ipv4");
        Add("lookupDomain", "hosting.0", "ip", "asn");
        Add("lookupDomain", "hosting.0.asn", "asn", "name", "domain", "prefix", "country", "rpki_status");
        Add("lookupDomain", "reverse_ip", "ip", "total", "domains");
        Add("lookupDomain", "cohosted_domains", "ip", "total", "domains");
        Add("lookupDomain", "reverse_ns", "total", "domains");
        Add("lookupDomain", "reverse_mx", "total", "domains");
        Add("lookupDomain", "company", "name", "domain", "type", "country");
        Add("lookupDomain", "web", "url", "title", "description", "last_seen", "links");
        Add("lookupDomain", "web.links", "total", "hosts");
        Add("lookupDomain", "redirects", "total", "domains");
        Add("lookupDomain", "backlinks", "total", "domains");
        return data;
    }

    [Theory]
    [MemberData(nameof(RequiredMembers))]
    public async Task AnAnswerWithoutAMemberTheSpecRequiresIsARetriedServerError(string call, string at, string member)
    {
        using (var whole = Stub.Client(new StubHandler(_ => StubHandler.Json(new Route(Served(call, Body(call)))))))
        {
            await Answer(whole, call);
        }

        foreach (var drop in new[] { true, false })
        {
            var body = JsonNode.Parse(Body(call))!;
            var holder = At(body, at);
            if (drop)
            {
                Assert.True(holder.AsObject().Remove(member), $"{member} is not at {at}");
            }
            else
            {
                holder[member] = null;
            }
            var handler = new StubHandler(_ => StubHandler.Json(new Route(Served(call, body.ToJsonString()))));
            using var client = Stub.Client(
                handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

            var failure = await Failure(client, call);

            Assert.Equal(ErrorKind.ServerError, failure.Kind);
            Assert.Equal(200, failure.StatusCode);
            // A batch entry is read on its own, so one it cannot read is that address's error alone,
            // and the chunk is not sent again for it.
            Assert.Equal(call == "batch" ? 1 : 2, handler.Calls.Count);
        }
    }

    // A list or map the spec lets be absent still holds no null, at any depth: System.Text.Json sets
    // one into a list without a word.
    [Theory]
    [InlineData("lookup", "pubproxy", """{"entry":true,"exit":false,"protocols":[null],"num_ports":1,"num_proxies":1,"last_seen":"","last_usable":""}""")]
    [InlineData("lookup", "bittorrent", """{"verified":true,"id_matches_ip":false,"first_seen":"","last_seen":"","last_reachable":"","days_seen":1,"num_ports":1,"peak_num_ports":1,"indexer":false,"clients":[null]}""")]
    [InlineData("lookup", "web", "[null]")]
    [InlineData("lookup", "bot", """{"provider":"google","agents":[null],"categories":[]}""")]
    [InlineData("lookup", "bot", """{"provider":"google","agents":[],"categories":[null]}""")]
    [InlineData("lookup", "reverse_ip", """{"total":1,"domains":[null]}""")]
    [InlineData("lookup", "hosted_domains", """{"total":1,"domains":[null]}""")]
    [InlineData("lookupAsn", "reverse_asn", """{"total":1,"domains":[null]}""")]
    [InlineData("lookupAsn", "prefixes", "[null]")]
    [InlineData("lookupAsn", "whois", """{"name":null}""")]
    [InlineData("lookupAsn", "prefixes.0.other_origins", "[null]")]
    [InlineData("lookupDomain", "dns.ns", "[null]")]
    [InlineData("lookupDomain", "disposable", """{"confidence":"high","providers":[null],"first_seen":"","last_seen":""}""")]
    [InlineData("lookupDomain", "hosting", "[null]")]
    [InlineData("lookupDomain", "ip_ranges.ranges", "[null]")]
    [InlineData("lookupDomainGrouped", "ip_ranges.domains", "[null]")]
    [InlineData("lookupDomain", "reverse_ip.domains", "[null]")]
    [InlineData("lookupDomain", "cohosted_domains.domains", "[null]")]
    [InlineData("lookupDomain", "reverse_ns.domains", "[null]")]
    [InlineData("lookupDomain", "reverse_mx.domains", "[null]")]
    [InlineData("lookupDomain", "web.links.hosts", "[null]")]
    [InlineData("lookupDomain", "redirects.domains", "[null]")]
    [InlineData("lookupDomain", "backlinks.domains", "[null]")]
    [InlineData("myEntitlement", "apikey.allowed_cidrs", "[null]")]
    public async Task ANullInsideAListIsARetriedServerError(string call, string path, string value)
    {
        var body = JsonNode.Parse(Body(call))!;
        var dot = path.LastIndexOf('.');
        At(body, dot < 0 ? "" : path[..dot])[path[(dot + 1)..]] = JsonNode.Parse(value);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Served(call, body.ToJsonString()))));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Failure(client, call);

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(2, handler.Calls.Count);
    }

    // A member of the wrong type, or one holding a member of the wrong type, is refused as its
    // deprecated twin is: System.Text.Json would read a number as a string only under
    // AllowReadingFromString, and nothing here turns it on.
    [Theory]
    [InlineData("lookup", "reverse_ip", "5")]
    [InlineData("lookup", "reverse_ip", "\"x\"")]
    [InlineData("lookup", "reverse_ip", "[]")]
    [InlineData("lookup", "reverse_ip", """{"total":"1","domains":[]}""")]
    [InlineData("lookup", "reverse_ip", """{"total":1,"domains":"a.example"}""")]
    [InlineData("lookup", "hosted_domains", "5")]
    [InlineData("lookupAsn", "reverse_asn", "5")]
    [InlineData("lookupAsn", "reverse_asn", "[]")]
    [InlineData("lookupAsn", "reverse_asn", """{"total":"1","domains":[]}""")]
    [InlineData("lookupDomain", "reverse_ip", "5")]
    [InlineData("lookupDomain", "reverse_ip", """{"ip":1,"total":1,"domains":[]}""")]
    [InlineData("lookupDomain", "reverse_ns", "\"x\"")]
    [InlineData("lookupDomain", "reverse_ns", """{"total":"1","domains":[]}""")]
    [InlineData("lookupDomain", "reverse_mx", "[]")]
    [InlineData("lookupDomain", "reverse_mx", """{"total":1,"domains":{}}""")]
    [InlineData("lookupDomain", "company", "5")]
    [InlineData("lookupDomain", "company", "[]")]
    [InlineData("lookupDomain", "company", """{"name":5,"domain":"","type":"","country":""}""")]
    public async Task AMemberOfTheWrongTypeIsARetriedServerError(string call, string member, string value)
    {
        var body = JsonNode.Parse(Body(call))!;
        body[member] = JsonNode.Parse(value);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Served(call, body.ToJsonString()))));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Failure(client, call);

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(200, failure.StatusCode);
        Assert.Equal(2, handler.Calls.Count);
    }

    // The organization's domains and a range's domain are refused as a bad `ranges` entry is: a list
    // that is not one, a member of the wrong type, a null where a string or a number goes.
    [Theory]
    [InlineData("ip_ranges.ranges", "{}")]
    [InlineData("ip_ranges.ranges.0.range", "5")]
    [InlineData("ip_ranges.ranges.0.name", "null")]
    [InlineData("ip_ranges.ranges.0.domain", "5")]
    [InlineData("ip_ranges.ranges.0.domain", "[]")]
    [InlineData("ip_ranges.ranges.1.domain", "{}")]
    [InlineData("ip_ranges.domains", "\"example.com\"")]
    [InlineData("ip_ranges.domains", "{}")]
    [InlineData("ip_ranges.domains", "5")]
    [InlineData("ip_ranges.domains.0", "null")]
    [InlineData("ip_ranges.domains.0", "\"example.com\"")]
    [InlineData("ip_ranges.domains.0", "[]")]
    [InlineData("ip_ranges.domains.0.domain", "5")]
    [InlineData("ip_ranges.domains.0.domain", "null")]
    [InlineData("ip_ranges.domains.1.total", "\"1\"")]
    [InlineData("ip_ranges.domains.1.total", "1.5")]
    [InlineData("ip_ranges.domains.1.total", "null")]
    [InlineData("ip_ranges.domains.1.ipv4", "\"256\"")]
    [InlineData("ip_ranges.domains.1.ipv4", "1.5")]
    [InlineData("ip_ranges.domains.1.ipv4", "null")]
    public async Task AnIpRangesMemberOfTheWrongTypeIsARetriedServerError(string path, string value)
    {
        var body = JsonNode.Parse(Body("lookupDomainGrouped"))!;
        var dot = path.LastIndexOf('.');
        var holder = At(body, path[..dot]);
        var step = path[(dot + 1)..];
        if (int.TryParse(step, out var index))
        {
            holder.AsArray()[index] = JsonNode.Parse(value);
        }
        else
        {
            holder[step] = JsonNode.Parse(value);
        }
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body.ToJsonString())));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Failure(client, "lookupDomainGrouped");

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(200, failure.StatusCode);
        Assert.Equal(2, handler.Calls.Count);
    }

    // The same bodies, whole, are answers: what the spec lets be null or absent still reads.
    [Theory]
    [InlineData("lookup")]
    [InlineData("batch")]
    [InlineData("myIp")]
    [InlineData("myEntitlement")]
    [InlineData("lookupAsn")]
    [InlineData("lookupDomain")]
    public async Task EachBodyWholeIsAnAnswer(string call)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Served(call, Body(call)))));
        using var client = Stub.Client(handler, new InternetDataClientOptions { CacheEnabled = false });

        await Answer(client, call);

        Assert.Single(handler.Calls);
    }

    // A date-time is RFC 3339's and nothing else, as on the database calls (2.6.2).
    [Theory]
    [InlineData("x")]
    [InlineData("2026-10-05")]
    [InlineData("2026-10-05T10:00:00")]
    [InlineData("2026-10-05T10:00Z")]
    [InlineData("2026-10-05T10:00:00+05")]
    [InlineData("2026-10-05 10:00:00Z")]
    public async Task AnEntitlementDateInAnotherFormIsARetriedServerError(string value)
    {
        var body = Bodies["myEntitlement"].Replace("2026-10-04T07:00:00Z", value, StringComparison.Ordinal);
        var handler = new StubHandler(_ => StubHandler.Json(new Route(body)));
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1 });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.MyEntitlementAsync());

        Assert.Equal(ErrorKind.ServerError, failure.Kind);
        Assert.Equal(2, handler.Calls.Count);
    }

    // A paid domain answer's network on each address, reverse IP, NS and MX, company, home page,
    // redirects and backlinks, each a typed member, which fails to compile without them.
    [Fact]
    public async Task APaidDomainAnswerReadsItsHostingWebAndReferrersAsTypedMembers()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(Bodies["lookupDomain"])));

        var answer = await client.LookupDomainAsync("example.com");

        Assert.Equal(["192.0.2.10", "2001:db8::10"], answer.Hosting!.Select(host => host.Ip));
        Assert.Equal(64496, answer.Hosting![1].Asn.Number);
        Assert.Equal("2001:db8::/32", answer.Hosting![1].Asn.Prefix);
        Assert.Equal("192.0.2.10", answer.ReverseIp!.Ip);
        Assert.Equal(3, answer.ReverseIp.Total);
        Assert.Equal(["example.net", "example.org", "shop.example"], answer.ReverseIp.Domains);
        Assert.Equal(0, answer.ReverseNs!.Total);
        Assert.Empty(answer.ReverseNs.Domains);
        Assert.Equal(1, answer.ReverseMx!.Total);
        Assert.Equal(["example.net"], answer.ReverseMx.Domains);
        Assert.Equal("Example Corp", answer.Company!.Name);
        Assert.Equal("example.com", answer.Company.Domain);
        Assert.Equal("business", answer.Company.Type);
        Assert.Equal("US", answer.Company.Country);
        // The deprecated twin still reads, as the same object.
#pragma warning disable CS0618
        Assert.Equal("192.0.2.10", answer.CohostedDomains!.Ip);
        Assert.Equal(3, answer.CohostedDomains.Total);
        Assert.Equal(["example.net", "example.org", "shop.example"], answer.CohostedDomains.Domains);
#pragma warning restore CS0618
        Assert.Equal("https://example.com/", answer.Web!.Url);
        Assert.Equal("Example Domain", answer.Web.Title);
        Assert.Equal("", answer.Web.Description);
        Assert.Equal("2026-11-18", answer.Web.LastSeen);
        Assert.Equal(1, answer.Web.Links.Total);
        Assert.Equal(["www.iana.org"], answer.Web.Links.Hosts);
        Assert.Equal(2, answer.Redirects!.Total);
        Assert.Equal(["example.net", "example.org"], answer.Redirects.Domains);
        Assert.Equal(3, answer.Backlinks!.Total);
        Assert.Equal(["docs.example", "news.example", "wiki.example"], answer.Backlinks.Domains);
    }

    // A group of domains under one organization: each domain's own counts, and the domain a range is
    // listed under, where it names one.
    [Fact]
    public async Task APaidDomainAnswerReadsTheDomainsItsIpRangesAreListedUnder()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(Bodies["lookupDomainGrouped"])));

        var ranges = (await client.LookupDomainAsync("example.com")).IpRanges!;

        Assert.Equal("example.com", ranges.Domain);
        Assert.Equal(3, ranges.Total);
        Assert.Equal(2, ranges.Domains!.Count);
        Assert.Equal("example.com", ranges.Domains[0].Domain);
        Assert.Equal(2, ranges.Domains[0].Total);
        Assert.Equal(512, ranges.Domains[0].Ipv4);
        Assert.Equal("example.net", ranges.Domains[1].Domain);
        Assert.Equal(1, ranges.Domains[1].Total);
        Assert.Equal(256, ranges.Domains[1].Ipv4);
        Assert.Equal(["example.com", "example.net", null], ranges.Ranges.Select(range => range.Domain));
        Assert.Equal("EXAMPLE-NET", ranges.Ranges[0].Name);
    }

    // An answer without them, as every answer is until the API serves them, reads them as absent.
    [Fact]
    public async Task APaidDomainAnswerWithoutTheDomainsReadsThemAbsent()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(WithoutTheDomains(Bodies["lookupDomain"]))));

        var ranges = (await client.LookupDomainAsync("example.com")).IpRanges!;

        Assert.Null(ranges.Domains);
        Assert.All(ranges.Ranges, range => Assert.Null(range.Domain));
        Assert.Equal("192.0.2.0/24", ranges.Ranges[0].Range);
    }

    // A paid address answer's reverse IP, and its deprecated twin the same object.
    [Fact]
    public async Task APaidAddressAnswerReadsItsReverseIp()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(Bodies["lookup"])));

        var answer = await client.LookupAsync(Ip);

        Assert.Equal(23427, answer.ReverseIp!.Total);
        Assert.Equal(10, answer.ReverseIp.Domains!.Count);
        Assert.Equal("lomalinda-ca.gov", answer.ReverseIp.Domains[0]);
#pragma warning disable CS0618
        Assert.Equal(answer.ReverseIp.Total, answer.HostedDomains!.Total);
        Assert.Equal(answer.ReverseIp.Domains, answer.HostedDomains.Domains);
#pragma warning restore CS0618
    }

    // A paid AS answer's reverse ASN, and its deprecated twin the same object.
    [Fact]
    public async Task APaidAsAnswerReadsItsReverseAsn()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(Bodies["lookupAsn"])));

        var answer = await client.LookupAsnAsync(9009);

        Assert.Equal(51759, answer.ReverseAsn!.Total);
        Assert.Equal(["fotopedia.com", "kissfm.ro"], answer.ReverseAsn.Domains);
#pragma warning disable CS0618
        Assert.Equal(answer.ReverseAsn.Total, answer.HostedDomains!.Total);
        Assert.Equal(answer.ReverseAsn.Domains, answer.HostedDomains.Domains);
#pragma warning restore CS0618
    }

    // A bogon is answered locally, with nobody to host anything: both members, 0 and no domains.
    [Fact]
    public async Task ABogonAnswersAnEmptyReverseIp()
    {
        using var client = Stub.Client(StubHandler.Lookups(new Dictionary<string, Route>()));

        var answer = await client.LookupAsync("10.0.0.1");

        Assert.Equal(0, answer.ReverseIp!.Total);
        Assert.Empty(answer.ReverseIp.Domains!);
#pragma warning disable CS0618
        Assert.Equal(0, answer.HostedDomains!.Total);
        Assert.Empty(answer.HostedDomains.Domains!);
#pragma warning restore CS0618
    }

    [Fact]
    public async Task AnEntitlementIsReadWithEveryMemberItCarries()
    {
        using var client = Stub.Client(StubHandler.Always(new Route(Bodies["myEntitlement"])));

        var entitlement = await client.MyEntitlementAsync();

        Assert.Equal("max", entitlement.Plan.Key);
        Assert.Equal(EntitlementPlanTier.Max, entitlement.Plan.Tier);
        Assert.Equal(5, entitlement.Usage.Requests);
        Assert.Null(entitlement.Usage.HardLimit);
        Assert.Null(entitlement.Apikey.Expires);
        Assert.Equal(
            "2026-10-04T07:00:00.0000000+00:00", entitlement.Usage.WindowStart.ToString("o", CultureInfo.InvariantCulture));
    }

    // A per-call retry count is refused as the client's is, before a bogon or a cache hit can
    // answer it: vpndetection 5.9.0 read -1 as no retries, and answered a bogon or a cached address
    // with it.
    [Theory]
    [InlineData("lookup")]
    [InlineData("bogon")]
    [InlineData("cached")]
    [InlineData("myIp")]
    [InlineData("myEntitlement")]
    [InlineData("batch")]
    [InlineData("bogonBatch")]
    [InlineData("lookupAsn")]
    [InlineData("lookupDomain")]
    public async Task ANegativePerCallRetryCountIsRefusedBeforeAnythingAnswers(string call)
    {
        var handler = new StubHandler(_ => StubHandler.Json(new Route(Stub.LookupBody(Ip))));
        using var client = Stub.Client(handler);
        await client.LookupAsync(Ip);
        var sent = handler.Calls.Count;
        var lookup = new LookupOptions { Retries = -1 };
        var batch = new BatchOptions { Retries = -1 };

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => call switch
        {
            "lookup" => client.LookupAsync("146.70.116.131", lookup),
            "bogon" => client.LookupAsync("10.0.0.1", lookup),
            "cached" => client.LookupAsync(Ip, lookup),
            "myIp" => client.MyIpAsync(lookup),
            "myEntitlement" => client.MyEntitlementAsync(lookup),
            "batch" => client.LookupBatchAsync(new[] { "146.70.116.131" }, batch),
            "bogonBatch" => client.LookupBatchAsync(new[] { "10.0.0.1" }, batch),
            "lookupAsn" => client.LookupAsnAsync(9009, lookup),
            _ => client.LookupDomainAsync("example.com", lookup),
        });

        Assert.Equal("Retries", refused.ParamName);
        Assert.Equal(sent, handler.Calls.Count);
    }

    // A body that ends short of its Content-Length raised a raw HttpIOException out of the call.
    [Fact]
    public async Task ABodyCutOffIsARetriedNetworkError()
    {
        var handler = new StubHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new CutOffContent() });
        using var client = Stub.Client(handler, new InternetDataClientOptions { Retries = 1, CacheEnabled = false });

        var failure = await Assert.ThrowsAsync<InternetDataException>(() => client.LookupAsync(Ip));

        Assert.Equal(ErrorKind.Network, failure.Kind);
        Assert.Equal(2, handler.Calls.Count);
    }

    // The corpus's paid domain answer as the API serves a group of one organization's domains: its
    // ranges under two of them, and a third range listed under none.
    private static string GroupedRanges(string body)
    {
        var answer = JsonNode.Parse(body)!;
        var ranges = answer["ip_ranges"]!;
        ranges["total"] = 3;
        ranges["ipv4"] = 768;
        ranges["domains"] = JsonNode.Parse("""[{"domain":"example.com","total":2,"ipv4":512},{"domain":"example.net","total":1,"ipv4":256}]""");
        var first = ranges["ranges"]![0]!;
        first["domain"] = "example.com";
        ranges["ranges"] = JsonNode.Parse($$"""
            [{{first.ToJsonString()}},
             {"range":"198.51.100.0/24","name":"EXAMPLE-TWO","country":"US","domain":"example.net"},
             {"range":"203.0.113.0/24","name":"EXAMPLE-THREE","country":"US"}]
            """);
        return answer.ToJsonString();
    }

    // A copy of the corpus's paid domain answer with `domains` and each range's `domain` deleted.
    private static string WithoutTheDomains(string body)
    {
        var answer = JsonNode.Parse(body)!;
        var ranges = answer["ip_ranges"]!.AsObject();
        ranges.Remove("domains");
        foreach (var range in ranges["ranges"]!.AsArray())
        {
            range!.AsObject().Remove("domain");
        }
        return answer.ToJsonString();
    }

    private static string Body(string call) => call switch
    {
        "batch" or "myIp" => Bodies["lookup"],
        _ => Bodies[call],
    };

    // A batch carries the lookup body as its one address's result.
    private static string Served(string call, string body)
        => call == "batch" ? "{\"results\":{\"" + Ip + "\":" + body + "},\"errors\":{}}" : body;

    private static JsonNode At(JsonNode body, string at)
        => at.Length == 0 ? body : at.Split('.').Aggregate(body, (node, step)
            => int.TryParse(step, out var index) ? node[index]! : node[step]!);

    private static async Task Answer(InternetDataClient client, string call)
    {
        switch (call)
        {
            case "lookup":
                await client.LookupAsync(Ip);
                break;
            case "batch":
                var answers = await client.LookupBatchAsync(new[] { Ip });
                Assert.True(answers[Ip].IsSuccess, answers[Ip].Error?.Message);
                break;
            case "myIp":
                await client.MyIpAsync();
                break;
            case "myEntitlement":
                await client.MyEntitlementAsync();
                break;
            case "lookupAsn":
                await client.LookupAsnAsync(9009);
                break;
            default:
                await client.LookupDomainAsync("example.com");
                break;
        }
    }

    private static async Task<InternetDataException> Failure(InternetDataClient client, string call)
    {
        if (call == "batch")
        {
            var answers = await client.LookupBatchAsync(new[] { Ip });
            Assert.False(answers[Ip].IsSuccess, "the batch entry was answered");
            return answers[Ip].Error!;
        }
        return await Assert.ThrowsAsync<InternetDataException>(() => Answer(client, call));
    }

    // Ten bytes of a body that promised more, then the end of the connection.
    private sealed class CutOffContent : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync("{\"ip\":\"14"u8.ToArray());
            throw new HttpIOException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 400;
            return true;
        }
    }
}
