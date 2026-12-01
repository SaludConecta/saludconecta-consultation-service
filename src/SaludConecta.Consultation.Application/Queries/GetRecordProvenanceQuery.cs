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

public sealed record GetRecordProvenanceQuery(
    ActorContext Actor,
    Guid PatientId,
    Guid RecordId);

public sealed record ProvenanceDetailDto(
    Guid RecordId,
    string ResourceType,
    ClinicalSource Provenance,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed class GetRecordProvenanceQueryHandler : IQueryHandler<GetRecordProvenanceQuery, ProvenanceDetailDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IClinicalSummaryRepository _summaryRepository;
    private readonly IHistoryRepository _historyRepository;
    private readonly IObservationRepository _observationRepository;
    private readonly IDocumentRepository _documentRepository;

    public GetRecordProvenanceQueryHandler(
        IClinicalAccessGuard accessGuard,
        IClinicalSummaryRepository summaryRepository,
        IHistoryRepository historyRepository,
        IObservationRepository observationRepository,
        IDocumentRepository documentRepository)
    {
        _accessGuard = accessGuard;
        _summaryRepository = summaryRepository;
        _historyRepository = historyRepository;
        _observationRepository = observationRepository;
        _documentRepository = documentRepository;
    }

    public async Task<ProvenanceDetailDto> HandleAsync(
        GetRecordProvenanceQuery query,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(query.Actor.Role, "PATIENT", StringComparison.OrdinalIgnoreCase)
            && query.Actor.PatientId != query.PatientId)
        {
            throw new ForbiddenAccessException("Solo puede consultar la procedencia de su propia información clínica.");
        }

        var match = await LocateRecordAsync(query.PatientId, query.RecordId, cancellationToken)
            ?? throw new NotFoundException("No se encontró el registro clínico solicitado.");

        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            match.Category,
            cancellationToken);

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            match.Category,
            auth,
            $"Consulta de procedencia de {match.Detail.ResourceType}",
            [query.RecordId],
            cancellationToken);

        return match.Detail;
    }

    private async Task<(ClinicalCategory Category, ProvenanceDetailDto Detail)?> LocateRecordAsync(
        Guid patientId,
        Guid recordId,
        CancellationToken cancellationToken)
    {
        var summary = await _summaryRepository.FindByPatientIdAsync(patientId, cancellationToken);
        if (summary is not null)
        {
            var allergy = (JsonSerializer.Deserialize<List<AllergyItem>>(summary.AllergiesJson, JsonOptions) ?? [])
                .FirstOrDefault(a => a.RecordId == recordId);
            if (allergy is not null)
            {
                return (ClinicalCategory.ALLERGIES, new ProvenanceDetailDto(
                    allergy.RecordId, "AllergyIntolerance", allergy.Provenance, allergy.SourceVersion, allergy.IntegratedAt));
            }

            var condition = (JsonSerializer.Deserialize<List<ConditionItem>>(summary.ConditionsJson, JsonOptions) ?? [])
                .FirstOrDefault(c => c.RecordId == recordId);
            if (condition is not null)
            {
                return (ClinicalCategory.CONDITIONS, new ProvenanceDetailDto(
                    condition.RecordId, "Condition", condition.Provenance, condition.SourceVersion, condition.IntegratedAt));
            }

            var medication = (JsonSerializer.Deserialize<List<MedicationItem>>(summary.MedicationsJson, JsonOptions) ?? [])
                .FirstOrDefault(m => m.RecordId == recordId);
            if (medication is not null)
            {
                return (ClinicalCategory.MEDICATIONS, new ProvenanceDetailDto(
                    medication.RecordId, "MedicationStatement", medication.Provenance, medication.SourceVersion, medication.IntegratedAt));
            }
        }

        var observation = await _observationRepository.FindByRecordIdAsync(patientId, recordId, cancellationToken);
        if (observation is not null)
        {
            return (ClinicalCategory.OBSERVATIONS, new ProvenanceDetailDto(
                observation.RecordId, "Observation", observation.ToClinicalSource(), observation.SourceVersion, observation.IntegratedAt));
        }

        var encounter = await _historyRepository.FindByRecordIdAsync(patientId, recordId, cancellationToken);
        if (encounter is not null)
        {
            return (ClinicalCategory.ENCOUNTERS, new ProvenanceDetailDto(
                encounter.RecordId, "Encounter", encounter.ToClinicalSource(), encounter.SourceVersion, encounter.IntegratedAt));
        }

        var document = await _documentRepository.FindByIdAsync(patientId, recordId, cancellationToken);
        if (document is not null)
        {
            return (ClinicalCategory.DOCUMENTS, new ProvenanceDetailDto(
                document.DocumentId, "DocumentReference", document.ToClinicalSource(), document.SourceVersion, document.IntegratedAt));
        }

        return null;
    }
}
