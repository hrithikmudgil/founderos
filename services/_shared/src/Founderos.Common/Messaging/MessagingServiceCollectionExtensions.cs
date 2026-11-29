using Founderos.Common.Configuration;
using Founderos.Common.Observability;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Founderos.Common.Messaging;

/// <summary>Returned by <see cref="MessagingServiceCollectionExtensions.AddFounderosMessaging"/> to add producers and consumers.</summary>
public sealed class MessagingBuilder
{
    internal MessagingBuilder(IServiceCollection services) => Services = services;

    /// <summary>The service collection.</summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// Producer side: registers <see cref="IEventOutbox"/> (scoped, writes into <typeparamref name="TContext"/>)
    /// and the background publisher that sends outbox rows to RabbitMQ. The context's model must call
    /// <see cref="MessagingModelBuilderExtensions.AddOutbox"/>.
    /// </summary>
    public MessagingBuilder AddOutbox<TContext>() where TContext : DbContext
    {
        Services.AddScoped<IEventOutbox, EfEventOutbox<TContext>>();
        Services.TryAddSingleton<OutboxProcessor<TContext>>();
        Services.AddHostedService<OutboxPublisherService<TContext>>();
        return this;
    }

    /// <summary>
    /// Consumer side: a durable queue named <paramref name="queue"/> (normally the service name) bound to the
    /// event types configured in <paramref name="configure"/>. The context's model must call
    /// <see cref="MessagingModelBuilderExtensions.AddInbox"/>.
    /// </summary>
    public MessagingBuilder AddConsumer<TContext>(string queue, Action<ConsumerBuilder> configure) where TContext : DbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        ArgumentNullException.ThrowIfNull(configure);

        var consumer = new ConsumerBuilder(Services);
        configure(consumer);
        if (consumer.Handlers.Count == 0)
        {
            throw new InvalidOperationException($"Consumer '{queue}' has no handlers.");
        }
        var handlers = new Dictionary<string, Type>(consumer.Handlers, StringComparer.Ordinal);

        Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(sp =>
        {
            var loggers = sp.GetRequiredService<ILoggerFactory>();
            var dispatcher = new EventDispatcher<TContext>(
                sp.GetRequiredService<IServiceScopeFactory>(), handlers,
                sp.GetRequiredService<TimeProvider>(), loggers.CreateLogger("Founderos.Common.Messaging.EventDispatcher"));
            return new RabbitMqConsumerService<TContext>(
                queue, dispatcher, sp.GetRequiredService<RabbitMqConnection>(),
                sp.GetRequiredService<IOptions<MessagingOptions>>(),
                loggers.CreateLogger($"Founderos.Common.Messaging.Consumer.{queue}"));
        });
        return this;
    }
}

/// <summary>Registers RabbitMQ messaging.</summary>
public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the shared RabbitMQ connection (from <c>RABBITMQ_URL</c>), the confirming publisher and a
    /// <c>rabbitmq</c> readiness check. Chain <see cref="MessagingBuilder.AddOutbox{TContext}"/> and/or
    /// <see cref="MessagingBuilder.AddConsumer{TContext}"/>.
    /// </summary>
    public static MessagingBuilder AddFounderosMessaging(
        this IServiceCollection services, FounderosSettings settings, Action<MessagingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.RabbitMqUrl is null)
        {
            throw new InvalidOperationException($"{EnvNames.RabbitMqUrl} is not set for {settings.ServiceName}.");
        }

        services.AddOptions<MessagingOptions>();
        if (configure is not null) services.Configure(configure);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new ServiceIdentity(settings.ServiceName));
        services.TryAddSingleton(sp => new RabbitMqConnection(
            settings.RabbitMqUrl, sp.GetRequiredService<ServiceIdentity>(), sp.GetRequiredService<ILogger<RabbitMqConnection>>()));
        services.TryAddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: [HealthTags.Ready]);
        return new MessagingBuilder(services);
    }
}
