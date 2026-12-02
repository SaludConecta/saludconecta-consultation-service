using SaludConecta.Consultation.Application.Queries;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record ReferenceResource(
    Guid ReferenceId,
    ClinicalDocumentResource Document,
    EstablishmentSummaryResource OriginEstablishment,
    EstablishmentSummaryResource? DestinationEstablishment,
    string? Reason,
    bool HasCounterReference)
{
    public static ReferenceResource From(ReferenceDto dto) => new(
        dto.ReferenceId,
        ClinicalDocumentResource.From(dto.Document),
        new EstablishmentSummaryResource(dto.OriginEstablishmentId, dto.OriginEstablishmentName),
        dto.DestinationEstablishmentId.HasValue && !string.IsNullOrWhiteSpace(dto.DestinationEstablishmentName)
            ? new EstablishmentSummaryResource(dto.DestinationEstablishmentId.Value, dto.DestinationEstablishmentName)
            : null,
        dto.Reason,
        dto.HasCounterReference);
}
