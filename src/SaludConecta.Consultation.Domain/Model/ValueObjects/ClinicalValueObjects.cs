using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Domain.Model.ValueObjects;

public sealed record ClinicalSource(
    string SourceId,
    string? EstablishmentId,
    string EstablishmentName,
    DateTimeOffset? RecordedAt,
    string? Author,
    ValidationStatus ValidationStatus = ValidationStatus.UNKNOWN);

public sealed record PatientReference(Guid PatientId);

public sealed record ClinicalRecordReference(Guid RecordId, string ResourceType);

public sealed record SourceCoverageEntry(
    string SourceId,
    string Name,
    SourceStatus Status,
    DateTimeOffset? LastUpdatedAt);

public sealed record CoverageSummary(
    CoverageStatus Status,
    DateTimeOffset? LastUpdatedAt,
    IReadOnlyList<SourceCoverageEntry> Sources);
