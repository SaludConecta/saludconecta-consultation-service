using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Commands;
using SaludConecta.Consultation.Interfaces.Resources;
using SaludConecta.Consultation.Interfaces.Security;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/clinical-assistant")]
[Authorize(Roles = "PROFESSIONAL,PATIENT")]
public sealed class ClinicalAssistantController : ControllerBase
{
    private readonly ICommandHandler<AskClinicalAssistantCommand, AssistantAnswerDto> _askHandler;

    public ClinicalAssistantController(
        ICommandHandler<AskClinicalAssistantCommand, AssistantAnswerDto> askHandler)
    {
        _askHandler = askHandler;
    }

    [HttpPost("questions")]
    [ProducesResponseType(typeof(AssistantAnswerResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AssistantAnswerResource>> AskQuestionAsync(
        [FromBody] AssistantQuestionResource resource,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _askHandler.HandleAsync(
            new AskClinicalAssistantCommand(actor, resource.Question, resource.PatientId, resource.ContextRecordId),
            cancellationToken);

        return Ok(new AssistantAnswerResource(
            dto.Status,
            dto.Answer,
            dto.Sources.Select(s => new AssistantSourceResource(s.RecordId, s.Label)).ToList(),
            dto.Disclaimer));
    }
}
