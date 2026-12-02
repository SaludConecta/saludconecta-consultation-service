using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record ObservationPageResource(
    ClinicalInformationStatus Status,
    IReadOnlyList<ObservationResource> Items,
    int Page,
    int Size,
    int Total);

public sealed record ObservationSeriesPointResource(
    decimal Value,
    DateTimeOffset EffectiveAt,
    ProvenanceResource Provenance);

public sealed record ObservationSeriesResource(
    string Code,
    string Display,
    string Unit,
    decimal? ReferenceLow,
    decimal? ReferenceHigh,
    IReadOnlyList<ObservationSeriesPointResource> Points);
