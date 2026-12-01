namespace SaludConecta.Consultation.Application.Exceptions;

public abstract class ConsultationException : Exception
{
    protected ConsultationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class ValidationException : ConsultationException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationException(string message, IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Errors = errors ?? new Dictionary<string, string[]>();
    }
}

public sealed class ForbiddenAccessException : ConsultationException
{
    public string? DenialReason { get; }

    public ForbiddenAccessException(string message, string? denialReason = null)
        : base(message)
    {
        DenialReason = denialReason;
    }
}

public sealed class NotFoundException : ConsultationException
{
    public NotFoundException(string message) : base(message)
    {
    }
}

public sealed class ExternalServiceUnavailableException : ConsultationException
{
    public ExternalServiceUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class AuditFailureException : ConsultationException
{
    public AuditFailureException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
