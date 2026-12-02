using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Commands;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class AskClinicalAssistantCommandHandlerTests
{
    private readonly Mock<IClinicalAccessGuard> _accessGuard = new();
    private readonly Mock<IClinicalSummaryRepository> _summaryRepo = new();
    private readonly Mock<IObservationRepository> _obsRepo = new();
    private readonly Mock<IHistoryRepository> _historyRepo = new();
    private readonly Mock<IGlossaryRepository> _glossaryRepo = new();
    private readonly Mock<IAssistantUsageRepository> _usageRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IClinicalAIProvider> _aiProvider = new();

    private AskClinicalAssistantCommandHandler CreateHandler(int maxRequests = 1000) => new(
        _accessGuard.Object,
        _summaryRepo.Object,
        _obsRepo.Object,
        _historyRepo.Object,
        _glossaryRepo.Object,
        _usageRepo.Object,
        _unitOfWork.Object,
        _aiProvider.Object,
        new AssistantLimits(0m, maxRequests),
        NullLogger<AskClinicalAssistantCommandHandler>.Instance);

    [Fact]
    public async Task Should_ReturnOutOfScope_When_QuestionIsDiagnostic()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", patientId, null);

        var result = await CreateHandler().HandleAsync(
            new AskClinicalAssistantCommand(actor, "¿Tengo diabetes?", null, null));

        Assert.Equal(AssistantAnswerStatus.OUT_OF_SCOPE, result.Status);
        Assert.Contains("profesional de salud", result.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(result.Sources);
        _aiProvider.Verify(x => x.GenerateAnswerAsync(It.IsAny<ClinicalAIRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Should_ReturnGlossaryDefinition_When_QuestionAsksTermMeaning()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", patientId, null);

        _glossaryRepo.Setup(x => x.FindMatchingTermAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GlossaryEntry
            {
                Term = "Epicrisis",
                NormalizedTerm = "epicrisis",
                Definition = "Resumen médico elaborado al alta de una hospitalización."
            });

        var result = await CreateHandler().HandleAsync(
            new AskClinicalAssistantCommand(actor, "¿Qué significa epicrisis?", null, null));

        Assert.Equal(AssistantAnswerStatus.ANSWERED, result.Status);
        Assert.Contains("Resumen médico", result.Answer);
    }

    [Fact]
    public async Task Should_ReturnInsufficientData_When_RequestedExamDoesNotExist()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", patientId, null);

        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, It.IsAny<ClinicalCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null));
        _obsRepo.Setup(x => x.SearchAsync(patientId, null, null, null, 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(([], 0));

        var result = await CreateHandler().HandleAsync(
            new AskClinicalAssistantCommand(actor, "¿Cuál fue mi último examen de tiroides?", null, null));

        Assert.Equal(AssistantAnswerStatus.INSUFFICIENT_DATA, result.Status);
        _aiProvider.Verify(x => x.GenerateAnswerAsync(It.IsAny<ClinicalAIRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Should_ThrowServiceUnavailable_When_MonthlyCapReached()
    {
        var patientId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PATIENT", patientId, null);

        _accessGuard.Setup(x => x.CheckCategoryAsync(actor, patientId, It.IsAny<ClinicalCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null));
        _obsRepo.Setup(x => x.SearchAsync(patientId, null, null, null, 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(([new ObservationPoint
            {
                RecordId = Guid.NewGuid(),
                PatientId = patientId,
                Code = "2345-7",
                Display = "Glucosa",
                Value = 120m,
                Unit = "mg/dL",
                EffectiveAt = DateTimeOffset.UtcNow,
                EstablishmentName = "C.S. Santa Rosa"
            }], 1));
        _usageRepo.Setup(x => x.GetMonthlyTotalRequestsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(100);

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() =>
            CreateHandler(maxRequests: 100).HandleAsync(
                new AskClinicalAssistantCommand(actor, "¿Cuándo fue mi último examen de glucosa?", null, null)));
    }

    [Fact]
    public void Should_StripDniEmailAndUuids_When_SanitizingPii()
    {
        var raw = "DNI 70000001 correo rosa@demo.saludconecta.pe id 12345678-1234-1234-1234-1234567890ab glucosa 110";
        var sanitized = AskClinicalAssistantCommandHandler.SanitizePii(raw);

        Assert.DoesNotContain("70000001", sanitized);
        Assert.DoesNotContain("rosa@demo.saludconecta.pe", sanitized);
        Assert.DoesNotContain("12345678-1234-1234-1234-1234567890ab", sanitized);
        Assert.Contains("glucosa 110", sanitized);
    }
}
