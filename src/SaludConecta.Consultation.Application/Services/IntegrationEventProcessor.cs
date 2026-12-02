using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Services;

public sealed class IntegrationEventProcessor : IIntegrationEventProcessor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IIntegrationClient _integrationClient;
    private readonly IClinicalSummaryRepository _summaryRepository;
    private readonly IHistoryRepository _historyRepository;
    private readonly IObservationRepository _observationRepository;
    private readonly IDocumentRepository _documentRepository;
    private readonly IContinuityLinkRepository _continuityLinkRepository;
    private readonly IOutboxRepository _outboxRepository;
    private readonly ILogger<IntegrationEventProcessor> _logger;

    public IntegrationEventProcessor(
        IIntegrationClient integrationClient,
        IClinicalSummaryRepository summaryRepository,
        IHistoryRepository historyRepository,
        IObservationRepository observationRepository,
        IDocumentRepository documentRepository,
        IContinuityLinkRepository continuityLinkRepository,
        IOutboxRepository outboxRepository,
        ILogger<IntegrationEventProcessor> logger)
    {
        _integrationClient = integrationClient;
        _summaryRepository = summaryRepository;
        _historyRepository = historyRepository;
        _observationRepository = observationRepository;
        _documentRepository = documentRepository;
        _continuityLinkRepository = continuityLinkRepository;
        _outboxRepository = outboxRepository;
        _logger = logger;
    }

    public async Task ProcessAsync(
        string eventType,
        string payloadJson,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        switch (eventType)
        {
            case "ResourcesIntegratedEvent":
                await HandleResourcesIntegratedAsync(payloadJson, correlationId, cancellationToken);
                break;
            case "SourceUnavailableEvent":
                await HandleSourceUnavailableAsync(payloadJson, cancellationToken);
                break;
            case "IntegrityDiscrepancyDetectedEvent":
                await HandleIntegrityDiscrepancyAsync(payloadJson, cancellationToken);
                break;
            case "DocumentsLinkedEvent":
                await HandleDocumentsLinkedAsync(payloadJson, cancellationToken);
                break;
            default:
                _logger.LogInformation("Ignoring unhandled integration event type {EventType}", eventType);
                break;
        }
    }

    private async Task HandleResourcesIntegratedAsync(
        string payloadJson,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ResourcesIntegratedPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.PatientId == Guid.Empty)
        {
            return;
        }

        var resources = await _integrationClient.GetIntegratedResourcesAsync(payload.PatientId, cancellationToken: cancellationToken);
        var now = DateTimeOffset.UtcNow;

        var allergies = new List<AllergyItem>();
        var conditions = new List<ConditionItem>();
        var medications = new List<MedicationItem>();
        var allObservations = new List<ObservationItem>();
        var respondedSources = new Dictionary<string, SourceCoverageEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var resource in resources)
        {
            var integratedAt = resource.IntegratedAt ?? now;
            var sourceVersion = resource.SourceKey?.VersionId ?? "1";

            if (!string.IsNullOrWhiteSpace(resource.Provenance.SourceId))
            {
                respondedSources[resource.Provenance.SourceId] = new SourceCoverageEntry(
                    resource.Provenance.SourceId,
                    string.IsNullOrWhiteSpace(resource.Provenance.EstablishmentName)
                        ? resource.Provenance.SourceId
                        : resource.Provenance.EstablishmentName,
                    SourceStatus.RESPONDED,
                    integratedAt);
            }

            switch (resource.ResourceType)
            {
                case "AllergyIntolerance":
                    allergies.Add(MapAllergy(resource, sourceVersion, integratedAt));
                    break;
                case "Condition":
                    conditions.Add(MapCondition(resource, sourceVersion, integratedAt));
                    break;
                case "MedicationStatement":
                    medications.Add(MapMedication(resource, sourceVersion, integratedAt));
                    break;
                case "Observation":
                    var obsItem = MapObservation(resource, sourceVersion, integratedAt);
                    allObservations.Add(obsItem);
                    await _observationRepository.UpsertAsync(MapObservationPoint(payload.PatientId, resource, obsItem), cancellationToken);
                    break;
                case "Encounter":
                    await _historyRepository.UpsertAsync(MapHistoryEntry(payload.PatientId, resource, sourceVersion, integratedAt), cancellationToken);
                    break;
                case "DocumentReference":
                    await _documentRepository.UpsertAsync(MapDocumentView(payload.PatientId, resource, sourceVersion, integratedAt), cancellationToken);
                    break;
            }
        }

        var latestObservations = allObservations
            .GroupBy(o => o.Code, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(o => o.EffectiveAt).First())
            .OrderByDescending(o => o.EffectiveAt)
            .ToList();

        var existingSummary = await _summaryRepository.FindByPatientIdAsync(payload.PatientId, cancellationToken);
        var existingSources = existingSummary is not null
            ? JsonSerializer.Deserialize<List<SourceCoverageEntry>>(existingSummary.SourcesJson, JsonOptions) ?? []
            : [];

        var mergedSources = new Dictionary<string, SourceCoverageEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in existingSources)
        {
            mergedSources[s.SourceId] = s;
        }
        foreach (var kvp in respondedSources)
        {
            mergedSources[kvp.Key] = kvp.Value;
        }

        var coverageStatus = Enum.TryParse<CoverageStatus>(payload.Coverage, true, out var parsedCoverage)
            ? parsedCoverage
            : (mergedSources.Values.Any(s => s.Status == SourceStatus.UNAVAILABLE || s.Status == SourceStatus.ERROR)
                ? CoverageStatus.PARTIAL
                : (mergedSources.Count > 0 ? CoverageStatus.COMPLETE : CoverageStatus.NONE));

        var summary = new ClinicalSummaryView
        {
            PatientId = payload.PatientId,
            CoverageStatus = coverageStatus,
            LastUpdatedAt = now,
            SourcesJson = JsonSerializer.Serialize(mergedSources.Values.ToList(), JsonOptions),
            AllergiesJson = JsonSerializer.Serialize(allergies, JsonOptions),
            ConditionsJson = JsonSerializer.Serialize(conditions, JsonOptions),
            MedicationsJson = JsonSerializer.Serialize(medications, JsonOptions),
            LatestObservationsJson = JsonSerializer.Serialize(latestObservations, JsonOptions),
            AllergiesUpdatedAt = allergies.Count > 0 ? now : existingSummary?.AllergiesUpdatedAt,
            ConditionsUpdatedAt = conditions.Count > 0 ? now : existingSummary?.ConditionsUpdatedAt,
            MedicationsUpdatedAt = medications.Count > 0 ? now : existingSummary?.MedicationsUpdatedAt,
            ObservationsUpdatedAt = latestObservations.Count > 0 ? now : existingSummary?.ObservationsUpdatedAt,
            UpdatedAt = now
        };

        await _summaryRepository.UpsertAsync(summary, cancellationToken);

        var resourceIds = resources.Select(r => r.ResourceId).Distinct().ToList();
        var resourceTypes = resources.Select(r => r.ResourceType).Distinct().ToList();

        await _outboxRepository.AddAsync(new OutboxMessage
        {
            EventId = Guid.NewGuid(),
            EventType = "ClinicalSummaryUpdatedEvent",
            RoutingKey = "clinical-summary-updated",
            Version = 1,
            OccurredAt = now,
            CorrelationId = correlationId,
            Producer = "consultation-service",
            PayloadJson = JsonSerializer.Serialize(new
            {
                patientId = payload.PatientId,
                resourceIds,
                resourceTypes
            })
        }, cancellationToken);

        _logger.LogInformation(
            "Projected {Count} integrated resources for patient {PatientId} with coverage {Coverage}",
            resources.Count,
            payload.PatientId,
            coverageStatus);
    }

    private async Task HandleSourceUnavailableAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SourceUnavailablePayload>(payloadJson, JsonOptions);
        if (payload is null || payload.PatientId == Guid.Empty || string.IsNullOrWhiteSpace(payload.SourceId))
        {
            return;
        }

        var existing = await _summaryRepository.FindByPatientIdAsync(payload.PatientId, cancellationToken)
            ?? new ClinicalSummaryView { PatientId = payload.PatientId };

        var sources = JsonSerializer.Deserialize<List<SourceCoverageEntry>>(existing.SourcesJson, JsonOptions) ?? [];
        var idx = sources.FindIndex(s => string.Equals(s.SourceId, payload.SourceId, StringComparison.OrdinalIgnoreCase));
        var unavailableEntry = new SourceCoverageEntry(
            payload.SourceId,
            idx >= 0 ? sources[idx].Name : payload.SourceId,
            SourceStatus.UNAVAILABLE,
            payload.DetectedAt);

        if (idx >= 0)
        {
            sources[idx] = unavailableEntry;
        }
        else
        {
            sources.Add(unavailableEntry);
        }

        existing.SourcesJson = JsonSerializer.Serialize(sources, JsonOptions);
        existing.CoverageStatus = sources.Any(s => s.Status == SourceStatus.RESPONDED)
            ? CoverageStatus.PARTIAL
            : CoverageStatus.PARTIAL;
        existing.LastUpdatedAt = payload.DetectedAt;
        existing.UpdatedAt = DateTimeOffset.UtcNow;

        await _summaryRepository.UpsertAsync(existing, cancellationToken);
        _logger.LogWarning(
            "Marked source {SourceId} as UNAVAILABLE for patient {PatientId}",
            payload.SourceId,
            payload.PatientId);
    }

    private async Task HandleIntegrityDiscrepancyAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<IntegrityDiscrepancyPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.PatientId == Guid.Empty || payload.ResourceId == Guid.Empty)
        {
            return;
        }

        var summary = await _summaryRepository.FindByPatientIdAsync(payload.PatientId, cancellationToken);
        if (summary is not null)
        {
            var allergies = (JsonSerializer.Deserialize<List<AllergyItem>>(summary.AllergiesJson, JsonOptions) ?? [])
                .Where(x => x.RecordId != payload.ResourceId).ToList();
            var conditions = (JsonSerializer.Deserialize<List<ConditionItem>>(summary.ConditionsJson, JsonOptions) ?? [])
                .Where(x => x.RecordId != payload.ResourceId).ToList();
            var medications = (JsonSerializer.Deserialize<List<MedicationItem>>(summary.MedicationsJson, JsonOptions) ?? [])
                .Where(x => x.RecordId != payload.ResourceId).ToList();
            var observations = (JsonSerializer.Deserialize<List<ObservationItem>>(summary.LatestObservationsJson, JsonOptions) ?? [])
                .Where(x => x.RecordId != payload.ResourceId).ToList();

            summary.AllergiesJson = JsonSerializer.Serialize(allergies, JsonOptions);
            summary.ConditionsJson = JsonSerializer.Serialize(conditions, JsonOptions);
            summary.MedicationsJson = JsonSerializer.Serialize(medications, JsonOptions);
            summary.LatestObservationsJson = JsonSerializer.Serialize(observations, JsonOptions);
            summary.UpdatedAt = DateTimeOffset.UtcNow;
            await _summaryRepository.UpsertAsync(summary, cancellationToken);
        }

        await _historyRepository.RemoveByRecordIdAsync(payload.PatientId, payload.ResourceId, cancellationToken);
        await _observationRepository.RemoveByRecordIdAsync(payload.PatientId, payload.ResourceId, cancellationToken);
        await _documentRepository.RemoveByIdAsync(payload.PatientId, payload.ResourceId, cancellationToken);

        _logger.LogWarning(
            "Removed resource {ResourceId} ({ResourceType}) for patient {PatientId} due to integrity discrepancy",
            payload.ResourceId,
            payload.ResourceType,
            payload.PatientId);
    }

    private async Task HandleDocumentsLinkedAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DocumentsLinkedPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.PatientId == Guid.Empty)
        {
            return;
        }

        await _continuityLinkRepository.UpsertAsync(new ContinuityLink
        {
            PatientId = payload.PatientId,
            ReferenceDocumentId = payload.ReferenceDocumentId,
            CounterReferenceDocumentId = payload.CounterReferenceDocumentId,
            LinkedAt = DateTimeOffset.UtcNow
        }, cancellationToken);

        var refDoc = await _documentRepository.FindByIdAsync(payload.PatientId, payload.ReferenceDocumentId, cancellationToken);
        if (refDoc is not null)
        {
            refDoc.RelatedDocumentId = payload.CounterReferenceDocumentId;
            await _documentRepository.UpsertAsync(refDoc, cancellationToken);
        }

        var counterDoc = await _documentRepository.FindByIdAsync(payload.PatientId, payload.CounterReferenceDocumentId, cancellationToken);
        if (counterDoc is not null)
        {
            counterDoc.RelatedDocumentId = payload.ReferenceDocumentId;
            await _documentRepository.UpsertAsync(counterDoc, cancellationToken);
        }

        _logger.LogInformation(
            "Linked reference {ReferenceId} with counter-reference {CounterReferenceId} for patient {PatientId}",
            payload.ReferenceDocumentId,
            payload.CounterReferenceDocumentId,
            payload.PatientId);
    }

    private static AllergyItem MapAllergy(IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        return new AllergyItem(
            resource.ResourceId,
            resource.Provenance,
            GetString(c, "substance") ?? "No especificado",
            GetString(c, "code"),
            GetString(c, "criticality")?.ToUpperInvariant(),
            GetString(c, "reaction"),
            GetDateTimeOffset(c, "recordedAt") ?? resource.Provenance.RecordedAt,
            sourceVersion,
            integratedAt);
    }

    private static ConditionItem MapCondition(IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        return new ConditionItem(
            resource.ResourceId,
            resource.Provenance,
            GetString(c, "description") ?? "No especificado",
            GetString(c, "code"),
            GetString(c, "clinicalStatus")?.ToUpperInvariant(),
            GetDateOnly(c, "onsetDate"),
            sourceVersion,
            integratedAt);
    }

    private static MedicationItem MapMedication(IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        return new MedicationItem(
            resource.ResourceId,
            resource.Provenance,
            GetString(c, "name") ?? "No especificado",
            GetString(c, "code"),
            GetString(c, "dosage"),
            GetString(c, "status")?.ToUpperInvariant(),
            GetDateOnly(c, "effectiveFrom"),
            sourceVersion,
            integratedAt);
    }

    private static ObservationItem MapObservation(IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        return new ObservationItem(
            resource.ResourceId,
            resource.Provenance,
            GetString(c, "code") ?? string.Empty,
            GetString(c, "display") ?? GetString(c, "code") ?? "Examen",
            GetDecimal(c, "value"),
            GetString(c, "valueText"),
            GetString(c, "unit"),
            GetDecimal(c, "referenceLow"),
            GetDecimal(c, "referenceHigh"),
            GetString(c, "interpretation")?.ToUpperInvariant(),
            GetDateTimeOffset(c, "effectiveAt") ?? resource.Provenance.RecordedAt ?? integratedAt,
            sourceVersion,
            integratedAt);
    }

    private static ObservationPoint MapObservationPoint(Guid patientId, IntegratedResourceDto resource, ObservationItem item) => new()
    {
        RecordId = item.RecordId,
        PatientId = patientId,
        Code = item.Code,
        System = GetString(resource.Content, "system"),
        Display = item.Display,
        Value = item.Value,
        ValueText = item.ValueText,
        Unit = item.Unit,
        ReferenceLow = item.ReferenceLow,
        ReferenceHigh = item.ReferenceHigh,
        Interpretation = item.Interpretation,
        EffectiveAt = item.EffectiveAt,
        SourceId = resource.Provenance.SourceId,
        EstablishmentId = resource.Provenance.EstablishmentId,
        EstablishmentName = resource.Provenance.EstablishmentName,
        RecordedAt = resource.Provenance.RecordedAt,
        Author = resource.Provenance.Author,
        ValidationStatus = resource.Provenance.ValidationStatus,
        SourceVersion = item.SourceVersion,
        IntegratedAt = item.IntegratedAt
    };

    private static HistoryEntry MapHistoryEntry(Guid patientId, IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        var typeRaw = GetString(c, "type");
        var encounterType = Enum.TryParse<EncounterType>(typeRaw, true, out var parsedType) ? parsedType : EncounterType.OTHER;
        var estIdStr = GetString(c, "establishmentId") ?? resource.Provenance.EstablishmentId;
        var estId = Guid.TryParse(estIdStr, out var parsedEstId) ? parsedEstId : Guid.Empty;

        return new HistoryEntry
        {
            RecordId = resource.ResourceId,
            PatientId = patientId,
            OccurredAt = GetDateTimeOffset(c, "date") ?? resource.Provenance.RecordedAt ?? integratedAt,
            Type = encounterType,
            EstablishmentId = estId,
            EstablishmentName = resource.Provenance.EstablishmentName,
            Reason = GetString(c, "reason"),
            Practitioner = GetString(c, "practitioner") ?? resource.Provenance.Author,
            SourceId = resource.Provenance.SourceId,
            RecordedAt = resource.Provenance.RecordedAt,
            Author = resource.Provenance.Author,
            ValidationStatus = resource.Provenance.ValidationStatus,
            SourceVersion = sourceVersion,
            IntegratedAt = integratedAt
        };
    }

    private static DocumentView MapDocumentView(Guid patientId, IntegratedResourceDto resource, string sourceVersion, DateTimeOffset integratedAt)
    {
        var c = resource.Content;
        var docTypeRaw = GetString(c, "docType");
        var docType = Enum.TryParse<ClinicalDocumentType>(docTypeRaw, true, out var parsedDocType)
            ? parsedDocType
            : ClinicalDocumentType.DISCHARGE_SUMMARY;

        Guid? originEstId = Guid.TryParse(GetString(c, "originEstablishmentId") ?? resource.Provenance.EstablishmentId, out var oId) ? oId : null;
        Guid? destEstId = Guid.TryParse(GetString(c, "destinationEstablishmentId"), out var dId) ? dId : null;

        return new DocumentView
        {
            DocumentId = resource.ResourceId,
            PatientId = patientId,
            DocumentKey = GetString(c, "documentKey"),
            Type = docType,
            Title = GetString(c, "title") ?? "Documento clínico",
            Date = GetDateTimeOffset(c, "date") ?? resource.Provenance.RecordedAt ?? integratedAt,
            ContentType = GetString(c, "contentType") ?? "application/pdf",
            ContentAvailable = !string.IsNullOrWhiteSpace(GetString(c, "attachmentUrl")) || GetBool(c, "contentAvailable") == true,
            OriginEstablishmentId = originEstId,
            OriginEstablishmentName = GetString(c, "originEstablishmentName") ?? resource.Provenance.EstablishmentName,
            DestinationEstablishmentId = destEstId,
            DestinationEstablishmentName = GetString(c, "destinationEstablishmentName"),
            Reason = GetString(c, "reason"),
            SourceId = resource.Provenance.SourceId,
            EstablishmentId = resource.Provenance.EstablishmentId,
            EstablishmentName = resource.Provenance.EstablishmentName,
            RecordedAt = resource.Provenance.RecordedAt,
            Author = resource.Provenance.Author,
            ValidationStatus = resource.Provenance.ValidationStatus,
            SourceVersion = sourceVersion,
            IntegratedAt = integratedAt
        };
    }

    private static string? GetString(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static decimal? GetDecimal(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var val)
            ? val
            : null;

    private static bool? GetBool(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var prop) && (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False)
            ? prop.GetBoolean()
            : null;

    private static DateTimeOffset? GetDateTimeOffset(JsonElement element, string property)
    {
        var str = GetString(element, property);
        return !string.IsNullOrWhiteSpace(str) && DateTimeOffset.TryParse(str, out var dt) ? dt : null;
    }

    private static DateOnly? GetDateOnly(JsonElement element, string property)
    {
        var str = GetString(element, property);
        if (string.IsNullOrWhiteSpace(str))
        {
            return null;
        }
        if (DateOnly.TryParse(str, out var d))
        {
            return d;
        }
        if (DateTimeOffset.TryParse(str, out var dt))
        {
            return DateOnly.FromDateTime(dt.UtcDateTime);
        }
        return null;
    }

    private sealed record ResourcesIntegratedPayload(Guid PatientId, Guid RunId, string? Coverage);
    private sealed record SourceUnavailablePayload(Guid PatientId, Guid RunId, string SourceId, DateTimeOffset DetectedAt);
    private sealed record IntegrityDiscrepancyPayload(Guid PatientId, Guid ResourceId, string ResourceType, DateTimeOffset DetectedAt);
    private sealed record DocumentsLinkedPayload(Guid PatientId, Guid ReferenceDocumentId, Guid CounterReferenceDocumentId);
}
