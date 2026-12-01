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
public sealed class DocumentsEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConsultationApiFixture _fixture;

    public DocumentsEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnDischargeSummaryPdfAndMetadata_When_DocumentsScopeGranted()
    {
        var patientId = Guid.NewGuid();
        var docId = Guid.NewGuid();

        using (var scope = _fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
            db.DocumentViews.Add(new DocumentView
            {
                DocumentId = docId,
                PatientId = patientId,
                Type = ClinicalDocumentType.DISCHARGE_SUMMARY,
                Title = "Epicrisis - Hospital Regional",
                Date = new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero),
                ContentType = "application/pdf",
                ContentAvailable = true,
                SourceId = "fuente-b",
                EstablishmentName = "Hospital Regional",
                Author = "Dra. Ana Salas",
                ValidationStatus = ValidationStatus.VALIDATED
            });
            await db.SaveChangesAsync();
        }

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.DOCUMENTS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null));

        _fixture.ConsentClientMock
            .Setup(x => x.RecordAccessAsync(It.IsAny<RecordAccessRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordAccessResponseDto(Guid.NewGuid().ToString()));

        _fixture.IntegrationClientMock
            .Setup(x => x.GetDocumentContentAsync(docId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentContentDto("%PDF-1.4 fake-epicrisis"u8.ToArray(), "application/pdf"));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());

        var metaResponse = await client.GetAsync($"/api/v1/patients/{patientId}/documents/{docId}");
        Assert.Equal(HttpStatusCode.OK, metaResponse.StatusCode);
        var meta = await metaResponse.Content.ReadFromJsonAsync<ClinicalDocumentResource>(JsonOptions);
        Assert.NotNull(meta);
        Assert.Equal(ClinicalDocumentType.DISCHARGE_SUMMARY, meta!.Type);
        Assert.Equal("Hospital Regional", meta.Provenance.EstablishmentName);

        var contentResponse = await client.GetAsync($"/api/v1/patients/{patientId}/documents/{docId}/content");
        Assert.Equal(HttpStatusCode.OK, contentResponse.StatusCode);
        Assert.Equal("application/pdf", contentResponse.Content.Headers.ContentType?.MediaType);
        var bytes = await contentResponse.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public async Task Should_ReturnForbidden_When_ConsentDoesNotIncludeDocuments()
    {
        var patientId = Guid.NewGuid();
        var docId = Guid.NewGuid();

        _fixture.ConsentClientMock
            .Setup(x => x.CheckAuthorizationAsync(It.Is<AuthorizationCheckRequestDto>(r => r.PatientId == patientId.ToString() && r.Category == ClinicalCategory.DOCUMENTS), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "OUT_OF_SCOPE"));

        var client = _fixture.CreateAuthenticatedClient(Guid.NewGuid(), "PROFESSIONAL", establishmentId: Guid.NewGuid());
        var response = await client.GetAsync($"/api/v1/patients/{patientId}/documents/{docId}/content");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
