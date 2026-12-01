namespace SaludConecta.Consultation.Application.Abstractions;

public interface ICommandHandler<in TCommand, TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

public interface IQueryHandler<in TQuery, TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}

public sealed record ActorContext(
    Guid ActorId,
    string Role,
    Guid? PatientId,
    Guid? EstablishmentId,
    string? BearerToken = null);

public interface ICorrelationContext
{
    string CorrelationId { get; set; }
}

public interface IIntegrationEventProcessor
{
    Task ProcessAsync(string eventType, string payloadJson, string correlationId, CancellationToken cancellationToken = default);
}
