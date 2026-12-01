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

public sealed class ReferenceQueryHandlerTests
{
    [Fact]
    public async Task Should_ThrowNotFoundWithNonAbsenceMessage_When_NoExplicitCounterReferenceLinkExists()
    {
        var patientId = Guid.NewGuid();
        var referenceId = Guid.NewGuid();
        var actor = new ActorContext(Guid.NewGuid(), "PROFESSIONAL", null, Guid.NewGuid());
        var auth = new AuthorizationCheckResponseDto("GRANTED", "CONSENT", Guid.NewGuid().ToString(), null, null, null, null);

        var accessGuard = new Mock<IClinicalAccessGuard>();
        var docRepo = new Mock<IDocumentRepository>();
        var linkRepo = new Mock<IContinuityLinkRepository>();

        accessGuard.Setup(x => x.EnsureAuthorizedAsync(actor, patientId, ClinicalCategory.DOCUMENTS, It.IsAny<CancellationToken>())).ReturnsAsync(auth);
        linkRepo.Setup(x => x.FindByReferenceDocumentIdAsync(patientId, referenceId, It.IsAny<CancellationToken>())).ReturnsAsync((ContinuityLink?)null);

        var handler = new GetCounterReferenceQueryHandler(accessGuard.Object, docRepo.Object, linkRepo.Object);

        var ex = await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.HandleAsync(new GetCounterReferenceQuery(actor, patientId, referenceId)));

        Assert.Contains("no implica que la atención no haya ocurrido", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
