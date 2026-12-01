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
public sealed class ProvenanceAndEvidenceEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public ProvenanceAndEvidenceEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnProvenanceDetail_When_ProfessionalRequestsConditionProvenance()
    {
        var patientId = Guid.NewGuid();
        var conditionId = Guid.NewGuid();
        var source = new ClinicalSource("fuente-a", Guid.NewGuid().ToString(), "C.S. Santa Rosa", DateTimeOffset.UtcNow, "Dr. Luis Mendoza", ValidationStatus.VALIDATED);

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.ClinicalSummaryViews.Add(new ClinicalSummaryView
            {
                PatientId = patientId,
                CoverageStatus = CoverageStatus.COMPLETE,
                ConditionsJson = JsonSerializer.Serialize(new[]
                {
                    new ConditionItem(conditionId, source, "Diabetes Mellitus tipo 2", "E11", "ACTIVE", new DateOnly(2024, 1, 10), "2", DateTimeOffset.UtcNow)
                }, JsonOptions)
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.CONDITIONS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/clinical-records/{conditionId}/provenance");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await response.Content.ReadFromJsonAsync<ProvenanceDetailResource>(JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal("Condition", detail!.ResourceType);
        Assert.Equal("C.S. Santa Rosa", detail.Provenance.EstablishmentName);
        Assert.Equal("Dr. Luis Mendoza", detail.Provenance.Author);
        Assert.Equal(ValidationStatus.VALIDATED, detail.Provenance.ValidationStatus);
    }

    [Fact]
    public async Task Should_ReturnClinicalEvidence_When_ServiceRoleCallsInternalEndpoint()
    {
        var patientId = Guid.NewGuid();
        var obsId = Guid.NewGuid();

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.ObservationPoints.Add(new ObservationPoint
            {
                RecordId = obsId,
                PatientId = patientId,
                Code = "2345-7",
                Display = "Glucosa",
                Value = 420m,
                Unit = "mg/dL",
                EffectiveAt = DateTimeOffset.UtcNow,
                SourceId = "fuente-b",
                EstablishmentName = "Hospital Regional",
                ValidationStatus = ValidationStatus.VALIDATED
            });
            await db.SaveChangesAsync();
        }

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "SERVICE");
        var response = await client.GetAsync($"/internal/v1/patients/{patientId}/clinical-evidence?resourceIds={obsId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var evidence = await response.Content.ReadFromJsonAsync<List<ClinicalEvidenceItemResource>>(JsonOptions);
        Assert.NotNull(evidence);
        Assert.Single(evidence!);
        Assert.Equal("Observation", evidence![0].ResourceType);
        Assert.Contains("420", evidence[0].Value);
    }
}
