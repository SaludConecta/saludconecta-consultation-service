using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class GetPatientHistoryQueryHandlerTests
{
    private readonly Mock<IClinicalAccessGuard> _accessGuard = new();
    private readonly Mock<IHistoryRepository> _historyRepository = new();
    private readonly GetPatientHistoryQueryHandler _handler;

    public GetPatientHistoryQueryHandlerTests()
    {
        _handler = new GetPatientHistoryQueryHandler(_accessGuard.Object, _historyRepository.Object);
    }

    [Fact]
    public async Task Should_ReturnChronologicalHistoryAndAuditAccess_When_Authorized()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", patientId, null);
        var auth = new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null);

        var recent = new HistoryEntry
        {
            RecordId = Guid.NewGuid(),
            PatientId = patientId,
            OccurredAt = DateTimeOffset.UtcNow,
            Type = EncounterType.OUTPATIENT,
            EstablishmentId = Guid.NewGuid(),
            EstablishmentName = "Hospital Regional",
            SourceId = "fuente-b"
        };

        var older = new HistoryEntry
        {
            RecordId = Guid.NewGuid(),
            PatientId = patientId,
            OccurredAt = DateTimeOffset.UtcNow.AddDays(-15),
            Type = EncounterType.OUTPATIENT,
            EstablishmentId = Guid.NewGuid(),
            EstablishmentName = "C.S. Santa Rosa",
            SourceId = "fuente-a"
        };

        _accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.ENCOUNTERS, It.IsAny<CancellationToken>())).ReturnsAsync(auth);
        _historyRepository.Setup(x => x.SearchAsync(patientId, null, null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(([recent, older], 2));

        var result = await _handler.HandleAsync(new GetPatientHistoryQuery(actor, patientId, null, null, null));

        Assert.Equal(ClinicalInformationStatus.AVAILABLE, result.Status);
        Assert.Equal(2, result.Total);
        Assert.Equal("Hospital Regional", result.Items[0].EstablishmentName);
        Assert.Equal("C.S. Santa Rosa", result.Items[1].EstablishmentName);

        _accessGuard.Verify(
            x => x.RecordConfirmedAccessAsync(actor, patientId, ClinicalCategory.ENCOUNTERS, auth, It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
