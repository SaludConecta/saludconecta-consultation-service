using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Infrastructure.Persistence;
using SaludConecta.Consultation.IntegrationTests.Infrastructure;
using SaludConecta.Consultation.Interfaces.Resources;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Endpoints;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class HistoryEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public HistoryEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnHistoryOrderedNewestFirst_When_PatientConsultsOwnHistory()
    {
        var patientId = Guid.NewGuid();
        var estA = Guid.NewGuid();
        var estB = Guid.NewGuid();

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.HistoryEntries.AddRange(
                new HistoryEntry
                {
                    RecordId = Guid.NewGuid(),
                    PatientId = patientId,
                    OccurredAt = new DateTimeOffset(2026, 9, 10, 10, 0, 0, TimeSpan.Zero),
                    Type = EncounterType.OUTPATIENT,
                    EstablishmentId = estA,
                    EstablishmentName = "C.S. Santa Rosa",
                    Reason = "Control de glucosa",
                    Practitioner = "Dr. Luis Mendoza",
                    SourceId = "fuente-a",
                    ValidationStatus = ValidationStatus.VALIDATED
                },
                new HistoryEntry
                {
                    RecordId = Guid.NewGuid(),
                    PatientId = patientId,
                    OccurredAt = new DateTimeOffset(2026, 10, 15, 14, 0, 0, TimeSpan.Zero),
                    Type = EncounterType.EMERGENCY,
                    EstablishmentId = estB,
                    EstablishmentName = "Hospital Regional",
                    Reason = "Hiperglucemia",
                    Practitioner = "Dra. Ana Salas",
                    SourceId = "fuente-b",
                    ValidationStatus = ValidationStatus.VALIDATED
                });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.ENCOUNTERS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: patientId);
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<HistoryPageResource>(JsonOptions);
        Assert.NotNull(page);
        Assert.Equal(ClinicalInformationStatus.AVAILABLE, page!.Status);
        Assert.Equal(2, page.Total);
        Assert.Equal("Hospital Regional", page.Items[0].Establishment.Name);
        Assert.Equal("C.S. Santa Rosa", page.Items[1].Establishment.Name);
    }

    [Fact]
    public async Task Should_ReturnForbidden_When_PatientConsultsAnotherPatientsHistory()
    {
        var rosaId = Guid.NewGuid();
        var pedroId = Guid.NewGuid();

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: rosaId);
        var response = await client.GetAsync($"/api/v1/patients/{pedroId}/history");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
