using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;

namespace SaludConecta.Consultation.Domain.Model.Entities;

public sealed record AllergyItem(
    Guid RecordId,
    ClinicalSource Provenance,
    string Substance,
    string? Code,
    string? Criticality,
    string? Reaction,
    DateTimeOffset? RecordedAt,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed record ConditionItem(
    Guid RecordId,
    ClinicalSource Provenance,
    string Description,
    string? Code,
    string? ClinicalStatus,
    DateOnly? OnsetDate,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed record MedicationItem(
    Guid RecordId,
    ClinicalSource Provenance,
    string Name,
    string? Code,
    string? Dosage,
    string? Status,
    DateOnly? EffectiveFrom,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed record ObservationItem(
    Guid RecordId,
    ClinicalSource Provenance,
    string Code,
    string Display,
    decimal? Value,
    string? ValueText,
    string? Unit,
    decimal? ReferenceLow,
    decimal? ReferenceHigh,
    string? Interpretation,
    DateTimeOffset EffectiveAt,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed class ClinicalSummaryView
{
    public Guid PatientId { get; set; }
    public CoverageStatus CoverageStatus { get; set; } = CoverageStatus.NONE;
    public DateTimeOffset? LastUpdatedAt { get; set; }
    public string SourcesJson { get; set; } = "[]";
    public string AllergiesJson { get; set; } = "[]";
    public string ConditionsJson { get; set; } = "[]";
    public string MedicationsJson { get; set; } = "[]";
    public string LatestObservationsJson { get; set; } = "[]";
    public DateTimeOffset? AllergiesUpdatedAt { get; set; }
    public DateTimeOffset? ConditionsUpdatedAt { get; set; }
    public DateTimeOffset? MedicationsUpdatedAt { get; set; }
    public DateTimeOffset? ObservationsUpdatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
