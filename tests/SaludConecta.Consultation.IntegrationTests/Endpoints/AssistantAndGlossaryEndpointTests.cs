using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Infrastructure.Persistence;
using SaludConecta.Consultation.IntegrationTests.Infrastructure;
using SaludConecta.Consultation.Interfaces.Resources;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Endpoints;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class AssistantAndGlossaryEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public AssistantAndGlossaryEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnSeededGlossaryTerms_When_SearchingEpicrisis()
    {
        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: Guid.NewGuid());
        var response = await client.GetAsync("/api/v1/glossary?term=epicrisis");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await response.Content.ReadFromJsonAsync<List<GlossaryEntryResource>>(JsonOptions);
        Assert.NotNull(entries);
        Assert.Contains(entries!, e => e.Term.Equals("Epicrisis", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Should_LocateGlucoseAndCiteSource_When_PatientAsksLastGlucoseExam()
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
                Value = 142m,
                Unit = "mg/dL",
                ReferenceLow = 70m,
                ReferenceHigh = 100m,
                EffectiveAt = new DateTimeOffset(2026, 10, 12, 8, 30, 0, TimeSpan.Zero),
                SourceId = "fuente-a",
                EstablishmentName = "C.S. Santa Rosa",
                ValidationStatus = ValidationStatus.VALIDATED
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString()), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: patientId);
        var response = await client.PostAsJsonAsync(
            "/api/v1/clinical-assistant/questions",
            new { question = "¿Cuándo fue mi último examen de glucosa?" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await response.Content.ReadFromJsonAsync<AssistantAnswerResource>(JsonOptions);
        Assert.NotNull(answer);
        Assert.Equal(AssistantAnswerStatus.ANSWERED, answer!.Status);
        Assert.Contains("142", answer.Answer);
        Assert.Contains("12/10/2026", answer.Answer);
        Assert.Contains(answer.Sources, s => s.RecordId == obsId);
    }

    [Fact]
    public async Task Should_ReturnOutOfScopeAndExplainTerm_When_PatientAsksDiagnosticAndGlossaryQuestions()
    {
        var patientId = Guid.NewGuid();
        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PATIENT", patientId: patientId);

        var diagResponse = await client.PostAsJsonAsync(
            "/api/v1/clinical-assistant/questions",
            new { question = "¿Tengo diabetes?" });

        Assert.Equal(HttpStatusCode.OK, diagResponse.StatusCode);
        var diagAnswer = await diagResponse.Content.ReadFromJsonAsync<AssistantAnswerResource>(JsonOptions);
        Assert.Equal(AssistantAnswerStatus.OUT_OF_SCOPE, diagAnswer!.Status);
        Assert.Contains("profesional de salud", diagAnswer.Answer, StringComparison.OrdinalIgnoreCase);

        var termResponse = await client.PostAsJsonAsync(
            "/api/v1/clinical-assistant/questions",
            new { question = "¿Qué significa epicrisis?" });

        Assert.Equal(HttpStatusCode.OK, termResponse.StatusCode);
        var termAnswer = await termResponse.Content.ReadFromJsonAsync<AssistantAnswerResource>(JsonOptions);
        Assert.Equal(AssistantAnswerStatus.ANSWERED, termAnswer!.Status);
        Assert.Contains("alta", termAnswer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Return503ForAssistantWhileHistoryStaysAvailable_When_AIProviderFails()
    {
        var patientId = Guid.NewGuid();
        var failingProvider = new Mock<IClinicalAIProvider>();
        failingProvider
            .Setup(x => x.GenerateAnswerAsync(It.IsAny<ClinicalAIRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceUnavailableException("El asistente de IA no está disponible temporalmente."));

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.ObservationPoints.Add(new ObservationPoint
            {
                RecordId = Guid.NewGuid(),
                PatientId = patientId,
                Code = "2345-7",
                Display = "Glucosa",
                Value = 115m,
                Unit = "mg/dL",
                EffectiveAt = DateTimeOffset.UtcNow,
                SourceId = "fuente-a",
                EstablishmentName = "C.S. Santa Rosa"
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString()), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "OWNER", null, null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        using var customFactory = _fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IClinicalAIProvider>();
                services.AddSingleton(failingProvider.Object);
            });
        });

        var client = customFactory.CreateClient();
        var token = _fixture.TokenGenerator.CreateToken(Guid.NewGuid(), "PATIENT", patientId: patientId);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var aiResponse = await client.PostAsJsonAsync(
            "/api/v1/clinical-assistant/questions",
            new { question = "¿Cuándo fue mi último examen de glucosa?" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, aiResponse.StatusCode);

        var historyResponse = await client.GetAsync($"/api/v1/patients/{patientId}/history");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
    }
}
