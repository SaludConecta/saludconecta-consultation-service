using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record PatientSearchResultResource(
    bool Found,
    Guid? PatientId,
    string? FullName,
    string? MaskedDocument,
    int? Age,
    bool HasAccount,
    AuthorizationStatus? Authorization,
    DateTimeOffset? AuthorizationValidUntil);
