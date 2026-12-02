using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Interfaces.Resources;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("internal/v1/patients/{patientId:guid}")]
[Authorize(Roles = "SERVICE")]
public sealed class InternalConsultationController : ControllerBase
{
    private readonly IQueryHandler<GetClinicalEvidenceQuery, IReadOnlyList<ClinicalEvidenceItemDto>> _evidenceHandler;

    public InternalConsultationController(
        IQueryHandler<GetClinicalEvidenceQuery, IReadOnlyList<ClinicalEvidenceItemDto>> evidenceHandler)
    {
        _evidenceHandler = evidenceHandler;
    }

    [HttpGet("clinical-evidence")]
    [ProducesResponseType(typeof(IReadOnlyList<ClinicalEvidenceItemResource>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ClinicalEvidenceItemResource>>> GetClinicalEvidenceAsync(
        [FromRoute] Guid patientId,
        [FromQuery] string? resourceIds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(resourceIds))
        {
            throw new ValidationException(
                "El parámetro resourceIds es obligatorio.",
                new Dictionary<string, string[]> { ["resourceIds"] = ["Debe proporcionar al menos un identificador de recurso."] });
        }

        var parsedIds = new List<Guid>();
        foreach (var raw in resourceIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Guid.TryParse(raw, out var id))
            {
                throw new ValidationException(
                    "Uno o más resourceIds no tienen formato UUID válido.",
                    new Dictionary<string, string[]> { ["resourceIds"] = ["Todos los identificadores deben ser UUID válidos."] });
            }

            parsedIds.Add(id);
        }

        var items = await _evidenceHandler.HandleAsync(new GetClinicalEvidenceQuery(patientId, parsedIds), cancellationToken);
        return Ok(items.Select(i => new ClinicalEvidenceItemResource(
            i.ResourceId,
            i.ResourceType,
            i.Display,
            i.Value,
            i.Date,
            ProvenanceResource.From(i.Provenance))).ToList());
    }
}
