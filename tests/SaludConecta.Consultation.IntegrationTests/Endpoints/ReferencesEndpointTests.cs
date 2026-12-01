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
public sealed class ReferencesEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public ReferencesEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnReferenceAndLinkedCounterReference_When_ContinuityLinkExists()
    {
        var patientId = Guid.NewGuid();
        var refId = Guid.NewGuid();
        var counterRefId = Guid.NewGuid();
        var originId = Guid.NewGuid();
        var destId = Guid.NewGuid();

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.DocumentViews.AddRange(
                new DocumentView
                {
                    DocumentId = refId,
                    PatientId = patientId,
                    Type = ClinicalDocumentType.REFERRAL,
                    Title = "Hoja de Referencia - Endocrinología",
                    Date = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero),
                    ContentType = "application/pdf",
                    ContentAvailable = true,
                    OriginEstablishmentId = originId,
                    OriginEstablishmentName = "C.S. Santa Rosa",
                    DestinationEstablishmentId = destId,
                    DestinationEstablishmentName = "Hospital Regional",
                    Reason = "Descompensación glucémica",
                    SourceId = "fuente-a",
                    EstablishmentName = "C.S. Santa Rosa",
                    RelatedDocumentId = counterRefId
                },
                new DocumentView
                {
                    DocumentId = counterRefId,
                    PatientId = patientId,
                    Type = ClinicalDocumentType.COUNTER_REFERRAL,
                    Title = "Contrarreferencia - Hospital Regional",
                    Date = new DateTimeOffset(2026, 10, 18, 11, 0, 0, TimeSpan.Zero),
                    ContentType = "application/pdf",
                    ContentAvailable = true,
                    SourceId = "fuente-b",
                    EstablishmentName = "Hospital Regional",
                    RelatedDocumentId = refId
                });
            db.ContinuityLinks.Add(new ContinuityLink
            {
                PatientId = patientId,
                ReferenceDocumentId = refId,
                CounterReferenceDocumentId = counterRefId
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.DOCUMENTS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: originId);

        var refResponse = await client.GetAsync($"/api/v1/patients/{patientId}/references/{refId}");
        Assert.Equal(HttpStatusCode.OK, refResponse.StatusCode);
        var reference = await refResponse.Content.ReadFromJsonAsync<ReferenceResource>(JsonOptions);
        Assert.NotNull(reference);
        Assert.True(reference!.HasCounterReference);
        Assert.Equal("C.S. Santa Rosa", reference.OriginEstablishment.Name);
        Assert.Equal("Hospital Regional", reference.DestinationEstablishment?.Name);
        Assert.Equal("Descompensación glucémica", reference.Reason);

        var counterResponse = await client.GetAsync($"/api/v1/patients/{patientId}/references/{refId}/counter-reference");
        Assert.Equal(HttpStatusCode.OK, counterResponse.StatusCode);
        var counter = await counterResponse.Content.ReadFromJsonAsync<ClinicalDocumentResource>(JsonOptions);
        Assert.NotNull(counter);
        Assert.Equal(counterRefId, counter!.DocumentId);
        Assert.Equal(ClinicalDocumentType.COUNTER_REFERRAL, counter.Type);
    }

    [Fact]
    public async Task Should_ReturnNotFound_When_ReferenceHasNoCounterReferenceLink()
    {
        var patientId = Guid.NewGuid();
        var refId = Guid.NewGuid();

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.DOCUMENTS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/references/{refId}/counter-reference");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
