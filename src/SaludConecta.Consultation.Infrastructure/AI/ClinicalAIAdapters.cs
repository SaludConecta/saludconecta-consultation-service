using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Infrastructure.AI;

public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";
    public string Provider { get; set; } = "Fake"; // "Fake" | "External"
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string Model { get; set; } = "gemini-2.5-flash";
    public string ApiKey { get; set; } = string.Empty;
    public decimal MonthlyBudgetUsd { get; set; } = 0.0m; // 0.0 = free-tier mode (enforces MonthlyMaxRequests)
    public int MonthlyMaxRequests { get; set; } = 1000;
    public int TimeoutSeconds { get; set; } = 10;
    public int CircuitBreakerFailureThreshold { get; set; } = 3;
    public int CircuitBreakerCooldownSeconds { get; set; } = 30;
}

public sealed class FakeClinicalAIAdapter : IClinicalAIProvider
{
    public Task<ClinicalAIResponse> GenerateAnswerAsync(
        ClinicalAIRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Intent == QuestionIntent.EXPLAIN_TERM && !string.IsNullOrWhiteSpace(request.GlossaryContext))
        {
            return Task.FromResult(new ClinicalAIResponse(request.GlossaryContext, 0m));
        }

        if (string.IsNullOrWhiteSpace(request.SanitizedClinicalContext))
        {
            return Task.FromResult(new ClinicalAIResponse(
                "No se encontraron datos suficientes en la información clínica autorizada para responder a esa consulta.",
                0m));
        }

        var lines = request.SanitizedClinicalContext
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var summary = lines.Length == 1
            ? $"Según la información clínica autorizada: {lines[0]}."
            : $"Según la información clínica autorizada, se encontraron los siguientes registros relevantes:\n- {string.Join("\n- ", lines)}";

        return Task.FromResult(new ClinicalAIResponse(summary, 0m));
    }
}

/// <summary>
/// Anti-Corruption Layer for Google Gemini free-tier (OpenAI-compatible /chat/completions endpoint)
/// with built-in timeout and circuit breaker (QAS06, TS019).
/// </summary>
public sealed class ExternalClinicalAIAdapter : IClinicalAIProvider
{
    private readonly HttpClient _httpClient;
    private readonly AssistantOptions _options;
    private readonly ILogger<ExternalClinicalAIAdapter> _logger;

    private readonly object _circuitLock = new();
    private int _consecutiveFailures;
    private DateTimeOffset _circuitOpenUntil = DateTimeOffset.MinValue;

    public ExternalClinicalAIAdapter(
        HttpClient httpClient,
        IOptions<AssistantOptions> options,
        ILogger<ExternalClinicalAIAdapter> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ClinicalAIResponse> GenerateAnswerAsync(
        ClinicalAIRequest request,
        CancellationToken cancellationToken = default)
    {
        lock (_circuitLock)
        {
            if (DateTimeOffset.UtcNow < _circuitOpenUntil)
            {
                _logger.LogWarning("Clinical AI circuit breaker is open until {OpenUntil}", _circuitOpenUntil);
                throw new ExternalServiceUnavailableException(
                    "El asistente de IA no está disponible temporalmente. El resumen y el historial siguen funcionando con normalidad.");
            }
        }

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new ExternalServiceUnavailableException(
                "El proveedor externo de IA no está configurado (falta Assistant__ApiKey).");
        }

        var systemPrompt = """
            Eres un asistente informativo de SaludConecta.
            Reglas estrictas:
            1. Responde únicamente en español claro y conciso.
            2. Solo localiza datos del contexto clínico autorizado proporcionado o explica términos del glosario.
            3. NUNCA diagnostiques enfermedades, NUNCA recomiendes tratamientos ni dosis, y NUNCA inventes datos que no estén en el contexto.
            4. Cita siempre la fecha y el establecimiento de cada dato que menciones.
            """;

        var userPrompt = request.Intent == QuestionIntent.EXPLAIN_TERM
            ? $"Pregunta: {request.SanitizedQuestion}\nDefinición validada del glosario: {request.GlossaryContext}"
            : $"Pregunta: {request.SanitizedQuestion}\nContexto clínico autorizado (anonimizado):\n{request.SanitizedClinicalContext}";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = JsonContent.Create(new
            {
                model = _options.Model,
                temperature = 0.1,
                max_tokens = 300,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            })
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(2, _options.TimeoutSeconds)));

        try
        {
            using var response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                RegisterFailure();
                _logger.LogWarning("External AI provider returned HTTP {StatusCode}", (int)response.StatusCode);
                throw new ExternalServiceUnavailableException(
                    "El asistente de IA no está disponible temporalmente. El resumen y el historial siguen funcionando con normalidad.");
            }

            var payload = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: timeoutCts.Token);
            var content = payload?.Choices?.FirstOrDefault()?.Message?.Content?.Trim();
            if (string.IsNullOrWhiteSpace(content))
            {
                RegisterFailure();
                throw new ExternalServiceUnavailableException(
                    "El asistente de IA devolvió una respuesta vacía. Intente nuevamente más tarde.");
            }

            ResetCircuit();
            // Free tier of Google Gemini has $0 cost; estimated cost remains 0m while request count is tracked.
            return new ClinicalAIResponse(content, 0m);
        }
        catch (ExternalServiceUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            RegisterFailure();
            _logger.LogWarning(ex, "External AI provider call failed or timed out");
            throw new ExternalServiceUnavailableException(
                "El asistente de IA no está disponible temporalmente. El resumen y el historial siguen funcionando con normalidad.",
                ex);
        }
    }

    private void RegisterFailure()
    {
        lock (_circuitLock)
        {
            _consecutiveFailures++;
            if (_consecutiveFailures >= Math.Max(1, _options.CircuitBreakerFailureThreshold))
            {
                _circuitOpenUntil = DateTimeOffset.UtcNow.AddSeconds(Math.Max(5, _options.CircuitBreakerCooldownSeconds));
            }
        }
    }

    private void ResetCircuit()
    {
        lock (_circuitLock)
        {
            _consecutiveFailures = 0;
            _circuitOpenUntil = DateTimeOffset.MinValue;
        }
    }

    private sealed record ChatCompletionResponse(
        [property: JsonPropertyName("choices")] List<ChoiceItem>? Choices);

    private sealed record ChoiceItem(
        [property: JsonPropertyName("message")] MessageItem? Message);

    private sealed record MessageItem(
        [property: JsonPropertyName("content")] string? Content);
}
