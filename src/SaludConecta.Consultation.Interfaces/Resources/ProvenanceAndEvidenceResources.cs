namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record ProvenanceDetailResource(
    Guid RecordId,
    string ResourceType,
    ProvenanceResource Provenance,
    string SourceVersion,
    DateTimeOffset IntegratedAt);

public sealed record ClinicalEvidenceItemResource(
    Guid ResourceId,
    string ResourceType,
    string Display,
    string? Value,
    DateTimeOffset? Date,
    ProvenanceResource Provenance);
