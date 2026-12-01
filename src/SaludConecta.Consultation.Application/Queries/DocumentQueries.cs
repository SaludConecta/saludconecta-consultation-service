using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetDocumentsQuery(
    ActorContext Actor,
    Guid PatientId,
    ClinicalDocumentType? Type,
    int Page = 1,
    int Size = 20);

public sealed record DocumentPageDto(
    ClinicalInformationStatus Status,
    IReadOnlyList<DocumentView> Items,
    int Page,
    int Size,
    int Total);

public sealed record GetDocumentDetailQuery(
    ActorContext Actor,
    Guid PatientId,
    Guid DocumentId);

public sealed record GetDocumentContentQuery(
    ActorContext Actor,
    Guid PatientId,
    Guid DocumentId);

public sealed class GetDocumentsQueryHandler : IQueryHandler<GetDocumentsQuery, DocumentPageDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;

    public GetDocumentsQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
    }

    public async Task<DocumentPageDto> HandleAsync(
        GetDocumentsQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.Size, 1, 100);

        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var (items, total) = await _documentRepository.SearchAsync(
            query.PatientId,
            query.Type,
            page,
            size,
            cancellationToken);

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            "Consulta de listado de documentos clínicos",
            items.Select(i => i.DocumentId).ToList(),
            cancellationToken);

        var status = total > 0
            ? ClinicalInformationStatus.AVAILABLE
            : ClinicalInformationStatus.NOT_AVAILABLE;

        return new DocumentPageDto(status, items, page, size, total);
    }
}

public sealed class GetDocumentDetailQueryHandler : IQueryHandler<GetDocumentDetailQuery, DocumentView>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;

    public GetDocumentDetailQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
    }

    public async Task<DocumentView> HandleAsync(
        GetDocumentDetailQuery query,
        CancellationToken cancellationToken = default)
    {
        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var document = await _documentRepository.FindByIdAsync(query.PatientId, query.DocumentId, cancellationToken)
            ?? throw new NotFoundException("No se encontró el documento clínico solicitado.");

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            $"Consulta de metadatos de documento ({document.Type})",
            [document.DocumentId],
            cancellationToken);

        return document;
    }
}

public sealed class GetDocumentContentQueryHandler : IQueryHandler<GetDocumentContentQuery, DocumentContentDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IDocumentRepository _documentRepository;
    private readonly IIntegrationClient _integrationClient;

    public GetDocumentContentQueryHandler(
        IClinicalAccessGuard accessGuard,
        IDocumentRepository documentRepository,
        IIntegrationClient integrationClient)
    {
        _accessGuard = accessGuard;
        _documentRepository = documentRepository;
        _integrationClient = integrationClient;
    }

    public async Task<DocumentContentDto> HandleAsync(
        GetDocumentContentQuery query,
        CancellationToken cancellationToken = default)
    {
        // TS015: Strictly requires DOCUMENTS scope (emergency access without DOCUMENTS is denied).
        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            cancellationToken);

        var document = await _documentRepository.FindByIdAsync(query.PatientId, query.DocumentId, cancellationToken)
            ?? throw new NotFoundException("No se encontró el documento clínico solicitado.");

        var content = await _integrationClient.GetDocumentContentAsync(document.DocumentId, cancellationToken)
            ?? throw new NotFoundException("El contenido binario del documento no está disponible.");

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.DOCUMENTS,
            auth,
            $"Visualización de contenido binario de documento ({document.Type})",
            [document.DocumentId],
            cancellationToken);

        return content;
    }
}
