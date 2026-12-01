using System.Text.Json;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;

namespace SaludConecta.Consultation.Application.Abstractions;

public sealed record InternalUserDto(
    Guid UserId,
    string Role,
    string FullName,
    EstablishmentSummaryDto? Establishment,
    Guid? PatientId,
    DocumentType? DocumentType,
    string? DocumentNumber,
    DateOnly? BirthDate,
    string? Status,
    bool HasAccount);

public sealed record EstablishmentSummaryDto(Guid EstablishmentId, string Name);

public interface IIamClient
{
    Task<InternalUserDto?> FindPatientByDocumentAsync(
        DocumentType documentType,
        string documentNumber,
        CancellationToken cancellationToken = default);

    Task<InternalUserDto?> GetUserByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public sealed record AuthorizationCheckRequestDto(
    string ActorId,
    string Role,
    string PatientId,
    ClinicalCategory Category);

public sealed record AuthorizationCheckResponseDto(
    string Decision,
    string? LegalBasis,
    string? ConsentId,
    string? EmergencyAccessId,
    IReadOnlyList<ClinicalCategory>? AllowedCategories,
    DateTimeOffset? ValidUntil,
    string? DenialReason)
{
    public bool IsGranted => string.Equals(Decision, "GRANTED", StringComparison.OrdinalIgnoreCase);
}

public sealed record RecordAccessRequestDto(
    string ActorId,
    string Role,
    string PatientId,
    ClinicalCategory Category,
    string ResourceDescription,
    IReadOnlyList<string>? ResourceIds,
    string LegalBasis,
    string? ConsentId,
    string? EmergencyAccessId);

public sealed record RecordAccessResponseDto(string RecordId);

public sealed record PatientAuthorizationStatusDto(
    AuthorizationStatus Status,
    DateTimeOffset? ValidUntil);

public interface IConsentClient
{
    Task<AuthorizationCheckResponseDto> CheckAuthorizationAsync(
        AuthorizationCheckRequestDto request,
        CancellationToken cancellationToken = default);

    Task<RecordAccessResponseDto> RecordAccessAsync(
        RecordAccessRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PatientAuthorizationStatusDto> GetPatientAuthorizationStatusAsync(
        Guid patientId,
        string professionalBearerToken,
        CancellationToken cancellationToken = default);
}

public sealed record IntegratedSourceKeyDto(string SourceId, string FhirId, string VersionId);

public sealed record IntegratedResourceDto(
    Guid ResourceId,
    string ResourceType,
    IntegratedSourceKeyDto SourceKey,
    ClinicalSource Provenance,
    JsonElement Content,
    string ContentHash,
    DateTimeOffset? IntegratedAt);

public sealed record DocumentContentDto(byte[] Content, string ContentType);

public interface IIntegrationClient
{
    Task<IReadOnlyList<IntegratedResourceDto>> GetIntegratedResourcesAsync(
        Guid patientId,
        string? resourceType = null,
        DateTimeOffset? updatedSince = null,
        CancellationToken cancellationToken = default);

    Task<DocumentContentDto?> GetDocumentContentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);
}

public sealed record ClinicalAIRequest(
    string SanitizedQuestion,
    string SanitizedClinicalContext,
    string? GlossaryContext,
    QuestionIntent Intent);

public sealed record ClinicalAIResponse(
    string Answer,
    decimal EstimatedCostUsd);

public interface IClinicalAIProvider
{
    Task<ClinicalAIResponse> GenerateAnswerAsync(
        ClinicalAIRequest request,
        CancellationToken cancellationToken = default);
}
