using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetClinicalEvidenceQuery(Guid PatientId, IReadOnlyList<Guid> ResourceIds);

public sealed record ClinicalEvidenceItemDto(
    Guid ResourceId,
    string ResourceType,
    string Display,
    string? Value,
    DateTimeOffset? Date,
    ClinicalSource Provenance);

public sealed class GetClinicalEvidenceQueryHandler
    : IQueryHandler<GetClinicalEvidenceQuery, IReadOnlyList<ClinicalEvidenceItemDto>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IClinicalSummaryRepository _summaryRepository;
    private readonly IHistoryRepository _historyRepository;
    private readonly IObservationRepository _observationRepository;
    private readonly IDocumentRepository _documentRepository;

    public GetClinicalEvidenceQueryHandler(
        IClinicalSummaryRepository summaryRepository,
        IHistoryRepository historyRepository,
        IObservationRepository observationRepository,
        IDocumentRepository documentRepository)
    {
        _summaryRepository = summaryRepository;
        _historyRepository = historyRepository;
        _observationRepository = observationRepository;
        _documentRepository = documentRepository;
    }

    public async Task<IReadOnlyList<ClinicalEvidenceItemDto>> HandleAsync(
        GetClinicalEvidenceQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.ResourceIds.Count == 0)
        {
            return [];
        }

        var requested = query.ResourceIds.ToHashSet();
        var results = new List<ClinicalEvidenceItemDto>();

        var summary = await _summaryRepository.FindByPatientIdAsync(query.PatientId, cancellationToken);
        if (summary is not null)
        {
            foreach (var a in (JsonSerializer.Deserialize<List<AllergyItem>>(summary.AllergiesJson, JsonOptions) ?? []).Where(x => requested.Contains(x.RecordId)))
            {
                results.Add(new ClinicalEvidenceItemDto(a.RecordId, "AllergyIntolerance", a.Substance, a.Criticality, a.RecordedAt, a.Provenance));
            }

            foreach (var c in (JsonSerializer.Deserialize<List<ConditionItem>>(summary.ConditionsJson, JsonOptions) ?? []).Where(x => requested.Contains(x.RecordId)))
            {
                var date = c.OnsetDate.HasValue ? new DateTimeOffset(c.OnsetDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : c.Provenance.RecordedAt;
                results.Add(new ClinicalEvidenceItemDto(c.RecordId, "Condition", c.Description, c.ClinicalStatus, date, c.Provenance));
            }

            foreach (var m in (JsonSerializer.Deserialize<List<MedicationItem>>(summary.MedicationsJson, JsonOptions) ?? []).Where(x => requested.Contains(x.RecordId)))
            {
                var date = m.EffectiveFrom.HasValue ? new DateTimeOffset(m.EffectiveFrom.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : m.Provenance.RecordedAt;
                results.Add(new ClinicalEvidenceItemDto(m.RecordId, "MedicationStatement", m.Name, m.Dosage ?? m.Status, date, m.Provenance));
            }
        }

        var observations = await _observationRepository.FindByRecordIdsAsync(query.PatientId, requested, cancellationToken);
        foreach (var o in observations)
        {
            var formattedValue = o.Value.HasValue
                ? string.IsNullOrWhiteSpace(o.Unit)
                    ? o.Value.Value.ToString(CultureInfo.InvariantCulture)
                    : $"{o.Value.Value.ToString(CultureInfo.InvariantCulture)} {o.Unit}"
                : o.ValueText;

            results.Add(new ClinicalEvidenceItemDto(o.RecordId, "Observation", o.Display, formattedValue, o.EffectiveAt, o.ToClinicalSource()));
        }

        var encounters = await _historyRepository.FindByRecordIdsAsync(query.PatientId, requested, cancellationToken);
        foreach (var e in encounters)
        {
            results.Add(new ClinicalEvidenceItemDto(e.RecordId, "Encounter", e.Reason ?? e.Type.ToString(), e.Type.ToString(), e.OccurredAt, e.ToClinicalSource()));
        }

        var documents = await _documentRepository.FindByIdsAsync(query.PatientId, requested, cancellationToken);
        foreach (var d in documents)
        {
            results.Add(new ClinicalEvidenceItemDto(d.DocumentId, "DocumentReference", d.Title, d.Type.ToString(), d.Date, d.ToClinicalSource()));
        }

        return results;
    }
}
