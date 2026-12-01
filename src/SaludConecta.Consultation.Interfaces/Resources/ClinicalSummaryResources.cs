using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record ProvenanceResource(
    string SourceId,
    string? EstablishmentId,
    string EstablishmentName,
    DateTimeOffset? RecordedAt,
    string? Author,
    ValidationStatus ValidationStatus)
{
    public static ProvenanceResource From(ClinicalSource source) => new(
        source.SourceId,
        source.EstablishmentId,
        source.EstablishmentName,
        source.RecordedAt,
        source.Author,
        source.ValidationStatus);
}

public sealed record SourceCoverageResource(
    string SourceId,
    string Name,
    SourceStatus Status,
    DateTimeOffset? LastUpdatedAt);

public sealed record CoverageResource(
    CoverageStatus Status,
    DateTimeOffset? LastUpdatedAt,
    IReadOnlyList<SourceCoverageResource> Sources);

public sealed record AllergyResource(
    Guid RecordId,
    ProvenanceResource Provenance,
    string Substance,
    string? Code,
    string? Criticality,
    string? Reaction,
    DateTimeOffset? RecordedAt);

public sealed record ConditionResource(
    Guid RecordId,
    ProvenanceResource Provenance,
    string Description,
    string? Code,
    string? ClinicalStatus,
    DateOnly? OnsetDate);

public sealed record MedicationResource(
    Guid RecordId,
    ProvenanceResource Provenance,
    string Name,
    string? Code,
    string? Dosage,
    string? Status,
    DateOnly? EffectiveFrom);

public sealed record ObservationResource(
    Guid RecordId,
    ProvenanceResource Provenance,
    string Code,
    string Display,
    decimal? Value,
    string? ValueText,
    string? Unit,
    decimal? ReferenceLow,
    decimal? ReferenceHigh,
    string? Interpretation,
    DateTimeOffset EffectiveAt);

public sealed record CategoryResource<TItem>(
    ClinicalInformationStatus Status,
    IReadOnlyList<TItem> Items,
    DateTimeOffset? LastUpdatedAt);

public sealed record ClinicalSummaryResource(
    Guid PatientId,
    CoverageResource Coverage,
    CategoryResource<AllergyResource> Allergies,
    CategoryResource<ConditionResource> Conditions,
    CategoryResource<MedicationResource> Medications,
    CategoryResource<ObservationResource> LatestObservations);

public sealed record EstablishmentSummaryResource(
    Guid EstablishmentId,
    string Name);
