using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Interfaces.Resources;
using SaludConecta.Consultation.Interfaces.Security;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/patients/{patientId:guid}/documents")]
[Authorize(Roles = "PROFESSIONAL,PATIENT")]
public sealed class DocumentsController : ControllerBase
{
    private readonly IQueryHandler<GetDocumentsQuery, DocumentPageDto> _listHandler;
    private readonly IQueryHandler<GetDocumentDetailQuery, DocumentView> _detailHandler;
    private readonly IQueryHandler<GetDocumentContentQuery, DocumentContentDto> _contentHandler;

    public DocumentsController(
        IQueryHandler<GetDocumentsQuery, DocumentPageDto> listHandler,
        IQueryHandler<GetDocumentDetailQuery, DocumentView> detailHandler,
        IQueryHandler<GetDocumentContentQuery, DocumentContentDto> contentHandler)
    {
        _listHandler = listHandler;
        _detailHandler = detailHandler;
        _contentHandler = contentHandler;
    }

    [HttpGet]
    [ProducesResponseType(typeof(DocumentPageResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DocumentPageResource>> GetDocumentsAsync(
        [FromRoute] Guid patientId,
        [FromQuery] ClinicalDocumentType? type,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        CancellationToken cancellationToken = default)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _listHandler.HandleAsync(
            new GetDocumentsQuery(actor, patientId, type, page, size),
            cancellationToken);

        return Ok(new DocumentPageResource(
            dto.Status,
            dto.Items.Select(ClinicalDocumentResource.From).ToList(),
            dto.Page,
            dto.Size,
            dto.Total));
    }

    [HttpGet("{documentId:guid}")]
    [ProducesResponseType(typeof(ClinicalDocumentResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClinicalDocumentResource>> GetDocumentDetailAsync(
        [FromRoute] Guid patientId,
        [FromRoute] Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var actor = User.ToActorContext(Request);
        var doc = await _detailHandler.HandleAsync(
            new GetDocumentDetailQuery(actor, patientId, documentId),
            cancellationToken);

        return Ok(ClinicalDocumentResource.From(doc));
    }

    [HttpGet("{documentId:guid}/content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetDocumentContentAsync(
        [FromRoute] Guid patientId,
        [FromRoute] Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var actor = User.ToActorContext(Request);
        var content = await _contentHandler.HandleAsync(
            new GetDocumentContentQuery(actor, patientId, documentId),
            cancellationToken);

        return File(content.Content, content.ContentType);
    }
}
