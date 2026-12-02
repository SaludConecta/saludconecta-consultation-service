using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Interfaces.Resources;
using SaludConecta.Consultation.Interfaces.Security;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/patients/{patientId:guid}/references")]
[Authorize(Roles = "PROFESSIONAL,PATIENT")]
public sealed class ReferencesController : ControllerBase
{
    private readonly IQueryHandler<GetReferencesQuery, IReadOnlyList<ReferenceDto>> _listHandler;
    private readonly IQueryHandler<GetReferenceDetailQuery, ReferenceDto> _detailHandler;
    private readonly IQueryHandler<GetCounterReferenceQuery, DocumentView> _counterRefHandler;

    public ReferencesController(
        IQueryHandler<GetReferencesQuery, IReadOnlyList<ReferenceDto>> listHandler,
        IQueryHandler<GetReferenceDetailQuery, ReferenceDto> detailHandler,
        IQueryHandler<GetCounterReferenceQuery, DocumentView> counterRefHandler)
    {
        _listHandler = listHandler;
        _detailHandler = detailHandler;
        _counterRefHandler = counterRefHandler;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ReferenceResource>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReferenceResource>>> GetReferencesAsync(
        [FromRoute] Guid patientId,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var dtos = await _listHandler.HandleAsync(new GetReferencesQuery(actor, patientId), cancellationToken);
        return Ok(dtos.Select(ReferenceResource.From).ToList());
    }

    [HttpGet("{referenceId:guid}")]
    [ProducesResponseType(typeof(ReferenceResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReferenceResource>> GetReferenceDetailAsync(
        [FromRoute] Guid patientId,
        [FromRoute] Guid referenceId,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _detailHandler.HandleAsync(
            new GetReferenceDetailQuery(actor, patientId, referenceId),
            cancellationToken);
        return Ok(ReferenceResource.From(dto));
    }

    [HttpGet("{referenceId:guid}/counter-reference")]
    [ProducesResponseType(typeof(ClinicalDocumentResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClinicalDocumentResource>> GetCounterReferenceAsync(
        [FromRoute] Guid patientId,
        [FromRoute] Guid referenceId,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var doc = await _counterRefHandler.HandleAsync(
            new GetCounterReferenceQuery(actor, patientId, referenceId),
            cancellationToken);
        return Ok(ClinicalDocumentResource.From(doc));
    }
}
