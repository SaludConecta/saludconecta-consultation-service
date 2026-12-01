using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record ClinicalDocumentResource(
    Guid DocumentId,
    ClinicalDocumentType Type,
    string Title,
    DateTimeOffset Date,
    ProvenanceResource Provenance,
    string ContentType,
    bool ContentAvailable,
    Guid? RelatedDocumentId)
{
    public static ClinicalDocumentResource From(DocumentView doc) => new(
        doc.DocumentId,
        doc.Type,
        doc.Title,
        doc.Date,
        ProvenanceResource.From(doc.ToClinicalSource()),
        doc.ContentType,
        doc.ContentAvailable,
        doc.RelatedDocumentId);
}

public sealed record DocumentPageResource(
    ClinicalInformationStatus Status,
    IReadOnlyList<ClinicalDocumentResource> Items,
    int Page,
    int Size,
    int Total);
