using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Interfaces.Resources;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/glossary")]
[Authorize(Roles = "PROFESSIONAL,PATIENT")]
public sealed class GlossaryController : ControllerBase
{
    private readonly IQueryHandler<GetGlossaryQuery, IReadOnlyList<GlossaryEntryDto>> _glossaryHandler;

    public GlossaryController(IQueryHandler<GetGlossaryQuery, IReadOnlyList<GlossaryEntryDto>> glossaryHandler)
    {
        _glossaryHandler = glossaryHandler;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<GlossaryEntryResource>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<GlossaryEntryResource>>> GetGlossaryAsync(
        [FromQuery] string? term,
        CancellationToken cancellationToken)
    {
        var entries = await _glossaryHandler.HandleAsync(new GetGlossaryQuery(term), cancellationToken);
        return Ok(entries.Select(e => new GlossaryEntryResource(e.Term, e.Definition, e.Synonyms)).ToList());
    }
}
