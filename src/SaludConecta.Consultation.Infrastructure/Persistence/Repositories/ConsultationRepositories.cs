using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Infrastructure.Persistence.Repositories;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly ConsultationDbContext _context;

    public UnitOfWork(ConsultationDbContext context) => _context = context;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => _context.SaveChangesAsync(cancellationToken);
}

public sealed class ClinicalSummaryRepository : IClinicalSummaryRepository
{
    private readonly ConsultationDbContext _context;

    public ClinicalSummaryRepository(ConsultationDbContext context) => _context = context;

    public Task<ClinicalSummaryView?> FindByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default)
        => _context.ClinicalSummaryViews.FirstOrDefaultAsync(x => x.PatientId == patientId, cancellationToken);

    public async Task UpsertAsync(ClinicalSummaryView summaryView, CancellationToken cancellationToken = default)
    {
        var existing = await _context.ClinicalSummaryViews
            .FirstOrDefaultAsync(x => x.PatientId == summaryView.PatientId, cancellationToken);

        if (existing is null)
        {
            await _context.ClinicalSummaryViews.AddAsync(summaryView, cancellationToken);
        }
        else
        {
            existing.CoverageStatus = summaryView.CoverageStatus;
            existing.LastUpdatedAt = summaryView.LastUpdatedAt;
            existing.SourcesJson = summaryView.SourcesJson;
            existing.AllergiesJson = summaryView.AllergiesJson;
            existing.ConditionsJson = summaryView.ConditionsJson;
            existing.MedicationsJson = summaryView.MedicationsJson;
            existing.LatestObservationsJson = summaryView.LatestObservationsJson;
            existing.AllergiesUpdatedAt = summaryView.AllergiesUpdatedAt;
            existing.ConditionsUpdatedAt = summaryView.ConditionsUpdatedAt;
            existing.MedicationsUpdatedAt = summaryView.MedicationsUpdatedAt;
            existing.ObservationsUpdatedAt = summaryView.ObservationsUpdatedAt;
            existing.UpdatedAt = summaryView.UpdatedAt;
        }
    }
}

public sealed class HistoryRepository : IHistoryRepository
{
    private readonly ConsultationDbContext _context;

    public HistoryRepository(ConsultationDbContext context) => _context = context;

    public async Task<(IReadOnlyList<HistoryEntry> Items, int Total)> SearchAsync(
        Guid patientId,
        DateOnly? from,
        DateOnly? to,
        Guid? establishmentId,
        int page,
        int size,
        CancellationToken cancellationToken = default)
    {
        var query = _context.HistoryEntries
            .AsNoTracking()
            .Where(x => x.PatientId == patientId);

        if (from.HasValue)
        {
            var fromOffset = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(x => x.OccurredAt >= fromOffset);
        }

        if (to.HasValue)
        {
            var toOffset = new DateTimeOffset(to.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
            query = query.Where(x => x.OccurredAt <= toOffset);
        }

        if (establishmentId.HasValue)
        {
            query = query.Where(x => x.EstablishmentId == establishmentId.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.OccurredAt)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public Task<HistoryEntry?> FindByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default)
        => _context.HistoryEntries.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.RecordId == recordId, cancellationToken);

    public async Task<IReadOnlyList<HistoryEntry>> FindByRecordIdsAsync(
        Guid patientId,
        IReadOnlyCollection<Guid> recordIds,
        CancellationToken cancellationToken = default)
        => await _context.HistoryEntries.AsNoTracking()
            .Where(x => x.PatientId == patientId && recordIds.Contains(x.RecordId))
            .ToListAsync(cancellationToken);

    public async Task UpsertAsync(HistoryEntry entry, CancellationToken cancellationToken = default)
    {
        var existing = await _context.HistoryEntries
            .FirstOrDefaultAsync(x => x.RecordId == entry.RecordId, cancellationToken);

        if (existing is null)
        {
            await _context.HistoryEntries.AddAsync(entry, cancellationToken);
        }
        else
        {
            _context.Entry(existing).CurrentValues.SetValues(entry);
        }
    }

    public async Task RemoveByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default)
    {
        var existing = await _context.HistoryEntries
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.RecordId == recordId, cancellationToken);
        if (existing is not null)
        {
            _context.HistoryEntries.Remove(existing);
        }
    }
}

public sealed class ObservationRepository : IObservationRepository
{
    private readonly ConsultationDbContext _context;

    public ObservationRepository(ConsultationDbContext context) => _context = context;

    public async Task<(IReadOnlyList<ObservationPoint> Items, int Total)> SearchAsync(
        Guid patientId,
        string? code,
        DateOnly? from,
        DateOnly? to,
        int page,
        int size,
        CancellationToken cancellationToken = default)
    {
        var query = _context.ObservationPoints
            .AsNoTracking()
            .Where(x => x.PatientId == patientId);

        if (!string.IsNullOrWhiteSpace(code))
        {
            query = query.Where(x => x.Code == code);
        }

        if (from.HasValue)
        {
            var fromOffset = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(x => x.EffectiveAt >= fromOffset);
        }

        if (to.HasValue)
        {
            var toOffset = new DateTimeOffset(to.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
            query = query.Where(x => x.EffectiveAt <= toOffset);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.EffectiveAt)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<ObservationPoint>> FindSeriesAsync(
        Guid patientId,
        string code,
        CancellationToken cancellationToken = default)
        => await _context.ObservationPoints.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.Code == code && x.Value.HasValue)
            .OrderBy(x => x.EffectiveAt)
            .ToListAsync(cancellationToken);

    public Task<ObservationPoint?> FindByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default)
        => _context.ObservationPoints.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.RecordId == recordId, cancellationToken);

    public async Task<IReadOnlyList<ObservationPoint>> FindByRecordIdsAsync(
        Guid patientId,
        IReadOnlyCollection<Guid> recordIds,
        CancellationToken cancellationToken = default)
        => await _context.ObservationPoints.AsNoTracking()
            .Where(x => x.PatientId == patientId && recordIds.Contains(x.RecordId))
            .ToListAsync(cancellationToken);

    public async Task UpsertAsync(ObservationPoint point, CancellationToken cancellationToken = default)
    {
        var existing = await _context.ObservationPoints
            .FirstOrDefaultAsync(x => x.RecordId == point.RecordId, cancellationToken);

        if (existing is null)
        {
            await _context.ObservationPoints.AddAsync(point, cancellationToken);
        }
        else
        {
            _context.Entry(existing).CurrentValues.SetValues(point);
        }
    }

    public async Task RemoveByRecordIdAsync(Guid patientId, Guid recordId, CancellationToken cancellationToken = default)
    {
        var existing = await _context.ObservationPoints
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.RecordId == recordId, cancellationToken);
        if (existing is not null)
        {
            _context.ObservationPoints.Remove(existing);
        }
    }
}

public sealed class DocumentRepository : IDocumentRepository
{
    private readonly ConsultationDbContext _context;

    public DocumentRepository(ConsultationDbContext context) => _context = context;

    public async Task<(IReadOnlyList<DocumentView> Items, int Total)> SearchAsync(
        Guid patientId,
        ClinicalDocumentType? type,
        int page,
        int size,
        CancellationToken cancellationToken = default)
    {
        var query = _context.DocumentViews
            .AsNoTracking()
            .Where(x => x.PatientId == patientId);

        if (type.HasValue)
        {
            query = query.Where(x => x.Type == type.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.Date)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public Task<DocumentView?> FindByIdAsync(Guid patientId, Guid documentId, CancellationToken cancellationToken = default)
        => _context.DocumentViews.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.DocumentId == documentId, cancellationToken);

    public async Task<IReadOnlyList<DocumentView>> FindByIdsAsync(
        Guid patientId,
        IReadOnlyCollection<Guid> documentIds,
        CancellationToken cancellationToken = default)
        => await _context.DocumentViews.AsNoTracking()
            .Where(x => x.PatientId == patientId && documentIds.Contains(x.DocumentId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DocumentView>> FindReferencesByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await _context.DocumentViews.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.Type == ClinicalDocumentType.REFERRAL)
            .OrderByDescending(x => x.Date)
            .ToListAsync(cancellationToken);

    public async Task UpsertAsync(DocumentView documentView, CancellationToken cancellationToken = default)
    {
        var existing = await _context.DocumentViews
            .FirstOrDefaultAsync(x => x.DocumentId == documentView.DocumentId, cancellationToken);

        if (existing is null)
        {
            await _context.DocumentViews.AddAsync(documentView, cancellationToken);
        }
        else
        {
            _context.Entry(existing).CurrentValues.SetValues(documentView);
        }
    }

    public async Task RemoveByIdAsync(Guid patientId, Guid documentId, CancellationToken cancellationToken = default)
    {
        var existing = await _context.DocumentViews
            .FirstOrDefaultAsync(x => x.PatientId == patientId && x.DocumentId == documentId, cancellationToken);
        if (existing is not null)
        {
            _context.DocumentViews.Remove(existing);
        }
    }
}

public sealed class ContinuityLinkRepository : IContinuityLinkRepository
{
    private readonly ConsultationDbContext _context;

    public ContinuityLinkRepository(ConsultationDbContext context) => _context = context;

    public Task<ContinuityLink?> FindByReferenceDocumentIdAsync(
        Guid patientId,
        Guid referenceDocumentId,
        CancellationToken cancellationToken = default)
        => _context.ContinuityLinks.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.PatientId == patientId && x.ReferenceDocumentId == referenceDocumentId,
                cancellationToken);

    public async Task<IReadOnlyList<ContinuityLink>> FindByPatientIdAsync(Guid patientId, CancellationToken cancellationToken = default)
        => await _context.ContinuityLinks.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .ToListAsync(cancellationToken);

    public async Task UpsertAsync(ContinuityLink link, CancellationToken cancellationToken = default)
    {
        var existing = await _context.ContinuityLinks
            .FirstOrDefaultAsync(
                x => x.PatientId == link.PatientId && x.ReferenceDocumentId == link.ReferenceDocumentId,
                cancellationToken);

        if (existing is null)
        {
            await _context.ContinuityLinks.AddAsync(link, cancellationToken);
        }
        else
        {
            existing.CounterReferenceDocumentId = link.CounterReferenceDocumentId;
            existing.LinkedAt = link.LinkedAt;
        }
    }
}

public sealed class GlossaryRepository : IGlossaryRepository
{
    private readonly ConsultationDbContext _context;

    public GlossaryRepository(ConsultationDbContext context) => _context = context;

    public async Task<IReadOnlyList<GlossaryEntry>> SearchAsync(string? term, CancellationToken cancellationToken = default)
    {
        var entries = await _context.GlossaryEntries
            .AsNoTracking()
            .OrderBy(x => x.Term)
            .ToListAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(term))
        {
            return entries;
        }

        var normalizedQuery = NormalizeText(term);
        return entries
            .Where(e => e.NormalizedTerm.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase)
                || NormalizeText(e.SynonymsJson).Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public async Task<GlossaryEntry?> FindMatchingTermAsync(string normalizedQuestion, CancellationToken cancellationToken = default)
    {
        var entries = await _context.GlossaryEntries.AsNoTracking().ToListAsync(cancellationToken);
        var normalized = NormalizeText(normalizedQuestion);

        foreach (var entry in entries)
        {
            if (normalized.Contains(entry.NormalizedTerm, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }

            var synonyms = JsonSerializer.Deserialize<List<string>>(entry.SynonymsJson) ?? [];
            if (synonyms.Any(s => !string.IsNullOrWhiteSpace(s)
                && normalized.Contains(NormalizeText(s), StringComparison.OrdinalIgnoreCase)))
            {
                return entry;
            }
        }

        return null;
    }

    private static string NormalizeText(string text)
    {
        return text.Trim().ToLowerInvariant()
            .Replace("á", "a")
            .Replace("é", "e")
            .Replace("í", "i")
            .Replace("ó", "o")
            .Replace("ú", "u")
            .Replace("ü", "u")
            .Replace("ñ", "n");
    }
}

public sealed class AssistantUsageRepository : IAssistantUsageRepository
{
    private readonly ConsultationDbContext _context;

    public AssistantUsageRepository(ConsultationDbContext context) => _context = context;

    public async Task<decimal> GetMonthlyTotalCostAsync(string yearMonth, CancellationToken cancellationToken = default)
        => await _context.AssistantUsages.AsNoTracking()
            .Where(x => x.YearMonth == yearMonth)
            .SumAsync(x => (decimal?)x.EstimatedCostUsd, cancellationToken) ?? 0m;

    public async Task<int> GetMonthlyTotalRequestsAsync(string yearMonth, CancellationToken cancellationToken = default)
        => await _context.AssistantUsages.AsNoTracking()
            .Where(x => x.YearMonth == yearMonth)
            .SumAsync(x => (int?)x.RequestCount, cancellationToken) ?? 0;

    public async Task IncrementUsageAsync(
        string yearMonth,
        Guid actorId,
        decimal estimatedCostUsd,
        CancellationToken cancellationToken = default)
    {
        var existing = await _context.AssistantUsages
            .FirstOrDefaultAsync(x => x.YearMonth == yearMonth && x.ActorId == actorId, cancellationToken);

        if (existing is null)
        {
            await _context.AssistantUsages.AddAsync(new AssistantUsage
            {
                YearMonth = yearMonth,
                ActorId = actorId,
                RequestCount = 1,
                EstimatedCostUsd = estimatedCostUsd,
                UpdatedAt = DateTimeOffset.UtcNow
            }, cancellationToken);
        }
        else
        {
            existing.RequestCount += 1;
            existing.EstimatedCostUsd += estimatedCostUsd;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
}

public sealed class OutboxRepository : IOutboxRepository
{
    private readonly ConsultationDbContext _context;

    public OutboxRepository(ConsultationDbContext context) => _context = context;

    public async Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        => await _context.OutboxMessages.AddAsync(message, cancellationToken);

    public async Task<IReadOnlyList<OutboxMessage>> GetUnpublishedAsync(int batchSize, CancellationToken cancellationToken = default)
        => await _context.OutboxMessages
            .Where(x => x.PublishedAt == null)
            .OrderBy(x => x.OccurredAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
}

public sealed class InboxRepository : IInboxRepository
{
    private readonly ConsultationDbContext _context;

    public InboxRepository(ConsultationDbContext context) => _context = context;

    public Task<bool> ExistsAsync(Guid eventId, CancellationToken cancellationToken = default)
        => _context.InboxMessages.AnyAsync(x => x.EventId == eventId, cancellationToken);

    public async Task AddAsync(InboxMessage message, CancellationToken cancellationToken = default)
        => await _context.InboxMessages.AddAsync(message, cancellationToken);
}
