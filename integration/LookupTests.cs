using Xunit;

namespace InternetData.Integration;

// The published package looking addresses, an AS and a domain up, without a key against staging
// and prod, and with the CI key against staging. That key's organization is on the free plan: its
// lookups answer the basics, every paid member absent, until the organization's
// quota every SDK's run shares is spent, and then each is a 429 without Retry-After, raised as
// quota_exceeded and sent once. A keyed test asserts by that relation, an answer that is the basics
// or a spent quota, and never by which one it gets. Nothing pins a field COUNT: presence is the plan,
// the value is the answer.
public class LookupTests
{
    // A stable public address on every plan: Google's anycast resolver.
    private const string Probe = "8.8.8.8";

    public static TheoryData<string> Hosts() => new() { Staging.BaseUrl, Staging.ProdBaseUrl };

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task ALookupWithoutAKeyAnswersTheCommonSetAndNoPaidMember(string host)
    {
        var (client, recorder) = Keyless(host);
        using (client)
        {
            var result = await client.LookupAsync(Probe);

            Assert.Equal(Probe, result.Ip);
            Assert.False(result.IsBogon, "a served answer is not a bogon");
            Assert.True(result.IsAnycast, $"{Probe} is anycast");
            Assert.Equal("US", result.Location.Country);
            Assert.Equal(15169, result.Asn.Number);
            // On every plan since 2026-11-20, as the AS's registry country is.
            Assert.False(string.IsNullOrEmpty(result.Asn.RpkiStatus), "the RPKI status is on every plan");
            // Absent, never false, empty or zero: each needs a paid plan, and this call carries no key.
            // The company, the abuse contact, the eight flags and the AS's type among them.
            Assert.Null(result.Company);
            Assert.Null(result.Abuse);
            Assert.Null(result.IsBot);
            Assert.Null(result.IsCarrier);
            Assert.Null(result.IsSatellite);
            Assert.Null(result.IsSsh);
            Assert.Null(result.IsSmtp);
            Assert.Null(result.IsWeb);
            Assert.Null(result.IsDnsResolver);
            Assert.Null(result.IsBittorrent);
            Assert.Null(result.Asn.Type);
            Assert.Null(result.IsVpn);
            Assert.Null(result.IsHosting);
            Assert.Null(result.IsIspproxy);
            Assert.Null(result.Vpn);
            Assert.Null(result.Ispproxy);
            Assert.Null(result.Location.City);
            Assert.Null(result.Location.Latitude);
            Assert.Null(result.Whois);
            // No key, so no quota to be past: the flag is not on the answer.
            Assert.Null(result.CapReached);
            Assert.Equal(new[] { "/" + Probe }, recorder.Seen.Select(fact => fact.Path).ToArray());
            Assert.False(recorder.CarriedKey, "a client built without a key sent one");
        }
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task AnAsAndADomainWithoutAKeyAnswerTheirRegistration(string host)
    {
        var (client, recorder) = Keyless(host);
        using (client)
        {
            var asn = await client.LookupAsnAsync(15169);
            var domain = await client.LookupDomainAsync("google.com");

            Assert.Equal(15169, asn.Asn);
            Assert.False(string.IsNullOrEmpty(asn.Name), "AS15169 has a name");
            Assert.Null(asn.Prefixes);
            Assert.Null(asn.NumIps);
            Assert.Equal("google.com", domain.Domain);
            Assert.True(domain.IsRegistered);
            Assert.Null(domain.Dns);
            Assert.Null(domain.IsDisposable);
            Assert.Equal(
                new[] { "/asn/15169", "/domain/google.com" },
                recorder.Seen.Select(fact => fact.Path).ToArray());
        }
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task MyIpAnswersTheAddressThisRunCallsFrom(string host)
    {
        var (client, _) = Keyless(host);
        using (client)
        {
            var result = await client.MyIpAsync();

            Assert.True(System.Net.IPAddress.TryParse(result.Ip, out _), $"{result.Ip} is not an address");
            Assert.False(result.IsBogon);
        }
    }

    [Fact]
    public async Task ABogonIsAnsweredWithoutTouchingTheNetwork()
    {
        using var client = new InternetDataClient(new InternetDataClientOptions
        {
            BaseUrl = Staging.BaseUrl,
            HttpClient = new HttpClient(new RefusingHandler()),
        });

        var result = await client.LookupAsync("10.0.0.1");

        Assert.True(result.IsBogon, "a private address must be answered locally");
        Assert.False(result.IsVpn);
        Assert.False(result.IsIspproxy);
        Assert.NotNull(result.Ispproxy);
        Assert.True(Bogon.IsBogon("10.0.0.1"), "the standalone function must agree with the client");
        Assert.True(client.IsBogon("10.0.0.1"));
        // Answered in the widest shape, whatever the plan.
        Assert.NotNull(result.Whois);
        Assert.Equal("", result.Location.City);
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task ABatchWithoutAKeyIsRefusedOnceAndItsBogonStillAnswered(string host)
    {
        var (client, recorder) = Keyless(host);
        using (client)
        {
            // Two addresses on the wire: a batch of one is answered as its lookup on any plan.
            var answers = await client.LookupBatchAsync(new[] { Probe, "1.1.1.1", "10.0.0.1" });

            Assert.True(answers["10.0.0.1"].Result?.IsBogon, "10.0.0.1 was not answered locally");
            foreach (var ip in new[] { Probe, "1.1.1.1" })
            {
                var refused = answers[ip].Error;
                Assert.NotNull(refused);
                Assert.Equal(ErrorKind.Unauthorized, refused.Kind);
                Assert.Equal(401, refused.StatusCode);
                Assert.False(refused.Retryable);
            }
            Assert.Equal(new[] { "/batch" }, recorder.Seen.Select(fact => fact.Path).ToArray());
        }
    }

    [Fact]
    public async Task TheCiKeyReachesTheWireAndItsLookupIsTheBasicsOrASpentQuota()
    {
        var (client, recorder) = Staging.Client();
        using (client)
        {
            // The organization's lookups answer the basics until its quota is spent, and then raise
            // quota_exceeded: which one a run sees depends on what every other run left.
            var result = await Keyed(() => client.LookupAsync(Probe));

            Assert.True(recorder.CarriedKey, "the CI key never reached the wire");
            Assert.Equal(new[] { "/" + Probe }, recorder.Seen.Select(fact => fact.Path).ToArray());
            if (result is not null)
            {
                Assert.Equal(Probe, result.Ip);
                AssertBasics(result);
            }
        }
    }

    [Fact]
    public async Task TheCiKeysEntitlementIsTheFreePlan()
    {
        var (client, recorder) = Staging.Client();
        using (client)
        {
            var entitlement = await client.MyEntitlementAsync();

            Assert.True(recorder.CarriedKey, "the CI key never reached the wire");
            Assert.Equal("free", entitlement.Plan.Key);
            Assert.True(entitlement.Usage.Quota > 0, "the free plan has a quota");
            Assert.True(entitlement.Usage.WindowEnd > entitlement.Usage.WindowStart);
        }
    }

    [Fact]
    public async Task TheCiKeysBatchOfTwoIsRefusedAsABadRequestOnce()
    {
        var (client, recorder) = Staging.Client();
        using (client)
        {
            var answers = await client.LookupBatchAsync(new[] { Probe, "1.1.1.1" });

            foreach (var ip in new[] { Probe, "1.1.1.1" })
            {
                var refused = answers[ip].Error;
                Assert.NotNull(refused);
                Assert.Equal(ErrorKind.BadRequest, refused.Kind);
                Assert.Equal(402, refused.StatusCode);
                Assert.False(refused.Retryable);
            }
            Assert.Equal(new[] { "/batch" }, recorder.Seen.Select(fact => fact.Path).ToArray());
            Assert.True(recorder.CarriedKey, "the CI key never reached the wire");
        }
    }

    [Fact]
    public async Task TheCiKeysBatchOfOneIsAnswered()
    {
        var (client, _) = Staging.Client();
        using (client)
        {
            var answers = await client.LookupBatchAsync(new[] { Probe });

            // A batch of one is answered as its lookup: the basics, or the spent quota's refusal.
            var entry = answers[Probe];
            if (entry.IsSuccess)
            {
                Assert.Equal(Probe, entry.Result!.Ip);
                AssertBasics(entry.Result!);
                return;
            }
            AssertSpentQuota(entry.Error!);
        }
    }

    // A keyed lookup: its answer, or null when the organization's quota is spent and it raised.
    private static async Task<Result?> Keyed(Func<Task<Result>> lookup)
    {
        try
        {
            return await lookup();
        }
        catch (InternetDataException spent) when (spent.Kind == ErrorKind.QuotaExceeded)
        {
            AssertSpentQuota(spent);
            return null;
        }
    }

    // A spent quota is a 429 without Retry-After, which the library never retries.
    private static void AssertSpentQuota(InternetDataException spent)
    {
        Assert.Equal(ErrorKind.QuotaExceeded, spent.Kind);
        Assert.Equal(429, spent.StatusCode);
        Assert.False(spent.Retryable);
    }

    // The free plan's answer, which is all a free key gets: every paid member is absent, as it is
    // without a key, and nothing is past a quota that answers or refuses and never half answers:
    // CapReached, false where an answer has it, is never true.
    private static void AssertBasics(Result result)
    {
        Assert.NotEqual(true, result.CapReached);
        Assert.Null(result.IsVpn);
        Assert.Null(result.IsHosting);
        Assert.Null(result.IsCdn);
        Assert.Null(result.IsResproxy);
        Assert.Null(result.IsDcproxy);
        Assert.Null(result.IsMobproxy);
        Assert.Null(result.IsIspproxy);
        Assert.Null(result.IsPubproxy);
        Assert.Null(result.IsBot);
        Assert.Null(result.Vpn);
        Assert.Null(result.Dcproxy);
        Assert.Null(result.Ispproxy);
        Assert.Null(result.Location.City);
        Assert.Null(result.Company);
        Assert.Null(result.Abuse);
        Assert.Null(result.Asn.Type);
        Assert.Null(result.Whois);
    }

    private static (InternetDataClient Client, RecordingHandler Recorder) Keyless(string host)
    {
        var recorder = new RecordingHandler(Staging.Key, new HttpClientHandler { AllowAutoRedirect = false });
        var client = new InternetDataClient(new InternetDataClientOptions
        {
            BaseUrl = host,
            HttpClient = new HttpClient(recorder),
            Retries = 0,
        });
        return (client, recorder);
    }

    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("the bogon path reached the network");
    }
}
