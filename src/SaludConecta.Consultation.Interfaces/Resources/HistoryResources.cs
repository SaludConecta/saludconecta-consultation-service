using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record HistoryEntryResource(
    Guid RecordId,
    ProvenanceResource Provenance,
    DateTimeOffset Date,
    EncounterType Type,
    EstablishmentSummaryResource Establishment,
    string? Reason,
    string? Practitioner);

public sealed record HistoryPageResource(
    ClinicalInformationStatus Status,
    IReadOnlyList<HistoryEntryResource> Items,
    int Page,
    int Size,
    int Total);
