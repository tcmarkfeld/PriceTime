using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PriceTime.MatchingEngine.Application.Services;
using Engine = PriceTime.MatchingEngine.Application.Services.MatchingEngine;
using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Kafka;
using PriceTime.Messaging.Processing;
using PriceTime.Messaging.Workers;

namespace PriceTime.Messaging.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPriceTimeMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<KafkaMessagingOptions>(configuration.GetSection("Kafka"));
        services.Configure<InstrumentOptions>(configuration.GetSection("Instruments"));

        services.AddSingleton<IMessagePublisher, KafkaMessagePublisher>();
        services.AddSingleton<IOrderIdDeduplicator, InMemoryOrderIdDeduplicator>();
        services.AddSingleton<IPendingCancellationStore, InMemoryPendingCancellationStore>();

        services.AddSingleton<SubmitOrderProcessor>();
        services.AddSingleton<CancelOrderProcessor>();
        services.AddSingleton<ModifyOrderProcessor>();

        services.AddSingleton<IMatchingEngine>(sp =>
        {
            var instrumentOptions = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<InstrumentOptions>>().Value;
            var configs = instrumentOptions.Instruments.ToDictionary(
                kvp => new InstrumentId(kvp.Key),
                kvp => new InstrumentConfig(
                    TickSize: kvp.Value.TickSize,
                    LotSize: kvp.Value.LotSize,
                    MinOrderSize: kvp.Value.MinOrderSize));

            return new Engine(configs);
        });

        services.AddHostedService<KafkaTopicInitializerHostedService>();
        services.AddHostedService<SubmitOrderWorker>();
        services.AddHostedService<CancelOrderWorker>();
        services.AddHostedService<ModifyOrderWorker>();

        return services;
    }
}
