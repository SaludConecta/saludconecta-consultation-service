using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Infrastructure.Persistence;
using SaludConecta.Consultation.IntegrationTests.Infrastructure;
using SaludConecta.Consultation.Interfaces.Resources;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Endpoints;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class ClinicalSummaryEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public ClinicalSummaryEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnPartialCoverageAndAuthorizedCategories_When_SourceBUnavailable()
    {
        var patientId = Guid.NewGuid();
        var sourceA = new ClinicalSource("fuente-a", Guid.NewGuid().ToString(), "C.S. Santa Rosa", DateTimeOffset.UtcNow, "Dr. Mendoza", ValidationStatus.VALIDATED);

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.ClinicalSummaryViews.Add(new ClinicalSummaryView
            {
                PatientId = patientId,
                CoverageStatus = CoverageStatus.PARTIAL,
                LastUpdatedAt = DateTimeOffset.UtcNow,
                SourcesJson = JsonSerializer.Serialize(new[]
                {
                    new SourceCoverageEntry("fuente-a", "C.S. Santa Rosa", SourceStatus.RESPONDED, DateTimeOffset.UtcNow),
                    new SourceCoverageEntry("fuente-b", "Hospital Regional", SourceStatus.UNAVAILABLE, DateTimeOffset.UtcNow)
                }, JsonOptions),
                AllergiesJson = JsonSerializer.Serialize(new[]
                {
                    new AllergyItem(Guid.NewGuid(), sourceA, "Penicilina", "PEN", "HIGH", "Rash", DateTimeOffset.UtcNow, "1", DateTimeOffset.UtcNow)
                }, JsonOptions),
                ConditionsJson = "[]",
                MedicationsJson = "[]",
                LatestObservationsJson = "[]"
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString()), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AuthorizationCheckRequestDto req, CancellationToken _) =>
                req.Category is ClinicalCategory.ALLERGIES or ClinicalCategory.MEDICATIONS
                    ? new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null)
                    : new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "OUT_OF_SCOPE"));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<ClinicalSummaryResource>(JsonOptions);
        Assert.NotNull(summary);
        Assert.Equal(CoverageStatus.PARTIAL, summary!.Coverage.Status);
        Assert.Contains(summary.Coverage.Sources, s => s.SourceId == "fuente-b" && s.Status == SourceStatus.UNAVAILABLE);
        Assert.Equal(ClinicalInformationStatus.PARTIAL, summary.Allergies.Status);
        Assert.Single(summary.Allergies.Items);
        Assert.Equal(ClinicalInformationStatus.NOT_AVAILABLE, summary.Medications.Status);
        Assert.Equal(ClinicalInformationStatus.NOT_AUTHORIZED, summary.Conditions.Status);
        Assert.Equal(ClinicalInformationStatus.NOT_AUTHORIZED, summary.LatestObservations.Status);
    }

    [Fact]
    public async Task Should_ReturnForbidden_When_ProfessionalHasNoConsent()
    {
        var patientId = Guid.NewGuid();
        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString()), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "NO_CONSENT"));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/summary");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
