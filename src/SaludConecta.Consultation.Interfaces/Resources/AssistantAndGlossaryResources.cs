using System.ComponentModel.DataAnnotations;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Interfaces.Resources;

public sealed record GlossaryEntryResource(
    string Term,
    string Definition,
    IReadOnlyList<string> Synonyms);

public sealed record AssistantQuestionResource(
    [Required][MaxLength(500)] string Question,
    Guid? PatientId,
    Guid? ContextRecordId);

public sealed record AssistantSourceResource(
    Guid RecordId,
    string Label);

public sealed record AssistantAnswerResource(
    AssistantAnswerStatus Status,
    string Answer,
    IReadOnlyList<AssistantSourceResource> Sources,
    string Disclaimer);
