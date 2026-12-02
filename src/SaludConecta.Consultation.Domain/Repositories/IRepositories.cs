using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Domain.Repositories;

public interface IClinicalSummaryRepository
{
    Task<ClinicalSummaryView?> FindByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default);
    Task UpsertAsync(ClinicalSummaryView summaryView, CancellationToken cancellationToken = default);
}

public interface IHistoryRepository
{
    Task<(IReadOnlyList<HistoryEntry> Items, int Total)> SearchAsync(
        Guid patientId,
        DateOnly? from,
        DateOnly? to,
        Guid? establishmentId,
        int page,
        int size,
        CancellationToken cancellationToken = default);

    Task<HistoryEntry?> FindByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HistoryEntry>> FindByRecordIdsAsync(Guid patientId, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default);
    Task UpsertAsync(HistoryEntry entry, CancellationToken cancellationToken = default);
    Task RemoveByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default);
}

public interface IObservationRepository
{
    Task<(IReadOnlyList<ObservationPoint> Items, int Total)> SearchAsync(
        Guid patientId,
        string? code,
        DateOnly? from,
        DateOnly? to,
        int page,
        int size,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ObservationPoint>> FindSeriesAsync(
        Guid patientId,
        string code,
        CancellationToken cancellationToken = default);

    Task<ObservationPoint?> FindByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ObservationPoint>> FindByRecordIdsAsync(Guid patientId, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default);
    Task UpsertAsync(ObservationPoint point, CancellationToken cancellationToken = default);
    Task RemoveByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default);
}

public interface IDocumentRepository
{
    Task<(IReadOnlyList<DocumentView> Items, int Total)> SearchAsync(
        Guid patientId,
        ClinicalDocumentType? type,
        int page,
        int size,
        CancellationToken cancellationToken = default);

    Task<DocumentView?> FindByIdAsync(Guid patientId, Guid documentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DocumentView>> FindByIdsAsync(Guid patientId, IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DocumentView>> FindReferencesByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default);
    Task UpsertAsync(DocumentView documentView, CancellationToken cancellationToken = default);
    Task RemoveByIdAsync(Guid patientId, Guid documentId, CancellationToken cancellationToken = default);
}

public interface IContinuityLinkRepository
{
    Task<ContinuityLink?> FindByReferenceDocumentIdAsync(Guid patientId, Guid referenceDocumentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContinuityLink>> FindByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default);
    Task UpsertAsync(ContinuityLink link, CancellationToken cancellationToken = default);
}

public interface IGlossaryRepository
{
    Task<IReadOnlyList<GlossaryEntry>> SearchAsync(string? term, CancellationToken cancellationToken = default);
    Task<GlossaryEntry?> FindMatchingTermAsync(string normalizedQuestion, CancellationToken cancellationToken = default);
}

public interface IAssistantUsageRepository
{
    Task<decimal> GetMonthlyTotalCostAsync(string yearMonth, CancellationToken cancellationToken = default);
    Task<int> GetMonthlyTotalRequestsAsync(string yearMonth, CancellationToken cancellationToken = default);
    Task IncrementUsageAsync(string yearMonth, Guid actorId, decimal estimatedCostUsd, CancellationToken cancellationToken = default);
}

public interface IOutboxRepository
{
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OutboxMessage>> GetUnpublishedAsync(int batchSize, CancellationToken cancellationToken = default);
}

public interface IInboxRepository
{
    Task<bool> ExistsAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task AddAsync(InboxMessage message, CancellationToken cancellationToken = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
