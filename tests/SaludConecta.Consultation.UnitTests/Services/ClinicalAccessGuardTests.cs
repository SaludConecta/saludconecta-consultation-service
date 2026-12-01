using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Enums;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Services;

public sealed class ClinicalAccessGuardTests
{
    private readonly Mock<IConsentClient> _consentClient = new();
    private readonly ClinicalAccessGuard _guard;

    public ClinicalAccessGuardTests()
    {
        _guard = new ClinicalAccessGuard(_consentClient.Object, NullLogger<ClinicalAccessGuard>.Instance);
    }

    [Fact]
    public async Task Should_ThrowForbidden_When_AdminAccessesClinicalData()
    {
        var actor = new ActorContext(Guid.NewGuid(), "ADMIN", null, Guid.NewGuid());
        var patientId = Guid.NewGuid();

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _guard.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.ALLERGIES));

        _consentClient.Verify(
            c => c.CheckAuthorizationAsync(It.IsAny<AuthorizationCheckRequestDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Should_ThrowForbidden_When_PatientAccessesAnotherPatient()
    {
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", Guid.NewGuid(), null);
        var otherPatientId = Guid.NewGuid();

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _guard.EnsureAuthorizedAsync(actor, otherPatientId, ClinicalCategory.ENCOUNTERS));
    }

    [Fact]
    public async Task Should_ThrowForbidden_When_ConsentDeniesAccess()
    {
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var patientId = Guid.NewGuid();

        _consentClient
            .Setup(c => c.CheckAuthorizationAsync(It.IsAny<AuthorizationCheckRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "NO_CONSENT"));

        var ex = await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _guard.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.DOCUMENTS));

        Assert.Equal("NO_CONSENT", ex.DenialReason);
    }

    [Fact]
    public async Task Should_ThrowAuditFailure_When_RecordAccessFails()
    {
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var patientId = Guid.NewGuid();
        var auth = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        _consentClient
            .Setup(c => c.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Consent unavailable"));

        await Assert.ThrowsAsync<AuditFailureException>(() =>
            _guard.RecordConfirmedAccessAsync(actor, patientId, ClinicalCategory.ALLERGIES, auth, "Consulta de alergias"));
    }
}
