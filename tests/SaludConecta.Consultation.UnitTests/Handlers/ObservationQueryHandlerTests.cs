using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class ObservationQueryHandlerTests
{
    [Fact]
    public async Task Should_NotMixDifferentUnitsInSeries_When_ObservationsHaveMixedUnits()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var auth = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        var accessGuard = new Mock<IClinicalAccessGuard>();
        var obsRepo = new Mock<IObservationRepository>();

        accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.OBSERVATIONS, It.IsAny<CancellationToken>())).ReturnsAsync(auth);
        obsRepo.Setup(x => x.FindSeriesAsync(patientId, "2345-7", It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ObservationPoint { RecordId = Guid.NewGuid(), PatientId = patientId, Code = "2345-7", Display = "Glucosa", Value = 6.1m, Unit = "mmol/L", EffectiveAt = DateTimeOffset.UtcNow.AddDays(-90), SourceId = "fuente-a", EstablishmentName = "C.S. Santa Rosa" },
                new ObservationPoint { RecordId = Guid.NewGuid(), PatientId = patientId, Code = "2345-7", Display = "Glucosa", Value = 110m, Unit = "mg/dL", ReferenceLow = 70m, ReferenceHigh = 100m, EffectiveAt = DateTimeOffset.UtcNow.AddDays(-60), SourceId = "fuente-a", EstablishmentName = "C.S. Santa Rosa" },
                new ObservationPoint { RecordId = Guid.NewGuid(), PatientId = patientId, Code = "2345-7", Display = "Glucosa", Value = 135m, Unit = "mg/dL", ReferenceLow = 70m, ReferenceHigh = 100m, EffectiveAt = DateTimeOffset.UtcNow.AddDays(-30), SourceId = "fuente-b", EstablishmentName = "Hospital Regional" }
            ]);

        var handler = new GetObservationSeriesQueryHandler(accessGuard.Object, obsRepo.Object);
        var series = await handler.HandleAsync(new GetObservationSeriesQuery(actor, patientId, "2345-7"));

        Assert.Equal("mg/dL", series.Unit);
        Assert.Equal(2, series.Points.Count);
        Assert.Equal(110m, series.Points[0].Value);
        Assert.Equal(135m, series.Points[1].Value);
    }
}
