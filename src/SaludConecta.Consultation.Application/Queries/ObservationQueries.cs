using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Model.ValueObjects;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetObservationsQuery(
    ActorContext Actor,
    Guid PatientId,
    string? Code,
    DateOnly? From,
    DateOnly? To,
    int Page = 1,
    int Size = 20);

public sealed record ObservationPageDto(
    ClinicalInformationStatus Status,
    IReadOnlyList<ObservationPoint> Items,
    int Page,
    int Size,
    int Total);

public sealed record GetObservationSeriesQuery(
    ActorContext Actor,
    Guid PatientId,
    string Code);

public sealed record ObservationSeriesPointDto(
    decimal Value,
    DateTimeOffset EffectiveAt,
    ClinicalSource Provenance);

public sealed record ObservationSeriesDto(
    string Code,
    string Display,
    string Unit,
    decimal? ReferenceLow,
    decimal? ReferenceHigh,
    IReadOnlyList<ObservationSeriesPointDto> Points);

public sealed class GetObservationsQueryHandler : IQueryHandler<GetObservationsQuery, ObservationPageDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IObservationRepository _observationRepository;

    public GetObservationsQueryHandler(
        IClinicalAccessGuard accessGuard,
        IObservationRepository observationRepository)
    {
        _accessGuard = accessGuard;
        _observationRepository = observationRepository;
    }

    public async Task<ObservationPageDto> HandleAsync(
        GetObservationsQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.Size, 1, 100);

        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.OBSERVATIONS,
            cancellationToken);

        var (items, total) = await _observationRepository.SearchAsync(
            query.PatientId,
            query.Code,
            query.From,
            query.To,
            page,
            size,
            cancellationToken);

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.OBSERVATIONS,
            auth,
            "Consulta de resultados de laboratorio",
            items.Select(i => i.RecordId).ToList(),
            cancellationToken);

        var status = total > 0
            ? ClinicalInformationStatus.AVAILABLE
            : ClinicalInformationStatus.NOT_AVAILABLE;

        return new ObservationPageDto(status, items, page, size, total);
    }
}

public sealed class GetObservationSeriesQueryHandler : IQueryHandler<GetObservationSeriesQuery, ObservationSeriesDto>
{
    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IObservationRepository _observationRepository;

    public GetObservationSeriesQueryHandler(
        IClinicalAccessGuard accessGuard,
        IObservationRepository observationRepository)
    {
        _accessGuard = accessGuard;
        _observationRepository = observationRepository;
    }

    public async Task<ObservationSeriesDto> HandleAsync(
        GetObservationSeriesQuery query,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query.Code))
        {
            throw new ValidationException(
                "El código del examen es obligatorio.",
                new Dictionary<string, string[]> { ["code"] = ["El código LOINC del examen es obligatorio."] });
        }

        var auth = await _accessGuard.EnsureAuthorizedAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.OBSERVATIONS,
            cancellationToken);

        var allPoints = await _observationRepository.FindSeriesAsync(
            query.PatientId,
            query.Code.Trim(),
            cancellationToken);

        var numericPoints = allPoints
            .Where(p => p.Value.HasValue && !string.IsNullOrWhiteSpace(p.Unit))
            .ToList();

        if (numericPoints.Count == 0)
        {
            throw new NotFoundException("No se encontraron resultados numéricos para el código solicitado.");
        }

        // Business rule: never mix different units in the same trend series.
        var latestPoint = numericPoints[^1];
        var canonicalUnit = latestPoint.Unit!;
        var homogeneousPoints = numericPoints
            .Where(p => string.Equals(p.Unit, canonicalUnit, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.EffectiveAt)
            .ToList();

        await _accessGuard.RecordConfirmedAccessAsync(
            query.Actor,
            query.PatientId,
            ClinicalCategory.OBSERVATIONS,
            auth,
            $"Consulta de serie temporal para código {query.Code.Trim()}",
            homogeneousPoints.Select(p => p.RecordId).ToList(),
            cancellationToken);

        return new ObservationSeriesDto(
            Code: latestPoint.Code,
            Display: latestPoint.Display,
            Unit: canonicalUnit,
            ReferenceLow: latestPoint.ReferenceLow,
            ReferenceHigh: latestPoint.ReferenceHigh,
            Points: homogeneousPoints.Select(p => new ObservationSeriesPointDto(
                p.Value!.Value,
                p.EffectiveAt,
                p.ToClinicalSource())).ToList());
    }
}
