using System.Text.Json;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Queries;

public sealed record GetGlossaryQuery(string? Term);

public sealed record GlossaryEntryDto(
    string Term,
    string Definition,
    IReadOnlyList<string> Synonyms);

public sealed class GetGlossaryQueryHandler : IQueryHandler<GetGlossaryQuery, IReadOnlyList<GlossaryEntryDto>>
{
    private readonly IGlossaryRepository _glossaryRepository;

    public GetGlossaryQueryHandler(IGlossaryRepository glossaryRepository)
    {
        _glossaryRepository = glossaryRepository;
    }

    public async Task<IReadOnlyList<GlossaryEntryDto>> HandleAsync(
        GetGlossaryQuery query,
        CancellationToken cancellationToken = default)
    {
        var entries = await _glossaryRepository.SearchAsync(query.Term, cancellationToken);
        return entries.Select(e => new GlossaryEntryDto(
            e.Term,
            e.Definition,
            JsonSerializer.Deserialize<List<string>>(e.SynonymsJson) ?? [])).ToList();
    }
}
