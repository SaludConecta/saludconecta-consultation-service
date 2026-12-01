using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetPatientHistoryQuery(
    ActorContext Actor,
    Guid PatientId,
    DateOnly? From,
    DateOnly? To,
    Guid? EstablishmentId,
    int Page = 1,
    int Size = 20);

public sealed record HistoryPageDto(
    ClinicalInformationStatus Status,
    IReadOnlyList<HistoryEntry> Items,
    int Page,
    int Size,
    int Total);

public sealed class GetPatientHistoryQueryHandler : IQueryHandler<GetPatientHistoryQuery, HistoryPageDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IHistoryRepository _historyRepository;

    public GetPatientHistoryQueryHandler(
        IClinicalAccessGuard accessGuard,
        IHistoryRepository historyRepository)
    {
        _accessGuard = accessGuard;
        _historyRepository = historyRepository;
    }

    public async Task<HistoryPageDto> HandleAsync(
        GetPatientHistoryQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.Size, 1, 100);

        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.ENCOUNTERS,
            cancellationToken);

        var (items, total) = await _historyRepository.SearchAsync(
            query.PatientId,
            query.From,
            query.To,
            query.EstablishmentId,
            page,
            size,
            cancellationToken);

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.ENCOUNTERS,
            auth,
            "Consulta de historial cronológico de atenciones",
            items.Select(i => i.RecordId).ToList(),
            cancellationToken);

        var status = total > 0
            ? ClinicalInformationStatus.AVAILABLE
            : ClinicalInformationStatus.NOT_AVAILABLE;

        return new HistoryPageDto(status, items, page, size, total);
    }
}
