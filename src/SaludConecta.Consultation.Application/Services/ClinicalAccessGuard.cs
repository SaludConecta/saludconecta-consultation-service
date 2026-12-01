using Microsoft.Extensions.Logging;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Application.Services;

public interface IClinicalAccessGuard
{
    Task<AuthorizationCheckResponseDto> EnsureAuthorizedAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        CancellationToken cancellationToken = default);

    Task<AuthorizationCheckResponseDto> CheckCategoryAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        CancellationToken cancellationToken = default);

    Task RecordConfirmedAccessAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        AuthorizationCheckResponseDto authorization,
        string resourceDescription,
        IReadOnlyList<Guid>? resourceIds = null,
        CancellationToken cancellationToken = default);
}

public sealed class ClinicalAccessGuard : IClinicalAccessGuard
{
    private readonly IConsentClient _consentClient;
    private readonly ILogger<ClinicalAccessGuard> _logger;

    public ClinicalAccessGuard(
        IConsentClient consentClient,
        ILogger<ClinicalAccessGuard> logger)
    {
        _consentClient = consentClient;
        _logger = logger;
    }

    public async Task<AuthorizationCheckResponseDto> EnsureAuthorizedAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        CancellationToken cancellationToken = default)
    {
        var result = await CheckCategoryAsync(actor, patientId, category, cancellationToken);
        if (!result.IsGranted)
        {
            _logger.LogWarning(
                "Clinical access denied for actor {ActorId} ({Role}) on patient {PatientId} category {Category}: {DenialReason}",
                actor.ActorId,
                actor.Role,
                patientId,
                category,
                result.DenialReason ?? "DENIED");

            throw new ForbiddenAccessException(
                "No cuenta con autorización vigente para consultar esta información clínica.",
                result.DenialReason);
        }

        return result;
    }

    public async Task<AuthorizationCheckResponseDto> CheckCategoryAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(actor.Role, "ADMIN", StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenAccessException("El rol ADMIN no está autorizado para acceder a datos clínicos.");
        }

        if (string.Equals(actor.Role, "PATIENT", StringComparison.OrdinalIgnoreCase))
        {
            if (actor.PatientId is null || actor.PatientId.Value != patientId)
            {
                _logger.LogWarning(
                    "Ownership violation: patient actor {ActorId} attempted to access patient {PatientId}",
                    actor.ActorId,
                    patientId);
                throw new ForbiddenAccessException("Solo puede consultar su propia información clínica.");
            }
        }

        var checkRequest = new AuthorizationCheckRequestDto(
            actor.ActorId.ToString(),
            actor.Role,
            patientId.ToString(),
            category);

        return await _consentClient.CheckAuthorizationAsync(checkRequest, cancellationToken);
    }

    public async Task RecordConfirmedAccessAsync(
        ActorContext actor,
        Guid patientId,
        ClinicalCategory category,
        AuthorizationCheckResponseDto authorization,
        string resourceDescription,
        IReadOnlyList<Guid>? resourceIds = null,
        CancellationToken cancellationToken = default)
    {
        var legalBasis = authorization.LegalBasis
            ?? (string.Equals(actor.Role, "PATIENT", StringComparison.OrdinalIgnoreCase) ? "OWNER" : "CONSENT");

        var recordRequest = new RecordAccessRequestDto(
            actor.ActorId.ToString(),
            actor.Role,
            patientId.ToString(),
            category,
            resourceDescription,
            resourceIds?.Select(id => id.ToString()).ToList(),
            legalBasis,
            authorization.ConsentId,
            authorization.EmergencyAccessId);

        try
        {
            await _consentClient.RecordAccessAsync(recordRequest, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(
                ex,
                "Audit recording failed for actor {ActorId} on patient {PatientId} category {Category}. Rejecting clinical read.",
                actor.ActorId,
                patientId,
                category);
            throw new AuditFailureException(
                "No se pudo confirmar el registro de auditoría del acceso clínico. La consulta fue rechazada.",
                ex);
        }
    }
}
