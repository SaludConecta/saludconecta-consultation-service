using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetReferencesQuery(ActorContext Actor, Guid PatientId);
public sealed record GetReferenceDetailQuery(ActorContext Actor, Guid PatientId, Guid ReferenceId);
public sealed record GetCounterReferenceQuery(ActorContext Actor, Guid PatientId, Guid ReferenceId);

public sealed record ReferenceDto(
    Guid ReferenceId,
    DocumentView Document,
    Guid OriginEstablishmentId,
    string OriginEstablishmentName,
    Guid? DestinationEstablishmentId,
    string? DestinationEstablishmentName,
    string? Reason,
    bool HasCounterReference);

public sealed class GetReferencesQueryHandler : IQueryHandler<GetReferencesQuery, IReadOnlyList<ReferenceDto>>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;
    private readonly IContinuityLinkRepository _continuityLinkRepository;

    public GetReferencesQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository,
        IContinuityLinkRepository continuityLinkRepository)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
        _continuityLinkRepository = continuityLinkRepository;
    }

    public async Task<IReadOnlyList<ReferenceDto>> HandleAsync(
        GetReferencesQuery query,
        CancellationToken cancellationToken = default)
    {
        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var references = await _documentRepository.FindReferencesByPatientIdAsync(query.PatientId, cancellationToken);
        var links = await _continuityLinkRepository.FindByPatientIdAsync(query.PatientId, cancellationToken);
        var linkedRefIds = links.Select(l => l.ReferenceDocumentId).ToHashSet();

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            "Consulta de referencias clínicas",
            references.Select(r => r.DocumentId).ToList(),
            cancellationToken);

        return references.Select(doc => MapReference(doc, linkedRefIds.Contains(doc.DocumentId))).ToList();
    }

    internal static ReferenceDto MapReference(DocumentView doc, bool hasCounterReference)
    {
        var originId = doc.OriginEstablishmentId
            ?? (Guid.TryParse(doc.EstablishmentId, out var parsed) ? parsed : Guid.Empty);
        var originName = !string.IsNullOrWhiteSpace(doc.OriginEstablishmentName)
            ? doc.OriginEstablishmentName
            : doc.EstablishmentName;

        return new ReferenceDto(
            ReferenceId: doc.DocumentId,
            Document: doc,
            OriginEstablishmentId: originId,
            OriginEstablishmentName: originName,
            DestinationEstablishmentId: doc.DestinationEstablishmentId,
            DestinationEstablishmentName: doc.DestinationEstablishmentName,
            Reason: doc.Reason,
            HasCounterReference: hasCounterReference);
    }
}

public sealed class GetReferenceDetailQueryHandler : IQueryHandler<GetReferenceDetailQuery, ReferenceDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;
    private readonly IContinuityLinkRepository _continuityLinkRepository;

    public GetReferenceDetailQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository,
        IContinuityLinkRepository continuityLinkRepository)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
        _continuityLinkRepository = continuityLinkRepository;
    }

    public async Task<ReferenceDto> HandleAsync(
        GetReferenceDetailQuery query,
        CancellationToken cancellationToken = default)
    {
        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var document = await _documentRepository.FindByIdAsync(query.PatientId, query.ReferenceId, cancellationToken);
        if (document is null || document.Type != ClinicalDocumentType.REFERRAL)
        {
            throw new NotFoundException("No se encontró la referencia solicitada.");
        }

        var link = await _continuityLinkRepository.FindByReferenceDocumentIdAsync(
            query.PatientId,
            query.ReferenceId,
            cancellationToken);

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            "Consulta de detalle de referencia clínica",
            [document.DocumentId],
            cancellationToken);

        return GetReferencesQueryHandler.MapReference(document, link is not null);
    }
}

public sealed class GetCounterReferenceQueryHandler : IQueryHandler<GetCounterReferenceQuery, DocumentView>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;
    private readonly IContinuityLinkRepository _continuityLinkRepository;

    public GetCounterReferenceQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository,
        IContinuityLinkRepository continuityLinkRepository)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
        _continuityLinkRepository = continuityLinkRepository;
    }

    public async Task<DocumentView> HandleAsync(
        GetCounterReferenceQuery query,
        CancellationToken cancellationToken = default)
    {
        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var link = await _continuityLinkRepository.FindByReferenceDocumentIdAsync(
            query.PatientId,
            query.ReferenceId,
            cancellationToken);

        if (link is null)
        {
            throw new NotFoundException(
                "No existe una contrarreferencia disponible vinculada a esta referencia. Esto no implica que la atención no haya ocurrido.");
        }

        var counterReference = await _documentRepository.FindByIdAsync(
            query.PatientId,
            link.CounterReferenceDocumentId,
            cancellationToken)
            ?? throw new NotFoundException(
                "No se encontró el documento de contrarreferencia disponible. Esto no implica que la atención no haya ocurrido.");

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            "Consulta de contrarreferencia vinculada",
            [counterReference.DocumentId],
            cancellationToken);

        return counterReference;
    }
}
