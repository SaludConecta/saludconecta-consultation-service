using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Interfaces.Resources;
using SaludConecta.Consultation.Interfaces.Security;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/patients/{patientId:guid}/observations")]
[Authorize(Roles = "PROFESSIONAL,PATIENT")]
public sealed class ObservationsController : ControllerBase
{
    private readonly IQueryHandler<GetObservationsQuery, ObservationPageDto> _observationsHandler;
    private readonly IQueryHandler<GetObservationSeriesQuery, ObservationSeriesDto> _seriesHandler;

    public ObservationsController(
        IQueryHandler<GetObservationsQuery, ObservationPageDto> observationsHandler,
        IQueryHandler<GetObservationSeriesQuery, ObservationSeriesDto> seriesHandler)
    {
        _observationsHandler = observationsHandler;
        _seriesHandler = seriesHandler;
    }

    [HttpGet]
    [ProducesResponseType(typeof(ObservationPageResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ObservationPageResource>> GetObservationsAsync(
        [FromRoute] Guid patientId,
        [FromQuery] string? code,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        CancellationToken cancellationToken = default)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _observationsHandler.HandleAsync(
            new GetObservationsQuery(actor, patientId, code, from, to, page, size),
            cancellationToken);

        return Ok(new ObservationPageResource(
            dto.Status,
            dto.Items.Select(o => new ObservationResource(
                o.RecordId,
                ProvenanceResource.From(o.ToClinicalSource()),
                o.Code,
                o.Display,
                o.Value,
                o.ValueText,
                o.Unit,
                o.ReferenceLow,
                o.ReferenceHigh,
                o.Interpretation,
                o.EffectiveAt)).ToList(),
            dto.Page,
            dto.Size,
            dto.Total));
    }

    [HttpGet("series")]
    [ProducesResponseType(typeof(ObservationSeriesResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ObservationSeriesResource>> GetSeriesAsync(
        [FromRoute] Guid patientId,
        [FromQuery] string? code,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ValidationException(
                "El código del examen es obligatorio.",
                new Dictionary<string, string[]> { ["code"] = ["El código del examen es obligatorio."] });
        }

        var actor = User.ToActorContext(Request);
        var dto = await _seriesHandler.HandleAsync(
            new GetObservationSeriesQuery(actor, patientId, code),
            cancellationToken);

        return Ok(new ObservationSeriesResource(
            dto.Code,
            dto.Display,
            dto.Unit,
            dto.ReferenceLow,
            dto.ReferenceHigh,
            dto.Points.Select(p => new ObservationSeriesPointResource(
                p.Value,
                p.EffectiveAt,
                ProvenanceResource.From(p.Provenance))).ToList()));
    }
}
