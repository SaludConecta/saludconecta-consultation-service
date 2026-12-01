using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Domain.Model.Enums;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class SearchPatientQueryHandlerTests
{
    private readonly Mock<IIamClient> _iamClient = new();
    private readonly Mock<IConsentClient> _consentClient = new();
    private readonly SearchPatientQueryHandler _handler;

    public SearchPatientQueryHandlerTests()
    {
        _handler = new SearchPatientQueryHandler(
            _iamClient.Object,
            _consentClient.Object,
            NullLogger<SearchPatientQueryHandler>.Instance);
    }

    [Fact]
    public async Task Should_ReturnMaskedDocumentAndAuthStatus_When_PatientExists()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid(), "prof-token");

        _iamClient
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "70000001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUserDto(
                Guid.NewGuid(), "PATIENT", "Rosa Huamán", null, patientId,
                DocumentType.DNI, "70000001", new DateOnly(1985, 5, 10), "ACTIVE", true));

        _consentClient
            .Setup(x => x.GetPatientAuthorizationStatusAsync(patientId, "prof-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PatientAuthorizationStatusDto(AuthorizationStatus.AUTHORIZED, DateTimeOffset.UtcNow.AddDays(7)));

        var result = await _handler.HandleAsync(new SearchPatientQuery(actor, DocumentType.DNI, "70000001"));

        Assert.True(result.Found);
        Assert.Equal(patientId, result.PatientId);
        Assert.Equal("Rosa Huamán", result.FullName);
        Assert.Equal("****0001", result.MaskedDocument);
        Assert.True(result.HasAccount);
        Assert.Equal(AuthorizationStatus.AUTHORIZED, result.Authorization);
        Assert.NotNull(result.Age);
        Assert.NotNull(result.AuthorizationValidUntil);
    }

    [Fact]
    public async Task Should_ReturnFoundFalse_When_PatientDoesNotExist()
    {
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid(), "prof-token");
        _iamClient
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "79999999", It.IsAny<CancellationToken>()))
            .ReturnsAsync((InternalUserDto?)null);

        var result = await _handler.HandleAsync(new SearchPatientQuery(actor, DocumentType.DNI, "79999999"));

        Assert.False(result.Found);
        Assert.Null(result.PatientId);
        Assert.Null(result.FullName);
        Assert.Null(result.MaskedDocument);
    }

    [Fact]
    public async Task Should_ReturnHasAccountFalse_When_PatientHasNoAccount()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid(), "prof-token");

        _iamClient
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "70000003", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUserDto(
                patientId, "PATIENT", "Jorge Quispe", null, patientId,
                DocumentType.DNI, "70000003", new DateOnly(1972, 1, 20), "ACTIVE", false));

        _consentClient
            .Setup(x => x.GetPatientAuthorizationStatusAsync(patientId, "prof-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PatientAuthorizationStatusDto(AuthorizationStatus.NONE, null));

        var result = await _handler.HandleAsync(new SearchPatientQuery(actor, DocumentType.DNI, "70000003"));

        Assert.True(result.Found);
        Assert.False(result.HasAccount);
        Assert.Equal("****0003", result.MaskedDocument);
        Assert.Equal(AuthorizationStatus.NONE, result.Authorization);
    }
}
