using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Application.Exceptions;
using SaludConecta.Consultation.Domain.Model.Enums;

namespace SaludConecta.Consultation.Infrastructure.Clients;

internal static class ClientJsonOptions
{
    public static readonly JsonSerializerOptions Default = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}

public sealed class IamHttpClient : IIamClient
{
    private readonly HttpClient _httpClient;
    private readonly IServiceTokenProvider _tokenProvider;
    private readonly ICorrelationContext _correlationContext;
    private readonly ILogger<IamHttpClient> _logger;

    public IamHttpClient(
        HttpClient httpClient,
        IServiceTokenProvider tokenProvider,
        ICorrelationContext correlationContext,
        ILogger<IamHttpClient> logger)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _correlationContext = correlationContext;
        _logger = logger;
    }

    public async Task<InternalUserDto?> FindPatientByDocumentAsync(
        DocumentType documentType,
        string documentNumber,
        CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        var url = $"/internal/v1/patient-accounts?documentType={Uri.EscapeDataString(documentType.ToString())}&documentNumber={Uri.EscapeDataString(documentNumber)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<InternalUserDto>(ClientJsonOptions.Default, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "IAM patient lookup failed");
            throw new ExternalServiceUnavailableException("El servicio de identidad no está disponible en este momento.", ex);
        }
    }

    public async Task<InternalUserDto?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/internal/v1/users/{userId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<InternalUserDto>(ClientJsonOptions.Default, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "IAM user lookup failed for userId {UserId}", userId);
            throw new ExternalServiceUnavailableException("El servicio de identidad no está disponible en este momento.", ex);
        }
    }

    private void AddCorrelationHeader(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_correlationContext.CorrelationId))
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", _correlationContext.CorrelationId);
        }
    }
}

public sealed class ConsentHttpClient : IConsentClient
{
    private readonly HttpClient _httpClient;
    private readonly IServiceTokenProvider _tokenProvider;
    private readonly ICorrelationContext _correlationContext;
    private readonly ILogger<ConsentHttpClient> _logger;

    public ConsentHttpClient(
        HttpClient httpClient,
        IServiceTokenProvider tokenProvider,
        ICorrelationContext correlationContext,
        ILogger<ConsentHttpClient> logger)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _correlationContext = correlationContext;
        _logger = logger;
    }

    public async Task<AuthorizationCheckResponseDto> CheckAuthorizationAsync(
        AuthorizationCheckRequestDto requestDto,
        CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/authorizations/check")
        {
            Content = JsonContent.Create(requestDto, options: ClientJsonOptions.Default)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<AuthorizationCheckResponseDto>(ClientJsonOptions.Default, cancellationToken)
                ?? new AuthorizationCheckResponseDto("DENIED", null, null, null, null, null, "NO_CONSENT");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Consent authorization check failed");
            throw new ExternalServiceUnavailableException("El servicio de consentimientos no está disponible.", ex);
        }
    }

    public async Task<RecordAccessResponseDto> RecordAccessAsync(
        RecordAccessRequestDto requestDto,
        CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/access-records")
        {
            Content = JsonContent.Create(requestDto, options: ClientJsonOptions.Default)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<RecordAccessResponseDto>(ClientJsonOptions.Default, cancellationToken)
            ?? throw new InvalidOperationException("Consent service returned an empty access-record response.");
    }

    public async Task<PatientAuthorizationStatusDto> GetPatientAuthorizationStatusAsync(
        Guid patientId,
        string professionalBearerToken,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/patients/{patientId}/authorization-status");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", professionalBearerToken);
        AddCorrelationHeader(request);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<PatientAuthorizationStatusDto>(ClientJsonOptions.Default, cancellationToken)
                ?? new PatientAuthorizationStatusDto(AuthorizationStatus.NONE, null);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Consent authorization-status lookup failed for patient {PatientId}", patientId);
            throw new ExternalServiceUnavailableException("El servicio de consentimientos no está disponible.", ex);
        }
    }

    private void AddCorrelationHeader(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_correlationContext.CorrelationId))
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", _correlationContext.CorrelationId);
        }
    }
}

public sealed class IntegrationHttpClient : IIntegrationClient
{
    private readonly HttpClient _httpClient;
    private readonly IServiceTokenProvider _tokenProvider;
    private readonly ICorrelationContext _correlationContext;
    private readonly ILogger<IntegrationHttpClient> _logger;

    public IntegrationHttpClient(
        HttpClient httpClient,
        IServiceTokenProvider tokenProvider,
        ICorrelationContext correlationContext,
        ILogger<IntegrationHttpClient> logger)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _correlationContext = correlationContext;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IntegratedResourceDto>> GetIntegratedResourcesAsync(
        Guid patientId,
        string? resourceType = null,
        DateTimeOffset? updatedSince = null,
        CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        var queryParams = new List<string>();
        if (!string.IsNullOrWhiteSpace(resourceType))
        {
            queryParams.Add($"type={Uri.EscapeDataString(resourceType)}");
        }
        if (updatedSince.HasValue)
        {
            queryParams.Add($"updatedSince={Uri.EscapeDataString(updatedSince.Value.ToString("O"))}");
        }

        var queryString = queryParams.Count > 0 ? "?" + string.Join("&", queryParams) : string.Empty;
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/internal/v1/patients/{patientId}/integrated-resources{queryString}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<IntegratedResourceDto>>(ClientJsonOptions.Default, cancellationToken)
            ?? [];
    }

    public async Task<DocumentContentDto?> GetDocumentContentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/internal/v1/documents/{documentId}/content");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        AddCorrelationHeader(request);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                throw new ExternalServiceUnavailableException("El contenido del documento no está disponible temporalmente.");
            }

            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/pdf";
            return new DocumentContentDto(bytes, contentType);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Integration document content fetch failed for document {DocumentId}", documentId);
            throw new ExternalServiceUnavailableException("El servicio de integración clínica no está disponible.", ex);
        }
    }

    private void AddCorrelationHeader(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_correlationContext.CorrelationId))
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", _correlationContext.CorrelationId);
        }
    }
}
