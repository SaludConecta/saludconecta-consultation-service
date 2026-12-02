using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;

namespace SaludConecta.Consultation.Domain.Model.Entities;

public sealed class HistoryEntry
{
    public Guid RecordId { get; set; }
    public Guid PatientId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public EncounterType Type { get; set; } = EncounterType.OTHER;
    public Guid EstablishmentId { get; set; }
    public string EstablishmentName { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? Practitioner { get; set; }

    public string SourceId { get; set; } = string.Empty;
    public DateTimeOffset? RecordedAt { get; set; }
    public string? Author { get; set; }
    public ValidationStatus ValidationStatus { get; set; } = ValidationStatus.UNKNOWN;
    public string SourceVersion { get; set; } = "1";
    public DateTimeOffset IntegratedAt { get; set; } = DateTimeOffset.UtcNow;

    public ClinicalSource ToClinicalSource() => new(
        SourceId,
        EstablishmentId == Guid.Empty ? null : EstablishmentId.ToString(),
        EstablishmentName,
        RecordedAt,
        Author,
        ValidationStatus);
}

public sealed class ObservationPoint
{
    public Guid RecordId { get; set; }
    public Guid PatientId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string? System { get; set; }
    public string Display { get; set; } = string.Empty;
    public decimal? Value { get; set; }
    public string? ValueText { get; set; }
    public string? Unit { get; set; }
    public decimal? ReferenceLow { get; set; }
    public decimal? ReferenceHigh { get; set; }
    public string? Interpretation { get; set; }
    public DateTimeOffset EffectiveAt { get; set; }

    public string SourceId { get; set; } = string.Empty;
    public string? EstablishmentId { get; set; }
    public string EstablishmentName { get; set; } = string.Empty;
    public DateTimeOffset? RecordedAt { get; set; }
    public string? Author { get; set; }
    public ValidationStatus ValidationStatus { get; set; } = ValidationStatus.UNKNOWN;
    public string SourceVersion { get; set; } = "1";
    public DateTimeOffset IntegratedAt { get; set; } = DateTimeOffset.UtcNow;

    public ClinicalSource ToClinicalSource() => new(
        SourceId,
        EstablishmentId,
        EstablishmentName,
        RecordedAt,
        Author,
        ValidationStatus);
}

public sealed class DocumentView
{
    public Guid DocumentId { get; set; }
    public Guid PatientId { get; set; }
    public string? DocumentKey { get; set; }
    public ClinicalDocumentType Type { get; set; } = ClinicalDocumentType.DISCHARGE_SUMMARY;
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string ContentType { get; set; } = "application/pdf";
    public bool ContentAvailable { get; set; }
    public Guid? RelatedDocumentId { get; set; }

    public Guid? OriginEstablishmentId { get; set; }
    public string? OriginEstablishmentName { get; set; }
    public Guid? DestinationEstablishmentId { get; set; }
    public string? DestinationEstablishmentName { get; set; }
    public string? Reason { get; set; }

    public string SourceId { get; set; } = string.Empty;
    public string? EstablishmentId { get; set; }
    public string EstablishmentName { get; set; } = string.Empty;
    public DateTimeOffset? RecordedAt { get; set; }
    public string? Author { get; set; }
    public ValidationStatus ValidationStatus { get; set; } = ValidationStatus.UNKNOWN;
    public string SourceVersion { get; set; } = "1";
    public DateTimeOffset IntegratedAt { get; set; } = DateTimeOffset.UtcNow;

    public ClinicalSource ToClinicalSource() => new(
        SourceId,
        EstablishmentId,
        EstablishmentName,
        RecordedAt,
        Author,
        ValidationStatus);
}

public sealed class ContinuityLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public Guid ReferenceDocumentId { get; set; }
    public Guid CounterReferenceDocumentId { get; set; }
    public DateTimeOffset LinkedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class GlossaryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Term { get; set; } = string.Empty;
    public string NormalizedTerm { get; set; } = string.Empty;
    public string Definition { get; set; } = string.Empty;
    public string SynonymsJson { get; set; } = "[]";
}

public sealed class AssistantUsage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string YearMonth { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public int RequestCount { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; } = Guid.NewGuid();
    public string EventType { get; set; } = string.Empty;
    public string RoutingKey { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public string CorrelationId { get; set; } = string.Empty;
    public string Producer { get; set; } = "consultation-service";
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset? PublishedAt { get; set; }
    public int RetryCount { get; set; }
    public string? LastError { get; set; }
}

public sealed class InboxMessage
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
}
