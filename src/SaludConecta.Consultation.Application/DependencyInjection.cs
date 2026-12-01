using Microsoft.Extensions.DependencyInjection;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Commands;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Application.Services;

namespace SaludConecta.Consultation.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddConsultationApplication(this IServiceCollection services)
    {
        services.AddScoped<IIntegrationEventProcessor, IntegrationEventProcessor>();
        services.AddScoped<IQueryHandler<SearchPatientQuery, PatientSearchResultDto>, SearchPatientQueryHandler>();
        services.AddScoped<IQueryHandler<GetClinicalSummaryQuery, ClinicalSummaryDto>, GetClinicalSummaryQueryHandler>();
        services.AddScoped<IQueryHandler<GetPatientHistoryQuery, HistoryPageDto>, GetPatientHistoryQueryHandler>();
        services.AddScoped<IQueryHandler<GetRecordProvenanceQuery, ProvenanceDetailDto>, GetRecordProvenanceQueryHandler>();
        services.AddScoped<IQueryHandler<GetClinicalEvidenceQuery, IReadOnlyList<ClinicalEvidenceItemDto>>, GetClinicalEvidenceQueryHandler>();
        services.AddScoped<IQueryHandler<GetObservationsQuery, ObservationPageDto>, GetObservationsQueryHandler>();
        services.AddScoped<IQueryHandler<GetObservationSeriesQuery, ObservationSeriesDto>, GetObservationSeriesQueryHandler>();
        services.AddScoped<IQueryHandler<GetDocumentsQuery, DocumentPageDto>, GetDocumentsQueryHandler>();
        services.AddScoped<IQueryHandler<GetDocumentDetailQuery, Domain.Model.Entities.DocumentView>, GetDocumentDetailQueryHandler>();
        services.AddScoped<IQueryHandler<GetDocumentContentQuery, DocumentContentDto>, GetDocumentContentQueryHandler>();
        services.AddScoped<IQueryHandler<GetReferencesQuery, IReadOnlyList<ReferenceDto>>, GetReferencesQueryHandler>();
        services.AddScoped<IQueryHandler<GetReferenceDetailQuery, ReferenceDto>, GetReferenceDetailQueryHandler>();
        services.AddScoped<IQueryHandler<GetCounterReferenceQuery, Domain.Model.Entities.DocumentView>, GetCounterReferenceQueryHandler>();
        services.AddScoped<IQueryHandler<GetGlossaryQuery, IReadOnlyList<GlossaryEntryDto>>, GetGlossaryQueryHandler>();
        services.AddScoped<ICommandHandler<AskClinicalAssistantCommand, AssistantAnswerDto>, AskClinicalAssistantCommandHandler>();
        return services;
    }
}
