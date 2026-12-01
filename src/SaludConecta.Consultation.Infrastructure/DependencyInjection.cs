using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Commands;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Repositories;
using SaludConecta.Consultation.Infrastructure.AI;
using SaludConecta.Consultation.Infrastructure.Clients;
using SaludConecta.Consultation.Infrastructure.Messaging;
using SaludConecta.Consultation.Infrastructure.Persistence;
using SaludConecta.Consultation.Infrastructure.Persistence.Repositories;

namespace SaludConecta.Consultation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddConsultationInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ServicesOptions>(configuration.GetSection(ServicesOptions.SectionName));
        services.Configure<ServiceClientOptions>(configuration.GetSection(ServiceClientOptions.SectionName));
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.Configure<AssistantOptions>(configuration.GetSection(AssistantOptions.SectionName));

        var assistantOptions = configuration.GetSection(AssistantOptions.SectionName).Get<AssistantOptions>() ?? new AssistantOptions();
        services.AddSingleton(new AssistantLimits(assistantOptions.MonthlyBudgetUsd, assistantOptions.MonthlyMaxRequests));

        if (string.Equals(assistantOptions.Provider, "External", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IClinicalAIProvider, ExternalClinicalAIAdapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<AssistantOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl.EndsWith('/') ? opts.BaseUrl : opts.BaseUrl + "/");
                client.Timeout = TimeSpan.FromSeconds(Math.Max(5, opts.TimeoutSeconds + 2));
            });
        }
        else
        {
            services.AddSingleton<IClinicalAIProvider, FakeClinicalAIAdapter>();
        }

        var connectionString = configuration.GetConnectionString("Default")
            ?? "Host=localhost;Port=5432;Database=consultation_db;Username=consultation_user;Password=consultation_local";

        services.AddDbContext<ConsultationDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddSingleton<ICorrelationContext, CorrelationContext>();

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IClinicalSummaryRepository, ClinicalSummaryRepository>();
        services.AddScoped<IHistoryRepository, HistoryRepository>();
        services.AddScoped<IObservationRepository, ObservationRepository>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IContinuityLinkRepository, ContinuityLinkRepository>();
        services.AddScoped<IGlossaryRepository, GlossaryRepository>();
        services.AddScoped<IAssistantUsageRepository, AssistantUsageRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IInboxRepository, InboxRepository>();

        services.AddScoped<IClinicalAccessGuard, ClinicalAccessGuard>();

        services.AddHttpClient<IServiceTokenProvider, ServiceTokenProvider>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<ServicesOptions>>().Value;
            client.BaseAddress = new Uri(opts.Iam);
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddHttpClient<IIamClient, IamHttpClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<ServicesOptions>>().Value;
            client.BaseAddress = new Uri(opts.Iam);
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddHttpClient<IConsentClient, ConsentHttpClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<ServicesOptions>>().Value;
            client.BaseAddress = new Uri(opts.Consent);
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddHttpClient<IIntegrationClient, IntegrationHttpClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<ServicesOptions>>().Value;
            client.BaseAddress = new Uri(opts.Integration);
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddHostedService<OutboxPublisherBackgroundService>();
        services.AddHostedService<IntegrationEventsConsumerBackgroundService>();

        return services;
    }
}
