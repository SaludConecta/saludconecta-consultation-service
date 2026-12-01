using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Interfaces.Resources;
using SaludConecta.Consultation.Interfaces.Security;

namespace SaludConecta.Consultation.Interfaces.Controllers;

[ApiController]
[Route("api/v1/patients")]
public sealed class PatientsController : ControllerBase
{
    private readonly IQueryHandler<SearchPatientQuery, PatientSearchResultDto> _searchPatientHandler;

    public PatientsController(IQueryHandler<SearchPatientQuery, PatientSearchResultDto> searchPatientHandler)
    {
        _searchPatientHandler = searchPatientHandler;
    }

    [HttpGet("search")]
    [Authorize(Roles = "PROFESSIONAL")]
    [ProducesResponseType(typeof(PatientSearchResultResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PatientSearchResultResource>> SearchAsync(
        [FromQuery] DocumentType? documentType,
        [FromQuery] string? documentNumber,
        CancellationToken cancellationToken)
    {
        if (!documentType.HasValue || string.IsNullOrWhiteSpace(documentNumber))
        {
            var errors = new Dictionary<string, string[]>();
            if (!documentType.HasValue)
            {
                errors["documentType"] = ["El tipo de documento es obligatorio (DNI, CE o PASSPORT)."];
            }
            if (string.IsNullOrWhiteSpace(documentNumber))
            {
                errors["documentNumber"] = ["El número de documento es obligatorio."];
            }

            throw new Application.Exceptions.ValidationException("Parámetros de búsqueda inválidos.", errors);
        }

        var actor = User.ToActorContext(Request);
        var result = await _searchPatientHandler.HandleAsync(
            new SearchPatientQuery(actor, documentType.Value, documentNumber),
            cancellationToken);

        return Ok(new PatientSearchResultResource(
            result.Found,
            result.PatientId,
            result.FullName,
            result.MaskedDocument,
            result.Age,
            result.HasAccount,
            result.Authorization,
            result.AuthorizationValidUntil));
    }
}
