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
public sealed class ObservationsEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public ObservationsEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnFourGlucosePointsInTrendSeries_When_ProfessionalRequestsCode2345_7()
    {
        var patientId = Guid.NewGuid();
        var baseDate = new DateTimeOffset(2026, 7, 1, 8, 0, 0, TimeSpan.Zero);

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            var values = new[] { 105m, 128m, 190m, 420m };
            for (var i = 0; i < values.Length; i++)
            {
                db.ObservationPoints.Add(new ObservationPoint
                {
                    RecordId = Guid.NewGuid(),
                    PatientId = patientId,
                    Code = "2345-7",
                    Display = "Glucosa",
                    Value = values[i],
                    Unit = "mg/dL",
                    ReferenceLow = 70m,
                    ReferenceHigh = 100m,
                    EffectiveAt = baseDate.AddMonths(i),
                    SourceId = i < 2 ? "fuente-a" : "fuente-b",
                    EstablishmentName = i < 2 ? "C.S. Santa Rosa" : "Hospital Regional",
                    ValidationStatus = ValidationStatus.VALIDATED
                });
            }
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.OBSERVATIONS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/observations/series?code=2345-7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var series = await response.Content.ReadFromJsonAsync<ObservationSeriesResource>(JsonOptions);
        Assert.NotNull(series);
        Assert.Equal("2345-7", series!.Code);
        Assert.Equal("mg/dL", series.Unit);
        Assert.Equal(70m, series.ReferenceLow);
        Assert.Equal(100m, series.ReferenceHigh);
        Assert.Equal(4, series.Points.Count);
        Assert.Equal(105m, series.Points[0].Value);
        Assert.Equal(420m, series.Points[3].Value);
    }
}
