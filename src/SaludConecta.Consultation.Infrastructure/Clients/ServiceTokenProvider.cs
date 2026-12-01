using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SaludConecta.Consultation.Application.Abstractions;

namespace SaludConecta.Consultation.Infrastructure.Clients;

public sealed class ServicesOptions
{
    public const string SectionName = "Services";
    public string Iam { get; set; } = "http://localhost:5101";
    public string Consent { get; set; } = "http://localhost:5102";
    public string Integration { get; set; } = "http://localhost:5103";
}

public sealed class ServiceClientOptions
{
    public const string SectionName = "ServiceClient";
    public string ClientId { get; set; } = "consultation-service";
    public string ClientSecret { get; set; } = "consultation-local-secret";
}

public interface IServiceTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}

public sealed class ServiceTokenProvider : IServiceTokenProvider
{
    private readonly HttpClient _httpClient;
    private readonly ServiceClientOptions _options;
    private readonly ICorrelationContext _correlationContext;
    private readonly ILogger<ServiceTokenProvider> _logger;
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    private string? _cachedToken;
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public ServiceTokenProvider(
        HttpClient httpClient,
        IOptions<ServiceClientOptions> options,
        ICorrelationContext correlationContext,
        ILogger<ServiceTokenProvider> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _correlationContext = correlationContext;
        _logger = logger;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _expiresAt)
        {
            return _cachedToken;
        }

        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _expiresAt)
            {
                return _cachedToken;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/service-tokens")
            {
                Content = JsonContent.Create(new
                {
                    clientId = _options.ClientId,
                    clientSecret = _options.ClientSecret
                })
            };

            if (!string.IsNullOrWhiteSpace(_correlationContext.CorrelationId))
            {
                request.Headers.TryAddWithoutValidation("X-Correlation-Id", _correlationContext.CorrelationId);
            }

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var payload = await response.Content.ReadFromJsonAsync<ServiceTokenResponse>(cancellationToken: cancellationToken)
                ?? throw new InvalidOperationException("IAM returned an empty service token response.");

            _cachedToken = payload.AccessToken;
            _expiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(30, payload.ExpiresIn - 30));

            _logger.LogDebug("Obtained new IAM service token for client {ClientId}", _options.ClientId);
            return _cachedToken;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private sealed record ServiceTokenResponse(
        [property: JsonPropertyName("accessToken")] string AccessToken,
        [property: JsonPropertyName("expiresIn")] int ExpiresIn,
        [property: JsonPropertyName("role")] string Role);
}

public sealed class CorrelationContext : ICorrelationContext
{
    private static readonly AsyncLocal<string?> Current = new();

    public string CorrelationId
    {
        get => Current.Value ?? string.Empty;
        set => Current.Value = value;
    }
}
