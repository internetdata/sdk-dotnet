using System.Text.Json;
using System.Text.Json.Serialization;

using InternetData.Middleware;

using Xunit;

namespace InternetData.Tests;

/// <summary>Options written as JSON, say to a log or a diagnostics page, never hold a secret.</summary>
public class OptionsJsonTests
{
    private const string Key = "idat_5ec2e7";

    [Fact]
    public void SerializingTheClientsOptionsLeavesTheKeyOut()
    {
        var json = JsonSerializer.Serialize(new InternetDataClientOptions { ApiKey = Key });

        Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
    }

    [Fact]
    public void SerializingTheMiddlewaresOptionsLeavesTheKeyOut()
    {
        using var client = new InternetDataClient(Key);

        var json = JsonSerializer.Serialize(new MiddlewareOptions<string> { ApiKey = Key, Client = client });

        Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
    }

    // Delegates have no JSON, and a framework package sets two of them as it mounts.
    [Fact]
    public void TheMiddlewaresOptionsAreWrittenOnceTheirCallbacksAreSet()
    {
        var options = new MiddlewareOptions<string>
        {
            ApiKey = Key,
            BaseUrl = "https://alice:5ec2e7@proxy.example.test",
            IpSelector = request => request,
            Skip = _ => false,
            OnWarn = _ => { },
            OnError = _ => { },
            BlockCondition = [new Condition { ["is_vpn"] = true, ["user_agent"] = new Condition { ["verdict"] = Verdict.Spoofed } }],
        };

        var json = JsonSerializer.Serialize(options);

        Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
        Assert.Contains("\"is_vpn\":true", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://alice:5ec2e7@proxy.example.test/v1", "https://proxy.example.test/v1")]
    [InlineData("https://5ec2e7@proxy.example.test", "https://proxy.example.test")]
    [InlineData("http://alice:p@5ec2e7@proxy.example.test", "http://proxy.example.test")]
    // One the client refuses is not written at all, since no part of it can be told from the password.
    [InlineData("https://alice:123/5ec2e7@api.internetdata.io", null)]
    [InlineData("https://alice:123?5ec2e7@api.internetdata.io", null)]
    [InlineData("https://alice:123#5ec2e7@api.internetdata.io", null)]
    [InlineData("alice:5ec2e7@proxy.example.test", null)]
    [InlineData("https://alice:5ec2e7/x@localhost", null)]
    [InlineData("https://5ec2e7/x@localhost", null)]
    [InlineData("http://alice:p@5ec2e7/word@proxy", null)]
    [InlineData(@"https:\\alice:123/5ec2e7@api.internetdata.io", null)]
    // One with no login is written as it is.
    [InlineData("https://proxy.example.test/v1", "https://proxy.example.test/v1")]
    [InlineData("https://proxy.example.test/a%40b", "https://proxy.example.test/a%40b")]
    [InlineData("https://proxy.example.test/a@b", null)]
    public void ALoginInTheBaseUrlIsLeftOut(string baseUrl, string? written)
    {
        foreach (var json in new[]
        {
            JsonSerializer.Serialize(new InternetDataClientOptions { BaseUrl = baseUrl }),
            JsonSerializer.Serialize(new MiddlewareOptions<string> { BaseUrl = baseUrl }),
        })
        {
            Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
            using var parsed = JsonDocument.Parse(json);
            Assert.Equal(written, parsed.RootElement.GetProperty("BaseUrl").GetString());
        }
    }

    [Fact]
    public void ASuppliedHttpClientIsNotWritten()
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add("Authorization", "Bearer 5ec2e7");

        var json = JsonSerializer.Serialize(new InternetDataClientOptions { HttpClient = http });

        Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
    }

    // A source generator drops a converter the app's assembly cannot reach, and writes the secret.
    // This suite sees the library's internals, so only the type's visibility shows it.
    [Theory]
    [InlineData("ApiKey")]
    [InlineData("BaseUrl")]
    public void TheConverterIsOneAnAppsOwnSerializerCanReach(string name)
    {
        foreach (var options in new[] { typeof(InternetDataClientOptions), typeof(MiddlewareOptions<string>) })
        {
            var converter = options.GetProperty(name)!
                .GetCustomAttributes(typeof(JsonConverterAttribute), inherit: true)
                .Cast<JsonConverterAttribute>().Single().ConverterType!;

            Assert.True(converter.IsVisible, $"{converter.Name} is not public");
        }
    }

    [Fact]
    public void WhatIsWrittenInJsonIsStillRead()
    {
        var json = $$"""{"ApiKey":"{{Key}}","BaseUrl":"https://alice:pass@proxy.example.test"}""";

        var client = JsonSerializer.Deserialize<InternetDataClientOptions>(json)!;
        var middleware = JsonSerializer.Deserialize<MiddlewareOptions<string>>(json)!;

        Assert.Equal(Key, client.ApiKey);
        Assert.Equal(Key, middleware.ApiKey);
        Assert.Equal("https://alice:pass@proxy.example.test", client.BaseUrl);
        Assert.Equal("https://alice:pass@proxy.example.test", middleware.BaseUrl);
    }
}
