using Microsoft.Extensions.DependencyInjection;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;

namespace SaludConecta.Consultation.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddConsultationApplication(this IServiceCollection services)
    {
        services.AddScoped<IQueryHandler<SearchPatientQuery, PatientSearchResultDto>, SearchPatientQueryHandler>();
        return services;
    }
}
