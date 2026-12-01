using System.Text.Json;
using System.Text.Json.Serialization;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Domain.Repositories;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class ProvenanceAndEvidenceQueryHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Should_ReturnConditionProvenance_When_Authorized()
    {
        var patientId = Guid.NewGuid();
        var recordId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var auth = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        var accessGuard = new Mock<IClinicalAccessGuard>();
        var summaryRepo = new Mock<IClinicalSummaryRepository>();
        var historyRepo = new Mock<IHistoryRepository>();
        var obsRepo = new Mock<IObservationRepository>();
        var docRepo = new Mock<IDocumentRepository>();

        var source = new ClinicalSource("fuente-a", Guid.NewGuid().ToString(), "C.S. Santa Rosa", DateTimeOffset.UtcNow, null, ValidationStatus.UNKNOWN);
        summaryRepo.Setup(x => x.FindByPatientIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClinicalSummaryView
            {
                PatientId = patientId,
                ConditionsJson = JsonSerializer.Serialize(new[]
                {
                    new ConditionItem(recordId, source, "Diabetes Mellitus tipo 2", "E11", "ACTIVE", new DateOnly(2024, 2, 1), "3", DateTimeOffset.UtcNow)
                }, JsonOptions)
            });

        accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.CONDITIONS, It.IsAny<CancellationToken>())).ReturnsAsync(auth);

        var handler = new GetRecordProvenanceQueryHandler(accessGuard.Object, summaryRepo.Object, historyRepo.Object, obsRepo.Object, docRepo.Object);
        var result = await handler.HandleAsync(new GetRecordProvenanceQuery(actor, patientId, recordId));

        Assert.Equal(recordId, result.RecordId);
        Assert.Equal("Condition", result.ResourceType);
        Assert.Equal("C.S. Santa Rosa", result.Provenance.EstablishmentName);
        Assert.Null(result.Provenance.Author);
        Assert.Equal(ValidationStatus.UNKNOWN, result.Provenance.ValidationStatus);
        Assert.Equal("3", result.SourceVersion);
    }

    [Fact]
    public async Task Should_ThrowNotFound_When_RecordDoesNotExist()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var handler = new GetRecordProvenanceQueryHandler(
            new Mock<IClinicalAccessGuard>().Object,
            new Mock<IClinicalSummaryRepository>().Object,
            new Mock<IHistoryRepository>().Object,
            new Mock<IObservationRepository>().Object,
            new Mock<IDocumentRepository>().Object);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.HandleAsync(new GetRecordProvenanceQuery(actor, patientId, Guid.NewGuid())));
    }
}
