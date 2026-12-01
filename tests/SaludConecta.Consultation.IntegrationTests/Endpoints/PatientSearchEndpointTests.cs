using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.IntegrationTests.Infrastructure;
using SaludConecta.Consultation.Interfaces.Resources;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Endpoints;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class PatientSearchEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public PatientSearchEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnPatientMinimalData_When_ProfessionalSearchesExistingPatient()
    {
        var patientId = Guid.NewGuid();
        _fixture.IamClientMock
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "70000001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUserDto(
                Guid.NewGuid(), "PATIENT", "Rosa Huamán", null, patientId,
                DocumentType.DNI, "70000001", new DateOnly(1985, 5, 10), "ACTIVE", true));

        _fixture.ConsentClientMock
            .Setup(x => x.GetPatientAuthorizationStatusAsync(patientId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PatientAuthorizationStatusDto(AuthorizationStatus.AUTHORIZED, DateTimeOffset.UtcNow.AddDays(5)));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync("/api/v1/patients/search?documentType=DNI&documentNumber=70000001");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<PatientSearchResultResource>(JsonOptions);
        Assert.NotNull(payload);
        Assert.True(payload!.Found);
        Assert.Equal("Rosa Huamán", payload.FullName);
        Assert.Equal("****0001", payload.MaskedDocument);
        Assert.True(payload.HasAccount);
        Assert.Equal(AuthorizationStatus.AUTHORIZED, payload.Authorization);
    }

    [Fact]
    public async Task Should_ReturnFoundFalse_When_DocumentNotFound()
    {
        _fixture.IamClientMock
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "79999999", It.IsAny<CancellationToken>()))
            .ReturnsAsync((InternalUserDto?)null);

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync("/api/v1/patients/search?documentType=DNI&documentNumber=79999999");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<PatientSearchResultResource>(JsonOptions);
        Assert.NotNull(payload);
        Assert.False(payload!.Found);
    }

    [Fact]
    public async Task Should_ReturnHasAccountFalse_When_PatientHasNoAccount()
    {
        var patientId = Guid.NewGuid();
        _fixture.IamClientMock
            .Setup(x => x.FindPatientByDocumentAsync(DocumentType.DNI, "70000003", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUserDto(
                patientId, "PATIENT", "Jorge Quispe", null, patientId,
                DocumentType.DNI, "70000003", new DateOnly(1972, 1, 20), "ACTIVE", false));

        _fixture.ConsentClientMock
            .Setup(x => x.GetPatientAuthorizationStatusAsync(patientId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PatientAuthorizationStatusDto(AuthorizationStatus.NONE, null));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync("/api/v1/patients/search?documentType=DNI&documentNumber=70000003");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<PatientSearchResultResource>(JsonOptions);
        Assert.NotNull(payload);
        Assert.True(payload!.Found);
        Assert.False(payload.HasAccount);
        Assert.Equal("****0003", payload.MaskedDocument);
    }

    [Fact]
    public async Task Should_ReturnForbidden_When_PatientCallsSearch()
    {
        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: Guid.NewGuid());
        var response = await client.GetAsync("/api/v1/patients/search?documentType=DNI&documentNumber=70000001");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
