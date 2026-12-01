using System.Text.Json;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;

namespace SaludConecta.Consultation.Interfaces.Middleware;

public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ICorrelationContext correlationContext)
    {
        try
        {
            await _next(context);
        }
        catch (ValidationException ex)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "https://saludconecta.pe/errors/validation",
                "Solicitud inválida",
                ex.Message,
                correlationContext.CorrelationId,
                ex.Errors);
        }
        catch (ForbiddenAccessException ex)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status403Forbidden,
                "https://saludconecta.pe/errors/forbidden",
                "Acceso denegado",
                ex.Message,
                correlationContext.CorrelationId);
        }
        catch (NotFoundException ex)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status404NotFound,
                "https://saludconecta.pe/errors/not-found",
                "Recurso no encontrado",
                ex.Message,
                correlationContext.CorrelationId);
        }
        catch (AuditFailureException ex)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status503ServiceUnavailable,
                "https://saludconecta.pe/errors/audit-unavailable",
                "Auditoría no disponible",
                ex.Message,
                correlationContext.CorrelationId);
        }
        catch (ExternalServiceUnavailableException ex)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status503ServiceUnavailable,
                "https://saludconecta.pe/errors/service-unavailable",
                "Servicio externo no disponible",
                ex.Message,
                correlationContext.CorrelationId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception while processing request {Path}", context.Request.Path);
            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "https://saludconecta.pe/errors/internal",
                "Error interno del servidor",
                "Ocurrió un error inesperado al procesar la solicitud.",
                correlationContext.CorrelationId);
        }
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string type,
        string title,
        string detail,
        string correlationId,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var payload = new Dictionary<string, object?>
        {
            ["type"] = type,
            ["title"] = title,
            ["status"] = statusCode,
            ["detail"] = detail,
            ["instance"] = context.Request.Path.Value,
            ["correlationId"] = correlationId
        };

        if (errors is { Count: > 0 })
        {
            payload["errors"] = errors;
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
