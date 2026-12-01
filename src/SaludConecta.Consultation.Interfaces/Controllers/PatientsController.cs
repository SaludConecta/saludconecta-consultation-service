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
    private readonly IQueryHandler<GetClinicalSummaryQuery, ClinicalSummaryDto> _summaryHandler;
    private readonly IQueryHandler<GetPatientHistoryQuery, HistoryPageDto> _historyHandler;
    private readonly IQueryHandler<GetRecordProvenanceQuery, ProvenanceDetailDto> _provenanceHandler;

    public PatientsController(
        IQueryHandler<SearchPatientQuery, PatientSearchResultDto> searchPatientHandler,
        IQueryHandler<GetClinicalSummaryQuery, ClinicalSummaryDto> summaryHandler,
        IQueryHandler<GetPatientHistoryQuery, HistoryPageDto> historyHandler,
        IQueryHandler<GetRecordProvenanceQuery, ProvenanceDetailDto> provenanceHandler)
    {
        _searchPatientHandler = searchPatientHandler;
        _summaryHandler = summaryHandler;
        _historyHandler = historyHandler;
        _provenanceHandler = provenanceHandler;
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

    [HttpGet("{patientId:guid}/summary")]
    [Authorize(Roles = "PROFESSIONAL")]
    [ProducesResponseType(typeof(ClinicalSummaryResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClinicalSummaryResource>> GetSummaryAsync(
        [FromRoute] Guid patientId,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _summaryHandler.HandleAsync(new GetClinicalSummaryQuery(actor, patientId), cancellationToken);

        return Ok(new ClinicalSummaryResource(
            dto.PatientId,
            new CoverageResource(
                dto.Coverage.Status,
                dto.Coverage.LastUpdatedAt,
                dto.Coverage.Sources.Select(s => new SourceCoverageResource(s.SourceId, s.Name, s.Status, s.LastUpdatedAt)).ToList()),
            new CategoryResource<AllergyResource>(
                dto.Allergies.Status,
                dto.Allergies.Items.Select(a => new AllergyResource(
                    a.RecordId, ProvenanceResource.From(a.Provenance), a.Substance, a.Code, a.Criticality, a.Reaction, a.RecordedAt)).ToList(),
                dto.Allergies.LastUpdatedAt),
            new CategoryResource<ConditionResource>(
                dto.Conditions.Status,
                dto.Conditions.Items.Select(c => new ConditionResource(
                    c.RecordId, ProvenanceResource.From(c.Provenance), c.Description, c.Code, c.ClinicalStatus, c.OnsetDate)).ToList(),
                dto.Conditions.LastUpdatedAt),
            new CategoryResource<MedicationResource>(
                dto.Medications.Status,
                dto.Medications.Items.Select(m => new MedicationResource(
                    m.RecordId, ProvenanceResource.From(m.Provenance), m.Name, m.Code, m.Dosage, m.Status, m.EffectiveFrom)).ToList(),
                dto.Medications.LastUpdatedAt),
            new CategoryResource<ObservationResource>(
                dto.LatestObservations.Status,
                dto.LatestObservations.Items.Select(o => new ObservationResource(
                    o.RecordId, ProvenanceResource.From(o.Provenance), o.Code, o.Display, o.Value, o.ValueText, o.Unit,
                    o.ReferenceLow, o.ReferenceHigh, o.Interpretation, o.EffectiveAt)).ToList(),
                dto.LatestObservations.LastUpdatedAt)));
    }

    [HttpGet("{patientId:guid}/history")]
    [Authorize(Roles = "PROFESSIONAL,PATIENT")]
    [ProducesResponseType(typeof(HistoryPageResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<HistoryPageResource>> GetHistoryAsync(
        [FromRoute] Guid patientId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? establishmentId,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        CancellationToken cancellationToken = default)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _historyHandler.HandleAsync(
            new GetPatientHistoryQuery(actor, patientId, from, to, establishmentId, page, size),
            cancellationToken);

        return Ok(new HistoryPageResource(
            dto.Status,
            dto.Items.Select(h => new HistoryEntryResource(
                h.RecordId,
                ProvenanceResource.From(h.ToClinicalSource()),
                h.OccurredAt,
                h.Type,
                new EstablishmentSummaryResource(h.EstablishmentId, h.EstablishmentName),
                h.Reason,
                h.Practitioner)).ToList(),
            dto.Page,
            dto.Size,
            dto.Total));
    }

    [HttpGet("{patientId:guid}/clinical-records/{recordId:guid}/provenance")]
    [Authorize(Roles = "PROFESSIONAL,PATIENT")]
    [ProducesResponseType(typeof(ProvenanceDetailResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProvenanceDetailResource>> GetProvenanceAsync(
        [FromRoute] Guid patientId,
        [FromRoute] Guid recordId,
        CancellationToken cancellationToken)
    {
        var actor = User.ToActorContext(Request);
        var dto = await _provenanceHandler.HandleAsync(
            new GetRecordProvenanceQuery(actor, patientId, recordId),
            cancellationToken);

        return Ok(new ProvenanceDetailResource(
            dto.RecordId,
            dto.ResourceType,
            ProvenanceResource.From(dto.Provenance),
            dto.SourceVersion,
            dto.IntegratedAt));
    }
}
