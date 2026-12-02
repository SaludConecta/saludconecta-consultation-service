using System.Net;
using SaludConecta.Consultation.IntegrationTests.Infrastructure;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Endpoints;

[Collection(ConsultationIntegrationCollection.Name)]
public sealed class HealthEndpointTests
{
    private readonly ConsultationApiFixture _fixture;

    public HealthEndpointTests(ConsultationApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Should_ReturnOkWithCorrelationHeader_When_CallingHealth()
    {
        var client = _fixture.Factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("X-Correlation-Id"));
    }
}
