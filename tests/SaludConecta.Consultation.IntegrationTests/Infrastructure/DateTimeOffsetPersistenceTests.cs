using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Infrastructure.Persistence;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Infrastructure;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class DateTimeOffsetPersistenceTests
{
    private readonly ConsultationApiFixture _fixture;

    public DateTimeOffsetPersistenceTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_PersistAsUtc_When_DateTimeOffsetHasNonUtcOffset()
    {
        var limaOffset = TimeSpan.FromHours(-5);
        var effectiveAt = new DateTimeOffset(2026, 3, 10, 9, 0, 0, limaOffset);
        var recordedAt = new DateTimeOffset(2026, 3, 10, 9, 30, 0, limaOffset);
        var recordId = Guid.NewGuid();

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.ObservationPoints.Add(new ObservationPoint
            {
                RecordId = recordId,
                PatientId = Guid.NewGuid(),
                Code = "2345-7",
                Display = "Glucosa",
                Value = 105m,
                Unit = "mg/dL",
                EffectiveAt = effectiveAt,
                RecordedAt = recordedAt,
                IntegratedAt = new DateTimeOffset(2026, 3, 10, 10, 0, 0, limaOffset),
                SourceId = "fuente-a",
                EstablishmentName = "C.S. Ficticio"
            });
            await db.SaveChangesAsync();
        }

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            var stored = await db.ObservationPoints.AsNoTracking().SingleAsync(o => o.RecordId == recordId);

            Assert.Equal(effectiveAt, stored.EffectiveAt);
            Assert.Equal(TimeSpan.Zero, stored.EffectiveAt.Offset);
            Assert.Equal(recordedAt, stored.RecordedAt);
        }
    }
}
