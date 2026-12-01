using Microsoft.Extensions.Logging;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record SearchPatientQuery(
    ActorContext Actor,
    DocumentType DocumentType,
    string DocumentNumber);

public sealed record PatientSearchResultDto(
    bool Found,
    Guid? PatientId,
    string? FullName,
    string? MaskedDocument,
    int? Age,
    bool HasAccount,
    AuthorizationStatus? Authorization,
    DateTimeOffset? AuthorizationValidUntil);

public sealed class SearchPatientQueryHandler : IQueryHandler<SearchPatientQuery, PatientSearchResultDto>
{
    private readonly IIamClient _iamClient;
    private readonly IConsentClient _consentClient;
    private readonly ILogger<SearchPatientQueryHandler> _logger;

    public SearchPatientQueryHandler(
        IIamClient iamClient,
        IConsentClient consentClient,
        ILogger<SearchPatientQueryHandler> logger)
    {
        _iamClient = iamClient;
        _consentClient = consentClient;
        _logger = logger;
    }

    public async Task<PatientSearchResultDto> HandleAsync(
        SearchPatientQuery query,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query.DocumentNumber))
        {
            throw new ValidationException(
                "El número de documento es obligatorio.",
                new Dictionary<string, string[]> { ["documentNumber"] = ["El número de documento es obligatorio."] });
        }

        var trimmedNumber = query.DocumentNumber.Trim();
        var user = await _iamClient.FindPatientByDocumentAsync(query.DocumentType, trimmedNumber, cancellationToken);

        if (user is null)
        {
            _logger.LogInformation("Patient search returned no match for actor {ActorId}", query.Actor.ActorId);
            return new PatientSearchResultDto(false, null, null, null, null, false, null, null);
        }

        var patientId = user.PatientId ?? user.UserId;
        var authStatus = !string.IsNullOrWhiteSpace(query.Actor.BearerToken)
            ? await _consentClient.GetPatientAuthorizationStatusAsync(patientId, query.Actor.BearerToken, cancellationToken)
            : new PatientAuthorizationStatusDto(AuthorizationStatus.NONE, null);

        var maskedDocument = MaskDocumentNumber(user.DocumentNumber ?? trimmedNumber);
        var age = CalculateAge(user.BirthDate);

        _logger.LogInformation(
            "Patient search resolved patient {PatientId} (hasAccount={HasAccount}, auth={AuthStatus}) for actor {ActorId}",
            patientId,
            user.HasAccount,
            authStatus.Status,
            query.Actor.ActorId);

        return new PatientSearchResultDto(
            Found: true,
            PatientId: patientId,
            FullName: user.FullName,
            MaskedDocument: maskedDocument,
            Age: age,
            HasAccount: user.HasAccount,
            Authorization: authStatus.Status,
            AuthorizationValidUntil: authStatus.ValidUntil);
    }

    public static string MaskDocumentNumber(string documentNumber)
    {
        if (string.IsNullOrWhiteSpace(documentNumber))
        {
            return "****";
        }

        var clean = documentNumber.Trim();
        if (clean.Length <= 4)
        {
            return new string('*', clean.Length);
        }

        return string.Concat(new string('*', clean.Length - 4), clean[^4..]);
    }

    public static int? CalculateAge(DateOnly? birthDate)
    {
        if (!birthDate.HasValue)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - birthDate.Value.Year;
        if (birthDate.Value > today.AddYears(-age))
        {
            age--;
        }

        return Math.Max(0, age);
    }
}
