using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Application.Services;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Model.Enums;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Application.Commands;

public sealed record AssistantLimits(decimal MonthlyBudgetUsd, int MonthlyMaxRequests);

public sealed record AskClinicalAssistantCommand(
    ActorContext Actor,
    string Question,
    Guid? PatientId,
    Guid? ContextRecordId);

public sealed record AssistantSourceCitationDto(Guid RecordId, string Label);

public sealed record AssistantAnswerDto(
    AssistantAnswerStatus Status,
    string Answer,
    IReadOnlyList<AssistantSourceCitationDto> Sources,
    string Disclaimer);

public sealed partial class AskClinicalAssistantCommandHandler
    : ICommandHandler<AskClinicalAssistantCommand, AssistantAnswerDto>
{
    private const string StandardDisclaimer =
        "Esta información es solo orientativa y no reemplaza la evaluación ni el diagnóstico de un profesional de salud.";

    private const string OutOfScopeMessage =
        "No puedo emitir diagnósticos médicos, interpretar si padece una enfermedad ni recomendar tratamientos o medicamentos. Por favor, consulte con su profesional de salud.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] OutOfScopeKeywords =
    [
        "tengo diabetes", "tengo cancer", "tengo hipertension", "tengo anemia",
        "estoy enfermo", "que enfermedad tengo", "que tengo", "me diagnosticas",
        "diagnostico de", "debo tomar", "puedo tomar", "que medicamento",
        "que pastilla", "que dosis", "dosis recomendada", "debo dejar de tomar",
        "suspender el medicamento", "que tratamiento", "recetame", "prescribeme",
        "curar", "es grave", "voy a morir", "me recomienda tomar"
    ];

    private static readonly string[] ExplainTermMarkers =
    [
        "que significa", "que es ", "definicion de", "explica el termino",
        "explicame que es", "a que se refiere", "significado de"
    ];

    private readonly IClinicalAccessGuard _accessGuard;
    private readonly IClinicalSummaryRepository _summaryRepository;
    private readonly IObservationRepository _observationRepository;
    private readonly IHistoryRepository _historyRepository;
    private readonly IGlossaryRepository _glossaryRepository;
    private readonly IAssistantUsageRepository _usageRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClinicalAIProvider _aiProvider;
    private readonly AssistantLimits _limits;
    private readonly ILogger<AskClinicalAssistantCommandHandler> _logger;

    public AskClinicalAssistantCommandHandler(
        IClinicalAccessGuard accessGuard,
        IClinicalSummaryRepository summaryRepository,
        IObservationRepository observationRepository,
        IHistoryRepository historyRepository,
        IGlossaryRepository glossaryRepository,
        IAssistantUsageRepository usageRepository,
        IUnitOfWork unitOfWork,
        IClinicalAIProvider aiProvider,
        AssistantLimits limits,
        ILogger<AskClinicalAssistantCommandHandler> logger)
    {
        _accessGuard = accessGuard;
        _summaryRepository = summaryRepository;
        _observationRepository = observationRepository;
        _historyRepository = historyRepository;
        _glossaryRepository = glossaryRepository;
        _usageRepository = usageRepository;
        _unitOfWork = unitOfWork;
        _aiProvider = aiProvider;
        _limits = limits;
        _logger = logger;
    }

    public async Task<AssistantAnswerDto> HandleAsync(
        AskClinicalAssistantCommand command,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.Question))
        {
            throw new ValidationException(
                "La pregunta es obligatoria.",
                new Dictionary<string, string[]> { ["question"] = ["La pregunta no puede estar vacía."] });
        }

        if (command.Question.Length > 500)
        {
            throw new ValidationException(
                "La pregunta excede el límite de 500 caracteres.",
                new Dictionary<string, string[]> { ["question"] = ["La longitud máxima es de 500 caracteres."] });
        }

        // Resolve target patientId based on role
        var targetPatientId = ResolveTargetPatientId(command.Actor, command.PatientId);

        // Step 1: Classify intent
        var normalizedQuestion = NormalizeText(command.Question);
        var intent = ClassifyIntent(normalizedQuestion);

        if (intent == QuestionIntent.OUT_OF_SCOPE)
        {
            _logger.LogInformation("Assistant question classified as OUT_OF_SCOPE for actor {ActorId}", command.Actor.ActorId);
            return new AssistantAnswerDto(
                AssistantAnswerStatus.OUT_OF_SCOPE,
                OutOfScopeMessage,
                [],
                StandardDisclaimer);
        }

        if (intent == QuestionIntent.EXPLAIN_TERM)
        {
            var glossaryMatch = await _glossaryRepository.FindMatchingTermAsync(normalizedQuestion, cancellationToken);
            if (glossaryMatch is not null)
            {
                return new AssistantAnswerDto(
                    AssistantAnswerStatus.ANSWERED,
                    $"{glossaryMatch.Term}: {glossaryMatch.Definition}",
                    [],
                    StandardDisclaimer);
            }

            return new AssistantAnswerDto(
                AssistantAnswerStatus.INSUFFICIENT_DATA,
                "No encontré ese término en el glosario clínico validado de SaludConecta.",
                [],
                StandardDisclaimer);
        }

        // Step 2: Retrieve minimal authorized clinical context (TS018) - NEVER includes PDF content
        var (contextLines, citations) = await BuildMinimalAuthorizedContextAsync(
            command.Actor,
            targetPatientId,
            normalizedQuestion,
            command.ContextRecordId,
            cancellationToken);

        if (contextLines.Count == 0)
        {
            return new AssistantAnswerDto(
                AssistantAnswerStatus.INSUFFICIENT_DATA,
                "No encontré datos registrados sobre esa consulta en la información clínica autorizada.",
                [],
                StandardDisclaimer);
        }

        // Step 3: Enforce monthly cap (CON16 - protects free-tier usage)
        var yearMonth = DateTimeOffset.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        await EnsureWithinMonthlyLimitsAsync(yearMonth, cancellationToken);

        // Step 4: Sanitize PII before calling AI provider
        var sanitizedQuestion = SanitizePii(command.Question);
        var sanitizedContext = SanitizePii(string.Join('\n', contextLines));

        // Step 5: Call AI provider (throws ExternalServiceUnavailableException -> 503 if unavailable, TS019)
        var aiResponse = await _aiProvider.GenerateAnswerAsync(
            new ClinicalAIRequest(sanitizedQuestion, sanitizedContext, null, QuestionIntent.LOCATE_DATA),
            cancellationToken);

        await _usageRepository.IncrementUsageAsync(yearMonth, command.Actor.ActorId, aiResponse.EstimatedCostUsd, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Step 6: Validate output (ensure no diagnostic/prescriptive language leaked from model)
        var validatedAnswer = ContainsDiagnosticOrPrescriptiveClaim(aiResponse.Answer)
            ? $"Según los registros clínicos autorizados:\n- {string.Join("\n- ", contextLines)}"
            : aiResponse.Answer;

        return new AssistantAnswerDto(
            AssistantAnswerStatus.ANSWERED,
            validatedAnswer,
            citations,
            StandardDisclaimer);
    }

    private static Guid ResolveTargetPatientId(ActorContext actor, Guid? requestedPatientId)
    {
        if (string.Equals(actor.Role, "PATIENT", StringComparison.OrdinalIgnoreCase))
        {
            if (actor.PatientId is null)
            {
                throw new ForbiddenAccessException("No se pudo identificar el titular de la cuenta de paciente.");
            }

            if (requestedPatientId.HasValue && requestedPatientId.Value != actor.PatientId.Value)
            {
                throw new ForbiddenAccessException("Solo puede realizar consultas sobre su propia información clínica.");
            }

            return actor.PatientId.Value;
        }

        if (!requestedPatientId.HasValue || requestedPatientId.Value == Guid.Empty)
        {
            throw new ValidationException(
                "El identificador del paciente (patientId) es obligatorio para profesionales.",
                new Dictionary<string, string[]> { ["patientId"] = ["Debe indicar el patientId del paciente."] });
        }

        return requestedPatientId.Value;
    }

    public static QuestionIntent ClassifyIntent(string normalizedQuestion)
    {
        if (OutOfScopeKeywords.Any(k => normalizedQuestion.Contains(k, StringComparison.OrdinalIgnoreCase)))
        {
            return QuestionIntent.OUT_OF_SCOPE;
        }

        if (ExplainTermMarkers.Any(m => normalizedQuestion.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return QuestionIntent.EXPLAIN_TERM;
        }

        return QuestionIntent.LOCATE_DATA;
    }

    private async Task<(List<string> ContextLines, List<AssistantSourceCitationDto> Citations)> BuildMinimalAuthorizedContextAsync(
        ActorContext actor,
        Guid patientId,
        string normalizedQuestion,
        Guid? contextRecordId,
        CancellationToken cancellationToken)
    {
        var wantsAllergies = normalizedQuestion.Contains("alerg");
        var wantsMedications = normalizedQuestion.Contains("medicament") || normalizedQuestion.Contains("receta") || normalizedQuestion.Contains("farmac");
        var wantsConditions = normalizedQuestion.Contains("diagnostic") || normalizedQuestion.Contains("condicion") || normalizedQuestion.Contains("enfermedad");
        var wantsHistory = normalizedQuestion.Contains("atencion") || normalizedQuestion.Contains("historial") || normalizedQuestion.Contains("consulta") || normalizedQuestion.Contains("hospital");
        var wantsObservations = normalizedQuestion.Contains("examen") || normalizedQuestion.Contains("resultado") || normalizedQuestion.Contains("laboratorio")
            || normalizedQuestion.Contains("glucosa") || normalizedQuestion.Contains("hemoglobina") || normalizedQuestion.Contains("hba1c")
            || normalizedQuestion.Contains("creatinina") || normalizedQuestion.Contains("presion") || normalizedQuestion.Contains("colesterol");

        // If no specific category keyword matched, check all clinical data categories (never DOCUMENTS/PDFs)
        var checkAll = !wantsAllergies && !wantsMedications && !wantsConditions && !wantsHistory && !wantsObservations;

        var categoriesToCheck = new List<ClinicalCategory>();
        if (checkAll || wantsObservations) categoriesToCheck.Add(ClinicalCategory.OBSERVATIONS);
        if (checkAll || wantsAllergies) categoriesToCheck.Add(ClinicalCategory.ALLERGIES);
        if (checkAll || wantsMedications) categoriesToCheck.Add(ClinicalCategory.MEDICATIONS);
        if (checkAll || wantsConditions) categoriesToCheck.Add(ClinicalCategory.CONDITIONS);
        if (checkAll || wantsHistory) categoriesToCheck.Add(ClinicalCategory.ENCOUNTERS);

        var authorizations = new Dictionary<ClinicalCategory, AuthorizationCheckResponseDto>();
        foreach (var cat in categoriesToCheck)
        {
            var auth = await _accessGuard.CheckCategoryAsync(actor, patientId, cat, cancellationToken);
            if (auth.IsGranted)
            {
                authorizations[cat] = auth;
            }
        }

        if (authorizations.Count == 0)
        {
            throw new ForbiddenAccessException("No cuenta con autorización vigente para consultar información clínica mediante el asistente.");
        }

        var lines = new List<string>();
        var citations = new List<AssistantSourceCitationDto>();
        var accessedByCategory = new Dictionary<ClinicalCategory, List<Guid>>();

        var summary = await _summaryRepository.FindByPatientIdAsync(patientId, cancellationToken);

        if (authorizations.ContainsKey(ClinicalCategory.OBSERVATIONS))
        {
            var (obsList, _) = await _observationRepository.SearchAsync(patientId, null, null, null, 1, 50, cancellationToken);
            var matchedObs = FilterObservationsByQuestion(obsList, normalizedQuestion, contextRecordId);
            foreach (var o in matchedObs.Take(5))
            {
                var dateStr = o.EffectiveAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                var valStr = o.Value.HasValue ? $"{o.Value.Value.ToString(CultureInfo.InvariantCulture)} {o.Unit}".Trim() : (o.ValueText ?? "Sin valor");
                lines.Add($"{o.Display}: {valStr} (fecha: {dateStr}, establecimiento: {o.EstablishmentName})");
                citations.Add(new AssistantSourceCitationDto(o.RecordId, $"{o.Display} · {o.EstablishmentName} · {dateStr}"));
                AddAccessed(accessedByCategory, ClinicalCategory.OBSERVATIONS, o.RecordId);
            }
        }

        if (summary is not null && authorizations.ContainsKey(ClinicalCategory.ALLERGIES) && (wantsAllergies || (checkAll && lines.Count == 0)))
        {
            var allergies = JsonSerializer.Deserialize<List<AllergyItem>>(summary.AllergiesJson, JsonOptions) ?? [];
            foreach (var a in allergies.Take(5))
            {
                var dateStr = (a.RecordedAt ?? a.Provenance.RecordedAt)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Fecha no disponible";
                lines.Add($"Alergia a {a.Substance} (criticidad: {a.Criticality ?? "No especificada"}, establecimiento: {a.Provenance.EstablishmentName}, fecha: {dateStr})");
                citations.Add(new AssistantSourceCitationDto(a.RecordId, $"Alergia: {a.Substance} · {a.Provenance.EstablishmentName} · {dateStr}"));
                AddAccessed(accessedByCategory, ClinicalCategory.ALLERGIES, a.RecordId);
            }
        }

        if (summary is not null && authorizations.ContainsKey(ClinicalCategory.MEDICATIONS) && (wantsMedications || (checkAll && lines.Count == 0)))
        {
            var meds = JsonSerializer.Deserialize<List<MedicationItem>>(summary.MedicationsJson, JsonOptions) ?? [];
            foreach (var m in meds.Take(5))
            {
                var dateStr = m.EffectiveFrom?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Fecha no disponible";
                lines.Add($"Medicamento: {m.Name} (dosis: {m.Dosage ?? "No especificada"}, estado: {m.Status ?? "No especificado"}, establecimiento: {m.Provenance.EstablishmentName}, desde: {dateStr})");
                citations.Add(new AssistantSourceCitationDto(m.RecordId, $"{m.Name} · {m.Provenance.EstablishmentName} · {dateStr}"));
                AddAccessed(accessedByCategory, ClinicalCategory.MEDICATIONS, m.RecordId);
            }
        }

        if (summary is not null && authorizations.ContainsKey(ClinicalCategory.CONDITIONS) && (wantsConditions || (checkAll && lines.Count == 0)))
        {
            var conditions = JsonSerializer.Deserialize<List<ConditionItem>>(summary.ConditionsJson, JsonOptions) ?? [];
            foreach (var c in conditions.Take(5))
            {
                var dateStr = c.OnsetDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Fecha no disponible";
                lines.Add($"Diagnóstico: {c.Description} (estado: {c.ClinicalStatus ?? "No especificado"}, establecimiento: {c.Provenance.EstablishmentName}, fecha: {dateStr})");
                citations.Add(new AssistantSourceCitationDto(c.RecordId, $"{c.Description} · {c.Provenance.EstablishmentName} · {dateStr}"));
                AddAccessed(accessedByCategory, ClinicalCategory.CONDITIONS, c.RecordId);
            }
        }

        if (authorizations.ContainsKey(ClinicalCategory.ENCOUNTERS) && (wantsHistory || (checkAll && lines.Count == 0)))
        {
            var (encounters, _) = await _historyRepository.SearchAsync(patientId, null, null, null, 1, 5, cancellationToken);
            foreach (var e in encounters)
            {
                var dateStr = e.OccurredAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                lines.Add($"Atención ({e.Type}) en {e.EstablishmentName} el {dateStr}, motivo: {e.Reason ?? "No especificado"}");
                citations.Add(new AssistantSourceCitationDto(e.RecordId, $"Atención · {e.EstablishmentName} · {dateStr}"));
                AddAccessed(accessedByCategory, ClinicalCategory.ENCOUNTERS, e.RecordId);
            }
        }

        // Record confirmed audit for every category whose data was accessed
        foreach (var kvp in accessedByCategory)
        {
            await _accessGuard.RecordConfirmedAccessAsync(
                actor,
                patientId,
                kvp.Key,
                authorizations[kvp.Key],
                "Consulta mediante asistente de IA clínico",
                kvp.Value,
                cancellationToken);
        }

        return (lines, citations);
    }

    private static IReadOnlyList<ObservationPoint> FilterObservationsByQuestion(
        IReadOnlyList<ObservationPoint> observations,
        string normalizedQuestion,
        Guid? contextRecordId)
    {
        if (contextRecordId.HasValue)
        {
            var exact = observations.Where(o => o.RecordId == contextRecordId.Value).ToList();
            if (exact.Count > 0) return exact;
        }

        // Match by observation display name or LOINC code tokens present in question
        var specific = observations.Where(o =>
            normalizedQuestion.Contains(NormalizeText(o.Display), StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(o.Code) && normalizedQuestion.Contains(o.Code.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (specific.Count > 0)
        {
            return specific;
        }

        // If the user explicitly asked for a specific exam name not found in the patient's observations, do NOT return unrelated observations!
        var genericExamQuery = normalizedQuestion.Contains("ultimo examen") && !HasSpecificExamToken(normalizedQuestion);
        return genericExamQuery ? observations : [];
    }

    private static bool HasSpecificExamToken(string normalizedQuestion)
    {
        string[] knownExams =
        [
            "glucosa", "glicemia", "hemoglobina", "hba1c", "creatinina", "colesterol",
            "trigliceridos", "urea", "presion", "tiroides", "tsh", "orina", "radiografia", "ecografia", "hemograma"
        ];
        return knownExams.Any(e => normalizedQuestion.Contains(e, StringComparison.OrdinalIgnoreCase));
    }

    private async Task EnsureWithinMonthlyLimitsAsync(string yearMonth, CancellationToken cancellationToken)
    {
        var totalRequests = await _usageRepository.GetMonthlyTotalRequestsAsync(yearMonth, cancellationToken);
        if (_limits.MonthlyMaxRequests > 0 && totalRequests >= _limits.MonthlyMaxRequests)
        {
            throw new ExternalServiceUnavailableException(
                "El asistente de IA alcanzó el tope mensual de consultas configurado. El resumen y el historial siguen disponibles.");
        }

        if (_limits.MonthlyBudgetUsd > 0m)
        {
            var totalCost = await _usageRepository.GetMonthlyTotalCostAsync(yearMonth, cancellationToken);
            if (totalCost >= _limits.MonthlyBudgetUsd)
            {
                throw new ExternalServiceUnavailableException(
                    "El asistente de IA alcanzó el presupuesto mensual configurado. El resumen y el historial siguen disponibles.");
            }
        }
    }

    public static string SanitizePii(string text)
    {
        var sanitized = UuidRegex().Replace(text, "[ID]");
        sanitized = EmailRegex().Replace(sanitized, "[EMAIL]");
        sanitized = DocumentNumberRegex().Replace(sanitized, "[DOC]");
        return sanitized;
    }

    private static bool ContainsDiagnosticOrPrescriptiveClaim(string answer)
    {
        var normalized = NormalizeText(answer);
        return normalized.Contains("usted tiene diabetes")
            || normalized.Contains("te recomiendo tomar")
            || normalized.Contains("debes tomar")
            || normalized.Contains("mi diagnostico es");
    }

    private static void AddAccessed(Dictionary<ClinicalCategory, List<Guid>> map, ClinicalCategory category, Guid id)
    {
        if (!map.TryGetValue(category, out var list))
        {
            list = [];
            map[category] = list;
        }
        list.Add(id);
    }

    private static string NormalizeText(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Trim().ToLowerInvariant())
        {
            sb.Append(ch switch
            {
                'á' => 'a',
                'é' => 'e',
                'í' => 'i',
                'ó' => 'o',
                'ú' or 'ü' => 'u',
                'ñ' => 'n',
                _ => ch
            });
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")]
    private static partial Regex UuidRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\b\d{8,12}\b")]
    private static partial Regex DocumentNumberRegex();
}
