using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Queries;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Handlers;

public sealed class DocumentQueryHandlerTests
{
    [Fact]
    public async Task Should_ReturnPdfAndAuditAccess_When_DocumentsScopeIsGranted()
    {
        var patientId = Guid.NewGuid();
        var docId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var auth = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        var accessGuard = new Mock<IClinicalAccessGuard>();
        var docRepo = new Mock<IDocumentRepository>();
        var integrationClient = new Mock<IIntegrationClient>();

        accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.DOCUMENTS, It.IsAny<CancellationToken>())).ReturnsAsync(auth);
        docRepo.Setup(x => x.FindByIdAsync(patientId, docId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentView
            {
                DocumentId = docId,
                PatientId = patientId,
                Type = ClinicalDocumentType.DISCHARGE_SUMMARY,
                Title = "Epicrisis Hospital Regional",
                ContentType = "application/pdf",
                ContentAvailable = true
            });
        integrationClient.Setup(x => x.GetDocumentContentAsync(docId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocumentContentDto("%PDF-1.4"u8.ToArray(), "application/pdf"));

        var handler = new GetDocumentContentQueryHandler(accessGuard.Object, docRepo.Object, integrationClient.Object);
        var result = await handler.HandleAsync(new GetDocumentContentQuery(actor, patientId, docId));

        Assert.Equal("application/pdf", result.ContentType);
        Assert.NotEmpty(result.Content);
        accessGuard.Verify(
            x => x.RecordConfirmedAccessAsync(actor, patientId, ClinicalCategory.DOCUMENTS, auth, It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Should_ThrowForbidden_When_DocumentsScopeIsDenied()
    {
        var patientId = Guid.NewGuid();
        var docId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());

        var accessGuard = new Mock<IClinicalAccessGuard>();
        accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.DOCUMENTS, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenAccessException("Fuera de alcance", "OUT_OF_SCOPE"));

        var handler = new GetDocumentContentQueryHandler(
            accessGuard.Object,
            new Mock<IDocumentRepository>().Object,
            new Mock<IIntegrationClient>().Object);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            handler.HandleAsync(new GetDocumentContentQuery(actor, patientId, docId)));
    }
}
