using System.Text.Json;
using System.Text.Json.Serialization;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetClinicalSummaryQuery(ActorContext Actor, Guid PatientId);

public sealed record SummaryCategoryResult<TItem>(
    ClinicalInformationStatus Status,
    IReadOnlyList<TItem> Items,
    DateTimeOffset? LastUpdatedAt);

public sealed record ClinicalSummaryDto(
    Guid PatientId,
    CoverageSummary Coverage,
    SummaryCategoryResult<AllergyItem> Allergies,
    SummaryCategoryResult<ConditionItem> Conditions,
    SummaryCategoryResult<MedicationItem> Medications,
    SummaryCategoryResult<ObservationItem> LatestObservations);

public sealed class GetClinicalSummaryQueryHandler : IQueryHandler<GetClinicalSummaryQuery, ClinicalSummaryDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IClinicalSummaryRepository _summaryRepository;

    public GetClinicalSummaryQueryHandler(
        IClinicalAccessGuard accessGuard,
        IClinicalSummaryRepository summaryRepository)
    {
        _accessGuard = accessGuard;
        _summaryRepository = summaryRepository;
    }

    public async Task<ClinicalSummaryDto> HandleAsync(
        GetClinicalSummaryQuery query,
        CancellationToken cancellationToken = default)
    {
        var allergiesAuth = await _accessGuard.CheckCategoryAsync(query.Actor, query.PatientId, ClinicalCategory.ALLERGIES, cancellationToken);
        var conditionsAuth = await _accessGuard.CheckCategoryAsync(query.Actor, query.PatientId, ClinicalCategory.CONDITIONS, cancellationToken);
        var medicationsAuth = await _accessGuard.CheckCategoryAsync(query.Actor, query.PatientId, ClinicalCategory.MEDICATIONS, cancellationToken);
        var observationsAuth = await _accessGuard.CheckCategoryAsync(query.Actor, query.PatientId, ClinicalCategory.OBSERVATIONS, cancellationToken);

        if (!allergiesAuth.IsGranted && !conditionsAuth.IsGranted && !medicationsAuth.IsGranted && !observationsAuth.IsGranted)
        {
            throw new ForbiddenAccessException(
                "No cuenta con consentimiento ni acceso de emergencia vigente para consultar el resumen clínico del paciente.",
                allergiesAuth.DenialReason ?? "NO_CONSENT");
        }

        var summaryView = await _summaryRepository.FindByPatientIdAsync(query.PatientId, cancellationToken);

        var sources = summaryView is not null
            ? JsonSerializer.Deserialize<List<SourceCoverageEntry>>(summaryView.SourcesJson, JsonOptions) ?? []
            : [];

        var coverage = new CoverageSummary(
            summaryView?.CoverageStatus ?? CoverageStatus.NONE,
            summaryView?.LastUpdatedAt,
            sources);

        var allergies = await ResolveCategoryAsync<AllergyItem>(
            query,
            ClinicalCategory.ALLERGIES,
            allergiesAuth,
            coverage.Status,
            summaryView?.AllergiesJson,
            summaryView?.AllergiesUpdatedAt,
            x => x.RecordId,
            "Consulta de resumen clínico: alergias",
            cancellationToken);

        var conditions = await ResolveCategoryAsync<ConditionItem>(
            query,
            ClinicalCategory.CONDITIONS,
            conditionsAuth,
            coverage.Status,
            summaryView?.ConditionsJson,
            summaryView?.ConditionsUpdatedAt,
            x => x.RecordId,
            "Consulta de resumen clínico: diagnósticos",
            cancellationToken);

        var medications = await ResolveCategoryAsync<MedicationItem>(
            query,
            ClinicalCategory.MEDICATIONS,
            medicationsAuth,
            coverage.Status,
            summaryView?.MedicationsJson,
            summaryView?.MedicationsUpdatedAt,
            x => x.RecordId,
            "Consulta de resumen clínico: medicamentos",
            cancellationToken);

        var latestObservations = await ResolveCategoryAsync<ObservationItem>(
            query,
            ClinicalCategory.OBSERVATIONS,
            observationsAuth,
            coverage.Status,
            summaryView?.LatestObservationsJson,
            summaryView?.ObservationsUpdatedAt,
            x => x.RecordId,
            "Consulta de resumen clínico: últimos resultados",
            cancellationToken);

        return new ClinicalSummaryDto(
            query.PatientId,
            coverage,
            allergies,
            conditions,
            medications,
            latestObservations);
    }

    private async Task<SummaryCategoryResult<TItem>> ResolveCategoryAsync<TItem>(
        GetClinicalSummaryQuery query,
        ClinicalCategory category,
        AuthorizationCheckResponseDto auth,
        CoverageStatus coverageStatus,
        string? itemsJson,
        DateTimeOffset? lastUpdatedAt,
        Func<TItem, Guid> idSelector,
        string auditDescription,
        CancellationToken cancellationToken)
    {
        if (!auth.IsGranted)
        {
            return new SummaryCategoryResult<TItem>(ClinicalInformationStatus.NOT_AUTHORIZED, [], null);
        }

        var items = !string.IsNullOrWhiteSpace(itemsJson)
            ? JsonSerializer.Deserialize<List<TItem>>(itemsJson, JsonOptions) ?? []
            : [];

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            category,
            auth,
            auditDescription,
            items.Select(idSelector).ToList(),
            cancellationToken);

        if (items.Count == 0)
        {
            return new SummaryCategoryResult<TItem>(ClinicalInformationStatus.NOT_AVAILABLE, [], lastUpdatedAt);
        }

        var status = coverageStatus == CoverageStatus.PARTIAL
            ? ClinicalInformationStatus.PARTIAL
            : ClinicalInformationStatus.AVAILABLE;

        return new SummaryCategoryResult<TItem>(status, items, lastUpdatedAt);
    }
}
