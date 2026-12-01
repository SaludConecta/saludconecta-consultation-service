using System.Security.Claims;
using SaludConecta.Consultation.Application.Abstractions;

namespace SaludConecta.Consultation.Interfaces.Security;

public static class ClaimsPrincipalExtensions
{
    public static ActorContext ToActorContext(this ClaimsPrincipal user, HttpRequest request)
    {
        var subClaim = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorId = Guid.TryParse(subClaim, out var parsedActorId) ? parsedActorId : Guid.Empty;
        var role = user.FindFirstValue("role") ?? user.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

        Guid? patientId = Guid.TryParse(user.FindFirstValue("patientId"), out var parsedPatientId)
            ? parsedPatientId
            : null;

        Guid? establishmentId = Guid.TryParse(user.FindFirstValue("establishmentId"), out var parsedEstId)
            ? parsedEstId
            : null;

        string? bearerToken = null;
        var authHeader = request.Headers.Authorization.ToString();
        if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            bearerToken = authHeader["Bearer ".Length..].Trim();
        }

        return new ActorContext(actorId, role, patientId, establishmentId, bearerToken);
    }
}
