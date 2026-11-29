using Founderos.Common.Configuration;
using Prometheus;

namespace Founderos.Common.Tests;

public class ConfigurationTests
{
    [Fact]
    public void Load_reads_the_environment_names()
    {
        var values = TestSettings.Values();
        values[EnvNames.DbConnection] = "Host=db";
        values[EnvNames.RabbitMqUrl] = "amqp://localhost";
        var s = FounderosSettings.Load(TestSettings.Configuration(values), "svc");

        Assert.Equal("svc", s.ServiceName);
        Assert.Equal("founderos", s.JwtIssuer);
        Assert.Equal("Host=db", s.DbConnection);
        Assert.Equal("amqp://localhost", s.RabbitMqUrl);
        Assert.Null(s.RedisUrl);
    }

    [Fact]
    public void Load_names_every_missing_variable()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            FounderosSettings.Load(TestSettings.Configuration(new Dictionary<string, string?>()), "svc"));
        Assert.Contains("JWT_ISSUER", ex.Message);
        Assert.Contains("JWT_AUDIENCE", ex.Message);
        Assert.Contains("JWT_SIGNING_KEY", ex.Message);
    }

    [Fact]
    public void Load_rejects_a_short_signing_key()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TestSettings.Settings(key: "too-short"));
        Assert.Contains("at least 32", ex.Message);
    }

    [Fact]
    public void GetMode_uses_default_normalises_case_and_exports_metric()
    {
        var config = TestSettings.Configuration(new Dictionary<string, string?> { ["TEST_MODE_A"] = " TTL " });
        Assert.Equal("ttl", config.GetMode("TEST_MODE_A", ExperimentModes.CacheModes, "off"));
        Assert.Equal("off", config.GetMode("TEST_MODE_B", ExperimentModes.CacheModes, "off"));

        var text = ScrapeMetrics();
        Assert.Contains("founderos_mode{toggle=\"TEST_MODE_A\",mode=\"ttl\"} 1", text);
        Assert.Contains("founderos_mode{toggle=\"TEST_MODE_B\",mode=\"off\"} 1", text);
    }

    [Fact]
    public void SetMode_replaces_the_previous_value()
    {
        Observability.FounderosMetrics.SetMode("TEST_MODE_C", "retry");
        Observability.FounderosMetrics.SetMode("TEST_MODE_C", "full");
        var text = ScrapeMetrics();
        Assert.Contains("founderos_mode{toggle=\"TEST_MODE_C\",mode=\"full\"} 1", text);
        Assert.DoesNotContain("toggle=\"TEST_MODE_C\",mode=\"retry\"", text);
    }

    [Fact]
    public void GetMode_rejects_unknown_values()
    {
        var config = TestSettings.Configuration(new Dictionary<string, string?> { ["TEST_MODE_D"] = "fast" });
        var ex = Assert.Throws<InvalidOperationException>(() => config.GetMode("TEST_MODE_D", ExperimentModes.ResilienceModes, "none"));
        Assert.Contains("none, retry, breaker, full", ex.Message);
    }

    internal static string ScrapeMetrics()
    {
        using var stream = new MemoryStream();
        Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream).GetAwaiter().GetResult();
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
