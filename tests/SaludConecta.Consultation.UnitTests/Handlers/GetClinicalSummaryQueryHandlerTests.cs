using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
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

public sealed class GetClinicalSummaryQueryHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly Mock<IClinicalAccessGuard> _accessGuard = new();
    private readonly Mock<IClinicalSummaryRepository> _summaryRepository = new();
    private readonly GetClinicalSummaryQueryHandler _handler;

    public GetClinicalSummaryQueryHandlerTests()
    {
        _handler = new GetClinicalSummaryQueryHandler(_accessGuard.Object, _summaryRepository.Object);
    }

    [Fact]
    public async Task Should_ReturnAuthorizedCategoriesAndMarkUnauthorizedOnes_When_ScopeIsPartial()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var granted = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);
        var denied = new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "OUT_OF_SCOPE");

        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, ClinicalCategory.ALLERGIES, It.IsAny<CancellationToken>())).ReturnsAsync(granted);
        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, ClinicalCategory.MEDICATIONS, It.IsAny<CancellationToken>())).ReturnsAsync(granted);
        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, ClinicalCategory.CONDITIONS, It.IsAny<CancellationToken>())).ReturnsAsync(denied);
        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, ClinicalCategory.OBSERVATIONS, It.IsAny<CancellationToken>())).ReturnsAsync(denied);

        var source = new ClinicalSource("fuente-a", Guid.NewGuid().ToString(), "C.S. Santa Rosa", DateTimeOffset.UtcNow, "Dr. Mendoza", ValidationStatus.VALIDATED);
        var summaryView = new ClinicalSummaryView
        {
            PatientId = patientId,
            CoverageStatus = CoverageStatus.COMPLETE,
            LastUpdatedAt = DateTimeOffset.UtcNow,
            SourcesJson = JsonSerializer.Serialize(new[] { new SourceCoverageEntry("fuente-a", "C.S. Santa Rosa", SourceStatus.RESPONDED, DateTimeOffset.UtcNow) }, JsonOptions),
            AllergiesJson = JsonSerializer.Serialize(new[] { new AllergyItem(Guid.NewGuid(), source, "Penicilina", "PEN", "HIGH", "Urticaria", DateTimeOffset.UtcNow, "1", DateTimeOffset.UtcNow) }, JsonOptions),
            MedicationsJson = JsonSerializer.Serialize(new[] { new MedicationItem(Guid.NewGuid(), source, "Metformina 850mg", "MET", "1 c/12h", "ACTIVE", new DateOnly(2026, 1, 1), "1", DateTimeOffset.UtcNow) }, JsonOptions),
            ConditionsJson = JsonSerializer.Serialize(new[] { new ConditionItem(Guid.NewGuid(), source, "Diabetes Mellitus tipo 2", "E11", "ACTIVE", new DateOnly(2024, 1, 1), "1", DateTimeOffset.UtcNow) }, JsonOptions),
            LatestObservationsJson = "[]"
        };

        _summaryRepository.Setup(x => x.FindByPatientIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(summaryView);

        var result = await _handler.HandleAsync(new GetClinicalSummaryQuery(actor, patientId));

        Assert.Equal(ClinicalInformationStatus.AVAILABLE, result.Allergies.Status);
        Assert.Single(result.Allergies.Items);
        Assert.Equal(ClinicalInformationStatus.AVAILABLE, result.Medications.Status);
        Assert.Single(result.Medications.Items);
        Assert.Equal(ClinicalInformationStatus.NOT_AUTHORIZED, result.Conditions.Status);
        Assert.Empty(result.Conditions.Items);
        Assert.Equal(ClinicalInformationStatus.NOT_AUTHORIZED, result.LatestObservations.Status);
        Assert.Empty(result.LatestObservations.Items);

        _accessGuard.Verify(
            x => x.RecordConfirmedAccessAsync(actor, patientId, ClinicalCategory.ALLERGIES, granted, It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _accessGuard.Verify(
            x => x.RecordConfirmedAccessAsync(actor, patientId, ClinicalCategory.MEDICATIONS, granted, It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Should_ReturnNotAvailable_When_AuthorizedCategoryHasNoData()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var granted = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, It.IsAny<ClinicalCategory>(), It.IsAny<CancellationToken>())).ReturnsAsync(granted);
        _summaryRepository.Setup(x => x.FindByPatientIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync((ClinicalSummaryView?)null);

        var result = await _handler.HandleAsync(new GetClinicalSummaryQuery(actor, patientId));

        Assert.Equal(ClinicalInformationStatus.NOT_AVAILABLE, result.Allergies.Status);
        Assert.Empty(result.Allergies.Items);
        Assert.Equal(CoverageStatus.NONE, result.Coverage.Status);
    }

    [Fact]
    public async Task Should_ThrowForbidden_When_NoCategoryIsAuthorized()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var denied = new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "NO_CONSENT");

        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, It.IsAny<ClinicalCategory>(), It.IsAny<CancellationToken>())).ReturnsAsync(denied);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            _handler.HandleAsync(new GetClinicalSummaryQuery(actor, patientId)));
    }
}

public sealed class IntegrationEventProcessorTests
{
    [Fact]
    public async Task Should_ProjectResourcesAndEnqueueOutboxEvent_When_ResourcesIntegrated()
    {
        var patientId = Guid.NewGuid();
        var allergyId = Guid.NewGuid();
        var integrationClient = new Mock<IIntegrationClient>();
        var summaryRepo = new Mock<IClinicalSummaryRepository>();
        var historyRepo = new Mock<IHistoryRepository>();
        var obsRepo = new Mock<IObservationRepository>();
        var docRepo = new Mock<IDocumentRepository>();
        var linkRepo = new Mock<IContinuityLinkRepository>();
        var outboxRepo = new Mock<IOutboxRepository>();

        var contentJson = JsonDocument.Parse("""{"substance":"Penicilina","code":"PEN","criticality":"HIGH"}""").RootElement;
        integrationClient
            .Setup(x => x.GetIntegratedResourcesAsync(patientId, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new IntegratedResourceDto(
                    allergyId,
                    "AllergyIntolerance",
                    new IntegratedSourceKeyDto("fuente-a", "alg-1", "1"),
                    new ClinicalSource("fuente-a", Guid.NewGuid().ToString(), "C.S. Santa Rosa", DateTimeOffset.UtcNow, "Dr. Mendoza", ValidationStatus.VALIDATED),
                    contentJson,
                    "sha256:abc",
                    DateTimeOffset.UtcNow)
            ]);

        var processor = new IntegrationEventProcessor(
            integrationClient.Object,
            summaryRepo.Object,
            historyRepo.Object,
            obsRepo.Object,
            docRepo.Object,
            linkRepo.Object,
            outboxRepo.Object,
            NullLogger<IntegrationEventProcessor>.Instance);

        var payload = JsonSerializer.Serialize(new { patientId, runId = Guid.NewGuid(), coverage = "COMPLETE" });
        await processor.ProcessAsync("ResourcesIntegratedEvent", payload, "corr-1");

        summaryRepo.Verify(x => x.UpsertAsync(It.Is<ClinicalSummaryView>(v => v.PatientId == patientId && v.CoverageStatus == CoverageStatus.COMPLETE), It.IsAny<CancellationToken>()), Times.Once);
        outboxRepo.Verify(x => x.AddAsync(It.Is<OutboxMessage>(m => m.EventType == "ClinicalSummaryUpdatedEvent" && m.RoutingKey == "clinical-summary-updated"), It.IsAny<CancellationToken>()), Times.Once);
    }
}
