using Microsoft.Extensions.Configuration;

namespace Founderos.Common.Configuration;

/// <summary>
/// Settings every FounderOS service reads from environment variables (names from CLAUDE.md).
/// Environment variables reach <see cref="IConfiguration"/> under their own names, for example <c>DB_CONNECTION</c>.
/// </summary>
public sealed class FounderosSettings
{
    /// <summary>Minimum length of <c>JWT_SIGNING_KEY</c> (256 bits for HS256).</summary>
    public const int MinSigningKeyLength = 32;

    /// <summary>Service name, used as the event producer and in logs, for example <c>identity-profile</c>.</summary>
    public required string ServiceName { get; init; }

    /// <summary><c>DB_CONNECTION</c>: the service's own database; null for services without one.</summary>
    public string? DbConnection { get; init; }

    /// <summary><c>REDIS_URL</c>; null if the service does not use Redis.</summary>
    public string? RedisUrl { get; init; }

    /// <summary><c>RABBITMQ_URL</c>, an AMQP URI such as <c>amqp://user:pass@rabbitmq:5672/</c>.</summary>
    public string? RabbitMqUrl { get; init; }

    /// <summary><c>JWT_ISSUER</c>.</summary>
    public required string JwtIssuer { get; init; }

    /// <summary><c>JWT_AUDIENCE</c>.</summary>
    public required string JwtAudience { get; init; }

    /// <summary><c>JWT_SIGNING_KEY</c> (HS256, at least <see cref="MinSigningKeyLength"/> characters).</summary>
    public required string JwtSigningKey { get; init; }

    /// <summary>
    /// Reads and validates the settings. Throws <see cref="InvalidOperationException"/> that names every
    /// missing or invalid variable, so a misconfigured container fails at start-up, not on the first request.
    /// </summary>
    public static FounderosSettings Load(IConfiguration configuration, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var problems = new List<string>();
        string Required(string name)
        {
            var value = configuration[name];
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"{name} is not set");
                return string.Empty;
            }
            return value;
        }

        var issuer = Required(EnvNames.JwtIssuer);
        var audience = Required(EnvNames.JwtAudience);
        var key = Required(EnvNames.JwtSigningKey);
        if (key.Length is > 0 and < MinSigningKeyLength)
        {
            problems.Add($"{EnvNames.JwtSigningKey} must be at least {MinSigningKeyLength} characters");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"Invalid configuration for {serviceName}: {string.Join("; ", problems)}.");
        }

        return new FounderosSettings
        {
            ServiceName = serviceName,
            DbConnection = Optional(configuration, EnvNames.DbConnection),
            RedisUrl = Optional(configuration, EnvNames.RedisUrl),
            RabbitMqUrl = Optional(configuration, EnvNames.RabbitMqUrl),
            JwtIssuer = issuer,
            JwtAudience = audience,
            JwtSigningKey = key,
        };
    }

    private static string? Optional(IConfiguration configuration, string name)
    {
        var value = configuration[name];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

/// <summary>Environment variable names shared by all services (see CLAUDE.md, "Conventions").</summary>
public static class EnvNames
{
    /// <summary>Database connection string.</summary>
    public const string DbConnection = "DB_CONNECTION";
    /// <summary>Redis connection URL.</summary>
    public const string RedisUrl = "REDIS_URL";
    /// <summary>RabbitMQ AMQP URI.</summary>
    public const string RabbitMqUrl = "RABBITMQ_URL";
    /// <summary>JWT issuer.</summary>
    public const string JwtIssuer = "JWT_ISSUER";
    /// <summary>JWT audience.</summary>
    public const string JwtAudience = "JWT_AUDIENCE";
    /// <summary>JWT HS256 signing key.</summary>
    public const string JwtSigningKey = "JWT_SIGNING_KEY";
    /// <summary>SMTP host.</summary>
    public const string SmtpHost = "SMTP_HOST";
    /// <summary>SMTP port.</summary>
    public const string SmtpPort = "SMTP_PORT";
    /// <summary>Experiment E1 toggle: <c>off|ttl|event</c>.</summary>
    public const string CacheMode = "CACHE_MODE";
    /// <summary>Experiment E3 toggle: <c>composition|readmodel</c>.</summary>
    public const string ReadinessMode = "READINESS_MODE";
    /// <summary>Experiment E2 toggle: <c>none|retry|breaker|full</c>.</summary>
    public const string ResilienceMode = "RESILIENCE_MODE";
    /// <summary>Experiment E4 toggle: <c>sync|async|async-cache|full</c>.</summary>
    public const string AiPipelineMode = "AI_PIPELINE_MODE";
}
